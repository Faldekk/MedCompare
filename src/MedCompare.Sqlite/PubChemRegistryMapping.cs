using System.Text.Json;
using System.Text.RegularExpressions;
using MedCompare.Application.Models;

namespace MedCompare.Infrastructure.SQLite;

/// <summary>Exact synonym, globally unique complete-name lookup and FDA CID/full InChIKey agreement.</summary>
public static class PubChemRegistryMapping
{
    public sealed record Artifact(string File, string Sha256, string Url, string Kind, string? Query = null);
    public sealed record Decision(string Name, string NormalizedName, int ProductsAffected, string Reason,
        long? Cid, string? UnII, string? InChIKey, long[] LocalIds);
    private static string Key(string value) => string.Join(" ", value.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static async Task RunAsync(string sourcePath, string? destination, string fdaDirectory, string artifactDirectory,
        string previousReport, string reportPath, CancellationToken token = default)
    {
        foreach (var path in new[] { sourcePath, fdaDirectory, artifactDirectory, previousReport, reportPath }) MappingSnapshotSafety.RequireIsolatedPath(path);
        if (File.Exists(reportPath) || Directory.Exists(reportPath)) throw new ArgumentException("New report required.");
        if (destination is not null)
        {
            MappingSnapshotSafety.RequireIsolatedPath(destination);
            if (File.Exists(destination) || Directory.Exists(destination) || Path.GetFullPath(destination).Equals(Path.GetFullPath(reportPath), StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("New distinct snapshot required.");
        }
        string Input(string directory, string name)
        {
            if (Path.GetFileName(name) != name) throw new InvalidDataException("Plain artifact file name required.");
            var path = Path.Combine(directory, name); MappingSnapshotSafety.RequireIsolatedPath(path); return path;
        }
        var source = SqliteConnectionFactory.ForReadOnlySnapshot(sourcePath);
        var sourceHash = MappingSnapshotSafety.Hash(source.DatabasePath);
        var artifactManifestPath = Input(artifactDirectory, "manifest.json");
        var artifactManifestHash = MappingSnapshotSafety.Hash(artifactManifestPath);
        var previousReportHash = MappingSnapshotSafety.Hash(previousReport);
        using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(artifactManifestPath, token));
        if (manifest.RootElement.GetProperty("Schema").GetString() != "pubchem-fda-artifacts-v1"
            || manifest.RootElement.GetProperty("SourceSnapshotSha256").GetString() != sourceHash)
            throw new InvalidDataException("Artifacts prepared for a different source snapshot.");
        var fdaManifestPath = Input(fdaDirectory, "source.manifest.json");
        if (MappingSnapshotSafety.Hash(fdaManifestPath) != manifest.RootElement.GetProperty("FdaManifestSha256").GetString())
            throw new InvalidDataException("FDA manifest changed.");
        using var fdaManifest = JsonDocument.Parse(await File.ReadAllTextAsync(fdaManifestPath, token));
        var checksums = new Dictionary<string, string>();
        foreach (var name in new[] { "UNIIs.zip", "UNII_Data.zip" })
        {
            var hash = fdaManifest.RootElement.GetProperty("FilesSha256").GetProperty(name).GetString()!;
            if (MappingSnapshotSafety.Hash(Input(fdaDirectory, name)) != hash) throw new InvalidDataException("FDA checksum mismatch.");
            checksums[Input(fdaDirectory, name)] = hash;
        }
        var baseline = await new SqliteRegistryMedicationResolver(source).ResolveAllAsync(token);
        using var previous = JsonDocument.Parse(await File.ReadAllTextAsync(previousReport, token));
        if (previous.RootElement.GetProperty("Schema").GetString() is not ("urpl-unii-mapping-v1" or "pubchem-fda-mapping-v1")
            || previous.RootElement.GetProperty("MappedDatasetId").GetString() != baseline.FirstOrDefault()?.DatasetId)
            throw new InvalidDataException("Stale or unsupported classification.");
        var blocked = previous.RootElement.GetProperty("Decisions").EnumerateArray()
            .Where(row => row.GetProperty("Reason").GetString() is "CrossSourceAmbiguityRequiresReview" or "ExistingLocalConflict")
            .Select(row => row.GetProperty("NormalizedName").GetString()!).ToHashSet(StringComparer.Ordinal);
        var local = new List<SubstanceIdentity>();
        await using (var connection = source.CreateConnection())
        {
            await connection.OpenAsync(token); await using var command = connection.CreateCommand();
            command.CommandText = "SELECT id,name,ddinter_id,source FROM active_substances ORDER BY id";
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) local.Add(new(reader.GetInt64(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3)));
        }
        var localNames = local.Select(row => Key(row.Name)).ToHashSet();
        var names = new Dictionary<string, HashSet<string>>();
        foreach (var (row, _) in UrplUnIIRegistryMapping.ReadArchive(Input(fdaDirectory, "UNIIs.zip"), fdaManifest.RootElement.GetProperty("NamesEntry").GetString()!, token))
            foreach (var value in new[] { row["NAME"], row["DISPLAY_NAME"] })
                if (localNames.Contains(Key(value)))
                { if (!names.TryGetValue(Key(value), out var ids)) names[Key(value)] = ids = []; ids.Add(row["UNII"]); }
        var records = UrplUnIIRegistryMapping.ReadArchive(Input(fdaDirectory, "UNII_Data.zip"), fdaManifest.RootElement.GetProperty("RecordsEntry").GetString()!, token)
            .Where(item => localNames.Contains(Key(item.Row["DISPLAY_NAME"]))).ToDictionary(item => item.Row["UNII"], item => item.Row);
        var synonyms = new Dictionary<long, HashSet<string>>(); var structures = new Dictionary<long, string>();
        var lookups = new Dictionary<string, HashSet<long>>();
        var artifacts = manifest.RootElement.GetProperty("Files").Deserialize<Artifact[]>()!;
        foreach (var file in artifacts)
        {
            var path = Input(artifactDirectory, file.File);
            if (MappingSnapshotSafety.Hash(path) != file.Sha256) throw new InvalidDataException("PubChem checksum mismatch.");
            checksums[path] = file.Sha256;
            if (!file.Url.StartsWith("https://pubchem.ncbi.nlm.nih.gov/rest/pug/compound/", StringComparison.Ordinal)) throw new InvalidDataException("Unexpected source URL.");
            using var json = JsonDocument.Parse(await File.ReadAllTextAsync(path, token));
            if (file.Kind == "synonyms")
                foreach (var row in json.RootElement.GetProperty("InformationList").GetProperty("Information").EnumerateArray())
                {
                    var cid = row.GetProperty("CID").GetInt64();
                    var labels = row.TryGetProperty("Synonym", out var values) ? values.EnumerateArray().Select(value => Key(value.GetString()!)).ToHashSet() : [];
                    if (!synonyms.TryAdd(cid, labels))
                        throw new InvalidDataException("Duplicate CID synonym response.");
                }
            else if (file.Kind == "properties")
            {
                foreach (var row in json.RootElement.GetProperty("PropertyTable").GetProperty("Properties").EnumerateArray())
                    if (!structures.TryAdd(row.GetProperty("CID").GetInt64(), row.GetProperty("InChIKey").GetString()!)) throw new InvalidDataException("Duplicate CID structure response.");
            }
            else if (file.Kind == "lookup" && file.Query is not null)
            {
                var expected = "https://pubchem.ncbi.nlm.nih.gov/rest/pug/compound/name/" + Uri.EscapeDataString(file.Query) + "/cids/JSON?name_type=complete";
                if (file.Url != expected || !lookups.TryAdd(Key(file.Query), json.RootElement.GetProperty("IdentifierList").GetProperty("CID").EnumerateArray().Select(value => value.GetInt64()).ToHashSet()))
                    throw new InvalidDataException("Invalid or duplicated complete-name lookup.");
            }
            else throw new InvalidDataException("Unsupported artifact kind.");
        }
        var targets = new Dictionary<long, List<(SubstanceIdentity Substance, string UnII, string InChIKey)>>();
        foreach (var substance in local)
        {
            if (!names.TryGetValue(Key(substance.Name), out var ids) || ids.Count != 1 || !records.TryGetValue(ids.Single(), out var row)
                || Key(row["DISPLAY_NAME"]) != Key(substance.Name) || row["INGREDIENT_TYPE"] != "INGREDIENT SUBSTANCE" || row["SUBSTANCE_TYPE"] != "chemical"
                || !long.TryParse(row["PUBCHEM"], out var cid) || !structures.TryGetValue(cid, out var structure) || structure != row["INCHIKEY"]
                || !Regex.IsMatch(structure, "^[A-Z]{14}-[A-Z]{10}-[A-Z]$") || !synonyms.TryGetValue(cid, out var labels) || !labels.Contains(Key(substance.Name))) continue;
            if (!targets.TryGetValue(cid, out var values)) targets[cid] = values = [];
            values.Add((substance, ids.Single(), structure));
        }
        var index = synonyms.SelectMany(row => row.Value.Select(name => (name, row.Key))).GroupBy(row => row.name)
            .ToDictionary(group => group.Key, group => group.Select(row => row.Key).ToHashSet());
        var decisions = new List<Decision>();
        foreach (var group in baseline.SelectMany(product => product.Components.Select(component => (product, component)))
            .GroupBy(row => SubstanceIdentityRules.Normalize(row.component.SourceName), StringComparer.Ordinal))
        {
            if (group.All(row => row.component.Substance.IsResolved)) continue;
            var variants = group.Select(row => row.component.SourceName).Distinct().Order().ToArray();
            var reason = "NoExactPubChemSynonym"; long? acceptedCid = null; string? unii = null; string? structure = null; long[] localIds = [];
            if (blocked.Contains(group.Key)) reason = "CrossSourceAmbiguityRequiresReview";
            else if (group.Any(row => row.component.Substance.MatchStatus != SubstanceMatchStatus.NotFound)) reason = "ExistingLocalConflict";
            else if (variants.Any(name => !IsUnqualifiedName(name))) reason = "QualifiedOrNonSimpleNameRequiresReview";
            else if (variants.All(name => index.ContainsKey(Key(name))))
            {
                var cids = variants.SelectMany(name => index[Key(name)]).ToHashSet();
                if (cids.Count != 1) reason = "AmbiguousPubChemSynonym";
                else
                {
                    var cid = cids.Single();
                    if (!variants.All(name => lookups.TryGetValue(Key(name), out var found) && found.SetEquals([cid]))) reason = "MissingOrAmbiguousGlobalNameLookup";
                    else if (!targets.TryGetValue(cid, out var values)) reason = "NoExactFdaStructureAndLocalIdentity";
                    else if (values.Select(value => value.UnII).Distinct().Count() != 1 || SubstanceIdentityRules.Classify(values.Select(value => value.Substance).ToArray(), values[0].Substance.Name) != SubstanceMatchStatus.Matched)
                        reason = "ConflictingLocalIdentities";
                    else { reason = "ExactPubChemFdaStructure"; acceptedCid = cid; unii = values[0].UnII; structure = values[0].InChIKey; localIds = values.Select(value => value.Substance.LocalId).Order().ToArray(); }
                }
            }
            decisions.Add(new(variants[0], group.Key, group.Select(row => row.product.Product!.ProductId).Distinct().Count(), reason, acceptedCid, unii, structure, localIds));
        }
        foreach (var (path, hash) in checksums) if (MappingSnapshotSafety.Hash(path) != hash) throw new IOException("Source artifact changed while planning.");
        if (MappingSnapshotSafety.Hash(artifactManifestPath) != artifactManifestHash || MappingSnapshotSafety.Hash(previousReport) != previousReportHash
            || MappingSnapshotSafety.Hash(fdaManifestPath) != manifest.RootElement.GetProperty("FdaManifestSha256").GetString())
            throw new IOException("Evidence manifest or classification changed while planning.");
        if (MappingSnapshotSafety.Hash(sourcePath) != sourceHash) throw new IOException("Source snapshot changed.");
        IReadOnlyList<RegistryMedicationResolution> after = baseline; var inserted = 0;
        if (destination is not null)
            (inserted, after) = await MappingSnapshotSafety.ApplyAsync(sourcePath, destination, baseline,
                decisions.Where(row => row.Reason == "ExactPubChemFdaStructure").SelectMany(row => row.LocalIds.Select(id => new MappingSnapshotSafety.Alias(id, row.Name, row.NormalizedName,
                    $"PubChem CID:{row.Cid}; FDA-UNII:{row.UnII}; full-InChIKey:{row.InChIKey}; evidence-manifest-sha256:{artifactManifestHash}"))), token);
        if (MappingSnapshotSafety.Hash(sourcePath) != sourceHash) throw new IOException("Backup changed.");
        await using var output = new FileStream(reportPath, FileMode.CreateNew, FileAccess.Write);
        await JsonSerializer.SerializeAsync(output, new
        {
            Schema = "pubchem-fda-mapping-v1",
            Applied = destination is not null,
            OriginalBackupSha256 = sourceHash,
            OriginalBackupUnchanged = true,
            SourceDatasetId = baseline.FirstOrDefault()?.DatasetId,
            MappedDatasetId = after.FirstOrDefault()?.DatasetId,
            ArtifactManifestSha256 = artifactManifestHash,
            PriorClassificationSha256 = previousReportHash,
            RemainingNamesBefore = decisions.Count,
            NamesAdded = decisions.Count(row => row.Reason == "ExactPubChemFdaStructure"),
            AliasRowsInserted = inserted,
            ResolvedBefore = baseline.Count(row => row.CanTransfer),
            ResolvedAfter = after.Count(row => row.CanTransfer),
            ProductStatusesAfter = after.GroupBy(row => row.Status).ToDictionary(group => group.Key.ToString(), group => group.Count()),
            DecisionCounts = decisions.GroupBy(row => row.Reason).ToDictionary(group => group.Key, group => group.Count()),
            Decisions = decisions.OrderByDescending(row => row.ProductsAffected).ThenBy(row => row.NormalizedName, StringComparer.Ordinal)
        }, new JsonSerializerOptions { WriteIndented = true }, token);
    }

    public static bool IsUnqualifiedName(string name) => Regex.IsMatch(name, "^[A-Za-z]+$")
        && !Regex.IsMatch(name.ToLowerInvariant(), "hydrat|hydric|chlorid|bromid|natric|kalic|calci|fumar|succina|sulfa|phospha|citras|tartras|arginin|besila|mesila");
}
