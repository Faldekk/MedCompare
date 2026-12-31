namespace MedCompare.Application.Models;

public sealed class DatabaseStatusResult
{
    public string DatabasePath { get; set; } = "";
    public string DataDirectory { get; set; } = "";
    public long DatabaseBytes { get; set; }
    public string ManifestStatus { get; set; } = MedCompare.Localization.DiagnosticText.Get("Nie sprawdzono manifestu pochodzenia.");
    public List<DatabaseTableStatus> Tables { get; set; } = [];
    public long DrugsCount { get; set; }

    public long ActiveSubstancesCount { get; set; }

    public long DrugActiveSubstancesCount { get; set; }

    public long SubstanceInteractionsCount { get; set; }
}

public sealed class DatabaseTableStatus
{
    public string Table { get; set; } = "";
    public long? Rows { get; set; }
    public string CountText => Rows?.ToString("N0") ?? MedCompare.Localization.DiagnosticText.Get("Brak tabeli");
    public string Sources { get; set; } = MedCompare.Localization.DiagnosticText.Get("Brak zapisanej etykiety");
    public string Versions { get; set; } = MedCompare.Localization.DiagnosticText.Get("Nie zapisano");
    public string ImportRange { get; set; } = MedCompare.Localization.DiagnosticText.Get("Nie zapisano");
    public string ProvenanceStatus => MedCompare.Localization.DiagnosticText.Get("Niepotwierdzony łańcuch upstream");
}
