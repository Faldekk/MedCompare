using System.Text;
using MedCompare.Application.Models.Rag;

namespace MedCompare.Application.Services.Implementations.Rag;

/// <summary>Presentation only: citations never add evidence or generate a new clinical narrative.</summary>
public static class RagAnswerFormatter
{
    public static string Format(RagAnswer answer, IReadOnlyList<KnowledgeChunkResult> sources)
    {
        var content = FormatContent(answer, sources);
        return answer.AnalyzedSubstances.Count < 2 ? content
            : MedCompare.Localization.DiagnosticText.Get("AnalyzedInteractionSet", string.Join(" + ", answer.AnalyzedSubstances))
                + "\n\n" + content;
    }

    private static string FormatContent(RagAnswer answer, IReadOnlyList<KnowledgeChunkResult> sources)
    {
        if (answer.ContextSources.Count > 0 && !string.IsNullOrWhiteSpace(answer.ModelLimitationSummary))
            return MedCompare.Localization.DiagnosticText.Get("Ollama — analiza braków źródeł, nie rozstrzygnięcie kliniczne:\n\n")
                + answer.ModelLimitationSummary
                + MedCompare.Localization.DiagnosticText.Get("\n\nDokumenty kontekstowe (nie cytowania potwierdzające parę):\n")
                + string.Join("\n", answer.ContextSources.Select(source => MedCompare.Localization.DiagnosticText.Get(
                    "{0}, sekcja {1}, status {2}, ID {3}", source.ProductName, source.SectionNumber, source.ReviewStatus, source.Id)));
        if (answer.InsufficientEvidence || answer.Findings.Count == 0)
            return answer.ModelWasCalled ? answer.Summary : MedCompare.Localization.DiagnosticText.TranslateExisting(answer.Summary);
        var displayedFindings = answer.Findings.Take(2).ToArray();
        var sourceById = sources.DistinctBy(s => s.Id).ToDictionary(s => s.Id);
        var ids = displayedFindings.SelectMany(f => f.SourceIds).Distinct().ToArray();
        if (ids.Any(id => !sourceById.ContainsKey(id)))
            throw new InvalidOperationException(MedCompare.Localization.DiagnosticText.Get("Nie można wyświetlić odpowiedzi z nieznanym źródłem."));
        if (displayedFindings.Any(f => f.SourceIds.Count == 0 || string.IsNullOrWhiteSpace(f.EvidenceQuote)))
            throw new InvalidOperationException(MedCompare.Localization.DiagnosticText.Get("Podsumowanie wymaga cytatu i źródła dla każdego wniosku."));
        var numbers = ids.Select((id, i) => (id, number: i + 1)).ToDictionary(x => x.id, x => x.number);
        string References(RagFinding finding) => string.Join(" ", finding.SourceIds.Distinct().Select(id => $"[{numbers[id]}]"));
        var text = new StringBuilder(MedCompare.Localization.DiagnosticText.Get("Podsumowanie — najważniejsze fragmenty wybrane przez model:\n\n"));
        // Keep complete, bound quotations (max 400 characters in RagEvidenceCatalog).
        // Cutting conditions or trusting unchecked paraphrases would weaken evidence validation.
        foreach (var finding in displayedFindings)
            text.AppendLine($"{finding.EvidenceQuote.Trim()} {References(finding)}").AppendLine();
        text.AppendLine(MedCompare.Localization.DiagnosticText.Get("Źródła cytowane:")).AppendLine();
        foreach (var id in ids)
        {
            var source = sourceById[id];
            var title = string.IsNullOrWhiteSpace(source.ProductName) ? source.SourceTitle : source.ProductName;
            text.AppendLine(MedCompare.Localization.DiagnosticText.Get("[{0}] {1} — ChPL, sekcja {2}", numbers[id], title, source.SectionNumber ?? MedCompare.Localization.DiagnosticText.Get("niepodana")));
            text.AppendLine(MedCompare.Localization.DiagnosticText.Get("Status weryfikacji: {0}", source.ReviewStatus));
            foreach (var quote in displayedFindings.Where(f => f.SourceIds.Contains(id)).Select(f => f.EvidenceQuote).Distinct())
                text.AppendLine($"„{quote.Trim()}”");
            if (Uri.TryCreate(source.SourceUrl, UriKind.Absolute, out var url) && url.Scheme is "https" or "http")
                text.AppendLine(url.AbsoluteUri);
            text.AppendLine();
        }
        text.AppendLine(MedCompare.Localization.DiagnosticText.Get("Ograniczenia: wybrane fragmenty, nie pełny przegląd ChPL. Podsumowanie jest ekstrakcyjne; nie stanowi samodzielnej oceny bezpieczeństwa."));
        if (!string.IsNullOrWhiteSpace(answer.EvidenceContextNote)) text.AppendLine(MedCompare.Localization.DiagnosticText.TranslateExisting(answer.EvidenceContextNote));
        return text.ToString().Trim();
    }
}
