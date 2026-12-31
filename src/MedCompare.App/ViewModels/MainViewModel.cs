using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MedCompare.Application.Models;
using MedCompare.Application.Services.Contracts;
using MedCompare.Features.IcdLooker;
using MedCompare.Features.InteractionChecker;
using MedCompare.Features.ChPLNavigator;
using MedCompare.Features.PolishRegistry;
using MedCompare.Application.Services.Contracts.KnowledgeBase;
using System.Collections.ObjectModel;
using MedCompare.Application.Models.KnowledgeBase;
using MedCompare.ViewModels.Interaction;
using MedCompare.Features.EvidenceAssistant;
using System.Text.Json;
using Microsoft.Win32;
using System.Windows;

namespace MedCompare.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly IDatabaseStatusService _databaseStatusService;
    private readonly IDataManagementService _dataManagementService;
    private readonly IInteractionHistoryService _interactionHistoryService;
    private readonly IAuditLogService _auditLogService;
    private readonly IKnowledgeBaseStatsService _knowledgeBaseStatsService;
    private readonly IKnowledgeBaseSearchService _knowledgeBaseSearchService;
    private readonly ILocalDatabaseBackupService _databaseBackupService;
    private readonly IChplBatchImportService _chplBatchImportService;

    private string _databaseStatusText = MedCompare.Localization.DiagnosticText.Get("Nie odczytano jeszcze stanu bazy. Użyj przycisku Odśwież stan.");
    private string _emaImportSummary = MedCompare.Localization.DiagnosticText.Get("EMA import status not loaded.");
    private string _ddinterImportSummary = MedCompare.Localization.DiagnosticText.Get("DDInter import status not loaded.");
    private string _statusMessage = MedCompare.Localization.DiagnosticText.Get("Ready.");
    [ObservableProperty] private int selectedTabIndex;
    private bool _isBusy;

    private AuditLogItem? _selectedAuditLog;
    private string _selectedAuditLogDetails = MedCompare.Localization.DiagnosticText.Get("Wybierz zdarzenie, aby zobaczyć szczegóły.");

    public MainViewModel(
    InteractionCheckerViewModel interactionChecker,
    IcdLookerViewModel icdLooker,
    PolishDrugRegistryViewModel polishDrugRegistry,
    ChPLNavigatorViewModel chPLNavigator,
    IDatabaseStatusService databaseStatusService,
    IDataManagementService dataManagementService,
    IInteractionHistoryService interactionHistoryService,
    IAuditLogService auditLogService, EvidenceAssistantViewModel evidenceAssistant,
    IKnowledgeBaseStatsService knowledgeBaseStatsService,
    IKnowledgeBaseSearchService knowledgeBaseSearchService,
    ILocalDatabaseBackupService databaseBackupService,
    IChplBatchImportService chplBatchImportService,
    SettingsViewModel? settings = null)
    {
        InteractionChecker = interactionChecker;
        IcdLooker = icdLooker;
        PolishDrugRegistry = polishDrugRegistry;
        PolishDrugRegistry.InteractionCheckerRequested += () => SelectedTabIndex = 2;
        ChPLNavigator = chPLNavigator;
        EvidenceAssistant = evidenceAssistant;
        Settings = settings;

        _databaseStatusService = databaseStatusService;
        _dataManagementService = dataManagementService;
        _interactionHistoryService = interactionHistoryService;
        _auditLogService = auditLogService;
        _knowledgeBaseStatsService = knowledgeBaseStatsService;
        _knowledgeBaseSearchService = knowledgeBaseSearchService;
        _databaseBackupService = databaseBackupService;
        _chplBatchImportService = chplBatchImportService;


        LoadDatabaseStatusCommand = new AsyncRelayCommand(LoadDatabaseStatusAsync);
        CancelDatabaseStatusCommand = new RelayCommand(() => LoadDatabaseStatusCommand.Cancel());
        LoadDataManagementCommand = new AsyncRelayCommand(LoadDataManagementAsync);
        LoadHistoryCommand = new AsyncRelayCommand(LoadHistoryAsync, () => !IsLoadingHistory);
        LoadAuditLogsCommand = new AsyncRelayCommand(LoadAuditLogsAsync, () => !IsLoadingAuditLogs);
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadHistoryCommand))]
    private bool isLoadingHistory;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadAuditLogsCommand))]
    private bool isLoadingAuditLogs;

    [ObservableProperty]
    private string historyStatus = MedCompare.Localization.DiagnosticText.Get("Historia nie została jeszcze wczytana.");

    [ObservableProperty]
    private string auditLogStatus = MedCompare.Localization.DiagnosticText.Get("Dziennik nie został jeszcze wczytany.");

    [ObservableProperty]
    private int chplDocumentCount;

    [ObservableProperty]
    private int chplSectionCount;

    [ObservableProperty]
    private int knowledgeChunkCount;

    [ObservableProperty]
    private int needsReviewChunkCount;

    [ObservableProperty]
    private int reviewedChunkCount;

    [ObservableProperty]
    private string knowledgeSearchQuery = string.Empty;

    [ObservableProperty]
    private string knowledgeSearchStatus = "Gotowe.";

    public ObservableCollection<KnowledgeSearchResult> KnowledgeSearchResults { get; } = new();
    [ObservableProperty]
    private int verifiedChunkCount;
    public InteractionCheckerViewModel InteractionChecker { get; }

    public IcdLookerViewModel IcdLooker { get; }

    public ChPLNavigatorViewModel ChPLNavigator { get; }

    public PolishDrugRegistryViewModel PolishDrugRegistry { get; }

    public EvidenceAssistantViewModel EvidenceAssistant { get; }
    public SettingsViewModel? Settings { get; }

    public string DatabaseStatusText
    {
        get => _databaseStatusText;
        set => SetProperty(ref _databaseStatusText, value);
    }

    public string EmaImportSummary
    {
        get => _emaImportSummary;
        set => SetProperty(ref _emaImportSummary, value);
    }

    public string DdinterImportSummary
    {
        get => _ddinterImportSummary;
        set => SetProperty(ref _ddinterImportSummary, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (SetProperty(ref _isBusy, value))
            {
                ImportChplBatchCommand.NotifyCanExecuteChanged();
                RetryChplImportCommand.NotifyCanExecuteChanged();
                RestoreDatabaseBackupCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public AuditLogItem? SelectedAuditLog
    {
        get => _selectedAuditLog;
        set
        {
            if (SetProperty(ref _selectedAuditLog, value))
            {
                SelectedAuditLogDetails = FormatAuditLogDetails(value?.DetailsJson);
            }
        }
    }

    public string SelectedAuditLogDetails
    {
        get => _selectedAuditLogDetails;
        set => SetProperty(ref _selectedAuditLogDetails, value);
    }


    public ObservableCollection<DataSourceVersionItem> RecentDataImports { get; } = new();

    public ObservableCollection<InteractionHistoryItem> InteractionHistory { get; } = new();

    public ObservableCollection<AuditLogItem> AuditLogs { get; } = new();

    public IAsyncRelayCommand LoadDatabaseStatusCommand { get; }
    public IRelayCommand CancelDatabaseStatusCommand { get; }
    [ObservableProperty] private DatabaseStatusResult? databaseStatusDetails;

    public IAsyncRelayCommand LoadDataManagementCommand { get; }

    public IAsyncRelayCommand LoadHistoryCommand { get; }

    public IAsyncRelayCommand LoadAuditLogsCommand { get; }


    public async Task<DatabaseStatusResult> GetDatabaseStatusForStartupAsync()
    {
        return await _databaseStatusService.GetDatabaseStatusAsync();
    }

    private async Task LoadDatabaseStatusAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;
        StatusMessage = MedCompare.Localization.DiagnosticText.Get("Odczytywanie stanu bazy (bez zmian danych)…");

        try
        {
            var status = await Task.Run(() => _databaseStatusService.GetDatabaseStatusAsync(cancellationToken), cancellationToken);
            DatabaseStatusDetails = status;

            DatabaseStatusText = MedCompare.Localization.DiagnosticText.Get("DatabaseCountsSummary",
                status.DrugsCount, status.ActiveSubstancesCount, status.DrugActiveSubstancesCount, status.SubstanceInteractionsCount);

            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Stan bazy odczytany. Daty importu nie są datami publikacji źródeł.");
        }
        catch (OperationCanceledException) { StatusMessage = MedCompare.Localization.DiagnosticText.Get("Odczyt stanu bazy anulowany; poprzedni odczyt może być nieaktualny."); }
        catch (Exception ex)
        {
            DatabaseStatusText = MedCompare.Localization.DiagnosticText.Get("Stan bazy niedostępny — nie należy odczytywać tego jako pustej bazy.");
            DatabaseStatusDetails = null;
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Nie udało się odczytać stanu bazy: {0}", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadDataManagementAsync()
    {
        IsBusy = true;
        StatusMessage = MedCompare.Localization.DiagnosticText.Get("Loading data management status...");

        try
        {
            var result = await _dataManagementService.GetDataManagementStatusAsync();

            EmaImportSummary = BuildImportSummary("EMA", result.LatestEmaImport);
            DdinterImportSummary = BuildImportSummary("DDInter", result.LatestDdinterImport);

            RecentDataImports.Clear();

            foreach (var item in result.RecentImports)
            {
                RecentDataImports.Add(item);
            }

            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Data management status loaded.");
        }
        catch (Exception ex)
        {
            EmaImportSummary = MedCompare.Localization.DiagnosticText.Get("EMA import status unavailable.");
            DdinterImportSummary = MedCompare.Localization.DiagnosticText.Get("DDInter import status unavailable.");
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Data management loading failed: {0}", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task CreateDatabaseBackupAsync()
    {
        var dialog = new SaveFileDialog { Title = MedCompare.Localization.DiagnosticText.Get("Zapisz kopię bazy SQLite"), Filter = MedCompare.Localization.DiagnosticText.Get("SQLite database (*.db)|*.db"), FileName = $"medcompare-backup-{DateTime.Now:yyyyMMdd-HHmm}.db" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            IsBusy = true;
            await _databaseBackupService.CreateBackupAsync(dialog.FileName);
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Utworzono kopię bazy: {0}", dialog.FileName);
            await SafeAuditAsync("DatabaseBackupCreated", new { Path = dialog.FileName, Timestamp = DateTime.UtcNow });
        }
        catch (Exception ex) { StatusMessage = MedCompare.Localization.DiagnosticText.Get("Tworzenie kopii nie powiodło się: {0}", ex.Message); }
        finally { IsBusy = false; }
    }

    [RelayCommand(CanExecute = nameof(CanImportChpl))]
    private async Task RestoreDatabaseBackupAsync()
    {
        var dialog = new OpenFileDialog { Title = MedCompare.Localization.DiagnosticText.Get("Wybierz kopię SQLite do przywrócenia"), Filter = MedCompare.Localization.DiagnosticText.Get("SQLite database (*.db)|*.db") };
        if (dialog.ShowDialog() != true) return;
        var confirmation = MessageBox.Show(MedCompare.Localization.DiagnosticText.Get("Aktualna baza zostanie zastąpiona. Przed podmianą aplikacja utworzy automatyczną kopię bezpieczeństwa. Kontynuować?"), MedCompare.Localization.DiagnosticText.Get("Przywracanie bazy"), MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirmation != MessageBoxResult.Yes) return;
        try
        {
            IsBusy = true;
            var safetyCopy = await _databaseBackupService.RestoreAsync(dialog.FileName);
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Przywrócono bazę. Kopia sprzed przywrócenia: {0}. Uruchom aplikację ponownie.", safetyCopy);
        }
        catch (Exception ex) { StatusMessage = MedCompare.Localization.DiagnosticText.Get("Przywracanie nie powiodło się: {0}", ex.Message); }
        finally { IsBusy = false; }
    }
    [RelayCommand]
    private async Task SearchKnowledgeBaseAsync()
    {
        KnowledgeSearchResults.Clear();

        if (string.IsNullOrWhiteSpace(KnowledgeSearchQuery))
        {
            KnowledgeSearchStatus = MedCompare.Localization.DiagnosticText.Get("Wpisz zapytanie.");
            return;
        }

        var results = await _knowledgeBaseSearchService.SearchAsync(
            KnowledgeSearchQuery,
            limit: 20);

        foreach (var result in results)
        {
            KnowledgeSearchResults.Add(result);
        }

        KnowledgeSearchStatus = results.Count == 0
            ? MedCompare.Localization.DiagnosticText.Get("Nie znaleziono wyników w Knowledge Base.")
            : MedCompare.Localization.DiagnosticText.Get("Znaleziono wyników: {0}.", results.Count);
    }
    private static string BuildImportSummary(string sourceName, DataSourceVersionItem? item)
    {
        if (item is null)
        {
            return MedCompare.Localization.DiagnosticText.Get("{0}: no import record found.", sourceName);
        }

        return MedCompare.Localization.DiagnosticText.Get("DataImportSummary", sourceName,
            item.ImportStatus, item.FileName, item.RecordsImported, item.ImportedAt);
    }

    private async Task LoadHistoryAsync()
    {
        if (IsLoadingHistory) return;
        IsLoadingHistory = true;
        HistoryStatus = MedCompare.Localization.DiagnosticText.Get("Wczytywanie historii interakcji…");

        try
        {
            var items = await _interactionHistoryService.GetRecentHistoryAsync(20);

            InteractionHistory.Clear();

            foreach (var item in items)
            {
                InteractionHistory.Add(item);
            }

            HistoryStatus = InteractionHistory.Count == 0
                ? MedCompare.Localization.DiagnosticText.Get("Brak zapisanych sprawdzeń interakcji.")
                : MedCompare.Localization.DiagnosticText.Get("Wczytane sprawdzenia: {0}.", InteractionHistory.Count);
        }
        catch (Exception ex)
        {
            HistoryStatus = MedCompare.Localization.DiagnosticText.Get("Nie udało się odświeżyć historii: {0}. Poprzednia lista pozostaje bez zmian. Spróbuj ponownie.", ex.Message);
        }
        finally
        {
            IsLoadingHistory = false;
        }
    }

    private async Task LoadAuditLogsAsync()
    {
        if (IsLoadingAuditLogs) return;
        IsLoadingAuditLogs = true;
        AuditLogStatus = MedCompare.Localization.DiagnosticText.Get("Wczytywanie dziennika zdarzeń…");

        try
        {
            var previouslySelectedId = SelectedAuditLog?.Id;

            var logs = await _auditLogService.GetRecentAsync(100);

            AuditLogs.Clear();

            foreach (var log in logs)
            {
                AuditLogs.Add(log);
            }

            SelectedAuditLog =
                AuditLogs.FirstOrDefault(x => x.Id == previouslySelectedId)
                ?? AuditLogs.FirstOrDefault();

            AuditLogStatus = AuditLogs.Count == 0
                ? MedCompare.Localization.DiagnosticText.Get("Brak zapisanych zdarzeń.")
                : MedCompare.Localization.DiagnosticText.Get("Wczytane zdarzenia: {0}.", AuditLogs.Count);
        }
        catch (Exception ex)
        {
            AuditLogStatus = MedCompare.Localization.DiagnosticText.Get("Nie udało się odświeżyć dziennika: {0}. Poprzednia lista pozostaje bez zmian. Spróbuj ponownie.", ex.Message);
        }
        finally
        {
            IsLoadingAuditLogs = false;
        }
    }

    private static string FormatAuditLogDetails(string? detailsJson)
    {
        if (string.IsNullOrWhiteSpace(detailsJson))
        {
            return MedCompare.Localization.DiagnosticText.Get("Brak szczegółów.");
        }

        try
        {
            using var document = JsonDocument.Parse(detailsJson);

            return JsonSerializer.Serialize(
                document.RootElement,
                new JsonSerializerOptions
                {
                    WriteIndented = true
                });
        }
        catch
        {
            return detailsJson;
        }
    }
    [RelayCommand]
    private async Task LoadKnowledgeBaseStatsAsync()
    {
        var stats = await _knowledgeBaseStatsService.GetStatsAsync();

        ChplDocumentCount = stats.ChplDocumentCount;
        ChplSectionCount = stats.ChplSectionCount;
        KnowledgeChunkCount = stats.KnowledgeChunkCount;
        NeedsReviewChunkCount = stats.NeedsReviewChunkCount;
        ReviewedChunkCount = stats.ReviewedChunkCount;
        VerifiedChunkCount = stats.VerifiedChunkCount;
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
