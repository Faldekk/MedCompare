using DrugCompare.Application.Models.Rag;
using DrugCompare.Application.Services.Implementations.Rag;
using DrugCompare.Infrastructure.SQLite.Rag;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DrugCompare.Tests.Contracts;

[TestClass]
[TestCategory("Deterministic")]
public class GeneralContractTests
{
    [TestMethod]
    public void ReviewPolicy_ExhaustiveStatusMatrix()
    {
        foreach (var working in new[] { false, true })
        foreach (var status in new[] { "reviewed", "verified", "needs_review", "rejected", "", "unknown", "Reviewed" })
        {
            var expected = status == "reviewed" || status == "verified" || (working && status == "needs_review");
            Assert.AreEqual(expected, RagSourcePolicy.IsAllowed(status, working), $"{status}, working={working}");
        }
    }

    [TestMethod]
    public void CitationContract_AcceptsOnlySuppliedIdAndLiteralEvidence()
    {
        var validator = new RagAnswerValidator();
        for (var id = 1; id <= 50; id++)
        {
            var text = $"Fixture record {id:D4}: exact source content for contract verification.";
            var sources = new[] { new KnowledgeChunkResult { Id = id, ReviewStatus = "verified", ChunkText = text } };
            var finding = new RagFinding { Claim = "Fixture claim", SourceIds = [id], EvidenceQuote = text };
            var answer = new RagAnswer { Findings = [finding] };
            Assert.IsTrue(validator.Validate(answer, sources).IsValid);
            finding.SourceIds = [id + 1000];
            Assert.IsFalse(validator.Validate(answer, sources).IsValid);
            finding.SourceIds = [id]; finding.EvidenceQuote = "Invented evidence absent from the source.";
            Assert.IsFalse(validator.Validate(answer, sources).IsValid);
            finding.EvidenceQuote = text; sources[0].ReviewStatus = "rejected";
            Assert.IsFalse(validator.Validate(answer, sources).IsValid);
        }
    }

    [TestMethod]
    public void Fusion_InvariantsAcrossFixedSeeds()
    {
        for (var seed = 0; seed < 50; seed++)
        {
            var random = new Random(seed);
            var a = Enumerable.Range(0, 30).Select(_ => new KnowledgeChunkResult { Id = random.Next(1, 21) }).ToArray();
            var b = Enumerable.Range(0, 30).Select(_ => new KnowledgeChunkResult { Id = random.Next(1, 21) }).ToArray();
            var allowed = a.Concat(b).Select(s => s.Id).ToHashSet();
            foreach (var limit in new[] { 1, 5, 10, 50 })
            {
                var result = OllamaHybridRagRetriever.Fuse(a, b, limit);
                Assert.IsTrue(result.Count <= limit);
                Assert.AreEqual(result.Count, result.Select(s => s.Id).Distinct().Count());
                Assert.IsTrue(result.All(s => allowed.Contains(s.Id)));
                CollectionAssert.AreEqual(result.Select(s => s.Id).ToArray(),
                    OllamaHybridRagRetriever.Fuse(a, b, limit).Select(s => s.Id).ToArray());
            }
        }
    }

    [TestMethod]
    public void Cosine_KnownVectorsAndInvalidInput()
    {
        Assert.AreEqual(1d, OllamaHybridRagRetriever.Cosine([1, 2], [2, 4]), 0.000001);
        Assert.AreEqual(0d, OllamaHybridRagRetriever.Cosine([1, 0], [0, 1]), 0.000001);
        Assert.AreEqual(-1d, OllamaHybridRagRetriever.Cosine([1, 0], [-1, 0]), 0.000001);
        Assert.AreEqual(-1d, OllamaHybridRagRetriever.Cosine([], []));
        Assert.AreEqual(-1d, OllamaHybridRagRetriever.Cosine([0, 0], [1, 0]));
        Assert.AreEqual(-1d, OllamaHybridRagRetriever.Cosine([float.PositiveInfinity], [1]));
    }
}
