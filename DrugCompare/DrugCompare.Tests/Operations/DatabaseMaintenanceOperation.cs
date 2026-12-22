using System.Text;
using System.Text.Json;
using DrugCompare.Application.Services.Implementations.KnowledgeBase;
using DrugCompare.Features.ChPLNavigator.Services;
using DrugCompare.Infrastructure.SQLite;
using DrugCompare.Infrastructure.SQLite.KnowledgeBase;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DrugCompare.Tests;

// Explicit operational entry point. Never runs as part of ordinary regression tests.
[TestClass]
public class DatabaseMaintenanceOperation
{
    [TestMethod]
    public async Task ExportInventory_AndOptionallyImportBatch()
    {
        var reportRoot = Environment.GetEnvironmentVariable("CLINICDADDY_MAINTENANCE_REPORT");
        if (string.IsNullOrWhiteSpace(reportRoot)) Assert.Inconclusive("Explicit export directory required.");
        if (Directory.Exists(reportRoot)) throw new IOException("Report directory already exists; preserve previous export.");
        Directory.CreateDirectory(reportRoot);
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClinicDaddy", "data", "medcompare.db");
        var import = Environment.GetEnvironmentVariable("CLINICDADDY_MAINTENANCE_IMPORT") == "1";
        var builder = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
        { DataSource = path, Mode = import ? Microsoft.Data.Sqlite.SqliteOpenMode.ReadWrite : Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly, Pooling = false };
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["ConnectionStrings:DefaultConnection"] = builder.ToString() }).Build();
        var factory = new SqliteConnectionFactory(config);
        await ExportAsync(factory, reportRoot, "przed");
        if (import)
        {
            var ingestion = new KnowledgeBaseIngestionService(new SqliteAtomicKnowledgeBaseIngestionRepository(factory));
            var importer = new ChplProductImporter(new ChplPdfDownloader(), ingestion);
            var service = new SqliteChplBatchImportService(factory, importer, new SqliteLocalDatabaseBackupService(factory));
            using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(8));
            var progress = new InlineProgress(p => Console.WriteLine($"{p.Completed}/{p.Total}; imported={p.Imported}; failed={p.Failed}; {p.ProductName}"));
            var limit = int.TryParse(Environment.GetEnvironmentVariable("CLINICDADDY_MAINTENANCE_LIMIT"), out var configuredLimit)
                ? Math.Clamp(configuredLimit, 1, 500) : 100;
            long[]? selectedIds = null;
            var recent = Environment.GetEnvironmentVariable("CLINICDADDY_MAINTENANCE_RECENT") == "1";
            var humanOnly = Environment.GetEnvironmentVariable("CLINICDADDY_MAINTENANCE_HUMAN_ONLY") == "1";
            var excluded = new HashSet<long>();
            foreach (var previousReport in (Environment.GetEnvironmentVariable("CLINICDADDY_MAINTENANCE_PREVIOUS_REPORTS") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                using var previous = JsonDocument.Parse(await File.ReadAllTextAsync(previousReport));
                if (previous.RootElement.TryGetProperty("Failures", out var failures))
                    foreach (var failure in failures.EnumerateArray()) excluded.Add(failure.GetProperty("ProductId").GetInt64());
            }
            if (long.TryParse(Environment.GetEnvironmentVariable("CLINICDADDY_MAINTENANCE_AFTER_ID"), out var afterId) || recent)
            {
                await using var selection = factory.CreateConnection();
                await selection.OpenAsync();
                await using var command = selection.CreateCommand();
                command.CommandText = "SELECT p.id FROM polish_drug_registry_items p WHERE p.id > $after AND TRIM(COALESCE(p.chpl_url,'')) <> '' AND NOT EXISTS (SELECT 1 FROM chpl_documents d WHERE d.rpl_product_id=p.id) "
                    + (humanOnly ? " AND p.product_type='ludzki' " : "")
                    + (excluded.Count > 0 ? " AND p.id NOT IN (" + string.Join(",", excluded.Select((_, i) => "$skip" + i)) + ") " : "")
                    + " ORDER BY p.id " + (recent ? "DESC" : "ASC") + " LIMIT $limit";
                foreach (var (id, index) in excluded.Select((id, index) => (id, index))) command.Parameters.AddWithValue("$skip" + index, id);
                command.Parameters.AddWithValue("$after", afterId);
                command.Parameters.AddWithValue("$limit", limit);
                var ids = new List<long>();
                await using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync()) ids.Add(reader.GetInt64(0));
                selectedIds = ids.ToArray();
                await File.WriteAllTextAsync(Path.Combine(reportRoot, "selected-product-ids.json"), JsonSerializer.Serialize(selectedIds));
            }
            var result = await service.ImportAsync(limit, progress, cancellation.Token, selectedIds);
            await File.WriteAllTextAsync(Path.Combine(reportRoot, "import-result.json"), JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"IMPORT: {result.Imported} imported, {result.Skipped} skipped, {result.Failures.Count} failures, cancelled={result.Cancelled}; backup={result.BackupPath}");
            await ExportAsync(factory, reportRoot, "po");
        }
    }

    private static async Task ExportAsync(SqliteConnectionFactory factory, string root, string phase)
    {
        await using var connection = factory.CreateConnection();
        await connection.OpenAsync();
        var summary = new StringBuilder($"BAZA: {factory.DatabasePath}\nETAP: {phase}\nCZAS UTC: {DateTime.UtcNow:O}\n\n");
        foreach (var table in new[] { "polish_drug_registry_items", "drugs", "chpl_documents", "knowledge_chunks" })
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT COUNT(*) FROM {table}";
            summary.AppendLine($"{table}: {await command.ExecuteScalarAsync()}");
        }
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT review_status, COUNT(*) FROM knowledge_chunks GROUP BY review_status";
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync()) summary.AppendLine($"status {reader.GetString(0)}: {reader.GetInt64(1)}");
        }
        await ExportQuery("SELECT id, product_name, strength, pharmaceutical_form, active_substance_text FROM polish_drug_registry_items ORDER BY product_name, strength, id", $"lista-lekow-rejestr-{phase}.txt", "ID | Produkt | Moc | Postać | Substancja");
        await ExportQuery("SELECT id, product_name, review_status, rpl_product_id FROM chpl_documents ORDER BY product_name, id", $"lista-lekow-ChPL-RAG-{phase}.txt", "ID dokumentu | Produkt | Status | ID produktu RPL");
        // Discover the legacy drugs schema instead of guessing its name column.
        var columns = new List<string>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "PRAGMA table_info(drugs)";
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync()) columns.Add(reader.GetString(1));
        }
        var name = new[] { "name", "product_name", "drug_name", "trade_name" }.FirstOrDefault(columns.Contains);
        if (name is not null) await ExportQuery($"SELECT DISTINCT [{name}] FROM drugs ORDER BY [{name}]", $"lista-lekow-modul-interakcji-{phase}.txt", "Nazwy produktów w tabeli drugs (unikalne)");
        summary.AppendLine("Eksport obejmuje rejestr, listę dokumentów ChPL oraz nazwy z modułu interakcji. Obecność w rejestrze nie oznacza posiadania ChPL w RAG.");
        await File.WriteAllTextAsync(Path.Combine(root, $"podsumowanie-{phase}.txt"), summary.ToString(), Encoding.UTF8);
        Console.WriteLine(summary.ToString());

        async Task ExportQuery(string sql, string filename, string header)
        {
            await using var stream = new FileStream(Path.Combine(root, filename), FileMode.CreateNew, FileAccess.Write);
            await using var writer = new StreamWriter(stream, new UTF8Encoding(true));
            await writer.WriteLineAsync(header);
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                await writer.WriteLineAsync(string.Join(" | ", Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "" : Convert.ToString(reader.GetValue(i))!.Replace('\n', ' ').Replace('\r', ' '))));
        }
    }

    private sealed class InlineProgress(Action<DrugCompare.Application.Services.Contracts.KnowledgeBase.ChplImportProgress> action)
        : IProgress<DrugCompare.Application.Services.Contracts.KnowledgeBase.ChplImportProgress>
    {
        public void Report(DrugCompare.Application.Services.Contracts.KnowledgeBase.ChplImportProgress value) => action(value);
    }
}
