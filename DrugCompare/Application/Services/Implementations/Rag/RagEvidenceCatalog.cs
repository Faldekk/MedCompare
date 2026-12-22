using System.Text.RegularExpressions;
using DrugCompare.Application.Models.Rag;

namespace DrugCompare.Application.Services.Implementations.Rag;

// The model selects immutable evidence IDs; only application code supplies quotations.
internal static class RagEvidenceCatalog
{
    internal sealed record Entry(int EvidenceId, long SourceId, string Text, string EvidenceBasis);

    public static IReadOnlyList<Entry> Build(IReadOnlyList<KnowledgeChunkResult> sources)
    {
        var entries = new List<Entry>();
        var seenTexts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in sources)
        {
            var characters = 0;
            foreach (var part in Regex.Split(source.ChunkText, @"(?<=[.!?])\s+(?=[\p{Lu}•])|[\r\n]+|(?=•)|(?<!\d)\s+(?=[-–]\s+\p{L})"))
            {
                var text = part.Trim();
                // Chunk boundaries can cut a sentence in half. Do not expose a dangling
                // prefix/suffix as complete evidence merely because the quote is verbatim.
                var start = text.TrimStart('•', '-', '–', ' ');
                var bullet = text.StartsWith('-') || text.StartsWith('•') || text.StartsWith('–');
                if (start.Length == 0 || (!char.IsUpper(start[0]) && !bullet) || !".!?;".Contains(text.LastOrDefault())) continue;
                var basis = source.RequiredInteractionSubstances.Count > 0 ? InteractionEvidencePolicy.EvidenceBasis(source, text) : "";
                if (basis is null) continue;
                // Do not truncate a sentence/condition to force it into the quote budget.
                if (text.Length is < 20 or > 400) continue;
                var normalized = Regex.Replace(text, @"\s+", " ");
                if (seenTexts.Contains(normalized)) continue;
                if (characters + text.Length > 900) continue;
                if (entries.Count(e => e.SourceId == source.Id) >= 8) break;
                seenTexts.Add(normalized);
                entries.Add(new Entry(entries.Count + 1, source.Id, text, basis));
                characters += text.Length;
            }
        }
        return entries;
    }

    public static bool Bind(RagAnswer answer, IReadOnlyList<Entry> entries)
    {
        if (answer.Findings is null) return false;
        foreach (var finding in answer.Findings)
        {
            if (finding is null) return false;
            var evidence = entries.FirstOrDefault(e => e.EvidenceId == finding.EvidenceId);
            if (evidence is null || finding.SourceIds is null || finding.SourceIds.Count != 1
                || finding.SourceIds[0] != evidence.SourceId) return false;
            finding.EvidenceQuote = evidence.Text;
            finding.EvidenceBasis = evidence.EvidenceBasis;
        }
        return true;
    }
}
