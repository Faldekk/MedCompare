using MedCompare.Application.Models.Rag;
using System.Text.RegularExpressions;

namespace MedCompare.Application.Services.Implementations.Rag;

public static class QueryIntentClassifier
{
    public static QueryIntent Classify(string query)
    {
        var text = query.ToLowerInvariant();
        if (Contains(text, "interakc", "interacje", "łączyć", "poląc", "polącz", "razem z", "interact", "combine", "combining", "combination", "taken with", "take together")) return QueryIntent.Interaction;
        if (Contains(text, "przeciwwskaz", "nie stosować", "zakaz", "contraindic", "do not take", "should not take")) return QueryIntent.Contraindication;
        if (Contains(text, "ciąż", "ciaz", "karmien", "laktac", "płodno", "plodno", "pregnan", "breastfeed", "lactation", "fertility")) return QueryIntent.PregnancyLactation;
        if (Contains(text, "działani", "dzialani", "skutki uboczne", "niepożądan", "niepozadan", "adverse", "side effect")) return QueryIntent.AdverseReaction;
        // "Przedawkowanie" contains "dawk": recognise overdose before the general dose stem.
        if (Contains(text, "przedawk", "overdose")) return QueryIntent.Overdose;
        if (Contains(text, "dawk", "dawkowan", "stosować", "dosage", "dose", "dosing", "how much", "how many")
            || Regex.IsMatch(text, @"\bile\b", RegexOptions.CultureInvariant)) return QueryIntent.Posology;
        if (Contains(text, "nerk", "nerek", "renal", "kidney")) return QueryIntent.RenalImpairment;
        if (Contains(text, "wątrob", "watrob", "hepatic", "liver")) return QueryIntent.HepaticImpairment;
        if (Contains(text, "farmakokin", "metabolizm", "eliminac", "pharmacokinet", "metabolism", "elimination")) return QueryIntent.Pharmacokinetics;
        if (Contains(text, "substancj", "laktoz", "barwnik", "alerg", "składnik", "skladnik", "excipient", "lactose", "ingredient", "colourant", "colorant")) return QueryIntent.Excipient;
        if (Contains(text, "ostrzeż", "ostrzez", "uwaga", "warning", "precaution")) return QueryIntent.Warning;
        return QueryIntent.Unknown;
    }

    public static IReadOnlyList<string> PreferredSections(QueryIntent intent) => intent switch
    {
        QueryIntent.Interaction => ["4.5", "4.4", "4.3", "5.2", "4.8"],
        QueryIntent.Contraindication => ["4.3", "4.4", "4.5", "4.8"],
        QueryIntent.Warning => ["4.4", "4.3", "4.5", "4.8"],
        QueryIntent.PregnancyLactation => ["4.6", "4.3", "4.4"],
        QueryIntent.AdverseReaction => ["4.8", "4.4", "4.9"],
        QueryIntent.Posology or QueryIntent.RenalImpairment or QueryIntent.HepaticImpairment => ["4.2", "4.4", "5.2"],
        QueryIntent.Excipient => ["6.1", "4.3", "4.4"],
        QueryIntent.Overdose => ["4.9", "4.4", "5.2"],
        QueryIntent.Pharmacokinetics => ["5.2", "4.2", "4.4"],
        _ => []
    };

    private static bool Contains(string text, params string[] terms) =>
        terms.Any(term => text.Contains(term, StringComparison.Ordinal));
}
