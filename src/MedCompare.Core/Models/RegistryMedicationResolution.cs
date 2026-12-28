namespace MedCompare.Application.Models;

public enum RegistryMedicationStatus
{
    Resolved, PartiallyResolved, Unresolved, MissingComposition, InvalidComposition, ProductNotFound, DatasetMismatch
}

public sealed record RegistryProductDetails(long ProductId, string? RegistryId, string ProductName,
    string? Strength, string? PharmaceuticalForm, string Source, string? SourceVersion);

public sealed record RegistryAliasEvidence(long AliasId, long LocalSubstanceId, string Alias, string? Source);

public sealed record RegistryComponentResolution(string SourceName, MedicationSubstanceSelection Substance,
    IReadOnlyList<SubstanceIdentity> Candidates, string Message, IReadOnlyList<RegistryAliasEvidence> AliasEvidence);

public sealed record RegistryMedicationResolution(string DatasetId, RegistryMedicationStatus Status,
    RegistryProductDetails? Product, string? RawComposition, MedicationSelection? Selection,
    IReadOnlyList<RegistryComponentResolution> Components, string Message)
{
    public bool CanTransfer => Status == RegistryMedicationStatus.Resolved
        && Selection is { HasOnlyResolvedSubstances: true }
        && Selection.Substances.Count == Components.Count;
}
