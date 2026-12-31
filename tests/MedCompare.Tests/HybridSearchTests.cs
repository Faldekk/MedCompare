using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using MedCompare.Application.Models.Rag;
using MedCompare.Application.Services.Contracts.Rag;
using MedCompare.Features.EvidenceAssistant;
using MedCompare.Infrastructure.SQLite;
using MedCompare.Infrastructure.SQLite.Rag;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MedCompare.Tests;

[TestClass]
public class HybridSearchTests
{
    [TestMethod]
    public async Task FtsPairEvidence_IsQualifiedBeforeLimit_WithoutEmbeddingIndex()
    {
        await WithDatabase(async (factory, _, execute) =>
        {
            await execute("""
                WITH RECURSIVE seq(n) AS (SELECT 1 UNION ALL SELECT n+1 FROM seq WHERE n<60)
                INSERT INTO knowledge_chunks(id,source_type,source_title,product_name,active_substance,section_number,chunk_text,chunk_hash,review_status,clinical_priority,created_at)
                SELECT 100+n,'ChPL','Ibuprofen','Ibuprofen','Ibuprofenum','4.5','Ibuprofen jest lekiem przeciwzapalnym.',CAST(100+n AS TEXT),'verified',100,'now' FROM seq;
                UPDATE knowledge_chunks SET product_name='Ibuprofen',active_substance='Ibuprofenum',clinical_priority=0,
                  chunk_text='Należy unikać jednoczesnego stosowania ibuprofenu z innymi NLPZ.' WHERE id=6;
                DELETE FROM knowledge_chunks_fts;
                INSERT INTO knowledge_chunks_fts(rowid,source_title,product_name,section_number,chunk_text)
                SELECT id,source_title,product_name,section_number,chunk_text FROM knowledge_chunks;
                """);
            var fts = new SqliteFtsRagRetriever(factory);
            var result = await fts.RetrieveAsync("ibuprofen", new RagRetrievalOptions
            { Limit = 1, SectionNumber = "4.5", RequiredInteractionSubstances = ["Ibuprofen", "Ketorolac"] });
            Assert.AreEqual(1, result.Count);
            Assert.AreEqual(6L, result[0].Id, "A relevant pair quote must survive unrelated higher-ranking rows.");
            Assert.AreEqual(2, result[0].RequiredInteractionSubstances.Count);
        });
    }

    [TestMethod]
    public async Task PairEvidence_IsSelectedBeforeTopK_NotCrowdedOutByUnrelatedChunks()
    {
        await WithDatabase(async (factory, config, execute) =>
        {
            await execute("UPDATE knowledge_chunks SET active_substance='Ibuprofenum', chunk_text='Należy unikać jednoczesnego stosowania ibuprofenu z innymi NLPZ.' WHERE id=6;");
            using var hybrid = new OllamaHybridRagRetriever(factory, config, new HttpClient(new EmbedHandler()));
            await hybrid.BuildAsync("4.5");
            var result = await hybrid.RetrieveAsync("unmatched", new RagRetrievalOptions
            { Limit = 1, SectionNumber = "4.5", RequiredInteractionSubstances = ["Ibuprofen", "Ketorolac"] });
            Assert.AreEqual(1, result.Count);
            Assert.AreEqual(6L, result[0].Id, "Eligible evidence must survive a one-item ranking budget.");
        });
    }

    [TestMethod]
    public void Fusion_DeduplicatesSources_AndRewardsBothBranches()
    {
        KnowledgeChunkResult S(long id) => new() { Id = id };
        var result = OllamaHybridRagRetriever.Fuse([S(1), S(2)], [S(2), S(3)], 3);
        CollectionAssert.AreEqual(new long[] { 2, 1, 3 }, result.Select(s => s.Id).ToArray());
        Assert.AreEqual(-1, OllamaHybridRagRetriever.Cosine([1], [1, 0]));
        Assert.AreEqual(-1, OllamaHybridRagRetriever.Cosine([float.NaN], [1]));
        Assert.AreEqual(1, OllamaHybridRagRetriever.Cosine([1, 0], [1, 0]), 0.00001);
    }

    [TestMethod]
    public async Task SemanticBranch_RecoversNonFtsMatch_EnforcesCurrentFiltersAndInvalidation()
    {
        await WithDatabase(async (factory, config, execute) =>
        {
            var handler = new EmbedHandler();
            using var hybrid = new OllamaHybridRagRetriever(factory, config, new HttpClient(handler));
            await hybrid.BuildAsync(null);
            var coverage = await hybrid.GetCoverageAsync();
            Assert.AreEqual(5, coverage.SourceCount);
            Assert.AreEqual(coverage.SourceCount, coverage.IndexedSources);
            var indexed = handler.EmbedCalls;
            await hybrid.BuildAsync(null);
            Assert.AreEqual(indexed, handler.EmbedCalls, "An unchanged index must be reused.");
            var options = new RagRetrievalOptions { ProductName = "Alpha", SectionNumber = "4.5", IncludeNeedsReview = false };
            var results = await hybrid.RetrieveAsync("unmatched", options);
            CollectionAssert.AreEquivalent(new long[] { 1, 2 }, results.Select(s => s.Id).ToArray());
            StringAssert.Contains(hybrid.SearchStatus, "Hybrydowe");
            await execute("UPDATE knowledge_chunks SET review_status='rejected' WHERE id=1; UPDATE knowledge_chunks SET chunk_text='changed after indexing' WHERE id=2;");
            Assert.AreEqual(0, (await hybrid.RetrieveAsync("unmatched", options)).Count,
                "A changed source and a newly rejected source must never leak from stale vector storage.");
            Assert.AreEqual(1, (await hybrid.GetCoverageAsync()).MissingBySection["4.5"]);
            handler.Digest = "model-v2";
            Assert.AreEqual(0, (await hybrid.RetrieveAsync("unmatched", options)).Count);
            StringAssert.Contains(hybrid.SearchStatus, "aktualnego modelu");
        });
    }

    [TestMethod]
    public async Task MissingEmbeddingModel_FallsBackToFts_AndCancellationPropagates()
    {
        await WithDatabase(async (factory, config, execute) =>
        {
            var handler = new EmbedHandler();
            using var hybrid = new OllamaHybridRagRetriever(factory, config, new HttpClient(handler));
            await hybrid.BuildAsync("4.5");
            handler.Fail = true;
            var result = await hybrid.RetrieveAsync("lexical", new RagRetrievalOptions());
            Assert.AreEqual(1, result.Count);
            StringAssert.Contains(hybrid.SearchStatus, "FTS awaryjne");
            using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
            try { await hybrid.RetrieveAsync("lexical", new(), cancellation.Token); Assert.Fail("Expected cancellation."); }
            catch (OperationCanceledException) { }
        });
    }

    [DataTestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public async Task Suggestions_IgnoreLateReplyForPreviousInput(bool firstField, bool staleReplyFirst)
    {
        var service = new ControlledSuggestions();
        var vm = new EvidenceAssistantViewModel(null!, null!, null!, null!, medicationSuggestions: service);
        void SetInput(string value) { if (firstField) vm.FirstMedication = value; else vm.SecondMedication = value; }
        Task RefreshTask() => firstField ? vm.FirstSuggestionsRefreshTask : vm.SecondSuggestionsRefreshTask;
        var suggestions = firstField ? vm.FirstMedicationSuggestions : vm.SecondMedicationSuggestions;
        SetInput("ibu");
        var staleRefresh = RefreshTask();
        await service.FirstCalled.Task.WaitAsync(TimeSpan.FromSeconds(10));
        SetInput("dic");
        var currentRefresh = RefreshTask();
        await service.SecondCalled.Task.WaitAsync(TimeSpan.FromSeconds(10));
        if (staleReplyFirst)
        {
            service.FirstResult.SetResult([new("Ibuprofen", "substancja czynna", "")]);
            await staleRefresh.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.AreEqual(0, suggestions.Count, "A cancelled response must not populate suggestions.");
        }
        service.SecondResult.SetResult([new("Diclofenac", "substancja czynna", "")]);
        await currentRefresh.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual("Diclofenac", suggestions.Single().Name);
        if (!staleReplyFirst)
        {
            service.FirstResult.SetResult([new("Ibuprofen", "substancja czynna", "")]);
            await staleRefresh.WaitAsync(TimeSpan.FromSeconds(10));
        }
        Assert.AreEqual("Diclofenac", suggestions.Single().Name);
        SetInput("");
        await RefreshTask().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(0, suggestions.Count);
    }

    [TestMethod]
    public async Task Suggestions_ReturnExactNamesAndComposition_WithLiteralSearch()
    {
        await WithDatabase(async (factory, config, execute) =>
        {
            await execute("""
                CREATE TABLE active_substances(id INTEGER PRIMARY KEY,name TEXT);
                CREATE TABLE drugs(id INTEGER PRIMARY KEY,name TEXT);
                CREATE TABLE drug_active_substances(drug_id INTEGER,active_substance_id INTEGER);
                INSERT INTO active_substances VALUES(1,'Ibuprofen');
                INSERT INTO drugs VALUES(1,'Ibuprom'),(2,'UnknownComposition');
                INSERT INTO drug_active_substances VALUES(1,1);
                """);
            var service = new SqliteMedicationSuggestionService(factory);
            var result = await service.SearchAsync("ibu");
            Assert.AreEqual(2, result.Count);
            Assert.AreEqual("Ibuprofen", result.Single(r => r.Name == "Ibuprom").Composition);
            Assert.AreEqual(0, (await service.SearchAsync("i")).Count);
            Assert.AreEqual(0, (await service.SearchAsync("%' OR 1=1 --")).Count);
            var vm = new EvidenceAssistantViewModel(null!, null!, null!, null!, medicationSuggestions: service);
            vm.ChooseFirstMedicationCommand.Execute("Ibuprom");
            Assert.AreEqual("Ibuprom", vm.FirstMedication);
            Assert.AreEqual(0, vm.FirstMedicationSuggestions.Count);
        });
    }

    private static async Task WithDatabase(Func<SqliteConnectionFactory, IConfiguration, Func<string, Task>, Task> action)
    {
        var directory = Path.Combine(Path.GetTempPath(), "clinic-hybrid-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var database = Path.Combine(directory, "source.db");
        try
        {
            await PolishDrugRegistryRepositoryTests.CreateKnowledgeBaseDatabaseAsync(database);
            async Task Execute(string sql)
            {
                await using var connection = new SqliteConnection($"Data Source={database};Pooling=False");
                await connection.OpenAsync(); await using var command = connection.CreateCommand(); command.CommandText = sql;
                await command.ExecuteNonQueryAsync();
            }
            await Execute("""
                INSERT INTO knowledge_chunks(id,source_type,source_title,product_name,section_number,chunk_text,chunk_hash,review_status,created_at)
                VALUES(1,'ChPL','Alpha','Alpha','4.5','lexical text','1','reviewed','now'),
                (2,'ChPL','Alpha','Alpha','4.5','semantic text','2','verified','now'),
                (3,'ChPL','Alpha','Alpha','4.5','unreviewed text','3','needs_review','now'),
                (4,'ChPL','Alpha','Alpha','4.5','rejected text','4','rejected','now'),
                (5,'ChPL','Alpha','Alpha','4.3','different section','5','verified','now'),
                (6,'ChPL','Beta','Beta','4.5','different product','6','verified','now');
                INSERT INTO knowledge_chunks_fts(rowid,source_title,product_name,section_number,chunk_text)
                SELECT id,source_title,product_name,section_number,chunk_text FROM knowledge_chunks;
                """);
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["ConnectionStrings:DefaultConnection"] = $"Data Source={database};Pooling=False", ["Rag:Embeddings:IndexPath"] = Path.Combine(directory, "vectors.db") }).Build();
            await action(new SqliteConnectionFactory(config), config, Execute);
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); }
    }

    private sealed class EmbedHandler : HttpMessageHandler
    {
        public int EmbedCalls { get; private set; }
        public string Digest { get; set; } = "model-v1";
        public bool Fail { get; set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Fail) return new(HttpStatusCode.ServiceUnavailable);
            object payload;
            if (request.RequestUri!.AbsolutePath == "/api/tags") payload = new { models = new[] { new { name = "embeddinggemma:latest", digest = Digest } } };
            else
            {
                EmbedCalls++;
                using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
                payload = new { embeddings = Enumerable.Range(0, body.RootElement.GetProperty("input").GetArrayLength()).Select(_ => new float[] { 1, 0 }).ToArray() };
            }
            return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json") };
        }
    }

    private sealed class ControlledSuggestions : IMedicationSuggestionService
    {
        public TaskCompletionSource FirstCalled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource SecondCalled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<IReadOnlyList<MedicationSuggestion>> FirstResult { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<IReadOnlyList<MedicationSuggestion>> SecondResult { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<IReadOnlyList<MedicationSuggestion>> SearchAsync(string text, CancellationToken cancellationToken = default)
        {
            if (text == "ibu") { FirstCalled.TrySetResult(); return FirstResult.Task; }
            if (text == "dic") { SecondCalled.TrySetResult(); return SecondResult.Task; }
            throw new InvalidOperationException($"Unexpected fixture query: {text}");
        }
    }
}
