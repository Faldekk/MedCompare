namespace MedCompare.Application.Models;

public enum RegistryMedicationStatus
{
    Resolved, PartiallyResolved, Unresolved, MissingComposition, InvalidComposition, ProductNotFound, DatasetMismatch,
    ChemicalFormConfirmationRequired
}

public sealed record RegistryProductDetails(long ProductId, string? RegistryId, string ProductName,
    string? Strength, string? PharmaceuticalForm, string Source, string? SourceVersion);

public sealed record RegistryAliasEvidence(long AliasId, long LocalSubstanceId, string Alias, string? Source);

public sealed record RegistryComponentResolution(string SourceName, MedicationSubstanceSelection Substance,
    IReadOnlyList<SubstanceIdentity> Candidates, string Message, IReadOnlyList<RegistryAliasEvidence> AliasEvidence)
{
    public RegistryChemicalFormEvidence? ChemicalForm { get; init; }
    public bool HasChemicalForm => ChemicalForm is not null;
}

public sealed record RegistryChemicalFormEvidence(string FormUnII, string FormName, string? Formula,
    string ParentUnII, string ParentName, string SourceUrl, string SourceSha256);

public sealed record RegistryMedicationResolution(string DatasetId, RegistryMedicationStatus Status,
    RegistryProductDetails? Product, string? RawComposition, MedicationSelection? Selection,
    IReadOnlyList<RegistryComponentResolution> Components, string Message)
{
    public bool ChemicalFormsConfirmed { get; init; }
    public bool HasChemicalFormMappings => Components.Any(component => component.ChemicalForm is not null);
    public bool CanConfirmChemicalForms => Status == RegistryMedicationStatus.ChemicalFormConfirmationRequired
        && HasChemicalFormMappings && Selection is { HasOnlyResolvedSubstances: true }
        && Selection.Substances.Count == Components.Count;
    public bool CanTransfer => Status == RegistryMedicationStatus.Resolved
        && Selection is { HasOnlyResolvedSubstances: true }
        && Selection.Substances.Count == Components.Count
        && (!HasChemicalFormMappings || ChemicalFormsConfirmed);

    public RegistryMedicationResolution ConfirmChemicalFormTransfer()
        => CanConfirmChemicalForms ? this with { Status = RegistryMedicationStatus.Resolved, ChemicalFormsConfirmed = true }
        : throw new InvalidOperationException(MedCompare.Localization.DiagnosticText.Get("Complete form-aware preview required before explicit confirmation."));
}
