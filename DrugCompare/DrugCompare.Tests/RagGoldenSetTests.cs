using System.Text.Json;
using DrugCompare.Application.Models.Rag;
using DrugCompare.Application.Services.Implementations.Rag;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DrugCompare.Tests;

[TestClass]
public sealed class RagGoldenSetTests
{
    // Synthetic document wording, not a quotation from a clinical source or treatment guidance.
    private const string Passage = "Nie można pominąć warunku kontrolnego, nawet jeżeli pozostała część dokumentu jest dostępna.";

    public sealed class Case
    {
        public string Id { get; set; } = "";
        public string Status { get; set; } = "reviewed";
        public bool AllowNeedsReview { get; set; }
        public bool ExpectedValid { get; set; }
        public long[] SourceIds { get; set; } = [101];
        public string Quote { get; set; } = Passage;
        public bool DuplicateFinding { get; set; }
        public bool OmitFindings { get; set; }
        public bool EmptySources { get; set; }
        public bool InsufficientEvidence { get; set; }
        public bool NullFindings { get; set; }
        public override string ToString() => Id;
    }

    public static IEnumerable<object[]> Cases()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "RagGoldenCases.json");
        var cases = JsonSerializer.Deserialize<List<Case>>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        if (cases.Count < 17 || cases.Select(c => c.Id).Distinct().Count() != cases.Count)
            throw new InvalidDataException("Golden-set cases must be nonempty and uniquely named; review intentional removals.");
        return cases.Select(c => new object[] { c });
    }

    [TestMethod]
    [TestCategory("Deterministic")]
    [DynamicData(nameof(Cases), DynamicDataSourceType.Method)]
    public void CitationAndReviewPolicyGoldenSet(Case fixture)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Rag:AllowNeedsReview"] = fixture.AllowNeedsReview.ToString() }).Build();
        List<KnowledgeChunkResult> sources = fixture.EmptySources ? [] :
            [new() { Id = 101, ProductName = "Syntetyczny dokument A", SectionNumber = "test", ReviewStatus = fixture.Status, ChunkText = Passage }];
        var finding = new RagFinding { Claim = "NIEZAUFANA PARAFRAZA MODELU", EvidenceQuote = fixture.Quote, SourceIds = fixture.SourceIds.ToList() };
        var answer = new RagAnswer
        {
            Summary = fixture.InsufficientEvidence ? "Brak wystarczających dowodów." : "NIEZAUFANE SUMMARY MODELU",
            InsufficientEvidence = fixture.InsufficientEvidence,
            Findings = fixture.NullFindings ? null! : fixture.OmitFindings ? [] : fixture.DuplicateFinding ? [finding, finding] : [finding]
        };
        var validation = new RagAnswerValidator(configuration).Validate(answer, sources);
        Assert.AreEqual(fixture.ExpectedValid, validation.IsValid, $"{fixture.Id}: {validation.Error}");
        if (!validation.IsValid) return;
        var output = RagAnswerFormatter.Format(answer, sources);
        if (fixture.InsufficientEvidence)
        {
            Assert.AreEqual("Brak wystarczających dowodów.", output);
            Assert.IsFalse(output.Contains("Źródła cytowane:"));
            return;
        }
        var sections = output.Split("Źródła cytowane:");
        Assert.AreEqual(2, sections.Length);
        StringAssert.Contains(sections[0], Passage + " [1]");
        StringAssert.Contains(sections[1], "[1] Syntetyczny dokument A");
        StringAssert.Contains(sections[1], fixture.Status);
        Assert.IsFalse(output.Contains("[2]"), "Repeated source IDs must not create spurious source entries.");
        Assert.IsFalse(output.Contains("NIEZAUFAN"), "Only bound quotations, not unchecked model prose, may be displayed.");
        Assert.IsFalse(output.Contains("DDInter"), "The source summary must not invent a separate checker result.");
    }
}
