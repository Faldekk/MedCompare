using System.Text.Json;
using MedCompare.Application.Models;
using Microsoft.Data.Sqlite;

namespace MedCompare.Infrastructure.SQLite;

/// <summary>Stages distinct chemical forms and verbatim source relationships. Never creates identity aliases.</summary>
public static class GsrsChemicalFormEvidence
{
    public sealed record Artifact(string Name, string NormalizedName, string UnII, string File, string Sha256, string Url);
    public sealed record Decision(string Name, string NormalizedName, string FormUnII, string? FormLabel,
        string? Formula, string Status, string? ParentUnII, long[] LocalParentIds, string[] RelationshipTypes);
    private static string Key(string value) => string.Join(" ", value.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static async Task StageAsync(string sourcePath, string destination, string fdaDirectory, string artifactDirectory,
        string urplReport, string reportPath, CancellationToken token = default)
    {
        foreach (var path in new[] { sourcePath, destination, fdaDirectory, artifactDirectory, urplReport, reportPath }) MappingSnapshotSafety.RequireIsolatedPath(path);
        if (File.Exists(destination) || Directory.Exists(destination) || File.Exists(reportPath) || Directory.Exists(reportPath)
            || Path.GetFullPath(destination).Equals(Path.GetFullPath(reportPath), StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("New distinct snapshot and report paths required.");
        string Input(string directory, string name)
        {
            if (Path.GetFileName(name) != name) throw new InvalidDataException("Plain file name required.");
            var path = Path.Combine(directory, name); MappingSnapshotSafety.RequireIsolatedPath(path); return path;
        }
        var sourceHash = MappingSnapshotSafety.Hash(sourcePath);
        var manifestPath = Input(artifactDirectory, "manifest.json"); var manifestHash = MappingSnapshotSafety.Hash(manifestPath);
        using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(manifestPath, token));
        if (manifest.RootElement.GetProperty("Schema").GetString() != "gsrs-form-artifacts-v1"
            || manifest.RootElement.GetProperty("SourceSnapshotSha256").GetString() != sourceHash
            || manifest.RootElement.GetProperty("UrplReportSha256").GetString() != MappingSnapshotSafety.Hash(urplReport)) throw new InvalidDataException("Stale source or nomenclature evidence.");
        using var prior = JsonDocument.Parse(await File.ReadAllTextAsync(urplReport, token));
        if (prior.RootElement.GetProperty("Schema").GetString() != "urpl-unii-mapping-v1") throw new InvalidDataException("Unsupported nomenclature report.");
        var knownNames = prior.RootElement.GetProperty("Decisions").EnumerateArray().ToDictionary(row => row.GetProperty("NormalizedName").GetString()!);
        var factory = SqliteConnectionFactory.ForReadOnlySnapshot(sourcePath);
        var baseline = await new SqliteRegistryMedicationResolver(factory).ResolveAllAsync(token);
        var unresolved = baseline.SelectMany(product => product.Components).Where(component => !component.Substance.IsResolved)
            .Select(component => SubstanceIdentityRules.Normalize(component.SourceName)).ToHashSet();
        var local = new List<SubstanceIdentity>();
        await using (var connection = factory.CreateConnection())
        {
            await connection.OpenAsync(token); await using var command = connection.CreateCommand();
            command.CommandText = "SELECT id,name,ddinter_id,source FROM active_substances ORDER BY id";
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) local.Add(new(reader.GetInt64(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3)));
        }
        var fdaPath = Input(fdaDirectory, "source.manifest.json"); var fdaHash = MappingSnapshotSafety.Hash(fdaPath);
        using var fda = JsonDocument.Parse(await File.ReadAllTextAsync(fdaPath, token));
        var hashes = new Dictionary<string, string> { [manifestPath] = manifestHash, [fdaPath] = fdaHash, [urplReport] = MappingSnapshotSafety.Hash(urplReport) };
        foreach (var file in new[] { "UNIIs.zip", "UNII_Data.zip" })
        {
            var path = Input(fdaDirectory, file); var expected = fda.RootElement.GetProperty("FilesSha256").GetProperty(file).GetString()!;
            if (MappingSnapshotSafety.Hash(path) != expected) throw new InvalidDataException("FDA source checksum mismatch."); hashes[path] = expected;
        }
        var localNames = local.Select(row => Key(row.Name)).ToHashSet(); var nameIds = new Dictionary<string, HashSet<string>>();
        foreach (var (row, _) in UrplUnIIRegistryMapping.ReadArchive(Input(fdaDirectory, "UNIIs.zip"), fda.RootElement.GetProperty("NamesEntry").GetString()!, token))
            foreach (var name in new[] { row["NAME"], row["DISPLAY_NAME"] })
                if (localNames.Contains(Key(name))) { if (!nameIds.TryGetValue(Key(name), out var ids)) nameIds[Key(name)] = ids = []; ids.Add(row["UNII"]); }
        var records = UrplUnIIRegistryMapping.ReadArchive(Input(fdaDirectory, "UNII_Data.zip"), fda.RootElement.GetProperty("RecordsEntry").GetString()!, token)
            .Where(item => localNames.Contains(Key(item.Row["DISPLAY_NAME"]))).ToDictionary(item => item.Row["UNII"], item => item.Row);
        var parentIndex = local.Where(row => nameIds.TryGetValue(Key(row.Name), out var ids) && ids.Count == 1 && records.TryGetValue(ids.Single(), out var record)
                && Key(record["DISPLAY_NAME"]) == Key(row.Name) && record["SUBSTANCE_TYPE"] == "chemical" && record["INGREDIENT_TYPE"] == "INGREDIENT SUBSTANCE")
            .GroupBy(row => nameIds[Key(row.Name)].Single()).ToDictionary(group => group.Key, group => group.ToArray());
        var decisions = new List<Decision>(); var payloads = new Dictionary<string, (string Json, Artifact Artifact)>();
        foreach (var artifact in manifest.RootElement.GetProperty("Files").Deserialize<Artifact[]>()!)
        {
            token.ThrowIfCancellationRequested();
            if (!unresolved.Contains(artifact.NormalizedName) || SubstanceIdentityRules.Normalize(artifact.Name) != artifact.NormalizedName
                || !knownNames.TryGetValue(artifact.NormalizedName, out var proof) || proof.GetProperty("UnII").GetString() != artifact.UnII
                || proof.GetProperty("Reason").GetString() is "CrossSourceAmbiguityRequiresReview" or "ExistingLocalConflict") throw new InvalidDataException("Unsupported or ambiguous source name.");
            var bilingual = proof.GetProperty("BilingualEvidence").EnumerateArray().ToArray();
            if (bilingual.Length == 0 || bilingual.Any(row => row.GetProperty("Status").GetString() != "ExactBilingualRow")) throw new InvalidDataException("Exact bilingual evidence required.");
            var expectedUrl = $"https://gsrs.ncats.nih.gov/api/v1/substances({artifact.UnII})?view=full";
            if (!System.Text.RegularExpressions.Regex.IsMatch(artifact.UnII, "^[A-Z0-9]{10}$") || artifact.Url != expectedUrl) throw new InvalidDataException("Unexpected GSRS identity URL.");
            var path = Input(artifactDirectory, artifact.File);
            if (MappingSnapshotSafety.Hash(path) != artifact.Sha256) throw new InvalidDataException("GSRS checksum mismatch."); hashes[path] = artifact.Sha256;
            var payload = await File.ReadAllTextAsync(path, token); using var json = JsonDocument.Parse(payload); var root = json.RootElement;
            if (root.GetProperty("approvalID").GetString() != artifact.UnII) throw new InvalidDataException("Wrong GSRS identity.");
            void Skip(string reason) => decisions.Add(new(artifact.Name, artifact.NormalizedName, artifact.UnII, null, null, reason, null, [], []));
            if (root.GetProperty("substanceClass").GetString() != "chemical"
                || (root.TryGetProperty("deprecated", out var deprecated) && deprecated.GetBoolean())) { Skip("Skipped_NotCurrentChemicalIdentity"); continue; }
            var labels = root.GetProperty("names").EnumerateArray().Where(row => !row.TryGetProperty("deprecated", out var dep) || !dep.GetBoolean())
                .Select(row => row.GetProperty("name").GetString()!).ToArray();
            if (bilingual.Any(row => !labels.Any(name => Key(name) == Key(row.GetProperty("EnglishName").GetString()!)))) { Skip("Skipped_NoExactGsrsBilingualName"); continue; }
            var label = labels.FirstOrDefault(name => root.GetProperty("names").EnumerateArray().Any(row => row.GetProperty("name").GetString() == name && row.TryGetProperty("displayName", out var display) && display.GetBoolean())) ?? labels[0];
            var relations = root.GetProperty("relationships").EnumerateArray().Where(row => !row.TryGetProperty("deprecated", out var dep) || !dep.GetBoolean()).ToArray();
            string? Related(JsonElement relation) => relation.GetProperty("relatedSubstance").TryGetProperty("approvalID", out var id) ? id.GetString() : null;
            var moieties = relations.Where(row => row.GetProperty("type").GetString() == "ACTIVE MOIETY").Select(Related).Where(id => id is not null).Distinct().ToArray();
            var parent = moieties.Length == 1 && moieties[0] != artifact.UnII ? moieties[0] : null;
            var parentIds = Array.Empty<long>(); var status = "ExactFormOnly_NoDistinctMoiety";
            if (parent is not null)
            {
                status = "ExplicitMoiety_NoLocalParent";
                if (relations.Any(row => row.GetProperty("type").GetString()!.Contains("SALT/SOLVATE", StringComparison.Ordinal) && Related(row) == parent)
                    && parentIndex.TryGetValue(parent, out var targets))
                {
                    status = "ConflictingLocalParent";
                    if (SubstanceIdentityRules.Classify(targets, targets[0].Name) == SubstanceMatchStatus.Matched)
                    { parentIds = targets.Select(row => row.LocalId).Order().ToArray(); status = "ExplicitSaltSolvateAndMoiety_ReviewRequired"; }
                }
            }
            if (moieties.Length > 1) status = "MultipleActiveMoieties_ReviewRequired";
            var formula = root.TryGetProperty("structure", out var structure) && structure.TryGetProperty("formula", out var value) ? value.GetString() : null;
            decisions.Add(new(artifact.Name, artifact.NormalizedName, artifact.UnII, label, formula, status, parent, parentIds,
                relations.Select(row => row.GetProperty("type").GetString()!).Distinct().Order().ToArray()));
            payloads[artifact.UnII] = (payload, artifact);
        }
        foreach (var (path, hash) in hashes) if (MappingSnapshotSafety.Hash(path) != hash) throw new IOException("Evidence changed while planning.");
        if (MappingSnapshotSafety.Hash(sourcePath) != sourceHash) throw new IOException("Source copy changed.");
        SnapshotExport.Create(sourcePath, destination);
        await using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = destination, Mode = SqliteOpenMode.ReadWrite, Pooling = false, ForeignKeys = true }.ToString()))
        {
            await connection.OpenAsync(token); using var transaction = connection.BeginTransaction();
            await using var schema = connection.CreateCommand(); schema.Transaction = transaction;
            schema.CommandText = """
                CREATE TABLE IF NOT EXISTS registry_chemical_forms(form_unii TEXT PRIMARY KEY, official_name TEXT NOT NULL, formula TEXT,
                    source_url TEXT NOT NULL, source_sha256 TEXT NOT NULL, source_json TEXT NOT NULL,
                    approval_scope TEXT NOT NULL CHECK(approval_scope='evidence_only_not_for_interaction_transfer'));
                CREATE TABLE IF NOT EXISTS registry_chemical_form_names(normalized_registry_name TEXT PRIMARY KEY, registry_name TEXT NOT NULL,
                    form_unii TEXT NOT NULL REFERENCES registry_chemical_forms(form_unii), evidence_manifest_sha256 TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS registry_chemical_form_parent_links(form_unii TEXT NOT NULL REFERENCES registry_chemical_forms(form_unii),
                    local_parent_id INTEGER NOT NULL REFERENCES active_substances(id), parent_unii TEXT NOT NULL,
                    review_status TEXT NOT NULL CHECK(review_status='needs_review'), PRIMARY KEY(form_unii,local_parent_id));
                """; await schema.ExecuteNonQueryAsync(token);
            foreach (var group in decisions.Where(row => !row.Status.StartsWith("Skipped_", StringComparison.Ordinal)).GroupBy(row => row.FormUnII))
            {
                var form = group.First(); var evidence = payloads[form.FormUnII];
                await Insert("INSERT INTO registry_chemical_forms VALUES($a,$b,$c,$d,$e,$f,'evidence_only_not_for_interaction_transfer')", form.FormUnII, form.FormLabel, form.Formula, evidence.Artifact.Url, evidence.Artifact.Sha256, evidence.Json);
                foreach (var row in group)
                {
                    await Insert("INSERT INTO registry_chemical_form_names VALUES($a,$b,$c,$d)", row.NormalizedName, row.Name, row.FormUnII, manifestHash);
                    foreach (var localId in row.LocalParentIds)
                        await Insert("INSERT OR IGNORE INTO registry_chemical_form_parent_links VALUES($a,$b,$c,'needs_review')", row.FormUnII, localId, row.ParentUnII);
                }
            }
            async Task Insert(string sql, params object?[] values)
            {
                await using var command = connection.CreateCommand(); command.Transaction = transaction; command.CommandText = sql;
                for (var index = 0; index < values.Length; index++) command.Parameters.AddWithValue("$" + (char)('a' + index), values[index] ?? DBNull.Value);
                await command.ExecuteNonQueryAsync(token);
            }
            transaction.Commit();
        }
        var afterFactory = SqliteConnectionFactory.ForReadOnlySnapshot(destination);
        var after = await new SqliteRegistryMedicationResolver(afterFactory).ResolveAllAsync(token);
        if (after.Count != baseline.Count
            || !baseline.Select(row => (row.Product!.ProductId, row.CanTransfer)).SequenceEqual(after.Select(row => (row.Product!.ProductId, row.CanTransfer))))
            throw new InvalidOperationException("Evidence staging must not change transfer eligibility.");
        await using var verify = afterFactory.CreateConnection(); await verify.OpenAsync(token);
        await using var integrity = verify.CreateCommand(); integrity.CommandText = "PRAGMA integrity_check";
        if (!Equals(await integrity.ExecuteScalarAsync(token), "ok")) throw new IOException("Integrity failed.");
        await using var fk = verify.CreateCommand(); fk.CommandText = "PRAGMA foreign_key_check"; await using var violations = await fk.ExecuteReaderAsync(token);
        if (await violations.ReadAsync(token)) throw new IOException("Foreign keys failed.");
        if (MappingSnapshotSafety.Hash(sourcePath) != sourceHash) throw new IOException("Source backup changed.");
        await using var report = new FileStream(reportPath, FileMode.CreateNew, FileAccess.Write);
        await JsonSerializer.SerializeAsync(report, new
        {
            Schema = "gsrs-form-evidence-v1",
            SourceBackupSha256 = sourceHash,
            SourceBackupUnchanged = true,
            ArtifactManifestSha256 = manifestHash,
            NamesStaged = decisions.Count(row => !row.Status.StartsWith("Skipped_", StringComparison.Ordinal)),
            FormsStaged = payloads.Count,
            LocalParentLinks = decisions.SelectMany(row => row.LocalParentIds.Select(id => (row.FormUnII, id))).Distinct().Count(),
            InteractionTransferUnchanged = true,
            FullyResolvedProducts = after.Count(row => row.CanTransfer),
            StatusCounts = decisions.GroupBy(row => row.Status).ToDictionary(group => group.Key, group => group.Count()),
            Decisions = decisions
        },
            new JsonSerializerOptions { WriteIndented = true }, token);
    }
}
