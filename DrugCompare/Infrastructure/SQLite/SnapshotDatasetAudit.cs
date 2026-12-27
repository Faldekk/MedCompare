using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace DrugCompare.Infrastructure.SQLite;

public sealed record SnapshotIdentity(string FileName, long Bytes, string Sha256);
public sealed record ObservedDatasetLabel(string? Value, long Rows);
public sealed record DatasetManifestEntry(string Table, long? Rows, string ProvenanceStatus,
    string? UpstreamVersion, string? UpstreamPublishedAt, string? SourceArtifactSha256, string? RedistributionLicense,
    string? ObservedImportLexicalMin, string? ObservedImportLexicalMax,
    IReadOnlyList<ObservedDatasetLabel> ObservedSources, IReadOnlyList<ObservedDatasetLabel> ObservedSourceVersions);
public sealed record InteractionPairAudit(IReadOnlyDictionary<string, long> Counts,
    IReadOnlyList<string> ExactDuplicateColumns,
    IReadOnlyList<Dictionary<string, object?>> SeverityConflictsWithinSource,
    IReadOnlyList<Dictionary<string, object?>> DuplicateExamples);
public sealed record SubstanceNameAudit(bool Available, IReadOnlyDictionary<string, long> Counts, string Comparison);
public sealed record SnapshotDatasetManifest(int FormatVersion, DateTime CreatedUtc, SnapshotIdentity Snapshot,
    IReadOnlyList<string> SchemaMigrations, IReadOnlyList<DatasetManifestEntry> Datasets,
    InteractionPairAudit Interactions, SubstanceNameAudit SubstanceNames, string[] Limitations);

/// <summary>Read-only snapshot audit. Unknown provenance is never inferred from filenames or import timestamps.</summary>
public static class SnapshotDatasetAudit
{
    private static readonly string[] Tables = ["active_substances", "substance_interactions", "icd_codes",
        "polish_drug_registry_items", "drugs", "drug_active_substances", "chpl_documents", "knowledge_chunks"];
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static async Task<SnapshotDatasetManifest> InspectAsync(string snapshotPath, CancellationToken token = default)
    {
        var factory = SqliteConnectionFactory.ForReadOnlySnapshot(snapshotPath);
        RejectLinkedParents(factory.DatabasePath);
        if (File.Exists(factory.DatabasePath + "-wal") || File.Exists(factory.DatabasePath + "-shm"))
            throw new InvalidDataException("Use a standalone exported snapshot without WAL/SHM sidecars.");
        var hashBefore = await HashAsync(factory.DatabasePath, token);
        var datasets = new List<DatasetManifestEntry>();
        var migrations = new List<string>();
        InteractionPairAudit interactions;
        SubstanceNameAudit names;
        await using (var connection = factory.CreateConnection())
        {
            await connection.OpenAsync(token);
            await using (var guard = connection.CreateCommand())
            {
                guard.CommandText = "PRAGMA query_only=ON";
                await guard.ExecuteNonQueryAsync(token);
            }
            foreach (var table in Tables)
            {
                var columns = await ColumnsAsync(connection, table, token);
                long? count = columns.Count == 0 ? null : await CountAsync(connection, $"SELECT COUNT(*) FROM {Quote(table)}", token);
                var sources = columns.Contains("source") ? await LabelsAsync(connection, table, "source", token) : [];
                var versions = columns.Contains("source_version") ? await LabelsAsync(connection, table, "source_version", token) : [];
                string? min = null, max = null;
                if (columns.Contains("imported_at"))
                {
                    var dates = await RowsAsync(connection, $"SELECT MIN(imported_at) lo,MAX(imported_at) hi FROM {Quote(table)}", token);
                    min = dates[0]["lo"]?.ToString(); max = dates[0]["hi"]?.ToString();
                }
                datasets.Add(new(table, count, "unverified", null, null, null, null, min, max, sources, versions));
            }
            if ((await ColumnsAsync(connection, "schema_migrations", token)).Contains("migration_id"))
                migrations.AddRange((await RowsAsync(connection, "SELECT migration_id FROM schema_migrations ORDER BY migration_id", token))
                    .Select(row => row["migration_id"]!.ToString()!));
            interactions = await AuditPairsAsync(connection, factory, token);
            names = await AuditNamesAsync(connection, token);
        }
        var hashAfter = await HashAsync(factory.DatabasePath, token);
        if (hashBefore != hashAfter) throw new IOException("Snapshot changed during audit. Discard results and use an immutable standalone copy.");
        return new(1, DateTime.UtcNow, new(Path.GetFileName(factory.DatabasePath), new FileInfo(factory.DatabasePath).Length, hashAfter),
            migrations, datasets, interactions, names,
            ["Read-only technical audit, not clinical validation; no rows were repaired or deduplicated.",
             "Upstream release dates, versions, input hashes and redistribution licences remain unverified unless independently documented.",
             "Observed import timestamps/source labels are not verified upstream publication dates or releases.",
             "Import min/max values are raw lexicographic SQL bounds, not chronological dates; stored timestamp formats may differ.",
             "Observed source/version distributions include at most 50 labels, ordered by row count.",
             "Pair grouping excludes null endpoints and self-pairs; invalid foreign keys are reported separately.",
             "Severity conflict comparison uses lower(trim(coalesce(severity,''))); source identity remains exact, including NULL.",
             "Multiple independent sources or different descriptions are not automatically duplicate clinical evidence.",
             "The database checksum is external to SQLite and must not be stored inside the hashed database."]);
    }

    private static async Task<SubstanceNameAudit> AuditNamesAsync(SqliteConnection connection, CancellationToken token)
    {
        const string comparison = "Legacy stored-key audit: Trim().ToLowerInvariant().Replace('_',' ').Replace('-',' ') compared to raw stored normalized_name. Current interaction fallback normalizes both sides and collapses whitespace; these counts do not measure current lookup failures. No data was changed.";
        if (!(await ColumnsAsync(connection, "active_substances", token)).Contains("normalized_name"))
            return new(false, new Dictionary<string, long>(), comparison);
        static string Normalize(string value) => value.Trim().ToLowerInvariant().Replace('_', ' ').Replace('-', ' ');
        long missing = 0, notNormal = 0, mismatch = 0, hyphens = 0, underscores = 0;
        var rows = await RowsAsync(connection, "SELECT name,normalized_name FROM active_substances", token);
        foreach (var row in rows)
        {
            var stored = row["normalized_name"]?.ToString() ?? "";
            if (string.IsNullOrWhiteSpace(stored)) { missing++; continue; }
            if (stored.Contains('-')) hyphens++;
            if (stored.Contains('_')) underscores++;
            if (Normalize(stored) != stored) notNormal++;
            if (Normalize(row["name"]?.ToString() ?? "") != stored) mismatch++;
        }
        return new(true, new Dictionary<string, long>
        {
            ["rowsChecked"] = rows.Count, ["missingNormalizedNameRows"] = missing,
            ["storedNotInInputNormalFormRows"] = notNormal, ["nameToStoredMismatchRows"] = mismatch,
            ["storedHyphenRows"] = hyphens, ["storedUnderscoreRows"] = underscores
        }, comparison);
    }

    public static async Task ExportAsync(string snapshotPath, string newManifestPath, CancellationToken token = default)
    {
        var target = Path.GetFullPath(newManifestPath);
        var activeRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClinicDaddy");
        if (target.StartsWith(Path.GetFullPath(activeRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Do not write an audit manifest into the active desktop profile.");
        if (File.Exists(target)) throw new IOException("Manifest already exists; preserve the previous audit.");
        RejectLinkedParents(target);
        var manifest = await InspectAsync(snapshotPath, token);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await using var file = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await JsonSerializer.SerializeAsync(file, manifest, JsonOptions, token);
    }

    private static async Task<InteractionPairAudit> AuditPairsAsync(SqliteConnection connection, SqliteConnectionFactory factory, CancellationToken token)
    {
        var columns = await ColumnsAsync(connection, "substance_interactions", token);
        foreach (var required in new[] { "substance_a_id", "substance_b_id", "severity", "source" })
            if (!columns.Contains(required)) throw new InvalidDataException($"Missing interaction column: {required}");
        const string pairs = """
            WITH pairs AS (
                SELECT MIN(substance_a_id,substance_b_id) lo,MAX(substance_a_id,substance_b_id) hi,
                    substance_a_id a,substance_b_id b,source,LOWER(TRIM(COALESCE(severity,''))) severity
                FROM substance_interactions
                WHERE substance_a_id IS NOT NULL AND substance_b_id IS NOT NULL AND substance_a_id<>substance_b_id
            )
            """;
        var counts = new Dictionary<string, long>();
        async Task Add(string name, string sql) => counts[name] = await CountAsync(connection, sql, token);
        await Add("totalRows", "SELECT COUNT(*) FROM substance_interactions");
        await Add("ascendingRows", "SELECT COUNT(*) FROM substance_interactions WHERE substance_a_id<substance_b_id");
        await Add("descendingRows", "SELECT COUNT(*) FROM substance_interactions WHERE substance_a_id>substance_b_id");
        await Add("selfPairRows", "SELECT COUNT(*) FROM substance_interactions WHERE substance_a_id=substance_b_id");
        await Add("nullEndpointRows", "SELECT COUNT(*) FROM substance_interactions WHERE substance_a_id IS NULL OR substance_b_id IS NULL");
        await Add("missingSubstanceRows", """
            SELECT COUNT(*) FROM substance_interactions i
            WHERE (i.substance_a_id IS NOT NULL AND NOT EXISTS(SELECT 1 FROM active_substances a WHERE a.id=i.substance_a_id))
               OR (i.substance_b_id IS NOT NULL AND NOT EXISTS(SELECT 1 FROM active_substances a WHERE a.id=i.substance_b_id))
            """);
        await Add("emptySeverityRows", "SELECT COUNT(*) FROM substance_interactions WHERE TRIM(COALESCE(severity,''))=''");
        await Add("uniqueNonSelfPairs", pairs + "SELECT COUNT(*) FROM (SELECT lo,hi FROM pairs GROUP BY lo,hi)");
        await Add("reciprocalPairs", pairs + "SELECT COUNT(*) FROM (SELECT lo,hi FROM pairs GROUP BY lo,hi HAVING MAX(a<b)=1 AND MAX(a>b)=1)");
        await Add("reciprocalPairsWithinSource", pairs + "SELECT COUNT(*) FROM (SELECT lo,hi,source FROM pairs GROUP BY lo,hi,source HAVING MAX(a<b)=1 AND MAX(a>b)=1)");
        await Add("severityConflictPairsAcrossAllSources", pairs + "SELECT COUNT(*) FROM (SELECT lo,hi FROM pairs GROUP BY lo,hi HAVING COUNT(DISTINCT severity)>1)");
        await Add("severityConflictPairSourceGroups", pairs + "SELECT COUNT(*) FROM (SELECT lo,hi,source FROM pairs GROUP BY lo,hi,source HAVING COUNT(DISTINCT severity)>1)");
        await Add("repeatedPairSourceSeverityGroups", pairs + "SELECT COUNT(*) FROM (SELECT lo,hi,source,severity FROM pairs GROUP BY lo,hi,source,severity HAVING COUNT(*)>1)");
        await Add("repeatedPairSourceSeverityExcessRows", pairs + "SELECT COALESCE(SUM(n-1),0) FROM (SELECT COUNT(*) n FROM pairs GROUP BY lo,hi,source,severity HAVING COUNT(*)>1)");
        var payloadColumns = columns.Where(name => !name.Equals("id", StringComparison.OrdinalIgnoreCase)).OrderBy(name => name).ToArray();
        var group = string.Join(",", payloadColumns.Select(Quote));
        await Add("exactDuplicateGroups", $"SELECT COUNT(*) FROM (SELECT COUNT(*) n FROM substance_interactions GROUP BY {group} HAVING COUNT(*)>1)");
        await Add("exactDuplicateExcessRows", $"SELECT COALESCE(SUM(n-1),0) FROM (SELECT COUNT(*) n FROM substance_interactions GROUP BY {group} HAVING COUNT(*)>1)");
        var conflicts = await RowsAsync(connection, pairs + "SELECT lo,hi,source,COUNT(*) rows,COUNT(DISTINCT severity) severityVariants,GROUP_CONCAT(DISTINCT severity) severities FROM pairs GROUP BY lo,hi,source HAVING COUNT(DISTINCT severity)>1 ORDER BY lo,hi,source LIMIT 20", token);
        var duplicates = await RowsAsync(connection, pairs + "SELECT lo,hi,source,severity,COUNT(*) rows FROM pairs GROUP BY lo,hi,source,severity HAVING COUNT(*)>1 ORDER BY rows DESC,lo,hi,source,severity LIMIT 20", token);
        var sample = (await RowsAsync(connection, """
            SELECT i.substance_a_id a,i.substance_b_id b,a.name aName,b.name bName
            FROM substance_interactions i JOIN active_substances a ON a.id=i.substance_a_id
            JOIN active_substances b ON b.id=i.substance_b_id
            WHERE i.substance_a_id<>i.substance_b_id ORDER BY i.id LIMIT 100
            """, token)).DistinctBy(row => (Math.Min(Convert.ToInt64(row["a"]), Convert.ToInt64(row["b"])),
                Math.Max(Convert.ToInt64(row["a"]), Convert.ToInt64(row["b"])))).ToArray();
        var repository = new SqliteInteractionRepository(factory);
        long mismatches = 0;
        foreach (var row in sample)
        {
            token.ThrowIfCancellationRequested();
            var a = new DrugCompare.Application.Models.ActiveSubstanceItem { DatabaseId = Convert.ToInt64(row["a"]), Name = row["aName"]?.ToString() ?? "" };
            var b = new DrugCompare.Application.Models.ActiveSubstanceItem { DatabaseId = Convert.ToInt64(row["b"]), Name = row["bName"]?.ToString() ?? "" };
            var forward = (await repository.CheckInteractionsAsync([a, b])).Select(r => (r.Severity, r.Source)).OrderBy(r => r.Severity).ThenBy(r => r.Source).ToArray();
            var reverse = (await repository.CheckInteractionsAsync([b, a])).Select(r => (r.Severity, r.Source)).OrderBy(r => r.Severity).ThenBy(r => r.Source).ToArray();
            if (forward.Length == 0 || !forward.SequenceEqual(reverse)) mismatches++;
        }
        counts["lookupSamplePairs"] = sample.Length;
        counts["lookupSampleMismatches"] = mismatches;
        return new(counts, payloadColumns, conflicts, duplicates);
    }

    private static async Task<string> HashAsync(string path, CancellationToken token)
    {
        await using var file = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(file, token));
    }
    private static void RejectLinkedParents(string path)
    {
        for (var directory = new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(path))!); directory is not null; directory = directory.Parent)
            if (directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new ArgumentException("Snapshot and manifest paths must not traverse symlinks or junctions.");
    }
    private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";
    private static async Task<List<string>> ColumnsAsync(SqliteConnection connection, string table, CancellationToken token)
        => (await RowsAsync(connection, $"PRAGMA table_info({Quote(table)})", token)).Select(row => row["name"]!.ToString()!).ToList();
    private static async Task<long> CountAsync(SqliteConnection connection, string sql, CancellationToken token)
    {
        await using var command = connection.CreateCommand(); command.CommandText = sql; command.CommandTimeout = 120;
        return Convert.ToInt64(await command.ExecuteScalarAsync(token));
    }
    private static async Task<List<ObservedDatasetLabel>> LabelsAsync(SqliteConnection connection, string table, string column, CancellationToken token)
        => (await RowsAsync(connection, $"SELECT {Quote(column)} label,COUNT(*) rows FROM {Quote(table)} GROUP BY {Quote(column)} ORDER BY rows DESC,{Quote(column)} LIMIT 50", token))
            .Select(row => new ObservedDatasetLabel(row["label"]?.ToString(), Convert.ToInt64(row["rows"]))).ToList();
    private static async Task<List<Dictionary<string, object?>>> RowsAsync(SqliteConnection connection, string sql, CancellationToken token)
    {
        await using var command = connection.CreateCommand(); command.CommandText = sql; command.CommandTimeout = 120;
        await using var reader = await command.ExecuteReaderAsync(token);
        var rows = new List<Dictionary<string, object?>>();
        while (await reader.ReadAsync(token))
        {
            var row = new Dictionary<string, object?>();
            for (var i = 0; i < reader.FieldCount; i++) row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            rows.Add(row);
        }
        return rows;
    }
}
