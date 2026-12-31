using MedCompare.Application.Models.Rag;
using MedCompare.Application.Services.Implementations.Rag;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MedCompare.Tests;

[TestClass]
public sealed class MedicationOverviewTests
{
    [TestMethod]
    public void OverviewHasLiteralExcerptAndItsOwnSourceNotPairEvidence()
    {
        var source = new KnowledgeChunkResult { Id=5,ActiveSubstance="Alpha",ProductName="Example",SectionNumber="4.1",ReviewStatus="needs_review",
            ChunkText="Example source sentence describing an indication.",SourceUrl="https://example.org/source" };
        var text=MedicationOverviewFormatter.Format("Alpha",[source],true);
        StringAssert.Contains(text,source.ChunkText); StringAssert.Contains(text,"[L1]"); StringAssert.Contains(text,"https://example.org/source");
    }
    [DataTestMethod]
    [DataRow("Other", "4.1", "verified")]
    [DataRow("Alpha; Other", "4.1", "verified")]
    [DataRow("Alpha", "4.5", "verified")]
    [DataRow("Alpha", "4.1", "rejected")]
    [DataRow("Alpha", "4.1", "needs_review")]
    public void WrongSubstanceSectionOrDisallowedReviewNeverBecomesOverview(string substance,string section,string status)
    {
        var text=MedicationOverviewFormatter.Format("Alpha",[new KnowledgeChunkResult { ActiveSubstance=substance,SectionNumber=section,ReviewStatus=status,ChunkText="Unrelated clinical statement must never appear here." }],false);
        Assert.IsFalse(text.Contains("Unrelated clinical statement")); Assert.IsFalse(text.Contains("[L1]"));
    }
}
