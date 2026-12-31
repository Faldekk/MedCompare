using MedCompare.Application.Models.Rag;
using MedCompare.Application.Services.Contracts.Rag;
using System.Text.RegularExpressions;

namespace MedCompare.Application.Services.Implementations.Rag;

public sealed class RagAnswerValidator : IRagAnswerValidator
{
    private readonly bool _allowNeedsReview;
    public RagAnswerValidator(Microsoft.Extensions.Configuration.IConfiguration? configuration = null)
        => _allowNeedsReview = RagSourcePolicy.AllowsUnreviewed(configuration);

    public RagAnswerValidationResult Validate(RagAnswer answer, IReadOnlyList<KnowledgeChunkResult> suppliedSources)
    {
        if (answer.Findings is null) return Invalid(MedCompare.Localization.DiagnosticText.Get("Model returned invalid findings."));
        if (answer.InsufficientEvidence)
            return answer.Findings.Count == 0 ? new RagAnswerValidationResult { IsValid = true } : Invalid(MedCompare.Localization.DiagnosticText.Get("An insufficient-evidence response cannot contain findings."));
        if (answer.Findings.Count == 0) return Invalid(MedCompare.Localization.DiagnosticText.Get("Model returned no source-backed findings."));
        if (answer.Findings.Count > 4) return Invalid(MedCompare.Localization.DiagnosticText.Get("Return at most four findings, without padding the answer."));

        var allowedIds = suppliedSources.Where(source => RagSourcePolicy.IsAllowed(source.ReviewStatus, _allowNeedsReview)).Select(source => source.Id).ToHashSet();
        var usedQuotes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var finding in answer.Findings)
        {
            if (finding is null || string.IsNullOrWhiteSpace(finding.Claim) || finding.SourceIds is null || finding.SourceIds.Count == 0)
                return Invalid(MedCompare.Localization.DiagnosticText.Get("Every finding requires a claim and at least one source_id."));
            if (finding.SourceIds.Any(id => !allowedIds.Contains(id)))
                return Invalid(MedCompare.Localization.DiagnosticText.Get("Model cited a source not supplied or not allowed by the configured review policy."));
            var quote = Normalize(finding.EvidenceQuote ?? string.Empty);
            if (quote.Count(character => character == '•') > 1)
                return Invalid(MedCompare.Localization.DiagnosticText.Get("Do not merge separate bullet points into one finding. Use a quote covering only one bullet point and preserve its conditions."));
            if (!usedQuotes.Add(quote))
                return Invalid(MedCompare.Localization.DiagnosticText.Get("Duplicate evidenceQuote: combine the supported conditions into one finding. Do not add filler or repeated findings."));
            if (quote.Length < 20 || !suppliedSources.Any(source => finding.SourceIds.Contains(source.Id)
                && Normalize(source.ChunkText).Contains(quote, StringComparison.Ordinal)))
                return Invalid(MedCompare.Localization.DiagnosticText.Get("Every finding requires a verbatim evidenceQuote from a cited, supplied fragment (at least 20 characters)."));
        }

        return new RagAnswerValidationResult { IsValid = true };
    }

    private static RagAnswerValidationResult Invalid(string error) => new() { IsValid = false, Error = error };
    private static string Normalize(string text) => Regex.Replace(text, @"\s+", " ").Trim();
}
