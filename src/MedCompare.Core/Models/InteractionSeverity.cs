namespace MedCompare.Application.Models;

/// <summary>
/// Shared presentation/selection rank, not a clinical risk score or safety decision.
/// Unknown, missing and unrecognised values rank below recognised labels.
/// The original source label is never rewritten by this policy.
/// </summary>
public static class InteractionSeverity
{
    public static int GetRank(string? severity) => severity?.Trim().ToLowerInvariant() switch
    {
        "contraindicated" or "x" => 5,
        "major" or "d" => 4,
        "moderate" or "c" => 3,
        "minor" or "b" => 2,
        "a" => 1,
        _ => 0
    };
}
