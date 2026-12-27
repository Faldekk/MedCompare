using DrugCompare.Application.Models.Rag;
using DrugCompare.Application.Services.Implementations.Rag;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DrugCompare.Tests;

[TestClass]
public class RagAnswerFormatterTests
{
    [TestMethod]
    public void SummaryUsesLocalCitationsAndKeepsSourcesBelowWithoutUncheckedNarrative()
    {
        var answer = new RagAnswer { Summary = "Niepoparta narracja", Findings = [
            new() { Claim = "Niepoparty zakaz", SourceIds = [9001], EvidenceQuote = "Należy zachować ostrożność podczas jednoczesnego stosowania." },
            new() { Claim = "Test", SourceIds = [42], EvidenceQuote = "Konieczna jest obserwacja pacjenta zgodnie z opisem źródła." },
            new() { SourceIds = [9001], EvidenceQuote = "Drugi warunek dotyczący pierwszego dokumentu źródłowego." }
        ] };
        var formatted = RagAnswerFormatter.Format(answer, [
            new() { Id = 42, ProductName = "Produkt B", SectionNumber = "4.5", ReviewStatus = "needs_review" },
            new() { Id = 9001, ProductName = "Produkt A", SectionNumber = "4.5", ReviewStatus = "reviewed", SourceUrl = "https://example.org/a.pdf" },
            new() { Id = 99, ProductName = "Nieużyty" }
        ]);
        var sections = formatted.Split("Źródła cytowane:");
        Assert.AreEqual(2, sections.Length);
        StringAssert.Contains(sections[0], "stosowania. [1]");
        StringAssert.Contains(sections[0], "źródła. [2]");
        Assert.IsFalse(sections[0].Contains("Drugi warunek"), "Summary contains at most two complete findings.");
        StringAssert.Contains(sections[1], "[1] Produkt A");
        StringAssert.Contains(sections[1], "[2] Produkt B");
        StringAssert.Contains(sections[1], "needs_review");
        StringAssert.Contains(sections[1], "https://example.org/a.pdf");
        Assert.IsFalse(formatted.Contains("Niepopart"));
        Assert.IsFalse(formatted.Contains("9001"));
        Assert.IsFalse(formatted.Contains("Nieużyty"));
        Assert.IsFalse(formatted.Contains("Drugi warunek"), "Omitted findings must not become uncited source entries.");
    }

    [TestMethod]
    public void UnknownCitationIsRejectedAndNoEvidenceDoesNotInventSources()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => RagAnswerFormatter.Format(new()
        { Findings = [new() { SourceIds = [17], EvidenceQuote = "Cytat" }] }, []));
        Assert.AreEqual("Brak dowodów", RagAnswerFormatter.Format(new()
        { InsufficientEvidence = true, Summary = "Brak dowodów" }, []));
    }
}
