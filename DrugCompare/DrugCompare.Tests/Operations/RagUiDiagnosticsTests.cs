using DrugCompare.Application.Models.Rag;
using DrugCompare.Infrastructure.SQLite;
using DrugCompare.Infrastructure.SQLite.Rag;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DrugCompare.Tests;

[TestClass]
public class RagUiDiagnosticsTests
{
    [TestMethod]
    public async Task ActualViewModelCommand_UsesApprovedSourcesAndRealOllama()
    {
        if (Environment.GetEnvironmentVariable("CLINICDADDY_UI_DIAGNOSTIC_MODEL") != "1")
            Assert.Inconclusive("Opt-in required for real UI-command model invocation.");
        var database = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClinicDaddy", "data", "medcompare.db");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
                { DataSource = database, Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly, Pooling = false }.ToString(),
            ["Rag:Ollama:Model"] = "qwen3:8b", ["Rag:Ollama:Endpoint"] = "http://127.0.0.1:11434/"
            , ["Rag:AllowNeedsReview"] = Environment.GetEnvironmentVariable("CLINICDADDY_UI_ALLOW_UNREVIEWED") == "1" ? "true" : "false"
        }).AddJsonFile(DrugCompare.Infrastructure.UserSettingsStore.DefaultPath, optional: true).Build();
        using var answerClient = new System.Net.Http.HttpClient();
        using var statusClient = new System.Net.Http.HttpClient();
        var vm = new DrugCompare.Features.EvidenceAssistant.EvidenceAssistantViewModel(
            new SqliteFtsRagRetriever(new SqliteConnectionFactory(config)), null!,
            new DrugCompare.Application.Services.Implementations.Rag.OllamaRagAnswerService(answerClient, config,
                new DrugCompare.Application.Services.Implementations.Rag.RagAnswerValidator(config)),
            new DrugCompare.Application.Services.Implementations.Rag.OllamaStatusService(statusClient, config), configuration: config)
        {
            Query = Environment.GetEnvironmentVariable("CLINICDADDY_UI_QUESTION") ?? "Jakie są przeciwwskazania leku Xanax?",
            ProductName = Environment.GetEnvironmentVariable("CLINICDADDY_UI_PRODUCT") ?? "Xanax", SectionNumber = "4.3"
        };
        await vm.GenerateRagAnswerCommand.ExecuteAsync(null);
        Console.WriteLine($"UI command: sources={vm.Results.Count}; output chars={vm.GeneratedAnswer.Length}; status={vm.StatusMessage}");
        Assert.IsFalse(vm.IsBusy);
        StringAssert.Contains(vm.GeneratedAnswer, "Wnioski modelu", vm.StatusMessage);
    }

    [TestMethod]
    public async Task InspectActualUiDatabase_ReadOnly()
    {
        if (Environment.GetEnvironmentVariable("CLINICDADDY_UI_DIAGNOSTIC") != "1")
            Assert.Inconclusive("Explicit opt-in required; read-only diagnostics, no model invocation.");
        var database = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClinicDaddy", "data", "medcompare.db");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["ConnectionStrings:DefaultConnection"] = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
            { DataSource = database, Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly, Pooling = false }.ToString() }).Build();
        var factory = new SqliteConnectionFactory(config);
        Console.WriteLine($"UI database: {factory.DatabasePath}");
        await using var connection = factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT review_status, COUNT(*) FROM knowledge_chunks GROUP BY review_status";
        await using (var reader = await command.ExecuteReaderAsync())
            while (await reader.ReadAsync()) Console.WriteLine($"Status {reader.GetString(0)}: {reader.GetInt64(1)}");
        var retriever = new SqliteFtsRagRetriever(factory);
        foreach (var query in new[] { "jakie interacje lekowe posiada APAP Forte", "APAP", "APAP przeciwwskazania", "Jakie przeciwwskazania ma APAP dla dzieci FORTE?", "Xanax", "Jakie są interakcje leku Xanax?" })
        {
            var approved = await retriever.RetrieveAsync(query, new RagRetrievalOptions());
            var all = await retriever.RetrieveAsync(query, new RagRetrievalOptions { IncludeNeedsReview = true });
            Console.WriteLine($"Query [{query}]: approved={approved.Count}, including unreviewed={all.Count}");
            if (query == "APAP")
                foreach (var source in all)
                    Console.WriteLine($"APAP source: product={source.ProductName}, section={source.SectionNumber}, status={source.ReviewStatus}");
        }
    }
}
