using DrugCompare.Application.Models.Rag;
using DrugCompare.Application.Services.Contracts.Rag;
using DrugCompare.Features.EvidenceAssistant;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Extensions.Configuration;

namespace DrugCompare.Tests;

[TestClass]
public class EvidenceAssistantFeedbackTests
{
    [TestMethod]
    public async Task WorkingPolicy_GeneratesFromNeedsReview_AndDisplaysWarning()
    {
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Rag:AllowNeedsReview"] = "true" }).Build();
        var services = new Services { NeedsReviewOnly = true, HasFindings = true };
        var vm = new EvidenceAssistantViewModel(services, null!, services, services, configuration: config) { Query = "APAP" };
        await vm.GenerateRagAnswerCommand.ExecuteAsync(null);
        Assert.AreEqual(1, services.Calls);
        Assert.AreEqual("needs_review", vm.Results[0].ReviewStatus);
        StringAssert.Contains(vm.GeneratedAnswer, "treść niezweryfikowana");
        Assert.IsTrue(vm.IncludeNeedsReview);
    }

    [TestMethod]
    public async Task SearchOnly_ExplainsThatModelWasNotCalled()
    {
        var services = new Services { HasSources = true };
        var vm = new EvidenceAssistantViewModel(services, null!, services, services) { Query = "APAP" };
        await vm.SearchCommand.ExecuteAsync(null);
        StringAssert.Contains(vm.GeneratedAnswer, "Wykonano tylko wyszukiwanie źródeł");
        Assert.AreEqual(0, services.Calls);
        Assert.AreEqual(1, vm.Results.Count);
    }

    [TestMethod]
    public async Task UnreviewedSources_AreShownAsExcluded_NotSilentlyUsedByModel()
    {
        var services = new Services { NeedsReviewOnly = true };
        var vm = new EvidenceAssistantViewModel(services, null!, services, services) { Query = "APAP" };
        await vm.GenerateRagAnswerCommand.ExecuteAsync(null);
        Assert.AreEqual(1, vm.Results.Count);
        Assert.AreEqual("needs_review", vm.Results[0].ReviewStatus);
        StringAssert.Contains(vm.SourcesSummary, "Dopuszczone do odpowiedzi modelu: 0");
        StringAssert.Contains(vm.StatusMessage, "Znalezione źródła: 1");
        Assert.AreEqual(0, services.Calls);
    }

    [TestMethod]
    public async Task NoApprovedSources_ShowsReasonInAnswerArea_WithoutCallingModel()
    {
        var services = new Services();
        var vm = new EvidenceAssistantViewModel(services, null!, services, services) { Query = "APAP" };
        await vm.GenerateRagAnswerCommand.ExecuteAsync(null);
        StringAssert.Contains(vm.GeneratedAnswer, "Ollama nie została wywołana");
        Assert.AreEqual(0, services.Calls);
        Assert.IsFalse(vm.IsBusy);
    }

    [TestMethod]
    public async Task UnavailableModel_ShowsReasonInAnswerArea()
    {
        var services = new Services { HasSources = true, Available = false };
        var vm = new EvidenceAssistantViewModel(services, null!, services, services) { Query = "Xanax" };
        await vm.GenerateRagAnswerCommand.ExecuteAsync(null);
        StringAssert.Contains(vm.GeneratedAnswer, "Brak połączenia");
        Assert.AreEqual(0, services.Calls);
        Assert.IsFalse(vm.IsBusy);
    }

    [TestMethod]
    public async Task InsufficientEvidence_NeverLeavesBlankAnswerArea()
    {
        var services = new Services { HasSources = true };
        var vm = new EvidenceAssistantViewModel(services, null!, services, services) { Query = "Xanax" };
        await vm.GenerateRagAnswerCommand.ExecuteAsync(null);
        StringAssert.Contains(vm.GeneratedAnswer, "Brak wystarczających dowodów");
        Assert.AreEqual(1, services.Calls);
    }

    [TestMethod]
    [TestCategory("Deterministic")]
    [DataRow(true)]
    [DataRow(false)]
    public async Task CheckerEvidenceStaysSeparateFromSourceSummaryEvenWithoutRagEvidence(bool hasSources)
    {
        var services = new Services { HasSources = hasSources, HasFindings = hasSources };
        var vm = new EvidenceAssistantViewModel(services, null!, services, services, evidenceInteractionService: services)
        { Query = "Syntetyczne pytanie kontrolne" };
        await vm.GenerateRagAnswerCommand.ExecuteAsync(null);
        StringAssert.Contains(vm.InteractionAssessment, "DDInter — syntetyczny wynik kontrolny");
        Assert.IsFalse(vm.GeneratedAnswer.Contains("DDInter"), "Checker results must not become model/source-summary text.");
        Assert.AreEqual(hasSources ? 1 : 0, services.Calls);
        if (hasSources)
        {
            StringAssert.Contains(vm.GeneratedAnswer, "Testowy fragment źródła. [1]");
            StringAssert.Contains(vm.GeneratedAnswer, "Źródła cytowane:");
        }
        else StringAssert.Contains(vm.GeneratedAnswer, "Ollama nie została wywołana");
    }

    private sealed class Services : IRagRetriever, IRagAnswerService, IOllamaStatusService, IEvidenceInteractionService
    {
        public bool HasSources { get; set; }
        public bool NeedsReviewOnly { get; set; }
        public bool Available { get; set; } = true;
        public bool HasFindings { get; set; }
        public int Calls { get; private set; }
        public Task<EvidenceInteractionAssessment> CheckAsync(string question, string firstMedication,
            string secondMedication, CancellationToken cancellationToken = default)
            => Task.FromResult(new EvidenceInteractionAssessment(true, true, "DDInter — syntetyczny wynik kontrolny",
                [new DrugCompare.Application.Models.ActiveSubstanceItem { Name = "Synthetic A" },
                 new DrugCompare.Application.Models.ActiveSubstanceItem { Name = "Synthetic B" }], []));
        public Task<IReadOnlyList<KnowledgeChunkResult>> RetrieveAsync(string query, RagRetrievalOptions options, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<KnowledgeChunkResult>>(HasSources ? [new() { Id = 1, ReviewStatus = "reviewed" }]
                : NeedsReviewOnly && options.IncludeNeedsReview ? [new() { Id = 2, ReviewStatus = "needs_review" }] : []);
        public Task<OllamaStatus> CheckAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new OllamaStatus(Available ? OllamaState.Ready : OllamaState.Unavailable, "test", "Brak połączenia"));
        public Task<RagAnswer> GenerateAsync(string question, IReadOnlyList<KnowledgeChunkResult> retrievedSources, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(new RagAnswer
            {
                ModelWasCalled = true, InsufficientEvidence = !HasFindings,
                Findings = HasFindings ? [new() { Claim = "Testowy wniosek", SourceIds = [NeedsReviewOnly ? 2 : 1], EvidenceQuote = "Testowy fragment źródła." }] : []
            });
        }
    }
}
