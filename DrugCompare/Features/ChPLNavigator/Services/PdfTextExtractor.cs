using System.IO;
using System.Text;
using UglyToad.PdfPig;

namespace DrugCompare.Features.ChPLNavigator.Services;

public sealed class PdfTextExtractor
{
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
            builder.AppendLine(page.Text);
            builder.AppendLine();
        }

        cancellationToken.ThrowIfCancellationRequested();
        return builder.ToString();
    }
}
