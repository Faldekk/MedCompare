using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MedCompare.Application.Models;
using MedCompare.Application.Services.Contracts;
using MedCompare.ViewModels.Interaction;

namespace MedCompare.Features.PolishRegistry;

public sealed partial class PolishDrugRegistryViewModel
{
    private readonly IRegistryMedicationResolver? _medicationResolver;
    private readonly InteractionCheckerViewModel? _interactionChecker;
    private string? _searchDatasetId;
    private CancellationTokenSource? _compositionCancellation;
    private long _compositionGeneration;
    [ObservableProperty] private RegistryMedicationResolution? compositionPreview;
    [ObservableProperty] private bool isResolvingComposition;
    [ObservableProperty] private bool chemicalFormAcknowledged;
    [ObservableProperty] private string compositionMessage = MedCompare.Localization.DiagnosticText.Get("Wybierz produkt i sprawdź jego pełny skład przed dodaniem do Checkera.");
    public bool HasCompositionPreview => CompositionPreview is not null;
    public bool CanPreviewComposition => CanWork && SelectedResult is not null && _searchDatasetId is not null && _medicationResolver is not null;
    public bool RequiresChemicalFormConfirmation => CompositionPreview?.HasChemicalFormMappings == true;
    public bool CanConfirmComposition => CanWork && _interactionChecker?.CanWork == true
        && (CompositionPreview?.CanTransfer == true || (CompositionPreview?.CanConfirmChemicalForms == true && ChemicalFormAcknowledged));
    public event Action? InteractionCheckerRequested;

    partial void OnSelectedResultChanged(PolishDrugRegistryItem? value)
    {
        InvalidateComposition();
        CompositionMessage = value is null ? MedCompare.Presentation.UiLanguage.Current["Wybierz produkt do podglądu składu."] : MedCompare.Presentation.UiLanguage.Current["Wybrano inny produkt. Otwórz podgląd jego składu przed dodaniem."];
    }
    partial void OnCompositionPreviewChanged(RegistryMedicationResolution? value)
    { ChemicalFormAcknowledged = false; OnPropertyChanged(nameof(HasCompositionPreview)); OnPropertyChanged(nameof(RequiresChemicalFormConfirmation)); NotifyCompositionCommands(); }
    partial void OnChemicalFormAcknowledgedChanged(bool value) => NotifyCompositionCommands();
    partial void OnIsResolvingCompositionChanged(bool value)
    {
        OnPropertyChanged(nameof(CanWork)); OnPropertyChanged(nameof(IsWorking));
        SearchCommand.NotifyCanExecuteChanged(); ClearCommand.NotifyCanExecuteChanged(); ChooseSuggestionCommand.NotifyCanExecuteChanged();
        NotifyCompositionCommands();
    }
    private void NotifyCompositionCommands()
    {
        OnPropertyChanged(nameof(CanPreviewComposition)); OnPropertyChanged(nameof(CanConfirmComposition));
        PreviewCompositionCommand.NotifyCanExecuteChanged(); ConfirmCompositionCommand.NotifyCanExecuteChanged();
    }
    private void InvalidateComposition()
    {
        _compositionGeneration++;
        _compositionCancellation?.Cancel();
        CompositionPreview = null;
        NotifyCompositionCommands();
    }
    [RelayCommand]
    private void CancelComposition()
    { InvalidateComposition(); CompositionMessage = MedCompare.Presentation.UiLanguage.Current["Podgląd anulowany. Nie dodano żadnych substancji."]; }

    [RelayCommand(CanExecute = nameof(CanPreviewComposition))]
    private async Task PreviewCompositionAsync() => await ResolveCompositionAsync(confirm: false);

    [RelayCommand(CanExecute = nameof(CanConfirmComposition))]
    private async Task ConfirmCompositionAsync() => await ResolveCompositionAsync(confirm: true);

    private async Task ResolveCompositionAsync(bool confirm)
    {
        if (confirm ? !CanConfirmComposition : !CanPreviewComposition) return;
        var product = SelectedResult!;
        var preview = CompositionPreview;
        var formsAcknowledged = confirm && ChemicalFormAcknowledged;
        var generation = ++_compositionGeneration;
        _compositionCancellation?.Dispose();
        using var cancellation = _compositionCancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        IsResolvingComposition = true;
        CompositionMessage = confirm ? MedCompare.Presentation.UiLanguage.Current["Ponowna weryfikacja wersji katalogu przed dodaniem…"] : MedCompare.Presentation.UiLanguage.Current["Rozpoznawanie pełnego składu…"];
        try
        {
            var result = await Task.Run(() => _medicationResolver!.ResolveAsync(product.Id,
                confirm ? preview!.DatasetId : _searchDatasetId, token), token);
            token.ThrowIfCancellationRequested();
            if (generation != _compositionGeneration || SelectedResult != product) return;
            CompositionPreview = result;
            CompositionMessage = result.Message;
            if (confirm && result.CanConfirmChemicalForms && formsAcknowledged)
                result = result.ConfirmChemicalFormTransfer();
            if (!confirm || !result.CanTransfer) return;
            if (!_interactionChecker!.TryAddRegistryMedication(result))
            { CompositionMessage = _interactionChecker.StatusMessage; return; }
            InvalidateComposition();
            CompositionMessage = MedCompare.Presentation.UiLanguage.Current["Dodano potwierdzony skład do Checkera. Sprawdzenie interakcji uruchom osobno."];
            InteractionCheckerRequested?.Invoke();
        }
        catch (OperationCanceledException) { if (generation == _compositionGeneration) CompositionMessage = MedCompare.Presentation.UiLanguage.Current["Operację anulowano; niczego nie dodano."]; }
        catch (Exception)
        { if (generation == _compositionGeneration) { CompositionPreview = null; CompositionMessage = MedCompare.Presentation.UiLanguage.Current["Nie udało się odczytać składu. Spróbuj ponownie; niczego nie dodano."]; } }
        finally { _compositionCancellation = null; IsResolvingComposition = false; }
    }
}
