using System.Security.Cryptography;
using System.Text.Json;
using DrugCompare.Application.Models;

namespace DrugCompare.Infrastructure.SQLite;

/// <summary>Read-only, repeatable regression of legacy hyphenated keys against the actual repository.</summary>
public static class InteractionNameVerification
{
    public static async Task ExportAsync(string snapshot, string reportPath)
    {
        var factory = SqliteConnectionFactory.ForReadOnlySnapshot(snapshot);
        if (File.Exists(snapshot + "-wal") || File.Exists(snapshot + "-shm")) throw new IOException("Standalone snapshot required.");
        var target = Path.GetFullPath(reportPath);
        foreach (var path in new[] { factory.DatabasePath, target })
        {
            for (var item = new DirectoryInfo(Path.GetDirectoryName(path)!); item is not null; item = item.Parent)
                if (item.Exists && (item.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked parent paths are not allowed.");
        }
        var active = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClinicDaddy") + Path.DirectorySeparatorChar;
        if (target.StartsWith(active, StringComparison.OrdinalIgnoreCase) || File.Exists(target)) throw new IOException("Use a new report outside the active profile.");
        static async Task<string> Hash(string path) { await using var stream = File.OpenRead(path); return Convert.ToHexString(await SHA256.HashDataAsync(stream)); }
        var before = await Hash(factory.DatabasePath);
        var substances = new List<ActiveSubstanceItem>();
        var rows = new List<object>();
        var failures = new List<string>();
        await using var connection = factory.CreateConnection();
        await connection.OpenAsync();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT id,name,normalized_name,ddinter_id,source FROM active_substances ORDER BY id";
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync()) substances.Add(new() { DatabaseId = reader.GetInt64(0), Name = reader.GetString(1), NormalizedName = reader.IsDBNull(2) ? "" : reader.GetString(2), DDInterId = reader.IsDBNull(3) ? null : reader.GetString(3), Source = reader.IsDBNull(4) ? "" : reader.GetString(4) });
        }
        var groups = substances.GroupBy(s => SqliteInteractionRepository.Normalize(s.NormalizedName)).ToDictionary(g => g.Key, g => g.ToList());
        var incidentCounts = new Dictionary<long, long>();
        long upstreamPairSourceGroups = 0, upstreamSeverityConflictGroups = 0;
        await using (var evidence = connection.CreateCommand())
        {
            evidence.CommandTimeout = 120;
            evidence.CommandText = """
                WITH edges AS (
                    SELECT coalesce(nullif(trim(a.ddinter_id),''),'local:'||a.id) a,
                           coalesce(nullif(trim(b.ddinter_id),''),'local:'||b.id) b,
                           si.source, lower(trim(coalesce(si.severity,''))) severity
                    FROM substance_interactions si
                    JOIN active_substances a ON a.id=si.substance_a_id
                    JOIN active_substances b ON b.id=si.substance_b_id
                ), logical AS (
                    SELECT min(a,b),max(a,b),source,count(DISTINCT severity) severity_count
                    FROM edges GROUP BY min(a,b),max(a,b),source
                )
                SELECT count(*),coalesce(sum(CASE WHEN severity_count>1 THEN 1 ELSE 0 END),0) FROM logical
                """;
            await using var reader = await evidence.ExecuteReaderAsync();
            if (await reader.ReadAsync()) { upstreamPairSourceGroups = reader.GetInt64(0); upstreamSeverityConflictGroups = reader.GetInt64(1); }
        }
        await using (var degrees = connection.CreateCommand())
        {
            degrees.CommandText = "SELECT id,count(*) FROM (SELECT substance_a_id id FROM substance_interactions UNION ALL SELECT substance_b_id id FROM substance_interactions) GROUP BY id";
            await using var reader = await degrees.ExecuteReaderAsync();
            while (await reader.ReadAsync()) incidentCounts[reader.GetInt64(0)] = reader.GetInt64(1);
        }
        static bool Equivalent(List<ActiveSubstanceItem> group, string key) => group.Count == 1 ||
            (!string.IsNullOrWhiteSpace(group[0].DDInterId)
             && System.Text.RegularExpressions.Regex.IsMatch(group[0].DDInterId!, @"^DDInter[0-9]+$")
             && group.All(s => s.DDInterId?.Trim() == group[0].DDInterId!.Trim() && SqliteInteractionRepository.Normalize(s.Name) == key));
        var candidates = substances.Where(s => s.NormalizedName.Contains('-')).ToList();
        var repository = new SqliteInteractionRepository(factory);
        var substanceLookup = new SqliteSubstanceRepository(factory);
        foreach (var substance in candidates)
        {
            var key = SqliteInteractionRepository.Normalize(substance.NormalizedName);
            var collision = groups[key].Count != 1;
            if (SqliteInteractionRepository.Normalize(substance.Name) != key) failures.Add($"Display/key mismatch: {substance.DatabaseId}");
            await using var partnerCommand = connection.CreateCommand();
            partnerCommand.CommandText = "SELECT DISTINCT CASE WHEN substance_a_id=@id THEN substance_b_id ELSE substance_a_id END AS partner FROM substance_interactions WHERE (substance_a_id=@id OR substance_b_id=@id) AND substance_a_id<>substance_b_id ORDER BY partner";
            partnerCommand.Parameters.AddWithValue("@id", substance.DatabaseId!.Value);
            var partnerIds = new HashSet<long>();
            await using (var partnerReader = await partnerCommand.ExecuteReaderAsync())
                while (await partnerReader.ReadAsync()) partnerIds.Add(partnerReader.GetInt64(0));
            var partners = substances.Where(s => partnerIds.Contains(s.DatabaseId!.Value)).ToList();
            if (partners.Count == 0) { failures.Add($"No real pair for: {substance.DatabaseId}"); continue; }
            // Prefer a uniquely named partner so ambiguity in an unrelated partner does not mask this key's result.
            var partner = partners.FirstOrDefault(s => groups[SqliteInteractionRepository.Normalize(s.NormalizedName)].Count == 1) ?? partners[0];
            var partnerKey = SqliteInteractionRepository.Normalize(partner.NormalizedName);
            var partnerCollision = groups[partnerKey].Count != 1;
            var equivalentIdentity = Equivalent(groups[key], key);
            var partnerEquivalentIdentity = Equivalent(groups[partnerKey], partnerKey);
            var blocked = !equivalentIdentity || !partnerEquivalentIdentity;
            var expected = await repository.CheckInteractionsAsync(new[] { substance, partner });
            static string Signature(List<InteractionResult> result) => JsonSerializer.Serialize(result.Select(r => new { Pair = new[] { r.SubstanceA, r.SubstanceB }.Order(StringComparer.Ordinal).ToArray(), r.Severity, r.Source }));
            var signature = Signature(expected);
            var checks = 0;
            foreach (var spelling in new[] { substance.NormalizedName, key, "  " + key.Replace(" ", "_  ").ToUpperInvariant() + "  ", substance.Name })
            {
                var recognized = await substanceLookup.FindActiveSubstanceAsync(spelling);
                if (equivalentIdentity
                    ? recognized?.DatabaseId is null || !groups[key].Any(s => s.DatabaseId == recognized.DatabaseId) || recognized.Source.StartsWith("Manual", StringComparison.Ordinal)
                    : recognized?.DatabaseId is not null)
                    failures.Add($"Initial substance recognition mismatch: {substance.DatabaseId}, spelling={spelling}");
                var manual = new ActiveSubstanceItem { Name = spelling };
                var other = new ActiveSubstanceItem { Name = partner.NormalizedName };
                foreach (var pair in new[] { new[] { manual, other }, new[] { other, manual } })
                {
                    var actual = await repository.CheckInteractionsAsync(pair);
                    checks++;
                    if (expected.Count != 1 || (blocked ? actual.Count != 0 : Signature(actual) != signature)) failures.Add($"Name/ID or collision guard mismatch: {substance.DatabaseId}, spelling={spelling}");
                }
            }
            var reversed = await repository.CheckInteractionsAsync(new[] { partner, substance });
            if (Signature(reversed) != signature) failures.Add($"ID symmetry mismatch: {substance.DatabaseId}");
            rows.Add(new { id = substance.DatabaseId, substance.Name, storedKey = substance.NormalizedName, normalizedKey = key, collision,
                collidingSubstances = groups[key].Select(s => new { s.DatabaseId, s.Name, s.NormalizedName, s.DDInterId, s.Source, interactionReferences = incidentCounts.GetValueOrDefault(s.DatabaseId!.Value) }),
                partnerId = partner.DatabaseId, partnerCollision,
                partnerCandidates = groups[partnerKey].Select(s => new { s.DatabaseId, s.Name, s.NormalizedName, s.DDInterId, s.Source, interactionReferences = incidentCounts.GetValueOrDefault(s.DatabaseId!.Value) }),
                equivalentIdentity, partnerEquivalentIdentity,
                nameOutcome = blocked ? "ambiguous-key-rejected-use-explicit-ids" : "matches-id-result",
                initialRecognitionChecks = 4, nameChecks = checks, idSymmetry = Signature(reversed) == signature, expected = expected.Select(r => new { r.Severity, r.Source }) });
        }
        await using var integrityCommand = connection.CreateCommand();
        integrityCommand.CommandText = "PRAGMA integrity_check";
        var integrity = (await integrityCommand.ExecuteScalarAsync())?.ToString();
        if (integrity != "ok") failures.Add("Integrity check failed");
        var after = await Hash(factory.DatabasePath);
        if (before != after) throw new IOException("Snapshot changed during verification.");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
        var duplicateGroups = groups.Where(g => g.Value.Count > 1).Select(g => new { key = g.Key, equivalentIdentity = Equivalent(g.Value, g.Key), candidates = g.Value.Select(s => new { s.DatabaseId, s.Name, s.DDInterId, s.Source, interactionReferences = incidentCounts.GetValueOrDefault(s.DatabaseId!.Value) }) }).ToList();
        await JsonSerializer.SerializeAsync(output, new { status = failures.Count == 0 ? "passed" : "failed", createdUtc = DateTime.UtcNow, snapshot = factory.DatabasePath, sha256Before = before, sha256After = after, substanceCount = substances.Count, hyphenatedCount = candidates.Count, verifiedCount = rows.Count, integrity, failures, rows, duplicateGroups, upstreamPairSourceGroups, upstreamSeverityConflictGroups, scope = "One real partner per hyphenated substance, four name spellings in both directions plus ID symmetry. Not all interaction pairs; not clinical validation. Equivalent local IDs share a nonempty DDInter identity and normalized display name; no rows merged. Global evidence grouping compares raw lower/trim severity labels, not clinical equivalence of aliases." }, new JsonSerializerOptions { WriteIndented = true });
        if (failures.Count != 0) throw new InvalidDataException($"Verification failed: {failures.Count}; see report.");
    }
}
