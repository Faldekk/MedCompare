using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MedCompare.Application.Models;
using MedCompare.Application.Services.Contracts;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.IO;

namespace MedCompare.ViewModels.Interaction;

public sealed class InteractionCheckerViewModel : ObservableObject
{
    private readonly IDrugLookupService _drugLookupService;
    private readonly ISubstanceLookupService _substanceLookupService;
    private readonly IInteractionCheckerService _interactionCheckerService;
    private readonly IAuditLogService _auditLogService;
    private readonly IInteractionHistoryService _interactionHistoryService;

    private string _drugNameInput = string.Empty;
    private string _manualSubstanceInput = string.Empty;
    private string _resultSummaryMessage = MedCompare.Localization.DiagnosticText.Get("Nie wykonano jeszcze sprawdzenia interakcji.");
    private string _statusMessage = MedCompare.Presentation.UiLanguage.Current["Gotowe."];
    private string _substanceMatchMessage = string.Empty;
    private bool _isBusy;

    private ActiveSubstanceItem? _selectedDetectedSubstance;
    private ActiveSubstanceItem? _selectedAcceptedSubstance;
    private InteractionResult? _selectedInteraction;

    public InteractionCheckerViewModel(
        IDrugLookupService drugLookupService,
        ISubstanceLookupService substanceLookupService,
        IInteractionCheckerService interactionCheckerService,
        IAuditLogService auditLogService,
        IInteractionHistoryService interactionHistoryService)
    {
        _drugLookupService = drugLookupService;
        _substanceLookupService = substanceLookupService;
        _interactionCheckerService = interactionCheckerService;
        _auditLogService = auditLogService;
        _interactionHistoryService = interactionHistoryService;

        FindDrugCommand = new AsyncRelayCommand(FindDrugAsync, () => CanWork);
        AcceptDetectedSubstanceCommand = new RelayCommand(AcceptDetectedSubstance, () => CanWork);
        AcceptAllDetectedSubstancesCommand = new RelayCommand(AcceptAllDetectedSubstances, () => CanWork);
        AddManualSubstanceCommand = new AsyncRelayCommand(AddManualSubstanceAsync, () => CanWork);
        RemoveAcceptedSubstanceCommand = new RelayCommand(RemoveAcceptedSubstance, () => CanWork);
        ClearCaseCommand = new RelayCommand(ClearCase, () => CanWork);
        CheckInteractionsCommand = new AsyncRelayCommand(CheckInteractionsAsync, () => CanWork);
        ExportCurrentReportCommand = new AsyncRelayCommand(ExportCurrentReportAsync, () => CanWork);
        AcceptedSubstances.CollectionChanged += (_, _) => InvalidateResults();
    }

    public string DrugNameInput
    {
        get => _drugNameInput;
        set => SetProperty(ref _drugNameInput, value);
    }

    public string ManualSubstanceInput
    {
        get => _manualSubstanceInput;
        set { if (SetProperty(ref _manualSubstanceInput, value)) SubstanceMatchMessage = string.Empty; }
    }

    public string SubstanceMatchMessage
    {
        get => _substanceMatchMessage;
        private set => SetProperty(ref _substanceMatchMessage, value);
    }

    public string ResultSummaryMessage
    {
        get => _resultSummaryMessage;
        set => SetProperty(ref _resultSummaryMessage, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!SetProperty(ref _isBusy, value)) return;
            OnPropertyChanged(nameof(CanWork));
            OnPropertyChanged(nameof(IsWorking));
            FindDrugCommand.NotifyCanExecuteChanged();
            AcceptDetectedSubstanceCommand.NotifyCanExecuteChanged();
            AcceptAllDetectedSubstancesCommand.NotifyCanExecuteChanged();
            AddManualSubstanceCommand.NotifyCanExecuteChanged();
            RemoveAcceptedSubstanceCommand.NotifyCanExecuteChanged();
            ClearCaseCommand.NotifyCanExecuteChanged();
            CheckInteractionsCommand.NotifyCanExecuteChanged();
            ExportCurrentReportCommand.NotifyCanExecuteChanged();
        }
    }

    public bool CanWork => !IsBusy;
    public bool IsWorking => IsBusy;

    private void InvalidateResults()
    {
        InteractionResults.Clear();
        SelectedInteraction = null;
        ResultSummaryMessage = MedCompare.Localization.DiagnosticText.Get("Zmieniono listę substancji. Sprawdź interakcje ponownie.");
    }

    public ActiveSubstanceItem? SelectedDetectedSubstance
    {
        get => _selectedDetectedSubstance;
        set => SetProperty(ref _selectedDetectedSubstance, value);
    }

    public ActiveSubstanceItem? SelectedAcceptedSubstance
    {
        get => _selectedAcceptedSubstance;
        set => SetProperty(ref _selectedAcceptedSubstance, value);
    }

    public InteractionResult? SelectedInteraction
    {
        get => _selectedInteraction;
        set => SetProperty(ref _selectedInteraction, value);
    }

    public ObservableCollection<ActiveSubstanceItem> DetectedSubstances { get; } = new();
    public ObservableCollection<ActiveSubstanceItem> AcceptedSubstances { get; } = new();
    public ObservableCollection<InteractionResult> InteractionResults { get; } = new();
    public ObservableCollection<RegistryMedicationResolution> RegistryMedications { get; } = new();

    internal bool TryAddRegistryMedication(RegistryMedicationResolution resolution)
    {
        if (!CanWork) { StatusMessage = MedCompare.Localization.DiagnosticText.Get("Checker jest zajęty. Spróbuj ponownie po zakończeniu operacji."); return false; }
        if (!resolution.CanTransfer || resolution.Selection is null)
        { StatusMessage = MedCompare.Localization.DiagnosticText.Get("Nie dodano niepełnego lub niejednoznacznego składu."); return false; }
        var selection = resolution.Selection;
        if (RegistryMedications.Any(item => item.DatasetId != resolution.DatasetId))
        { StatusMessage = MedCompare.Localization.DiagnosticText.Get("Zmieniono katalog. Wyczyść przypadek i wybierz produkty ponownie."); return false; }
        if (RegistryMedications.Any(item => item.Selection?.ProductId == selection.ProductId))
        { StatusMessage = MedCompare.Localization.DiagnosticText.Get("Ten produkt jest już dodany. Nie powielono składu."); return false; }
        foreach (var substance in selection.Substances)
        {
            if (AcceptedSubstances.Any(item => item.DatabaseId == substance.LocalSubstanceId)) continue;
            AcceptedSubstances.Add(new ActiveSubstanceItem { DatabaseId = substance.LocalSubstanceId, Name = substance.Name,
                NormalizedName = SubstanceIdentityRules.Normalize(substance.Name), DDInterId = substance.UpstreamId,
                Source = $"RPL: {selection.ProductName}", MatchStatus = substance.MatchStatus });
        }
        RegistryMedications.Add(resolution);
        InvalidateResults();
        StatusMessage = MedCompare.Localization.DiagnosticText.Get("Dodano skład: {0}. Sprawdź interakcje osobnym przyciskiem.", selection.ProductName);
        return true;
    }

    public IAsyncRelayCommand FindDrugCommand { get; }
    public IRelayCommand AcceptDetectedSubstanceCommand { get; }
    public IRelayCommand AcceptAllDetectedSubstancesCommand { get; }
    public IAsyncRelayCommand AddManualSubstanceCommand { get; }
    public IRelayCommand RemoveAcceptedSubstanceCommand { get; }
    public IRelayCommand ClearCaseCommand { get; }
    public IAsyncRelayCommand CheckInteractionsCommand { get; }
    public IAsyncRelayCommand ExportCurrentReportCommand { get; }

    private async Task FindDrugAsync()
    {
        if (!CanWork) return;
        DetectedSubstances.Clear();
        SelectedDetectedSubstance = null;

        if (string.IsNullOrWhiteSpace(DrugNameInput))
        {
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Wpisz nazwę leku.");
            return;
        }

        var searchedDrugName = DrugNameInput.Trim();

        IsBusy = true;
        StatusMessage = MedCompare.Localization.DiagnosticText.Get("Wyszukiwanie w lokalnym słowniku leków…");

        try
        {
            var result = await _drugLookupService.FindDrugAsync(searchedDrugName);

            if (result is null || result.ActiveSubstances.Count == 0)
            {
                StatusMessage = MedCompare.Localization.DiagnosticText.Get("Nie znaleziono leku w lokalnym słowniku. Dodaj substancję czynną ręcznie.");

                await SafeAuditAsync("DrugSearched", new
                {
                    DrugName = searchedDrugName,
                    Found = false,
                    DetectedSubstanceCount = 0,
                    Timestamp = DateTime.Now
                });

                return;
            }

            foreach (var substance in result.ActiveSubstances)
            {
                DetectedSubstances.Add(substance);
            }

            StatusMessage =
                MedCompare.Localization.DiagnosticText.Get("Lek: {0}. Znalezione substancje czynne: {1}.", result.DrugName, result.ActiveSubstances.Count);

            await SafeAuditAsync("DrugSearched", new
            {
                DrugName = searchedDrugName,
                Found = true,
                ResultDrugName = result.DrugName,
                DetectedSubstanceCount = result.ActiveSubstances.Count,
                DetectedSubstances = result.ActiveSubstances.Select(x => new
                {
                    x.Name,
                    x.DatabaseId,
                    x.DDInterId,
                    x.Source
                }).ToList(),
                Timestamp = DateTime.Now
            });
        }
        catch (Exception ex)
        {
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Błąd wyszukiwania leku: {0}. Spróbuj ponownie.", ex.Message);

            await SafeAuditAsync("DrugSearchFailed", new
            {
                DrugName = searchedDrugName,
                Error = ex.Message,
                Timestamp = DateTime.Now
            });
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task AddManualSubstanceAsync()
    {
        if (!CanWork) return;
        if (string.IsNullOrWhiteSpace(ManualSubstanceInput))
        {
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Wpisz nazwę substancji czynnej.");
            return;
        }

        IsBusy = true;
        StatusMessage = MedCompare.Localization.DiagnosticText.Get("Wyszukiwanie substancji czynnej…");
        SubstanceMatchMessage = string.Empty;

        try
        {
            var substance = await _substanceLookupService.FindActiveSubstanceAsync(ManualSubstanceInput);

            if (substance is null)
            {
                StatusMessage = MedCompare.Localization.DiagnosticText.Get("Nie znaleziono substancji czynnej. Sprawdź nazwę.");
                return;
            }

            if (RejectUnresolvedMatch(substance)) return;
            AddAcceptedSubstance(substance);
            ManualSubstanceInput = string.Empty;
        }
        catch (Exception ex)
        {
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Błąd dodawania substancji: {0}. Spróbuj ponownie.", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void AcceptDetectedSubstance()
    {
        if (!CanWork) return;
        if (SelectedDetectedSubstance is null)
        {
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Najpierw wybierz wykrytą substancję czynną.");
            return;
        }

        var substance = SelectedDetectedSubstance;

        if (RejectUnresolvedMatch(substance)) return;
        AddAcceptedSubstance(substance);

        DetectedSubstances.Remove(substance);
        SelectedDetectedSubstance = null;
    }

    private void AcceptAllDetectedSubstances()
    {
        if (!CanWork) return;
        if (DetectedSubstances.Count == 0)
        {
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Brak wykrytych substancji do dodania.");
            return;
        }

        var items = DetectedSubstances.ToList();
        var unresolved = items.FirstOrDefault(item => item.RequiresDisambiguation);
        if (unresolved is not null && RejectUnresolvedMatch(unresolved)) return;

        foreach (var substance in items)
        {
            AddAcceptedSubstance(substance);
        }

        DetectedSubstances.Clear();

        StatusMessage = MedCompare.Localization.DiagnosticText.Get("Substancje do sprawdzenia: {0}.", AcceptedSubstances.Count);
    }

    private void AddAcceptedSubstance(ActiveSubstanceItem substance)
    {
        if (RejectUnresolvedMatch(substance)) return;
        SubstanceMatchMessage = string.Empty;
        var alreadyExists = AcceptedSubstances.Any(x =>
            substance.DatabaseId.HasValue && x.DatabaseId == substance.DatabaseId
            || string.Equals(x.NormalizedName, substance.NormalizedName, StringComparison.OrdinalIgnoreCase));

        if (alreadyExists)
        {
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Substancja jest już na liście: {0}.", substance.Name);

            _ = SafeAuditAsync("SubstanceAcceptSkipped", new
            {
                substance.Name,
                substance.DatabaseId,
                substance.DDInterId,
                substance.Source,
                Reason = "Duplicate",
                Timestamp = DateTime.Now
            });

            return;
        }

        AcceptedSubstances.Add(new ActiveSubstanceItem
        {
            DatabaseId = substance.DatabaseId,
            Name = substance.Name,
            NormalizedName = substance.NormalizedName,
            DDInterId = substance.DDInterId,
            Source = substance.Source,
            MatchStatus = substance.MatchStatus
        });

        _ = SafeAuditAsync("SubstanceAccepted", new
        {
            substance.Name,
            substance.DatabaseId,
            substance.DDInterId,
            substance.Source,
            Timestamp = DateTime.Now
        });

        StatusMessage = MedCompare.Localization.DiagnosticText.Get("Dodano: {0}.", substance.Name);
    }

    private void RemoveAcceptedSubstance()
    {
        if (!CanWork) return;
        if (SelectedAcceptedSubstance is null)
        {
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Wybierz substancję do usunięcia.");
            return;
        }

        AcceptedSubstances.Remove(SelectedAcceptedSubstance);
        SelectedAcceptedSubstance = null;

        StatusMessage = MedCompare.Localization.DiagnosticText.Get("Usunięto substancję czynną.");
    }

    private async Task CheckInteractionsAsync()
    {
        if (!CanWork) return;
        InteractionResults.Clear();
        SelectedInteraction = null;

        var unresolved = AcceptedSubstances.FirstOrDefault(item => item.RequiresDisambiguation);
        if (unresolved is not null && RejectUnresolvedMatch(unresolved)) return;

        if (AcceptedSubstances.Count < 2)
        {
            ResultSummaryMessage = MedCompare.Localization.DiagnosticText.Get("Do sprawdzenia interakcji wymagane są co najmniej dwie substancje czynne.");
            StatusMessage = ResultSummaryMessage;
            return;
        }

        IsBusy = true;
        StatusMessage = MedCompare.Localization.DiagnosticText.Get("Sprawdzanie interakcji substancji…");
        ResultSummaryMessage = MedCompare.Localization.DiagnosticText.Get("Sprawdzanie interakcji…");

        try
        {
            // Keep the checked case independent from later edits to the UI models.
            var accepted = AcceptedSubstances.Select(substance => new ActiveSubstanceItem
            {
                DatabaseId = substance.DatabaseId,
                Name = substance.Name,
                NormalizedName = substance.NormalizedName,
                DDInterId = substance.DDInterId,
                Source = substance.Source,
                MatchStatus = substance.MatchStatus
            }).ToList();

            var interactions = await _interactionCheckerService.CheckInteractionsAsync(accepted);

            foreach (var interaction in interactions)
            {
                InteractionResults.Add(interaction);
            }

            SelectedInteraction = InteractionResults.FirstOrDefault();

            if (InteractionResults.Count == 0)
            {
                ResultSummaryMessage =
                    MedCompare.Localization.DiagnosticText.Get("Nie znaleziono znanej interakcji w lokalnej bazie. Brak danych nie oznacza, że połączenie jest bezpieczne.");
            }
            else
            {
                var highestSeverity = InteractionResults
                    .OrderByDescending(x => InteractionSeverity.GetRank(x.Severity))
                    .First()
                    .Severity;

                ResultSummaryMessage =
                    MedCompare.Localization.DiagnosticText.Get("Znalezione interakcje: {0}. Najwyższe ryzyko: {1}.", InteractionResults.Count, highestSeverity);
            }

            StatusMessage = ResultSummaryMessage;

            // A persistence failure must not turn a successful check into a failed check.
            try
            {
                StatusMessage = MedCompare.Localization.DiagnosticText.Get("Zapisywanie sprawdzenia w historii…");
                await _interactionHistoryService.SaveInteractionCheckAsync(accepted, interactions);
                StatusMessage = MedCompare.Localization.DiagnosticText.Get("HistorySavedSummary", ResultSummaryMessage);
            }
            catch (Exception historyError)
            {
                StatusMessage = MedCompare.Localization.DiagnosticText.Get("HistoryFailedSummary", ResultSummaryMessage);
                await SafeAuditAsync("InteractionHistorySaveFailed", new
                {
                    Error = historyError.Message,
                    Timestamp = DateTime.Now
                });
            }

            await SafeAuditAsync("InteractionChecked", new
            {
                AcceptedSubstances = accepted.Select(x => new
                {
                    x.Name,
                    x.DatabaseId,
                    x.DDInterId
                }).ToList(),
                InteractionCount = InteractionResults.Count,
                HighestSeverity = InteractionResults.Count == 0
                    ? "None"
                    : InteractionResults
                        .OrderByDescending(x => InteractionSeverity.GetRank(x.Severity))
                        .First()
                        .Severity,
                Timestamp = DateTime.Now
            });
        }
        catch (Exception ex)
        {
            InteractionResults.Clear();
            SelectedInteraction = null;
            ResultSummaryMessage = MedCompare.Localization.DiagnosticText.Get("Nie udało się sprawdzić interakcji. Wyniki nie są dostępne.");
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Błąd sprawdzania interakcji: {0}. Spróbuj ponownie.", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ClearCase()
    {
        if (!CanWork) return;
        DrugNameInput = string.Empty;
        ManualSubstanceInput = string.Empty;
        SubstanceMatchMessage = string.Empty;

        DetectedSubstances.Clear();
        AcceptedSubstances.Clear();
        RegistryMedications.Clear();
        InteractionResults.Clear();

        SelectedDetectedSubstance = null;
        SelectedAcceptedSubstance = null;
        SelectedInteraction = null;

        ResultSummaryMessage = MedCompare.Localization.DiagnosticText.Get("Nie wykonano jeszcze sprawdzenia interakcji.");
        StatusMessage = MedCompare.Presentation.UiLanguage.Current["Przypadek wyczyszczony."];
    }

    private async Task ExportCurrentReportAsync()
    {
        if (!CanWork) return;
        if (AcceptedSubstances.Count == 0)
        {
            StatusMessage = MedCompare.Presentation.UiLanguage.Current["Brak substancji do wyeksportowania."];
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = MedCompare.Localization.DiagnosticText.Get("Eksport raportu interakcji"),
            Filter = MedCompare.Localization.DiagnosticText.Get("Plik tekstowy (*.txt)|*.txt|Wszystkie pliki (*.*)|*.*"),
            FileName = $"medcompare-report-{DateTime.Now:yyyyMMdd-HHmm}.txt"
        };

        IsBusy = true;
        try
        {
            if (dialog.ShowDialog() != true) return;
            var report = BuildCurrentReport();

            StatusMessage = MedCompare.Presentation.UiLanguage.Current["Zapisywanie raportu…"];
            await File.WriteAllTextAsync(dialog.FileName, report);

            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Zapisano raport: {0}", dialog.FileName);

            await SafeAuditAsync("ReportExported", new
            {
                FilePath = dialog.FileName,
                SubstanceCount = AcceptedSubstances.Count,
                InteractionCount = InteractionResults.Count,
                HighestSeverity = InteractionResults.Count == 0
                    ? "None"
                    : InteractionResults
                        .OrderByDescending(x => InteractionSeverity.GetRank(x.Severity))
                        .First()
                        .Severity,
                Timestamp = DateTime.Now
            });
        }
        catch (Exception ex)
        {
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Błąd eksportu raportu: {0}", ex.Message);

            await SafeAuditAsync("ReportExportFailed", new
            {
                FilePath = dialog.FileName,
                Error = ex.Message,
                Timestamp = DateTime.Now
            });
        }
        finally
        {
            IsBusy = false;
        }
    }

    private string BuildCurrentReport()
    {
        var highestSeverity = InteractionResults.Count == 0
            ? "None"
            : InteractionResults
                .OrderByDescending(x => InteractionSeverity.GetRank(x.Severity))
                .First()
                .Severity;

        var report = new StringWriter();

        report.WriteLine(MedCompare.Localization.DiagnosticText.Get("MedCompare Interaction Report"));
        report.WriteLine("=============================");
        report.WriteLine();
        report.WriteLine(MedCompare.Localization.DiagnosticText.Get("Generated at: {0:yyyy-MM-dd HH:mm:ss}", DateTime.Now));
        report.WriteLine(MedCompare.Localization.DiagnosticText.Get("Highest severity: {0}", highestSeverity));
        report.WriteLine();

        report.WriteLine(MedCompare.Localization.DiagnosticText.Get("Accepted active substances:"));
        report.WriteLine("---------------------------");

        foreach (var substance in AcceptedSubstances)
        {
            report.WriteLine($"- {substance.Name}");
            report.WriteLine(MedCompare.Localization.DiagnosticText.Get("  Database ID: {0}", substance.DatabaseId));
            report.WriteLine(MedCompare.Localization.DiagnosticText.Get("  DDInter ID: {0}", substance.DDInterId));
            report.WriteLine(MedCompare.Localization.DiagnosticText.Get("  Source: {0}", substance.Source));
        }

        report.WriteLine();

        report.WriteLine(MedCompare.Localization.DiagnosticText.Get("Detected interactions:"));
        report.WriteLine("----------------------");

        if (InteractionResults.Count == 0)
        {
            report.WriteLine(ResultSummaryMessage);
            report.WriteLine(MedCompare.Localization.DiagnosticText.Get("Missing interaction data does not mean that the combination is safe."));
        }
        else
        {
            foreach (var interaction in InteractionResults)
            {
                report.WriteLine($"- {interaction.SubstanceA} + {interaction.SubstanceB}");
                report.WriteLine(MedCompare.Localization.DiagnosticText.Get("  Severity: {0}", interaction.Severity));
                report.WriteLine(MedCompare.Localization.DiagnosticText.Get("  Message: {0}", interaction.Message));
                report.WriteLine(MedCompare.Localization.DiagnosticText.Get("  Source: {0}", interaction.Source));
                report.WriteLine();
            }
        }

        report.WriteLine();
        report.WriteLine(MedCompare.Localization.DiagnosticText.Get("Medical disclaimer:"));
        report.WriteLine("-------------------");
        report.WriteLine(MedCompare.Localization.DiagnosticText.Get("This application is an educational clinical decision-support prototype."));
        report.WriteLine(MedCompare.Localization.DiagnosticText.Get("It does not replace physician or pharmacist judgment."));
        report.WriteLine(MedCompare.Localization.DiagnosticText.Get("Missing interaction data does not mean that a combination is safe."));
        report.WriteLine(MedCompare.Localization.DiagnosticText.Get("Every result must be clinically verified by qualified medical personnel."));

        return report.ToString();
    }

    private bool RejectUnresolvedMatch(ActiveSubstanceItem substance)
    {
        if (!substance.RequiresDisambiguation) return false;
        var reason = substance.MatchStatus switch
        {
            SubstanceMatchStatus.ConflictingUpstreamIds => MedCompare.Localization.DiagnosticText.Get("rekordy o tej nazwie mają różne identyfikatory DDInter"),
            SubstanceMatchStatus.MissingUpstreamId => MedCompare.Localization.DiagnosticText.Get("wśród rekordów o tej nazwie brakuje identyfikatora DDInter potrzebnego do potwierdzenia tożsamości"),
            SubstanceMatchStatus.InvalidUpstreamId => MedCompare.Localization.DiagnosticText.Get("identyfikator DDInter wśród rekordów o tej nazwie ma nieprawidłowy format"),
            _ => MedCompare.Localization.DiagnosticText.Get("ten sam klucz wyszukiwania wskazuje różne nazwy substancji")
        };
        SubstanceMatchMessage = MedCompare.Localization.DiagnosticText.Get("AmbiguousSubstanceSummary", substance.Name, reason);
        InteractionResults.Clear();
        SelectedInteraction = null;
        ResultSummaryMessage = SubstanceMatchMessage;
        StatusMessage = SubstanceMatchMessage;
        return true;
    }

    private async Task SafeAuditAsync(string eventType, object details)
    {
        try
        {
            await _auditLogService.WriteAsync(eventType, details);
        }
        catch
        {
            // Audit log is non-critical in the current version.
        }
    }
}
