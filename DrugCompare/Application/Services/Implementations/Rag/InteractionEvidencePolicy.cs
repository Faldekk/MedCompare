using System.Text.RegularExpressions;

namespace DrugCompare.Application.Services.Implementations.Rag;

internal static class InteractionEvidencePolicy
{
    // Lexical aliases only: never infer chemical classes, contraindications or severity.
    private static readonly Dictionary<string, string[]> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ibuprofen"] = ["ibuprofen"],
        ["ketorolac"] = ["ketorolac", "ketorolak"],
        ["diclofenac"] = ["diclofenac", "diklofenak", "diklofenac"],
        ["amlodipine"] = ["amlodipine", "amlodypin"],
        ["clarithromycin"] = ["clarithromycin", "klarytromycyn"]
    };

    public static IReadOnlyList<string> SearchAliases(string term)
        => Aliases.TryGetValue(term, out var aliases) ? aliases : [];

    public static bool CoversPair(string text, IReadOnlyList<string> substances)
        => substances.Count >= 2 && substances.All(name =>
            (Aliases.TryGetValue(name, out var aliases) ? aliases : new[] { name })
            .Any(alias => Regex.IsMatch(text, @"(?<!\p{L})" + Regex.Escape(alias) + @"\p{L}{0,4}(?!\p{L})",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)));
}
