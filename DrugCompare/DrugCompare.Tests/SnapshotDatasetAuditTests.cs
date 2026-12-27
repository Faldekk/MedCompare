using System.Security.Cryptography;
using System.Text.Json;
using DrugCompare.Infrastructure.SQLite;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DrugCompare.Tests;

[TestClass]
public class SnapshotDatasetAuditTests
{
    [TestMethod]
    public async Task AuditSeparatesExactDuplicatesReversePairsAndSeverityConflicts()
    {
        var directory = Path.Combine(Path.GetTempPath(), "dataset-audit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var database = await CreateAsync(directory);
            var before = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(database)));
            var audit = await SnapshotDatasetAudit.InspectAsync(database);
            var counts = audit.Interactions.Counts;
            Assert.AreEqual(9L, counts["totalRows"]);
            Assert.AreEqual(3L, counts["uniqueNonSelfPairs"]);
            Assert.AreEqual(1L, counts["reciprocalPairs"]);
            Assert.AreEqual(1L, counts["reciprocalPairsWithinSource"]);
            Assert.AreEqual(1L, counts["exactDuplicateGroups"]);
            Assert.AreEqual(1L, counts["exactDuplicateExcessRows"]);
            Assert.AreEqual(1L, counts["repeatedPairSourceSeverityGroups"]);
            Assert.AreEqual(2L, counts["repeatedPairSourceSeverityExcessRows"]);
            Assert.AreEqual(1L, counts["severityConflictPairsAcrossAllSources"]);
            Assert.AreEqual(1L, counts["severityConflictPairSourceGroups"]);
            Assert.AreEqual(1L, counts["selfPairRows"]);
            Assert.AreEqual(1L, counts["nullEndpointRows"]);
            Assert.AreEqual(1L, counts["missingSubstanceRows"]);
            Assert.AreEqual(2L, counts["lookupSamplePairs"]);
            Assert.AreEqual(0L, counts["lookupSampleMismatches"]);
            Assert.IsFalse(audit.Interactions.ExactDuplicateColumns.Contains("id"));
            Assert.AreEqual(before, audit.Snapshot.Sha256);
            Assert.AreEqual(before, Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(database))));
            Assert.IsFalse(File.Exists(database + "-wal"));
            Assert.IsFalse(File.Exists(database + "-shm"));
        }
        finally { Directory.Delete(directory, true); }
    }

    [TestMethod]
    public async Task NameAuditDetectsStoredHyphensWithoutRewritingNames()
    {
        var directory = Path.Combine(Path.GetTempPath(), "dataset-names-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var database = await CreateAsync(directory);
            await using (var connection = new SqliteConnection($"Data Source={database};Pooling=False"))
            {
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = "ALTER TABLE active_substances ADD COLUMN normalized_name TEXT; UPDATE active_substances SET normalized_name=LOWER(name); UPDATE active_substances SET normalized_name='a-b' WHERE id=1; UPDATE active_substances SET normalized_name=NULL WHERE id=2;";
                await command.ExecuteNonQueryAsync();
            }
            var audit = await SnapshotDatasetAudit.InspectAsync(database);
            Assert.IsTrue(audit.SubstanceNames.Available);
            Assert.AreEqual(3L, audit.SubstanceNames.Counts["rowsChecked"]);
            Assert.AreEqual(1L, audit.SubstanceNames.Counts["missingNormalizedNameRows"]);
            Assert.AreEqual(1L, audit.SubstanceNames.Counts["storedNotInInputNormalFormRows"]);
            Assert.AreEqual(1L, audit.SubstanceNames.Counts["nameToStoredMismatchRows"]);
            Assert.AreEqual(1L, audit.SubstanceNames.Counts["storedHyphenRows"]);
        }
        finally { Directory.Delete(directory, true); }
    }

    [TestMethod]
    public async Task AuditRefusesWalSidecarsAndDefaultActiveDatabaseBeforeOpening()
    {
        var active = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClinicDaddy", "data", "medcompare.db");
        await Assert.ThrowsExceptionAsync<ArgumentException>(() => SnapshotDatasetAudit.InspectAsync(active));
        var directory = Path.Combine(Path.GetTempPath(), "dataset-sidecar-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var database = await CreateAsync(directory);
            await File.WriteAllTextAsync(database + "-wal", "synthetic sidecar");
            await Assert.ThrowsExceptionAsync<InvalidDataException>(() => SnapshotDatasetAudit.InspectAsync(database));
        }
        finally { Directory.Delete(directory, true); }
    }

    [TestMethod]
    public async Task ManifestPreservesUnknownProvenanceAndRefusesOverwrite()
    {
        var directory = Path.Combine(Path.GetTempPath(), "dataset-manifest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var database = await CreateAsync(directory);
            var output = Path.Combine(directory, "manifest.json");
            await SnapshotDatasetAudit.ExportAsync(database, output);
            using var json = JsonDocument.Parse(await File.ReadAllTextAsync(output));
            Assert.AreEqual(1, json.RootElement.GetProperty("formatVersion").GetInt32());
            Assert.AreEqual(64, json.RootElement.GetProperty("snapshot").GetProperty("sha256").GetString()!.Length);
            foreach (var dataset in json.RootElement.GetProperty("datasets").EnumerateArray())
            {
                Assert.AreEqual("unverified", dataset.GetProperty("provenanceStatus").GetString());
                Assert.AreEqual(JsonValueKind.Null, dataset.GetProperty("upstreamPublishedAt").ValueKind);
                Assert.AreEqual(JsonValueKind.Null, dataset.GetProperty("sourceArtifactSha256").ValueKind);
            }
            await Assert.ThrowsExceptionAsync<IOException>(() => SnapshotDatasetAudit.ExportAsync(database, output));
            var tableCount = json.RootElement.GetProperty("datasets").EnumerateArray().Single(d => d.GetProperty("table").GetString() == "substance_interactions");
            Assert.AreEqual(9L, tableCount.GetProperty("rows").GetInt64());
        }
        finally { Directory.Delete(directory, true); }
    }

    private static async Task<string> CreateAsync(string directory)
    {
        var path = Path.Combine(directory, "copy.db");
        await using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE active_substances(id INTEGER PRIMARY KEY,name TEXT);
            INSERT INTO active_substances VALUES(1,'A'),(2,'B'),(3,'C');
            CREATE TABLE substance_interactions(id INTEGER PRIMARY KEY,substance_a_id INTEGER,substance_b_id INTEGER,severity TEXT,source TEXT);
            INSERT INTO substance_interactions VALUES(1,1,2,'Major','DDInter'),(2,2,1,'Major','DDInter'),
              (3,1,2,'Major','DDInter'),(4,1,2,'Moderate','DDInter'),(5,1,2,'Minor','Other'),
              (6,2,3,'Major','DDInter'),(7,3,3,'Minor','DDInter'),(8,NULL,1,'Major','DDInter'),(9,99,1,'Major','DDInter');
            CREATE TABLE schema_migrations(migration_id TEXT PRIMARY KEY,applied_at TEXT);
            INSERT INTO schema_migrations VALUES('fixture-schema','2020-01-01');
            """;
        await command.ExecuteNonQueryAsync();
        return path;
    }
}
