namespace MedCompare.Application.Models;

/// <summary>One explicitly resolved component, not a parsed free-text composition.</summary>
public sealed record MedicationSubstanceSelection(
    long? LocalSubstanceId, string Name, string? UpstreamId, SubstanceMatchStatus MatchStatus)
{
    public bool IsResolved => LocalSubstanceId is > 0 && MatchStatus == SubstanceMatchStatus.Matched;
}

/// <summary>
/// Snapshot of a selected RPL product. ProductId belongs to the RPL table, not
/// the separate drugs table. DatasetId must come from a catalog identity provider;
/// this DTO neither derives identity from a path nor resolves names itself.
/// </summary>
public sealed class MedicationSelection
{
    public string DatasetId { get; }
    public long ProductId { get; }
    public string ProductName { get; }
    public string? RegistryId { get; }
    public IReadOnlyList<MedicationSubstanceSelection> Substances { get; }

    public MedicationSelection(string datasetId, long productId, string productName,
        IEnumerable<MedicationSubstanceSelection> substances, string? registryId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(datasetId);
        ArgumentException.ThrowIfNullOrWhiteSpace(productName);
        ArgumentNullException.ThrowIfNull(substances);
        if (productId <= 0) throw new ArgumentOutOfRangeException(nameof(productId));
        var snapshot = substances.ToArray();
        if (snapshot.Any(item => item is null || string.IsNullOrWhiteSpace(item.Name)))
            throw new ArgumentException(MedCompare.Localization.DiagnosticText.Get("Each component must have a source name."), nameof(substances));
        DatasetId = datasetId;
        ProductId = productId;
        ProductName = productName;
        RegistryId = registryId;
        Substances = Array.AsReadOnly(snapshot);
    }

    // This local gate cannot verify that an external source supplied every
    // component. The product resolver must establish completeness before handoff.
    public bool HasOnlyResolvedSubstances => Substances.Count > 0 && Substances.All(item => item.IsResolved);

    public bool BelongsToDataset(string? datasetId) => string.Equals(DatasetId, datasetId, StringComparison.Ordinal);
}
