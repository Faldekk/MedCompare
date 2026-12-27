using System.Net.Http;
using System.Text.Json;
using DrugCompare.Application.Services.Implementations;
using DrugCompare.Application.Services.Implementations.Rag;
using DrugCompare.Features.EvidenceAssistant;
using DrugCompare.Infrastructure.SQLite;
using DrugCompare.Infrastructure.SQLite.Rag;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DrugCompare.Tests;

[TestClass]
public class AdditionalRagDiagnostics
{
    [TestMethod]
    public async Task LiveAdditionalQuestions_UseSnapshotAndCountRealModelRequests()
    {
        var report = Environment.GetEnvironmentVariable("CLINICDADDY_ADDITIONAL_RAG_REPORT");
        if (string.IsNullOrWhiteSpace(report)) Assert.Inconclusive("Explicit report path required.");
        if (File.Exists(report)) throw new IOException("Preserve previous report.");
        var database = LiveTestDatabase.SnapshotPath();
        var index = Environment.GetEnvironmentVariable("CLINICDADDY_TEST_INDEX");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
                { DataSource = database, Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly, Pooling = false }.ToString(),
            ["Rag:AllowNeedsReview"] = "true", ["Rag:Ollama:Model"] = "qwen3:8b"
            , ["Rag:Embeddings:IndexPath"] = index
        }).Build();
        var factory = new SqliteConnectionFactory(config);
        var checker = new DrugDataService(null!, null!, new SqliteInteractionRepository(factory), null!);
        using var counting = new CountingHandler();
        using var answerClient = new HttpClient(counting);
        using var statusClient = new HttpClient();
        var answer = new OllamaRagAnswerService(answerClient, config, new RagAnswerValidator(config));
        var status = new OllamaStatusService(statusClient, config);
        var rows = new List<object>();
        var failures = new List<string>();
        using var hybrid = string.IsNullOrWhiteSpace(index) ? null : new OllamaHybridRagRetriever(factory, config);
        foreach (var (question, expectModel) in new[]
        {
            ("Czy można łączyć ketorolac z diclofenac?", true),
            ("Czy można łączyć Nurofen z diclofenac?", true),
            ("Czy można łączyć Nurofen z Voltaren?", false),
            ("Czy można łączyć clarithromycin z amlodipine?", true),
            ("Czy można łączyć ibuprofen z fikcyjnylekxyz?", false)
        })
        {
            var before = counting.ChatCalls;
            DrugCompare.Application.Services.Contracts.Rag.IRagRetriever retriever = hybrid is null ? new SqliteFtsRagRetriever(factory) : hybrid;
            var vm = new EvidenceAssistantViewModel(retriever, null!, answer, status,
                configuration: config, evidenceInteractionService: new SqliteEvidenceInteractionService(factory, checker)) { Query = question };
            var timer = System.Diagnostics.Stopwatch.StartNew();
            await vm.GenerateRagAnswerCommand.ExecuteAsync(null);
            var calls = counting.ChatCalls - before;
            var passed = expectModel
                ? calls > 0 && vm.GeneratedAnswer.Contains("Podsumowanie") && vm.GeneratedAnswer.Contains("[1]")
                    && vm.GeneratedAnswer.Contains("Źródła cytowane:") && !vm.GeneratedAnswer.Contains("CHECKER INTERAKCJI")
                : calls == 0 && vm.StatusMessage.Contains("Doprecyzuj parę");
            if (vm.IsBusy || !passed) failures.Add(question + ": " + vm.StatusMessage);
            rows.Add(new { question, expectModel, modelRequests = calls, passed, seconds = timer.Elapsed.TotalSeconds,
                vm.StatusMessage, vm.InteractionAssessment, vm.GeneratedAnswer, sources = vm.Results.Count, retrieval = hybrid?.SearchStatus ?? "FTS" });
            await File.WriteAllTextAsync(report, JsonSerializer.Serialize(rows, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"{question}: passed={passed}, modelRequests={calls}, seconds={timer.Elapsed.TotalSeconds:F1}");
        }
        Assert.AreEqual(0, failures.Count, string.Join(Environment.NewLine, failures));
    }

    private sealed class CountingHandler : DelegatingHandler
    {
        public int ChatCalls { get; private set; }
        public CountingHandler() : base(new HttpClientHandler()) { }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri?.AbsolutePath == "/api/chat") ChatCalls++;
            return base.SendAsync(request, cancellationToken);
        }
    }
}
