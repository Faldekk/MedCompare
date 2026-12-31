using MedCompare.Features.ChPLNavigator.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UglyToad.PdfPig.Writer;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Core;

namespace MedCompare.Tests;

[TestClass]
public sealed class PdfOcrTests
{
    [TestMethod]
    public void HeaderAfterReferenceToSameSection_IsNotDiscarded()
    {
        var sections = new ChplSectionParser().ParseSections("4.2 Dawkowanie\nOpis, patrz punkty 4.3 i 4.4.\n4.3 Przeciwwskazania\nPełna treść.\n4.4 Specjalne ostrzeżenia\nOstrzeżenie.");
        CollectionAssert.AreEqual(new[] { "4.2", "4.3", "4.4" }, sections.Select(s => s.SectionNumber).ToArray());
    }

    [DataTestMethod]
    [DataRow("4.3. Przeciwwskazania\nTreść przeciwwskazań.\n4.5. Interakcje z innymi produktami leczniczymi\nTreść interakcji.")]
    [DataRow("4.3 Przeciwwskazania\nTreść przeciwwskazań.\n4.5 Interakcje z innymi produktami leczniczymi\nTreść interakcji.")]
    public void OfficialHeadingPunctuation_PreservesBothSections(string text)
    {
        var sections = new ChplSectionParser().ParseSections(text);
        CollectionAssert.AreEqual(new[] { "4.3", "4.5" }, sections.Select(s => s.SectionNumber).ToArray());
        Assert.IsTrue(sections[0].Text.Contains("przeciwwskazań"));
        Assert.IsFalse(sections[0].Text.Contains("Treść interakcji"));
    }

    [TestMethod]
    public void MixedDocument_OcrsOnlyEmptyPage_AndPreservesOrder()
    {
        var path = CreatePdf();
        try
        {
            var ocr = new StubOcr("Scanned page text");
            var text = new PdfTextExtractor(ocr).ExtractText(path);
            CollectionAssert.AreEqual(new[] { 2 }, ocr.Pages);
            Assert.IsTrue(text.IndexOf("Digital page", StringComparison.Ordinal) < text.IndexOf("Scanned page text", StringComparison.Ordinal));
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void EmptyOcr_RejectsPartialDocument()
    {
        var path = CreatePdf();
        try { Assert.ThrowsException<InvalidDataException>(() => new PdfTextExtractor(new StubOcr("")).ExtractText(path)); }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void Cancellation_DoesNotStartOcr()
    {
        var path = CreatePdf();
        try
        {
            var ocr = new StubOcr("text");
            Assert.ThrowsException<OperationCanceledException>(() => new PdfTextExtractor(ocr).ExtractText(path, new CancellationToken(true)));
            Assert.AreEqual(0, ocr.Pages.Count);
        }
        finally { File.Delete(path); }
    }

    private static string CreatePdf()
    {
        var document = new PdfDocumentBuilder();
        var font = document.AddStandard14Font(Standard14Font.Helvetica);
        document.AddPage(300, 300).AddText("Digital page", 12, new PdfPoint(20, 200), font);
        document.AddPage(300, 300);
        var path = Path.Combine(Path.GetTempPath(), "medcompare-ocr-test-" + Guid.NewGuid().ToString("N") + ".pdf");
        File.WriteAllBytes(path, document.Build());
        return path;
    }

    private sealed class StubOcr(string text) : IPdfPageOcr
    {
        public List<int> Pages { get; } = [];
        public string ExtractPage(string path, int page, CancellationToken token) { Pages.Add(page); return text; }
    }
}
