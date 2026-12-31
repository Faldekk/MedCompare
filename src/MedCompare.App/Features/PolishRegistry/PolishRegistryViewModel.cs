using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MedCompare.Application.Models;
using MedCompare.Application.Services.Contracts;
using MedCompare.Features.ChPLNavigator;
using System.Collections.ObjectModel;
using MedCompare.Presentation;

namespace MedCompare.Features.PolishRegistry;

public sealed partial class PolishDrugRegistryViewModel : ObservableObject
{
    private readonly IPolishDrugRegistryService _polishDrugRegistryService;
    private readonly ChPLNavigatorViewModel _chplNavigator;
    private readonly WebDocumentLauncher _documentLauncher;

    [ObservableProperty]
    private string searchText = string.Empty;

    public ObservableCollection<string> SearchSuggestions { get; } = [];
    [ObservableProperty] private string suggestionStatus = MedCompare.Localization.DiagnosticText.Get("Wpisz co najmniej 2 znaki — podpowiedzi pochodzą z RPL.");
    private CancellationTokenSource? _suggestionCancellation;
    private bool _choosingSuggestion;

    // Track completion through stale-result handling, not only service completion.
    internal Task SuggestionsRefreshTask { get; private set; } = Task.CompletedTask;
    partial void OnSearchTextChanged(string value) => SuggestionsRefreshTask = RefreshSuggestionsAsync(value);

    private async Task RefreshSuggestionsAsync(string value)
    {
        _suggestionCancellation?.Cancel();
        _suggestionCancellation?.Dispose();
        var cancellation = _suggestionCancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        SearchSuggestions.Clear();
        if (_choosingSuggestion || IsBusy || value.Trim().Length < 2) return;
        try
        {
            await Task.Delay(250, token);
            var items = await _polishDrugRegistryService.SearchAsync(value.Trim(), limit: 8);
            token.ThrowIfCancellationRequested();
            if (value != SearchText || IsBusy) return;
            var names = items.SelectMany(item => new[] { item.ProductName, item.ActiveSubstanceText })
                .Where(name => !string.IsNullOrWhiteSpace(name) && name.Contains(value.Trim(), StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(8);
            foreach (var name in names) SearchSuggestions.Add(name!);
            SuggestionStatus = SearchSuggestions.Count == 0 ? MedCompare.Localization.DiagnosticText.Get("Brak podpowiedzi RPL. Spróbuj innego fragmentu nazwy.") : MedCompare.Localization.DiagnosticText.Get("Wybierz produkt lub substancję z RPL, aby wyszukać.");
        }
        catch (OperationCanceledException) { }
        catch (Exception) { if (!token.IsCancellationRequested) SuggestionStatus = MedCompare.Localization.DiagnosticText.Get("Nie udało się pobrać podpowiedzi RPL. Możesz wyszukać ręcznie."); }
    }

    [RelayCommand(CanExecute = nameof(CanWork))]
    private async Task ChooseSuggestionAsync(string name)
    {
        _choosingSuggestion = true;
        try { SearchText = name; }
        finally { _choosingSuggestion = false; }
        SearchSuggestions.Clear();
        await SearchAsync(name);
    }

    [ObservableProperty]
    private PolishDrugRegistryItem? selectedResult;

    [ObservableProperty]
    private string statusMessage = MedCompare.Presentation.UiLanguage.Current["Gotowe."];

    [ObservableProperty]
    private bool isBusy;
    public bool CanWork => !IsBusy && !IsResolvingComposition;
    public bool IsWorking => IsBusy || IsResolvingComposition;
    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(CanWork));
        OnPropertyChanged(nameof(IsWorking));
        SearchCommand.NotifyCanExecuteChanged();
        ClearCommand.NotifyCanExecuteChanged();
        ChooseSuggestionCommand.NotifyCanExecuteChanged();
        NotifyCompositionCommands();
    }

    public ObservableCollection<PolishDrugRegistryItem> Results { get; } = new();
    
    private void OpenUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Brak dostępnego linku.");

            return;
        }

        try
        {
            _documentLauncher.Open(url);
        }
        catch (Exception ex)
        {
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Nie udało się otworzyć linku: {0}", ex.Message);
        }
    }

    public PolishDrugRegistryViewModel(
        IPolishDrugRegistryService polishDrugRegistryService,
        ChPLNavigatorViewModel chplNavigator,
        WebDocumentLauncher? documentLauncher = null,
        IRegistryMedicationResolver? medicationResolver = null,
        MedCompare.ViewModels.Interaction.InteractionCheckerViewModel? interactionChecker = null)
    {
        _polishDrugRegistryService = polishDrugRegistryService;
        _chplNavigator = chplNavigator;
        _documentLauncher = documentLauncher ?? new WebDocumentLauncher();
        _medicationResolver = medicationResolver;
        _interactionChecker = interactionChecker;
        if (_interactionChecker is not null)
            _interactionChecker.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(_interactionChecker.IsBusy)) NotifyCompositionCommands(); };
    }
    [RelayCommand]
    private void OpenChpl()
    {
        OpenUrl(SelectedResult?.ChplUrl);
    }

    [RelayCommand]
    private void OpenLeaflet()
    {
        OpenUrl(SelectedResult?.LeafletUrl);
    }

    [RelayCommand(CanExecute = nameof(CanWork))]
    private async Task SearchAsync()
    {
        await SearchAsync(SearchText);
    }

    [RelayCommand]
    private void SendToChplNavigator()
    {
        if (SelectedResult is null)
        {
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Najpierw wybierz produkt z wyników.");
            return;
        }

        _chplNavigator.SetProductContext(SelectedResult);
        StatusMessage = MedCompare.Localization.DiagnosticText.Get("Produkt przekazano do ChPL Navigator. Otwórz moduł ChPL Navigator i wybierz plik PDF.");
    }

    public async Task SearchAsync(string query)
    {
        if (!CanWork) return;
        try
        {
            IsBusy = true;
            _suggestionCancellation?.Cancel();
            SearchSuggestions.Clear();
            SearchText = query;
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Wyszukiwanie w Polskim Rejestrze Produktów Leczniczych...");

            Results.Clear();
            SelectedResult = null;
            _searchDatasetId = null;
            var before = _medicationResolver is null ? null : await Task.Run(() => _medicationResolver.GetDatasetIdAsync());
            var items = await _polishDrugRegistryService.SearchAsync(query, limit: 100);
            var after = _medicationResolver is null ? null : await Task.Run(() => _medicationResolver.GetDatasetIdAsync());
            if (before != after) { StatusMessage = MedCompare.Localization.DiagnosticText.Get("Katalog zmienił się podczas wyszukiwania. Wyszukaj produkt ponownie."); return; }
            _searchDatasetId = after;

            foreach (var item in items)
            {
                Results.Add(item);
            }

            SelectedResult = Results.FirstOrDefault();

            StatusMessage = Results.Count == 0 ? MedCompare.Localization.DiagnosticText.Get("Nie znaleziono produktów. Zmień nazwę lub użyj jej fragmentu.") : MedCompare.Localization.DiagnosticText.Get("Znaleziono {0} produktów.", Results.Count);
        }
        catch (Exception ex)
        {
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Błąd wyszukiwania w rejestrze: {0}", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanWork))]
    private void Clear()
    {
        if (!CanWork) return;
        SearchText = string.Empty;
        Results.Clear();
        SelectedResult = null;
        StatusMessage = MedCompare.Presentation.UiLanguage.Current["Wyczyszczono."];
    }
}
