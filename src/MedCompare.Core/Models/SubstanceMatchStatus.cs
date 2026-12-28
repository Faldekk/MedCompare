namespace MedCompare.Application.Models;

/// <summary>In-memory lookup diagnostics; not a clinical classification.</summary>
public enum SubstanceMatchStatus
{
    Unspecified,
    Matched,
    NotFound,
    AmbiguousName,
    ConflictingUpstreamIds,
    MissingUpstreamId,
    InvalidUpstreamId
}
