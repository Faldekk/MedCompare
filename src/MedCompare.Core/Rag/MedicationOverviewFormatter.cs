using System.Text;
using System.Text.RegularExpressions;
using MedCompare.Application.Models.Rag;
using MedCompare.Localization;

namespace MedCompare.Application.Services.Implementations.Rag;

/// <summary>Separate source excerpts, never evidence for a drug-drug interaction.</summary>
public static class MedicationOverviewFormatter
{
    public static string Format(string substance, IReadOnlyList<KnowledgeChunkResult> sources, bool allowNeedsReview, string referencePrefix = "L")
    {
        var text = new StringBuilder(substance + "\n");
        var selected = sources.Where(s => RagSourcePolicy.IsAllowed(s.ReviewStatus, allowNeedsReview)
            && (s.ActiveSubstance ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Length == 1
            && InteractionEvidencePolicy.ContainsSubstance(s.ActiveSubstance ?? "", substance)
            && s.SectionNumber is "4.1" or "5.1").ToArray();
        var references = new List<KnowledgeChunkResult>();
        foreach (var section in new[] { "4.1", "5.1" })
        {
            var candidate = selected.Where(s => s.SectionNumber == section).OrderBy(s => s.ChunkIndex)
                .Select(s => (Source:s, Excerpt:CompleteExcerpt(s.ChunkText, section))).FirstOrDefault(s => s.Excerpt is not null);
            var source = candidate.Source;
            var excerpt = candidate.Excerpt;
            if (excerpt is null) continue;
            references.Add(source);
            text.AppendLine(DiagnosticText.Get(section == "4.1" ? "OverviewIndications" : "OverviewAction") + " „" + excerpt + $"” [{referencePrefix}{references.Count}]");
        }
        if (references.Count == 0) text.AppendLine(DiagnosticText.Get("OverviewMissing"));
        else
        {
            text.AppendLine(DiagnosticText.Get("OverviewSources"));
            for (var i = 0; i < references.Count; i++)
            {
                var s = references[i];
                text.AppendLine($"[{referencePrefix}{i + 1}] {s.ProductName ?? s.SourceTitle} — ChPL {s.SectionNumber}; {s.ReviewStatus}");
                if (Uri.TryCreate(s.SourceUrl, UriKind.Absolute, out var url) && url.Scheme is "https" or "http") text.AppendLine(url.AbsoluteUri);
            }
        }
        return text.ToString().Trim();
    }

    private static string? CompleteExcerpt(string text, string section)
    {
        // Match inside a chunk, but require a complete start and terminal punctuation.
        // A lowercase continuation or an unterminated chunk tail is never a summary.
        return Regex.Matches(text.Trim(), @"(?:^|(?<=[.!?])\s+)(?<sentence>\p{Lu}[^.!?]*(?:\d\.\d[^.!?]*)*[.!?])")
            .Select(m => m.Groups["sentence"].Value.Trim())
            .FirstOrDefault(s => s.Length is >= 15 and <= 420
                && !Regex.IsMatch(s, @"wytyczn|należy uwzględnić|należy zapoznać", RegexOptions.IgnoreCase)
                && (section != "5.1" || Regex.IsMatch(s, @"\b(?:hamuj\p{L}*|antagonist\p{L}*|blokuj\p{L}*|inhibit\p{L}*|agonist\p{L}*|wiąże|wiążą|nasila|działa)\b|\breceptor\p{L}*|\bkanał\p{L}*|\bpodjednost\p{L}*|\bsyntez\p{L}*", RegexOptions.IgnoreCase)));
    }
}
