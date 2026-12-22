namespace DrugCompare.Application.Services.Implementations.Rag;

// Small, explicit reference catalogue. ATC membership is not a contraindication or severity.
public static class MedicationClassCatalog
{
    public sealed record Membership(string Substance, string AtcCode, string ClassId, string ClassLabel, string Scope, string ReferenceUrl);
    public static IReadOnlyList<Membership> Entries { get; } = Array.AsReadOnly(new[]
    {
        new Membership("Ibuprofen", "M01AE01", "M01A", "NLPZ", "stosowanie ogólnoustrojowe", "https://atcddd.fhi.no/atc_ddd_index/?code=M01AE01"),
        new Membership("Diclofenac", "M01AB05", "M01A", "NLPZ", "stosowanie ogólnoustrojowe", "https://atcddd.fhi.no/atc_ddd_index/?code=M01AB05"),
        new Membership("Ketorolac", "M01AB15", "M01A", "NLPZ", "stosowanie ogólnoustrojowe", "https://atcddd.fhi.no/atc_ddd_index/?code=M01AB15")
    });

    public static IReadOnlyList<Membership> SharedClass(IReadOnlyList<string> substances)
    {
        if (substances.Count != 2 || substances.Distinct(StringComparer.OrdinalIgnoreCase).Count() != 2) return [];
        var matches = substances.Select(name => Entries.FirstOrDefault(e => e.Substance.Equals(name, StringComparison.OrdinalIgnoreCase))).ToArray();
        return matches.All(e => e is not null) && matches[0]!.ClassId == matches[1]!.ClassId
            ? matches.Select(e => e!).ToArray() : [];
    }
}
