using System.IO;
using System.Text;
using UglyToad.PdfPig;

namespace MedCompare.Features.ChPLNavigator.Services;

public sealed class PdfTextExtractor
{
    private readonly IPdfPageOcr _ocr;

    public PdfTextExtractor() : this(new LocalTesseractOcr()) { }
    public PdfTextExtractor(IPdfPageOcr ocr) => _ocr = ocr;

    public string ExtractText(string filePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("PDF path is empty.", nameof(filePath));
        }

        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException("PDF file was not found.", filePath);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var builder = new StringBuilder();

        using var document = PdfDocument.Open(filePath);

        foreach (var page in document.GetPages())
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Keep the digital text untouched. OCR is a fallback, not another retriever.
            // Page.Text flattens line breaks and prevents section-header recognition.
            var text = string.Join("\n", page.GetWords()
                .GroupBy(word => Math.Round(word.Letters[0].StartBaseLine.Y / 3))
                .OrderByDescending(line => line.Key)
                .Select(line => string.Join(" ", line.OrderBy(word => word.BoundingBox.Left).Select(word => word.Text))));
            if (string.IsNullOrWhiteSpace(text) || (text.Count(char.IsLetterOrDigit) < 40 && page.NumberOfImages > 0))
                text = _ocr.ExtractPage(filePath, page.Number, cancellationToken);
            if (string.IsNullOrWhiteSpace(text))
                throw new InvalidDataException($"OCR returned no text for PDF page {page.Number}. Import stopped; no partial document was accepted.");
            builder.AppendLine(text);
            builder.AppendLine();
        }

        cancellationToken.ThrowIfCancellationRequested();
        return builder.ToString();
    }
}
