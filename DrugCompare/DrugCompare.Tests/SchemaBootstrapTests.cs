using DrugCompare.Infrastructure.SQLite;
using DrugCompare.Infrastructure.SQLite.Rag;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DrugCompare.Tests;

[TestClass]
public class SchemaBootstrapTests
{
    private static readonly string[] SqlFiles = ["database/migrations/000_core_schema.sql", "database/schema_sqlite.sql",
        "database/migrations/002_knowledge_clinical_metadata.sql", "database/migrations/003_review_metadata.sql",
        "database/migrations/004_section_aware_chunking.sql"];

    [TestMethod]
    public async Task NewSchemaSupportsAllEmptyRepositoriesWithoutClinicalSeedData()
    {
        await WithDirectory(async directory =>
        {
            foreach (var file in SqlFiles) Assert.IsTrue(File.Exists(Path.Combine(AppContext.BaseDirectory, file)), $"Missing distributed SQL: {file}");
            var path = Path.Combine(directory, "empty.db");
            await SqliteSchemaBootstrap.CreateNewAsync(path);
            var factory = Factory(path);
            Assert.IsTrue((await new SqliteDatabaseStatusRepository(factory).GetTableCountsAsync()).Values.All(count => count == 0));
            Assert.AreEqual(0, (await new SqlitePolishDrugRegistryRepository(factory).SearchAsync("APAP")).Count);
            Assert.AreEqual(0, (await new SqliteIcdCodeRepository(factory).SearchCodesAsync("test", null)).Count);
            Assert.IsNull(await new SqliteDrugRepository(factory).FindDrugAsync("test"));
            Assert.IsNull((await new SqliteSubstanceRepository(factory).FindActiveSubstanceAsync("test"))!.DatabaseId);
            Assert.AreEqual(0, (await new SqliteMedicationSuggestionService(factory).SearchAsync("test")).Count);
            Assert.AreEqual(0, (await new SqliteFtsRagRetriever(factory).RetrieveAsync("test", new())).Count);
            Assert.AreEqual(0, (await new SqliteInteractionHistoryRepository(factory).GetRecentHistoryAsync()).Count);
            Assert.AreEqual(0, (await new SqliteAuditLogRepository(factory).GetRecentLogsAsync()).Count);
            Assert.AreEqual(5L, await Scalar(path, "SELECT COUNT(*) FROM schema_migrations"));
            Assert.AreEqual(0L, await Scalar(path, "SELECT COUNT(*) FROM pragma_foreign_key_check"));
            Assert.AreEqual("ok", await Scalar(path, "PRAGMA integrity_check"));
            Assert.IsFalse(File.Exists(path + "-wal"));
            Assert.IsFalse(File.Exists(path + "-shm"));
        });
    }

    [TestMethod]
    public async Task CoreMigrationAdoptsExistingTablesAndPreservesRowsWhenReapplied()
    {
        await WithDirectory(async directory =>
        {
            var path = Path.Combine(directory, "legacy.db");
            await SqliteSchemaBootstrap.CreateNewAsync(path);
            await Execute(path, """
                INSERT INTO active_substances(id,name,normalized_name,source) VALUES(1,'Synthetic A','synthetic a','fixture');
                INSERT INTO drugs(id,name,normalized_name) VALUES(1,'Synthetic product','synthetic product');
                INSERT INTO drug_active_substances VALUES(1,1);
                DELETE FROM schema_migrations WHERE migration_id='000_core_schema';
                """);
            var initializer = new SqliteDatabaseInitializer(Factory(path));
            await initializer.InitializeAsync();
            await initializer.InitializeAsync();
            Assert.AreEqual(5L, await Scalar(path, "SELECT COUNT(*) FROM schema_migrations"));
            Assert.AreEqual("Synthetic A", await Scalar(path, "SELECT name FROM active_substances WHERE id=1"));
            Assert.AreEqual(1L, await Scalar(path, "SELECT COUNT(*) FROM drug_active_substances"));
        });
    }

    [TestMethod]
    public async Task UpgradeFromPreviousSchemaAppliesOnlyMissingMigration()
    {
        await WithDirectory(async directory =>
        {
            var path = Path.Combine(directory, "old.db");
            await Execute(path, "CREATE TABLE schema_migrations(migration_id TEXT PRIMARY KEY, applied_at TEXT NOT NULL)");
            var ids = new[] { "000_core_schema", "001_knowledge_base", "002_knowledge_clinical_metadata", "003_review_metadata" };
            for (var i = 0; i < ids.Length; i++)
            {
                await Execute(path, await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, SqlFiles[i])));
                await Execute(path, $"INSERT INTO schema_migrations VALUES('{ids[i]}','fixture')");
            }
            await Execute(path, "INSERT INTO active_substances(name,normalized_name) VALUES('Synthetic A','synthetic a')");
            await new SqliteDatabaseInitializer(Factory(path)).InitializeAsync();
            Assert.AreEqual(5L, await Scalar(path, "SELECT COUNT(*) FROM schema_migrations"));
            Assert.AreEqual(1L, await Scalar(path, "SELECT COUNT(*) FROM active_substances"));
            Assert.AreEqual(1L, await Scalar(path, "SELECT COUNT(*) FROM pragma_table_info('knowledge_chunks') WHERE name='parent_section_id'"));
        });
    }

    [TestMethod]
    public async Task FailedMigrationRollsBackItsChangesAndCanResume()
    {
        await WithDirectory(async directory =>
        {
            var root = await CopyMigrationFiles(directory);
            var bad = Path.Combine(root, SqlFiles[2]);
            var validSql = await File.ReadAllTextAsync(bad);
            await File.WriteAllTextAsync(bad, "CREATE TABLE rollback_probe(id INTEGER); INSERT INTO missing_table VALUES(1);");
            var path = Path.Combine(directory, "failure.db");
            await Execute(path, "CREATE TABLE fixture_marker(id INTEGER)");
            var initializer = new SqliteDatabaseInitializer(Factory(path), root);
            await Assert.ThrowsExceptionAsync<SqliteException>(() => initializer.InitializeAsync());
            Assert.AreEqual(2L, await Scalar(path, "SELECT COUNT(*) FROM schema_migrations"));
            Assert.AreEqual(0L, await Scalar(path, "SELECT COUNT(*) FROM sqlite_master WHERE name='rollback_probe'"));
            await File.WriteAllTextAsync(bad, validSql);
            await initializer.InitializeAsync();
            Assert.AreEqual(5L, await Scalar(path, "SELECT COUNT(*) FROM schema_migrations"));
        });
    }

    [TestMethod]
    public async Task BootstrapDoesNotOverwriteOrLeavePartialDestinationOnFailure()
    {
        await WithDirectory(async directory =>
        {
            var root = await CopyMigrationFiles(directory);
            File.Delete(Path.Combine(root, SqlFiles[0]));
            var destination = Path.Combine(directory, "new.db");
            await Assert.ThrowsExceptionAsync<FileNotFoundException>(() => SqliteSchemaBootstrap.CreateNewAsync(destination, root));
            Assert.IsFalse(File.Exists(destination));
            Assert.AreEqual(0, Directory.GetFiles(directory, ".schema-bootstrap-*").Length);
            await File.WriteAllTextAsync(destination, "keep existing file");
            await Assert.ThrowsExceptionAsync<IOException>(() => SqliteSchemaBootstrap.CreateNewAsync(destination));
            Assert.AreEqual("keep existing file", await File.ReadAllTextAsync(destination));
            var active = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClinicDaddy", "data", "medcompare.db");
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => SqliteSchemaBootstrap.CreateNewAsync(active));
        });
    }

    private static SqliteConnectionFactory Factory(string path) => new(new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string, string?> { ["ConnectionStrings:DefaultConnection"] = $"Data Source={path};Pooling=False" }).Build());
    private static async Task Execute(string path, string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand(); command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }
    private static async Task<object?> Scalar(string path, string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand(); command.CommandText = sql;
        return await command.ExecuteScalarAsync();
    }
    private static async Task<string> CopyMigrationFiles(string directory)
    {
        var root = Path.Combine(directory, "sql-root");
        foreach (var file in SqlFiles)
        {
            var target = Path.Combine(root, file);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(AppContext.BaseDirectory, file), target);
        }
        return root;
    }
    private static async Task WithDirectory(Func<string, Task> action)
    {
        var directory = Path.Combine(Path.GetTempPath(), "clinic-schema-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try { await action(directory); }
        finally { Directory.Delete(directory, recursive: true); }
    }
}
