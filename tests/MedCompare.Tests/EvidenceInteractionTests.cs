using MedCompare.Application.Models;
using MedCompare.Application.Models.Rag;
using MedCompare.Application.Services.Contracts;
using MedCompare.Application.Services.Contracts.Rag;
using MedCompare.Features.EvidenceAssistant;
using MedCompare.Infrastructure.SQLite;
using MedCompare.Infrastructure.SQLite.Rag;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MedCompare.Tests;

[TestClass]
public class EvidenceInteractionTests
{
    [TestMethod]
    public async Task ActualOllama_InteractionQuestions_ReadOnly()
    {
        var report = Environment.GetEnvironmentVariable("CLINICDADDY_INTERACTION_OLLAMA_REPORT");
        if (string.IsNullOrWhiteSpace(report)) Assert.Inconclusive("Explicit report path required for live Ollama diagnostics.");
        if (File.Exists(report)) throw new IOException("Report already exists.");
        var database = LiveTestDatabase.SnapshotPath();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = $"Data Source={database};Mode=ReadOnly;Pooling=False",
            ["Rag:AllowNeedsReview"] = "true"
        }).Build();
        var factory = new SqliteConnectionFactory(config);
        using var hybrid = Environment.GetEnvironmentVariable("CLINICDADDY_HYBRID") == "1"
            ? new OllamaHybridRagRetriever(factory, config) : null;
        if (hybrid is not null && Environment.GetEnvironmentVariable("CLINICDADDY_BUILD_EMBEDDINGS") == "1")
            await hybrid.BuildAsync(Environment.GetEnvironmentVariable("CLINICDADDY_EMBEDDING_SCOPE") == "all" ? null : "4.5", new IndexProgress(report + ".index-progress.txt"));
        var indexStatus = hybrid?.SearchStatus;
        var indexCoverage = hybrid is not null ? await hybrid.GetCoverageAsync() : null;
        var checker = new MedCompare.Application.Services.Implementations.DrugDataService(null!, null!, new SqliteInteractionRepository(factory), null!);
        using var answerClient = new System.Net.Http.HttpClient();
        using var statusClient = new System.Net.Http.HttpClient();
        var answerService = new MedCompare.Application.Services.Implementations.Rag.OllamaRagAnswerService(answerClient, config,
            new MedCompare.Application.Services.Implementations.Rag.RagAnswerValidator(config));
        var statusService = new MedCompare.Application.Services.Implementations.Rag.OllamaStatusService(statusClient, config);
        var results = new List<object>();
        var failures = new List<string>();
        var suggestionService = new SqliteMedicationSuggestionService(factory);
        var suggestionChecks = new Dictionary<string, IReadOnlyList<MedicationSuggestion>>();
        foreach (var prefix in new[] { "ibu", "nuro", "amlo", "clar" })
            suggestionChecks[prefix] = await suggestionService.SearchAsync(prefix);
        foreach (var question in new[]
        {
            "Czy można łączyć ibuprofen z ketorolac?",
            "Czy można łączyć amlodipine z clarithromycin?",
            "Czy można łączyć Ibuprom z Diclofenac?"
        })
        {
            var vm = new EvidenceAssistantViewModel((IRagRetriever?)hybrid ?? new SqliteFtsRagRetriever(factory), null!,
                answerService, statusService,
                configuration: config, evidenceInteractionService: new SqliteEvidenceInteractionService(factory, checker)) { Query = question };
            var timer = System.Diagnostics.Stopwatch.StartNew();
            await vm.GenerateRagAnswerCommand.ExecuteAsync(null);
            results.Add(new { question, seconds = timer.Elapsed.TotalSeconds, vm.InteractionAssessment,
                vm.GeneratedAnswer, vm.StatusMessage, retrievalMode = hybrid?.SearchStatus ?? "FTS", indexStatus, indexCoverage, suggestionChecks,
                sources = vm.Results.Select(s => new { s.Id, s.SourceTitle, s.SectionNumber, s.ReviewStatus, s.ChunkText }).ToArray() });
            await File.WriteAllTextAsync(report, System.Text.Json.JsonSerializer.Serialize(results,
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"{question}: {timer.Elapsed.TotalSeconds:F0}s; {vm.StatusMessage}; answer={vm.GeneratedAnswer.Length}");
            Assert.IsFalse(vm.IsBusy);
            Assert.IsFalse(vm.StatusMessage.StartsWith("Lokalny RAG nie jest dostępny"), vm.StatusMessage);
            if (Environment.GetEnvironmentVariable("CLINICDADDY_EXPECT_CLASS") == "1")
            {
                if (!vm.GeneratedAnswer.Contains("Podsumowanie")) failures.Add(question + ": " + vm.StatusMessage);
                if (!question.Contains("amlodipine"))
                    if (!vm.GeneratedAnswer.Contains("Reguła grupowa ChPL")) failures.Add(question + ": missing class evidence");
                Assert.IsFalse(vm.GeneratedAnswer.Contains("miejscowym stosowaniu diklofenaku"), "Do not mix topical and systemic class evidence.");
            }
        }
        if (Environment.GetEnvironmentVariable("CLINICDADDY_EXPECT_FULL_INDEX") == "1")
        {
            Assert.AreEqual(indexCoverage!.SourceCount, indexCoverage.IndexedSources, "Some current source chunks are not yet indexed.");
            var indexPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClinicDaddy", "search", "embeddings.db");
            await using var indexConnection = new SqliteConnection($"Data Source={indexPath};Mode=ReadOnly;Pooling=False");
            await indexConnection.OpenAsync();
            await using var integrity = indexConnection.CreateCommand(); integrity.CommandText = "PRAGMA integrity_check";
            var check = Convert.ToString(await integrity.ExecuteScalarAsync());
            await File.WriteAllTextAsync(report + ".integrity.txt", $"Index SQLite integrity_check: {check}\nSources: {indexCoverage.SourceCount}\nIndexed: {indexCoverage.IndexedSources}\nUnique vectors: {indexCoverage.IndexedUniqueTexts}\n");
            Assert.AreEqual("ok", check);
        }
        Assert.AreEqual(0, failures.Count, string.Join(Environment.NewLine, failures));
    }

    [TestMethod]
    public async Task ActualDatabase_EvidenceAssistantPairChecks_ReadOnly()
    {
        var report = Environment.GetEnvironmentVariable("CLINICDADDY_EVIDENCE_PAIR_REPORT");
        if (string.IsNullOrWhiteSpace(report)) Assert.Inconclusive("Explicit report path required; actual database is read-only.");
        if (File.Exists(report)) throw new IOException("Report already exists.");
        var database = LiveTestDatabase.SnapshotPath();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["ConnectionStrings:DefaultConnection"] = $"Data Source={database};Mode=ReadOnly;Pooling=False" }).Build();
        var factory = new SqliteConnectionFactory(config);
        var checker = new MedCompare.Application.Services.Implementations.DrugDataService(null!, null!, new SqliteInteractionRepository(factory), null!);
        var assessments = new List<object>();
        string? modelFailure = null;
        foreach (var (question, a, b) in new[]
        {
            ("Czy mogę łączyć ibuprofen z ketorolac?", "", ""),
            ("Czy mogę łączyć sertraline z phenelzine?", "", ""),
            ("Sprawdź interakcje", "Ibuprom", "Voltaren"),
            ("Sprawdź interakcje", "Nurofen", "Voltaren")
        })
        {
            var rag = new Rag();
            var vm = new EvidenceAssistantViewModel(rag, null!, rag, rag,
                evidenceInteractionService: new SqliteEvidenceInteractionService(factory, checker))
                { Query = question, FirstMedication = a, SecondMedication = b };
            await vm.GenerateRagAnswerCommand.ExecuteAsync(null);
            Console.WriteLine($"{question} [{a}, {b}]\n{vm.InteractionAssessment}");
            assessments.Add(new { question, firstMedication = a, secondMedication = b, vm.InteractionAssessment, vm.StatusMessage });
            Assert.IsFalse(vm.IsBusy);
            Assert.IsFalse(vm.InteractionAssessment.StartsWith("Nie udało się sprawdzić pary"), vm.StatusMessage);
            if (question.Contains("ketorolac")) StringAssert.Contains(vm.InteractionAssessment, "Major");
        }
        if (Environment.GetEnvironmentVariable("CLINICDADDY_EVIDENCE_PAIR_LLM") == "1")
        {
            config["Rag:AllowNeedsReview"] = "true";
            using var answerClient = new System.Net.Http.HttpClient();
            using var statusClient = new System.Net.Http.HttpClient();
            var vm = new EvidenceAssistantViewModel(new SqliteFtsRagRetriever(factory), null!,
                new MedCompare.Application.Services.Implementations.Rag.OllamaRagAnswerService(answerClient, config,
                    new MedCompare.Application.Services.Implementations.Rag.RagAnswerValidator(config)),
                new MedCompare.Application.Services.Implementations.Rag.OllamaStatusService(statusClient, config),
                configuration: config, evidenceInteractionService: new SqliteEvidenceInteractionService(factory, checker))
                { Query = "Czy można łączyć ibuprofen z diclofenac?", FirstMedication = "Ibuprom", SecondMedication = "Diclofenac" };
            await vm.GenerateRagAnswerCommand.ExecuteAsync(null);
            assessments.Add(new { realModel = true, vm.InteractionAssessment, vm.GeneratedAnswer, vm.StatusMessage, sourceCount = vm.Results.Count });
            Console.WriteLine($"REAL EA: sources={vm.Results.Count}; answer chars={vm.GeneratedAnswer.Length}; status={vm.StatusMessage}");
            StringAssert.Contains(vm.InteractionAssessment, "Moderate");
            if (!vm.GeneratedAnswer.Contains("Podsumowanie")) modelFailure = vm.StatusMessage;
        }
        await File.WriteAllTextAsync(report, System.Text.Json.JsonSerializer.Serialize(assessments,
            new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        Assert.IsNull(modelFailure, modelFailure);
    }

    [DataTestMethod]
    [DataRow("Czy można łączyć Ibuprofen z Diclofenac?", "", "")]
    [DataRow("Czy można łączyć BrandOne z BrandTwo?", "", "")]
    [DataRow("Ibuprofen Diclofenac", "", "")]
    [DataRow("Sprawdź interakcje", "BrandOne", "Diclofenac")]
    [DataRow("", "ibuprofen", "BrandTwo")]
    [DataRow("Czy ibuprofen + diklofenak to interakcja?", "", "")]
    public async Task NamesAndSubstances_UseActualChecker(string question, string first, string second)
    {
        await WithDatabase(async factory =>
        {
            var service = new SqliteEvidenceInteractionService(factory, new Checker());
            var result = await service.CheckAsync(question, first, second);
            Assert.IsTrue(result.Requested);
            Assert.IsTrue(result.Resolved, result.Message);
            Assert.AreEqual(2, result.Substances.Count);
            Assert.AreEqual("Major", result.Interactions.Single().Severity);
            StringAssert.Contains(result.Message, "Ibuprofen");
            StringAssert.Contains(result.Message, "Diclofenac");
        });
    }

    [TestMethod]
    public async Task UnknownAndPartialNames_AreNotSilentlyReplaced()
    {
        await WithDatabase(async factory =>
        {
            var service = new SqliteEvidenceInteractionService(factory, new Checker());
            Assert.IsFalse((await service.CheckAsync("", "Brand", "Diclofenac")).Resolved);
            Assert.IsFalse((await service.CheckAsync("Czy łączyć BrandOne z UnknownDrug?", "", "")).Resolved);
            Assert.IsFalse((await service.CheckAsync("", "BrandOne", "")).Resolved);
            Assert.IsFalse((await service.CheckAsync("", "BrandOne", "Ibuprofen")).Resolved, "Same active ingredient must warn about duplicate dosing.");
        });
    }

    [TestMethod]
    public async Task LegacyDatabaseWithoutSynonymTable_StillResolvesBrands()
    {
        await WithDatabase(async factory =>
        {
            await using var connection = factory.CreateConnection();
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "DROP TABLE active_substance_synonyms";
            await command.ExecuteNonQueryAsync();
            var result = await new SqliteEvidenceInteractionService(factory, new Checker()).CheckAsync("", "BrandOne", "BrandTwo");
            Assert.IsTrue(result.Resolved);
            Assert.AreEqual("Major", result.Interactions.Single().Severity);
        });
    }

    [TestMethod]
    public async Task SingleDrugInteractionQuestion_StillUsesChplRatherThanRequiringPair()
    {
        await WithDatabase(async factory =>
        {
            var result = await new SqliteEvidenceInteractionService(factory, new Checker()).CheckAsync("Jakie interakcje ma Ibuprofen?", "", "");
            Assert.IsFalse(result.Requested);
        });
    }

    [TestMethod]
    public async Task CheckerResult_RemainsVisibleWithoutOllamaOrChpl()
    {
        await WithDatabase(async factory =>
        {
            var rag = new Rag();
            var vm = new EvidenceAssistantViewModel(rag, null!, rag, rag,
                evidenceInteractionService: new SqliteEvidenceInteractionService(factory, new Checker()))
            { Query = "Czy mogę łączyć BrandOne z BrandTwo?" };
            await vm.GenerateRagAnswerCommand.ExecuteAsync(null);
            StringAssert.Contains(vm.InteractionAssessment, "Major");
            StringAssert.Contains(vm.GeneratedAnswer, "Ollama nie została wywołana");
            Assert.AreEqual(0, rag.ModelCalls);
            Assert.IsFalse(vm.IsBusy);
            vm.FirstMedication = "other";
            Assert.AreEqual("", vm.InteractionAssessment, "Changing inputs must invalidate an old pair result.");
            vm.ClearCommand.Execute(null);
            Assert.AreEqual("", vm.InteractionAssessment);
        });
    }

    [TestMethod]
    public async Task NoPairRecord_DoesNotClaimCombinationIsSafe()
    {
        await WithDatabase(async factory =>
        {
            var result = await new SqliteEvidenceInteractionService(factory, new Checker { Empty = true }).CheckAsync("", "Ibuprofen", "Diclofenac");
            Assert.IsTrue(result.Resolved);
            StringAssert.Contains(result.Message, "NIE oznacza to, że wolno łączyć");
        });
    }

    [TestMethod]
    public async Task StandalonePairButton_DoesNotCallModelOrRetriever()
    {
        await WithDatabase(async factory =>
        {
            var rag = new Rag();
            var vm = new EvidenceAssistantViewModel(rag, null!, rag, rag,
                evidenceInteractionService: new SqliteEvidenceInteractionService(factory, new Checker()))
                { FirstMedication = "BrandOne", SecondMedication = "BrandTwo" };
            await vm.CheckMedicationPairCommand.ExecuteAsync(null);
            StringAssert.Contains(vm.InteractionAssessment, "Major");
            Assert.AreEqual(0, rag.ModelCalls);
            Assert.AreEqual(0, rag.Queries.Count);
            Assert.IsFalse(vm.IsBusy);
        });
    }

    [TestMethod]
    public async Task PairRetrieval_DoesNotRequireBothDrugNamesInOneDocument()
    {
        await WithDatabase(async factory =>
        {
            var rag = new Rag { WithSources = true };
            var vm = new EvidenceAssistantViewModel(rag, null!, rag, rag,
                evidenceInteractionService: new SqliteEvidenceInteractionService(factory, new Checker()))
            { FirstMedication = "BrandOne", SecondMedication = "BrandTwo" };
            await vm.GenerateRagAnswerCommand.ExecuteAsync(null);
            Assert.AreEqual(1, rag.ModelCalls);
            CollectionAssert.Contains(rag.Queries, "interakcje Ibuprofen");
            CollectionAssert.Contains(rag.Queries, "interakcje Diclofenac");
            Assert.AreEqual(2, vm.Results.Count);
            StringAssert.Contains(vm.InteractionAssessment, "Major");
        });
    }

    [TestMethod]
    [DataRow("UnknownDrug i BrandOne")]
    [DataRow("BrandOne i UnknownDrug")]
    [DataRow("Jakie interakcje między BrandOne i UnknownDrug?")]
    [DataRow("Jakie interakcje ma BrandOne z UnknownDrug?")]
    [DataRow("Compare BrandOne with UnknownDrug")]
    public async Task PartiallyRecognisedPairNeverFallsBackToSingleMedicine(string question)
    {
        await WithDatabase(async factory =>
        {
            var service = new SqliteEvidenceInteractionService(factory, new Checker());
            var assessment = await service.CheckAsync(question, "", "");
            Assert.IsTrue(assessment.Requested);
            Assert.IsFalse(assessment.Resolved);
            var rag = new Rag { WithSources = true };
            var vm = new EvidenceAssistantViewModel(rag, null!, rag, rag, evidenceInteractionService: service) { Query = question };
            await vm.GenerateRagAnswerCommand.ExecuteAsync(null);
            Assert.AreEqual(0, rag.ModelCalls);
            Assert.AreEqual(0, rag.Queries.Count);
        });
    }

    [TestMethod]
    [DataRow("Jakie interakcje ma BrandOne?")]
    [DataRow("Jakie interakcje ma BrandOne z innymi lekami?")]
    [DataRow("What interactions does BrandOne have with other medicines?")]
    public async Task GenericSingleMedicineQuestionDoesNotInventASecondMedicine(string question)
    {
        await WithDatabase(async factory => Assert.IsFalse((await new SqliteEvidenceInteractionService(factory, new Checker())
            .CheckAsync(question, "", "")).Requested));
    }

    [TestMethod]
    public async Task ConfirmedPolishAndLatinAliasesResolveBothParticipants()
    {
        await WithDatabase(async factory =>
        {
            await using (var connection = factory.CreateConnection())
            {
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = """
                    INSERT INTO active_substances VALUES (3,'Warfarin','warfarin','DDInter1951','fixture');
                    INSERT INTO active_substance_synonyms VALUES (3,'warfaryna'),(1,'ibuprofenum');
                    """;
                await command.ExecuteNonQueryAsync();
            }
            var assessment = await new SqliteEvidenceInteractionService(factory, new Checker())
                .CheckAsync("warfaryna i ibuprofenum", "", "");
            Assert.IsTrue(assessment.Resolved);
            CollectionAssert.AreEquivalent(new[] { "Warfarin", "Ibuprofen" }, assessment.Substances.Select(s => s.Name).ToArray());
        });
    }

    [DataTestMethod]
    [DataRow("Amlodypina + klarytromycyna")]
    [DataRow("Czy można łączyć amlodypinę z klarytromycyną?")]
    public async Task PolishBaseNamesResolveWithoutSaltInference(string question)
    {
        await WithDatabase(async factory =>
        {
            await using var connection = factory.CreateConnection(); await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO active_substances VALUES(3,'Amlodipine','amlodipine','D3','fixture'),(4,'Clarithromycin','clarithromycin','D4','fixture')";
            await command.ExecuteNonQueryAsync();
            var service = new SqliteEvidenceInteractionService(factory, new Checker());
            var result = await service.CheckAsync(question, "", "");
            Assert.IsTrue(result.Resolved);
            CollectionAssert.AreEquivalent(new[] { "Amlodipine", "Clarithromycin" }, result.Substances.Select(s => s.Name).ToArray());
            Assert.IsFalse((await service.CheckAsync("", "amlodypina besylan", "klarytromycyna")).Resolved);
        });
    }

    private static async Task WithDatabase(Func<SqliteConnectionFactory, Task> action)
    {
        var path = Path.Combine(Path.GetTempPath(), $"evidence-pair-{Guid.NewGuid():N}.db");
        try
        {
            await using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = """
                    CREATE TABLE active_substances(id INTEGER PRIMARY KEY, name TEXT, normalized_name TEXT, ddinter_id TEXT, source TEXT);
                    CREATE TABLE active_substance_synonyms(active_substance_id INTEGER, synonym TEXT);
                    CREATE TABLE drugs(id INTEGER PRIMARY KEY, name TEXT);
                    CREATE TABLE drug_active_substances(drug_id INTEGER, active_substance_id INTEGER);
                    INSERT INTO active_substances VALUES (1,'Ibuprofen','ibuprofen','D1','fixture'),(2,'Diclofenac','diclofenac','D2','fixture');
                    INSERT INTO active_substance_synonyms VALUES (2,'diklofenak');
                    INSERT INTO drugs VALUES (10,'BrandOne'),(20,'BrandTwo');
                    INSERT INTO drug_active_substances VALUES (10,1),(20,2);
                    """;
                await command.ExecuteNonQueryAsync();
            }
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                { ["ConnectionStrings:DefaultConnection"] = $"Data Source={path};Pooling=False" }).Build();
            await action(new SqliteConnectionFactory(config));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    private sealed class Checker : IInteractionCheckerService
    {
        public bool Empty { get; set; }
        public Task<List<InteractionResult>> CheckInteractionsAsync(IReadOnlyCollection<ActiveSubstanceItem> substances)
            => Task.FromResult(Empty ? new List<InteractionResult>() : [new() { SubstanceA = "Ibuprofen", SubstanceB = "Diclofenac", Severity = "Major", Source = "fixture" }]);
    }

    private sealed class IndexProgress(string path) : IProgress<EmbeddingIndexProgress>
    {
        public void Report(EmbeddingIndexProgress progress)
        {
            File.WriteAllText(path, $"{DateTimeOffset.Now:O}\n{progress.Message}\n{progress.Completed}/{progress.Total}");
            if (progress.Completed % 256 < 32 || progress.Completed == progress.Total) Console.WriteLine(progress.Message);
        }
    }

    private sealed class Rag : IRagRetriever, IRagAnswerService, IOllamaStatusService
    {
        public bool WithSources { get; set; }
        public List<string> Queries { get; } = [];
        public int ModelCalls { get; private set; }
        public Task<IReadOnlyList<KnowledgeChunkResult>> RetrieveAsync(string query, RagRetrievalOptions options, CancellationToken cancellationToken = default)
        {
            Queries.Add(query);
            return Task.FromResult<IReadOnlyList<KnowledgeChunkResult>>(WithSources
                ? [new() { Id = query.Contains("Ibuprofen") ? 1 : 2, ReviewStatus = "reviewed", ChunkText = "fixture text" }] : []);
        }
        public Task<OllamaStatus> CheckAsync(CancellationToken cancellationToken = default) => Task.FromResult(new OllamaStatus(OllamaState.Ready, "fixture", "Ready"));
        public Task<RagAnswer> GenerateAsync(string question, IReadOnlyList<KnowledgeChunkResult> sources, CancellationToken cancellationToken = default)
        { ModelCalls++; return Task.FromResult(new RagAnswer { InsufficientEvidence = true }); }
    }
}
