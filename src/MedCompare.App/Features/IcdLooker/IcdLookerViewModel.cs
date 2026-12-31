using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MedCompare.Application.Models;
using MedCompare.Application.Services.Contracts;
using MedCompare.Presentation;

namespace MedCompare.Features.IcdLooker;

public sealed partial class IcdLookerViewModel : ObservableObject
{
    private readonly IIcdCodeService _icdCodeService;
    private long _languageGeneration;
    public string[] Languages { get; } = ["pl","en"];
    [ObservableProperty] private string selectedLanguage = "pl";
    public string EditionNotice => SelectedLanguage=="pl" ? MedCompare.Localization.DiagnosticText.Get("ICD-11 2026-01 · PL PRERELEASE — tłumaczenie przed publikacją; nie traktuj jako zatwierdzonej wersji PL.") : MedCompare.Localization.DiagnosticText.Get("ICD-11 MMS 2026-01 · English (WHO). English tabulation does not include full definitions.");
    partial void OnSelectedLanguageChanged(string value)
    {
        if(value is not ("pl" or "en")){SelectedLanguage="pl";return;}
        _languageGeneration++;Results.Clear();SelectedResult=null;OnPropertyChanged(nameof(EditionNotice));_ = LoadCategoriesAsync();
    }

    [ObservableProperty]
    private string searchText = string.Empty;

    [ObservableProperty]
    private string? selectedCategory;

    [ObservableProperty]
    private IcdCodeItem? selectedResult;

    [ObservableProperty]
    private string statusMessage = MedCompare.Presentation.UiLanguage.Current["Gotowe."];

    [ObservableProperty]
    private bool isBusy;
    [ObservableProperty]
    private bool isLoadingCategories;
    public bool CanWork => !IsWorking;
    public bool IsWorking => IsBusy || IsLoadingCategories;
    partial void OnIsBusyChanged(bool value) => UpdateCommands();
    partial void OnIsLoadingCategoriesChanged(bool value) => UpdateCommands();
    private void UpdateCommands()
    {
        OnPropertyChanged(nameof(CanWork));
        OnPropertyChanged(nameof(IsWorking));
        SearchCommand.NotifyCanExecuteChanged();
        ClearCommand.NotifyCanExecuteChanged();
    }

    public ObservableCollection<IcdCodeItem> Results { get; } = new();

    public ObservableCollection<string> Categories { get; } = new();

    public IcdLookerViewModel(IIcdCodeService icdCodeService)
    {
        _icdCodeService = icdCodeService;
        selectedLanguage=UiLanguage.Current.Language;
        StatusMessage=UiLanguage.Current["Gotowe."];
        _ = LoadCategoriesAsync();
    }

    [RelayCommand(CanExecute = nameof(CanWork))]
    private async Task SearchAsync()
    {
        if (!CanWork) return;
        try
        {
            IsBusy = true;
            var generation=_languageGeneration;var language=SelectedLanguage;
            StatusMessage = UiLanguage.Current["Wyszukiwanie kodów ICD..."];

            Results.Clear();
            SelectedResult = null;

            var chapterFilter =
                string.IsNullOrWhiteSpace(SelectedCategory) ||
                SelectedCategory.Equals("All", StringComparison.OrdinalIgnoreCase)
                    ? null
                    : SelectedCategory;

            var items = await _icdCodeService.SearchLocalizedAsync(
                SearchText,
                chapterFilter,
                language,
                limit: 100);
            if(generation!=_languageGeneration)return;

            foreach (var item in items)
            {
                Results.Add(item);
            }

            SelectedResult = Results.FirstOrDefault();

            StatusMessage = Results.Count == 0 ? UiLanguage.Current["Nie znaleziono kodów. Zmień zapytanie lub dział."] : string.Format(UiLanguage.Current["FoundCodes"],Results.Count);
        }
        catch (Exception ex)
        {
            StatusMessage = UiLanguage.Current["SearchFailed"]+" "+ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task LoadCategoriesAsync()
    {
        var generation=_languageGeneration;var language=SelectedLanguage;
        try
        {
            IsLoadingCategories = true;
            StatusMessage = UiLanguage.Current["Ładowanie działów ICD..."];
            Categories.Clear();
            Categories.Add("All");

            var categories = await _icdCodeService.GetLocalizedCategoriesAsync(language);
            if(generation!=_languageGeneration)return;

            foreach (var category in categories)
            {
                if (!string.IsNullOrWhiteSpace(category))
                {
                    Categories.Add(category);
                }
            }

            SelectedCategory = "All";
            StatusMessage = UiLanguage.Current["Gotowe."];
        }
        catch (Exception ex)
        {
            StatusMessage = UiLanguage.Current["ChaptersFailed"]+" "+ex.Message;
        }
        finally { IsLoadingCategories = false; }
    }

    [RelayCommand(CanExecute = nameof(CanWork))]
    private void Clear()
    {
        if (!CanWork) return;
        SearchText = string.Empty;
        SelectedCategory = "All";
        Results.Clear();
        SelectedResult = null;
        StatusMessage = UiLanguage.Current["Wyczyszczono."];
    }
}
