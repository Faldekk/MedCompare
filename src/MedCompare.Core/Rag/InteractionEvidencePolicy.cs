using System.Text.RegularExpressions;
using MedCompare.Application.Models.Rag;

namespace MedCompare.Application.Services.Implementations.Rag;

internal static class InteractionEvidencePolicy
{
    // Lexical aliases only: never infer chemical classes, contraindications or severity.
    private static readonly Dictionary<string, string[]> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ibuprofen"] = ["ibuprofen"],
        ["ketorolac"] = ["ketorolac", "ketorolak"],
        ["diclofenac"] = ["diclofenac", "diklofenak", "diklofenac"],
        ["amlodipine"] = ["amlodipine", "amlodipin", "amlodypin"],
        ["clarithromycin"] = ["clarithromycin", "klarytromycyn"],
        // Lexical PL/EN identity only: Dz.U. 2005 nr 72 poz. 642, annex item 203.
        // This does not equate any salt/formulation with the parent substance.
        ["warfarin"] = ["warfarin", "warfaryn"]
    };

    public static IReadOnlyList<string> SearchAliases(string term)
        => Aliases.TryGetValue(term, out var aliases) ? aliases : [];

    public static bool CoversPair(string text, IReadOnlyList<string> substances)
        => substances.Count >= 2 && substances.All(name =>
            (Aliases.TryGetValue(name, out var aliases) ? aliases : new[] { name })
            .Any(alias => Regex.IsMatch(text, @"(?<!\p{L})" + Regex.Escape(alias) + @"\p{L}{0,4}(?!\p{L})",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)));

    public static string? EvidenceBasis(KnowledgeChunkResult source, string text)
    {
        var substances = source.RequiredInteractionSubstances;
        if (CoversPair(text, substances)) return "";
        var group = MedicationClassCatalog.SharedClass(substances);
        if (group.Count == 0 || source.SectionNumber != "4.5") return null;
        // The curated M01A references cover systemic medicines. Do not silently apply a
        // topical/ophthalmic caveat to a systemic pair (or remove that caveat from its quote).
        if (Regex.IsMatch(text + " " + source.ProductName, @"miejscow|\bżel\b|\bgel\b|maść|kropl|oczn", RegexOptions.IgnoreCase)) return null;
        // The ChPL must belong to one member of the requested pair, not to an arbitrary third drug.
        var context = (source.ActiveSubstance ?? "") + " " + (source.ProductName ?? "");
        if (!substances.Any(name => ContainsSubstance(context, name))) return null;
        // Match a coadministration target, not analogies such as "podobnie jak innych NLPZ"
        // or statements about NSAIDs and aspirin/warfarin/diuretics.
        const string nsaid = @"(?:NLPZ|niesteroidow\p{L}*\s+lek\p{L}*\s+przeciwzapal\p{L}*)";
        var directOther = Regex.IsMatch(text,
            @"(?:\bz\s+innymi\s+|\bi\s+innych\s+)(?:lekami\s+(?:z\s+grupy\s+)?)?" + nsaid,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var listItem = Regex.IsMatch(text, @"^[-•–]\s*innymi\s+(?:lekami\s+z\s+grupy\s+)?" + nsaid + @"\s*:",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!listItem && (!directOther || !Regex.IsMatch(text, @"jednoczesn|równoczesn|stosowani|podawani|unika", RegexOptions.IgnoreCase))) return null;
        return MedCompare.Localization.DiagnosticText.Get("AtcClassEvidenceBasis",
            string.Join(" + ", group.Select(e => $"{e.Substance} ({e.AtcCode})")));
    }

    internal static bool ContainsSubstance(string text, string name)
        => (Aliases.TryGetValue(name, out var aliases) ? aliases : new[] { name }).Any(alias =>
            Regex.IsMatch(text, @"(?<!\p{L})" + Regex.Escape(alias) + @"\p{L}{0,6}(?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
}
