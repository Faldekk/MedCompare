using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using MedCompare.Application.Models;
using Microsoft.Data.Sqlite;
using Microsoft.VisualBasic.FileIO;

namespace MedCompare.Infrastructure.SQLite;

/// <summary>Offline exact checked-ChEBI identity bridge. Never follows parent, salt or ontology relations.</summary>
public static class ChebiRegistryMapping
{
    public sealed record NameEvidence(long ChebiId, string Name, string Field, string RecordId, bool Checked);
    public sealed record Decision(string Alias, string NormalizedAlias, string[] RegistryNames, long? ChebiId,
        string? PreferredName, long[] LocalIds, string Status, string Reason,
        NameEvidence[] RegistryEvidence, NameEvidence[] LocalEvidence);
    private sealed record Vocabulary(string Release, Dictionary<long, string> Entities,
        Dictionary<string, List<NameEvidence>> Names, Dictionary<string, string> Hashes);
    private static string Key(string value) => string.Join(" ", value.Trim().ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static async Task RunAsync(string sourcePath, string? newDestination, string vocabularyDirectory, string reportPath,
        CancellationToken token = default)
    {
        RequireIsolatedPath(sourcePath);
        RequireIsolatedPath(reportPath);
        RequireIsolatedPath(vocabularyDirectory);
        if (newDestination is not null) RequireIsolatedPath(newDestination);
        var source = SqliteConnectionFactory.ForReadOnlySnapshot(sourcePath);
        if (File.Exists(reportPath) || Directory.Exists(reportPath)) throw new ArgumentException("New absolute report path required.");
        if (newDestination is not null && (File.Exists(newDestination) || Directory.Exists(newDestination)
            || Path.GetFullPath(newDestination).Equals(Path.GetFullPath(reportPath), StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("New absolute snapshot destination required. Never overwrite an existing database.");
        var sourceHash = Hash(source.DatabasePath);
        var baseline = await new SqliteRegistryMedicationResolver(source).ResolveAllAsync(token);
        var local = new List<SubstanceIdentity>();
        await using (var connection = source.CreateConnection())
        {
            await connection.OpenAsync(token);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT id,name,ddinter_id,source FROM active_substances ORDER BY id";
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) local.Add(new(reader.GetInt64(0), reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3)));
        }
        var components = baseline.SelectMany(product => product.Components).ToArray();
        var wanted = components.Select(component => Key(component.SourceName)).Concat(local.Select(row => Key(row.Name))).ToHashSet(StringComparer.Ordinal);
        var vocabulary = Load(vocabularyDirectory, wanted, token);
        HashSet<long> Ids(string name) => vocabulary.Names.GetValueOrDefault(Key(name))?.Select(row => row.ChebiId).ToHashSet() ?? [];
        var localByChebi = new Dictionary<long, List<SubstanceIdentity>>();
        foreach (var row in local)
        {
            var ids = Ids(row.Name);
            if (ids.Count != 1 || !vocabulary.Entities.ContainsKey(ids.Single())
                || !vocabulary.Names[Key(row.Name)].Any(evidence => evidence.Checked)) continue;
            var id = ids.Single();
            if (!localByChebi.TryGetValue(id, out var candidates)) localByChebi[id] = candidates = [];
            candidates.Add(row);
        }
        var decisions = new List<Decision>();
        foreach (var group in components.GroupBy(component => SubstanceIdentityRules.Normalize(component.SourceName), StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            var variants = group.Select(row => row.SourceName).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            Decision Skip(string reason, long? id = null) => new(variants[0], group.Key, variants, id,
                id.HasValue ? vocabulary.Entities.GetValueOrDefault(id.Value) : null, [], "Skipped", reason, [], []);
            if (group.All(row => row.Substance.IsResolved)) { decisions.Add(Skip("AlreadyResolved")); continue; }
            if (group.Any(row => row.Substance.MatchStatus != SubstanceMatchStatus.NotFound))
            { decisions.Add(Skip("ExistingLocalConflict")); continue; }
            var matches = variants.Select(name => Ids(name)).ToArray();
            if (matches.Any(ids => ids.Count == 0)) { decisions.Add(Skip("NoExactCheckedChebiName")); continue; }
            var entities = matches.SelectMany(ids => ids).Distinct().ToArray();
            if (matches.Any(ids => ids.Count != 1) || entities.Length != 1)
            { decisions.Add(Skip("AmbiguousChebiName")); continue; }
            var entity = entities[0];
            if (!vocabulary.Entities.ContainsKey(entity) || variants.Any(name => !vocabulary.Names[Key(name)].Any(evidence => evidence.Checked)))
            { decisions.Add(Skip("UnreviewedChebiEntityOrSynonym")); continue; }
            if (!localByChebi.TryGetValue(entity, out var targets)) { decisions.Add(Skip("ChebiEntityNotInLocalDictionary", entity)); continue; }
            if (targets.Any(row => row.LocalId <= 0) || SubstanceIdentityRules.Classify(targets, targets[0].Name) != SubstanceMatchStatus.Matched)
            { decisions.Add(Skip("ConflictingLocalIdentities", entity)); continue; }
            var registryEvidence = variants.SelectMany(name => vocabulary.Names[Key(name)]).Where(row => row.ChebiId == entity).Distinct().ToArray();
            var targetEvidence = targets.SelectMany(row => vocabulary.Names[Key(row.Name)]).Where(row => row.ChebiId == entity).Distinct().ToArray();
            decisions.Add(new(variants[0], group.Key, variants, entity, vocabulary.Entities[entity], targets.Select(row => row.LocalId).Order().ToArray(),
                "ExactDictionaryIdentity", "Both names identify one identical checked 3-star ChEBI record; no parent/salt conversion.", registryEvidence, targetEvidence));
        }
        if (Hash(source.DatabasePath) != sourceHash) throw new IOException("Source changed while planning; no snapshot created.");
        IReadOnlyList<RegistryMedicationResolution> after = baseline;
        var inserted = 0;
        if (newDestination is not null)
        {
            SnapshotExport.Create(source.DatabasePath, newDestination); // Retain original source as the pre-change backup.
            await using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = newDestination, Mode = SqliteOpenMode.ReadWrite, Pooling = false, ForeignKeys = true }.ToString()))
            {
                await connection.OpenAsync(token);
                using var transaction = connection.BeginTransaction();
                foreach (var mapping in decisions.Where(row => row.Status == "ExactDictionaryIdentity"))
                foreach (var localId in mapping.LocalIds)
                {
                    token.ThrowIfCancellationRequested();
                    await using var command = connection.CreateCommand(); command.Transaction = transaction;
                    command.CommandText = """
                        INSERT INTO active_substance_synonyms(active_substance_id,synonym,normalized_synonym,source,created_at)
                        VALUES($id,$alias,$normalized,$source,$created)
                        """;
                    command.Parameters.AddWithValue("$id", localId);
                    command.Parameters.AddWithValue("$alias", mapping.Alias);
                    command.Parameters.AddWithValue("$normalized", mapping.NormalizedAlias);
                    command.Parameters.AddWithValue("$source", $"ChEBI:{mapping.ChebiId}; release={vocabulary.Release}; exact-checked-v1; names-sha256={vocabulary.Hashes["names.tsv.gz"]}");
                    command.Parameters.AddWithValue("$created", DateTime.UtcNow.ToString("O"));
                    inserted += await command.ExecuteNonQueryAsync(token);
                }
                // Commit only this new disposable copy. The original source is the retained backup.
                transaction.Commit();
            }
            var destination = SqliteConnectionFactory.ForReadOnlySnapshot(newDestination);
            after = await new SqliteRegistryMedicationResolver(destination).ResolveAllAsync(token);
            var previousResolved = baseline.Where(row => row.CanTransfer).Select(row => row.Product!.ProductId).ToHashSet();
            if (after.Any(row => previousResolved.Contains(row.Product!.ProductId) && !row.CanTransfer))
                throw new InvalidOperationException("Coverage regression in the new copy. Do not promote this snapshot.");
            await using var verify = destination.CreateConnection(); await verify.OpenAsync(token);
            await using var integrity = verify.CreateCommand(); integrity.CommandText = "PRAGMA integrity_check";
            if (!string.Equals(await integrity.ExecuteScalarAsync(token) as string, "ok", StringComparison.Ordinal)) throw new IOException("Mapped snapshot integrity failed.");
            await using var foreignKeys = verify.CreateCommand(); foreignKeys.CommandText = "PRAGMA foreign_key_check";
            await using var rows = await foreignKeys.ExecuteReaderAsync(token);
            if (await rows.ReadAsync(token)) throw new IOException("Mapped snapshot has foreign-key violations.");
        }
        if (Hash(source.DatabasePath) != sourceHash) throw new IOException("Original backup changed; reject this run.");
        var report = new
        {
            Schema = "chebi-rpl-exact-v1", Applied = newDestination is not null, OriginalBackupSha256 = sourceHash, OriginalBackupUnchanged = true,
            SourceDatasetId = baseline.FirstOrDefault()?.DatasetId, MappedDatasetId = after.FirstOrDefault()?.DatasetId,
            Vocabulary = new { Provider = "EMBL-EBI ChEBI", vocabulary.Release, License = "CC BY 4.0", Url = "https://ftp.ebi.ac.uk/pub/databases/chebi/flat_files/", vocabulary.Hashes },
            Method = "Exact names on both sides; active CHECKED status; 3 stars; unique same ChEBI ID. No inferred salt/parent/stereo equivalence, brand-name joins, fuzzy matching or suffix removal.",
            ProductCount = baseline.Count, ResolvedBefore = baseline.Count(row => row.CanTransfer), ResolvedAfter = after.Count(row => row.CanTransfer),
            ProductStatusesAfter = after.GroupBy(row => row.Status).ToDictionary(group => group.Key.ToString(), group => group.Count()),
            AliasesPlanned = decisions.Count(row => row.Status == "ExactDictionaryIdentity"), AliasRowsInserted = inserted,
            DecisionCounts = decisions.GroupBy(row => row.Reason).ToDictionary(group => group.Key, group => group.Count()), Decisions = decisions
        };
        var options = new JsonSerializerOptions { WriteIndented = true }; options.Converters.Add(new JsonStringEnumConverter());
        await using var output = new FileStream(reportPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await JsonSerializer.SerializeAsync(output, report, options, token);
    }

    private static Vocabulary Load(string directory, HashSet<string> wanted, CancellationToken token)
    {
        string FilePath(string name) => Path.Combine(directory, name);
        var files = new[] { "README", "LICENSE", "compounds.tsv.gz", "names.tsv.gz", "status.tsv.gz" };
        foreach (var name in files) RequireIsolatedPath(FilePath(name));
        var readme = File.ReadAllText(FilePath("README"));
        var release = Regex.Match(readme, @"ChEBI Release:\s*(\d+)").Groups[1].Value;
        if (release.Length == 0 || !File.ReadAllText(FilePath("LICENSE")).Contains("Attribution 4.0", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Versioned official ChEBI README/LICENSE required.");
        var hashes = files.ToDictionary(name => name, name => Hash(FilePath(name)), StringComparer.Ordinal);
        var statusRows = ReadTsv(FilePath("status.tsv.gz"), token).ToArray();
        var statuses = statusRows.Where(row => row["name"] == "CHECKED").Select(row => row["id"]).ToHashSet();
        var liveStatuses = statusRows.Where(row => row["name"] is "CHECKED" or "OK").Select(row => row["id"]).ToHashSet();
        if (statuses.Count != 1) throw new InvalidDataException("Expected one checked ChEBI status.");
        var entities = new Dictionary<long, string>();
        var names = new Dictionary<string, List<NameEvidence>>(StringComparer.Ordinal);
        void Add(long id, string name, string field, string record, bool isChecked)
        {
            var key = Key(name);
            if (!wanted.Contains(key)) return;
            if (!names.TryGetValue(key, out var matches)) names[key] = matches = [];
            matches.Add(new(id, name, field, record, isChecked));
        }
        var liveEntities = new HashSet<long>();
        foreach (var row in ReadTsv(FilePath("compounds.tsv.gz"), token))
        {
            if (!liveStatuses.Contains(row["status_id"])) continue;
            var id = long.Parse(row["id"], System.Globalization.CultureInfo.InvariantCulture);
            liveEntities.Add(id);
            var isChecked = statuses.Contains(row["status_id"]) && row["stars"] == "3";
            if (isChecked) entities.Add(id, row["name"]);
            Add(id, row["name"], "compounds.name", row["id"], isChecked);
            Add(id, row["ascii_name"], "compounds.ascii_name", row["id"], isChecked);
        }
        foreach (var row in ReadTsv(FilePath("names.tsv.gz"), token))
        {
            if (!liveStatuses.Contains(row["status_id"]) || row["type"] is not ("SYNONYM" or "IUPAC NAME" or "INN")) continue;
            var id = long.Parse(row["compound_id"], System.Globalization.CultureInfo.InvariantCulture);
            if (!liveEntities.Contains(id)) continue;
            var isChecked = statuses.Contains(row["status_id"]) && entities.ContainsKey(id);
            Add(id, row["name"], "names.name", row["id"], isChecked);
            Add(id, row["ascii_name"], "names.ascii_name", row["id"], isChecked);
        }
        foreach (var name in files)
            if (Hash(FilePath(name)) != hashes[name]) throw new IOException("Vocabulary changed while being read; reject this plan.");
        return new(release, entities, names, hashes);
    }

    private static IEnumerable<Dictionary<string, string>> ReadTsv(string path, CancellationToken token)
    {
        using var file = File.OpenRead(path); using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var parser = new TextFieldParser(gzip) { Delimiters = ["\t"], HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = false };
        var header = parser.ReadFields() ?? throw new InvalidDataException("Missing TSV header.");
        while (!parser.EndOfData)
        {
            token.ThrowIfCancellationRequested();
            var values = parser.ReadFields()!;
            if (values.Length != header.Length) throw new InvalidDataException("Unexpected TSV column count.");
            yield return header.Select((column, index) => (column, index)).ToDictionary(item => item.column, item => values[item.index], StringComparer.Ordinal);
        }
    }
    private static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
    private static void RequireIsolatedPath(string path)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Absolute isolated path required.");
        var full = Path.GetFullPath(path);
        var activeRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClinicDaddy");
        if (full.Equals(activeRoot, StringComparison.OrdinalIgnoreCase) || full.StartsWith(activeRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The active desktop profile is excluded from mapping operations.");
        FileSystemInfo? entry = File.Exists(full) ? new FileInfo(full) : new DirectoryInfo(full);
        while (entry is not null)
        {
            if (entry.Exists && (entry.Attributes & FileAttributes.ReparsePoint) != 0) throw new ArgumentException("Symlink/junction paths are excluded.");
            entry = entry is FileInfo file ? file.Directory : ((DirectoryInfo)entry).Parent;
        }
    }
}
