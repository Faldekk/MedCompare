using System.Text.Json;
using DrugCompare.Infrastructure.SQLite;
using DrugCompare.Infrastructure.SQLite.Rag;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DrugCompare.Tests;

[TestClass]
public class EmbeddingDiagnosticTests
{
    [TestMethod]
    public async Task CompleteExplicitSnapshotIndex_Resumable()
    {
        var indexPath = Environment.GetEnvironmentVariable("CLINICDADDY_TEST_INDEX");
        var report = Environment.GetEnvironmentVariable("CLINICDADDY_FULL_INDEX_REPORT");
        if (string.IsNullOrWhiteSpace(indexPath) || string.IsNullOrWhiteSpace(report))
            Assert.Inconclusive("Explicit snapshot, index and progress report required.");
        var factory = SqliteConnectionFactory.ForReadOnlySnapshot(LiveTestDatabase.SnapshotPath());
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Rag:Embeddings:IndexPath"] = indexPath, ["Rag:Embeddings:Model"] = "embeddinggemma" }).Build();
        using var hybrid = new OllamaHybridRagRetriever(factory, config);
        var progress = new FileProgress(report);
        progress.Write(new { state = "reading", database = factory.DatabasePath, index = indexPath, updatedUtc = DateTime.UtcNow });
        try
        {
            await hybrid.BuildAsync(null, progress);
            var coverage = await hybrid.GetCoverageAsync();
            Assert.AreEqual(coverage.UniqueTexts, coverage.IndexedUniqueTexts);
            progress.Write(new { state = "completed", coverage, updatedUtc = DateTime.UtcNow });
        }
        catch (Exception ex)
        {
            progress.Write(new { state = "failed", error = ex.ToString(), updatedUtc = DateTime.UtcNow });
            throw;
        }
    }

    private sealed class FileProgress(string path) : IProgress<DrugCompare.Application.Services.Contracts.Rag.EmbeddingIndexProgress>
    {
        public void Write(object value) => File.WriteAllText(path, JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
        public void Report(DrugCompare.Application.Services.Contracts.Rag.EmbeddingIndexProgress value)
        {
            Write(new { state = "indexing", value.Completed, value.Total, value.Message, updatedUtc = DateTime.UtcNow });
            Console.WriteLine(value.Message);
        }
    }

    [TestMethod]
    public async Task InspectExplicitSnapshotAndIndex()
    {
        var indexPath = Environment.GetEnvironmentVariable("CLINICDADDY_TEST_INDEX");
        if (string.IsNullOrWhiteSpace(indexPath)) Assert.Inconclusive("Set CLINICDADDY_TEST_INDEX explicitly.");
        var factory = SqliteConnectionFactory.ForReadOnlySnapshot(LiveTestDatabase.SnapshotPath());
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Rag:Embeddings:IndexPath"] = indexPath, ["Rag:Embeddings:Model"] = "embeddinggemma" }).Build();
        using var hybrid = new OllamaHybridRagRetriever(factory, config);
        if (Environment.GetEnvironmentVariable("CLINICDADDY_TEST_BUILD_INDEX") == "1")
        {
            using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            try { await hybrid.BuildAsync("4.5", new FirstBatchProgress(stop), stop.Token); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        }
        await using var database = factory.CreateConnection();
        await database.OpenAsync();
        await using var status = database.CreateCommand();
        status.CommandText = "SELECT review_status,COUNT(*) FROM knowledge_chunks GROUP BY review_status";
        var statuses = new Dictionary<string, long>();
        await using (var rows = await status.ExecuteReaderAsync())
            while (await rows.ReadAsync()) statuses[rows.GetString(0)] = rows.GetInt64(1);
        long vectors = 0;
        if (File.Exists(indexPath))
        {
            await using var index = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = indexPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            await index.OpenAsync();
            await using var count = index.CreateCommand();
            count.CommandText = "SELECT COUNT(*) FROM vectors";
            vectors = Convert.ToInt64(await count.ExecuteScalarAsync());
        }
        var diagnostic = await hybrid.DiagnoseAsync();
        Console.WriteLine(JsonSerializer.Serialize(new { statuses, totalVectorsInFile = vectors, diagnostic }));
        Assert.IsTrue(statuses.Values.Sum() > 0);
        if (Environment.GetEnvironmentVariable("CLINICDADDY_TEST_BUILD_INDEX") == "1"
            || Environment.GetEnvironmentVariable("CLINICDADDY_TEST_VERIFY_VECTORS") == "1")
        {
            Assert.IsTrue(vectors > 0, "The controlled batch must persist vectors.");
            var result = await hybrid.RetrieveAsync("interakcje leków", new()
            { SectionNumber = "4.5", IncludeNeedsReview = true, Limit = 5 });
            Console.WriteLine($"Retrieval: {hybrid.SearchStatus}; results={result.Count}");
            StringAssert.Contains(hybrid.SearchStatus, "Hybrydowe");
        }
    }

    private sealed class FirstBatchProgress(CancellationTokenSource stop) : IProgress<DrugCompare.Application.Services.Contracts.Rag.EmbeddingIndexProgress>
    {
        private int? initial;
        public void Report(DrugCompare.Application.Services.Contracts.Rag.EmbeddingIndexProgress value)
        {
            initial ??= value.Completed;
            Console.WriteLine(value.Message);
            if (value.Completed > initial) stop.Cancel();
        }
    }
}
