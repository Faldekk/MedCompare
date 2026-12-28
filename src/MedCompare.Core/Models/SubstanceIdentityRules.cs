namespace MedCompare.Application.Models;

public sealed record SubstanceIdentity(long LocalId, string Name, string? UpstreamId, string? Source = null);

/// <summary>Exact local identity rules, not chemical inference or clinical verification.</summary>
public static class SubstanceIdentityRules
{
    public static string Normalize(string? value) => string.Join(" ", (value ?? "").ToLowerInvariant()
        .Replace('_', ' ').Replace('-', ' ').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static SubstanceMatchStatus Classify(IReadOnlyList<SubstanceIdentity> candidates, string expectedName)
    {
        if (candidates.Count == 0) return SubstanceMatchStatus.NotFound;
        if (candidates.Count == 1) return SubstanceMatchStatus.Matched;
        if (candidates.Any(candidate => string.IsNullOrWhiteSpace(candidate.UpstreamId))) return SubstanceMatchStatus.MissingUpstreamId;
        if (candidates.Any(candidate => !System.Text.RegularExpressions.Regex.IsMatch(candidate.UpstreamId!.Trim(),
            @"^DDInter[0-9]+$", System.Text.RegularExpressions.RegexOptions.CultureInvariant))) return SubstanceMatchStatus.InvalidUpstreamId;
        if (candidates.Select(candidate => candidate.UpstreamId!.Trim()).Distinct(StringComparer.Ordinal).Count() > 1)
            return SubstanceMatchStatus.ConflictingUpstreamIds;
        if (candidates.Any(candidate => Normalize(candidate.Name) != Normalize(expectedName))) return SubstanceMatchStatus.AmbiguousName;
        return SubstanceMatchStatus.Matched;
    }
}
