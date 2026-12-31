using System.Collections.ObjectModel;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MedCompare.Application.Services.Contracts.KnowledgeBase;
using MedCompare.Application.Models;
using MedCompare.Features.ChPLNavigator.Models;
using MedCompare.Features.ChPLNavigator.Services;
using Microsoft.Win32;

namespace MedCompare.Features.ChPLNavigator;

public sealed partial class ChPLNavigatorViewModel : ObservableObject
{
    private readonly PdfTextExtractor _pdfTextExtractor = new();
    private readonly ChplSectionParser _sectionParser = new();
    private readonly ChplRuleTagger _tagger = new();
    private readonly ChplJsonExporter _jsonExporter = new();
    private readonly ChplCsvExporter _csvExporter = new();

    private readonly IKnowledgeBaseIngestionService _knowledgeBaseIngestionService;
    private readonly ChplPdfDownloader _chplPdfDownloader;

    private ChplDocument? _currentDocument;
    private string? _currentFileHash;

    public ChPLNavigatorViewModel(
        IKnowledgeBaseIngestionService knowledgeBaseIngestionService,
        ChplPdfDownloader chplPdfDownloader)
    {
        _knowledgeBaseIngestionService = knowledgeBaseIngestionService;
        _chplPdfDownloader = chplPdfDownloader;
    }

    [ObservableProperty]
    private string? selectedPdfPath;

    [ObservableProperty]
    private string rawText = string.Empty;

    [ObservableProperty]
    private ChplSection? selectedSection;

    [ObservableProperty]
    private string statusMessage = MedCompare.Presentation.UiLanguage.Current["Gotowe."];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanWork))]
    [NotifyCanExecuteChangedFor(nameof(DownloadAndImportChplCommand))]
    [NotifyCanExecuteChangedFor(nameof(SelectPdfCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExtractAndParseCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveToKnowledgeBaseCommand))]
    [NotifyCanExecuteChangedFor(nameof(ClearCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportJsonCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportCsvCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelOperationCommand))]
    private bool isBusy;

    [ObservableProperty]
    private ChplProductContext? selectedProductContext;

    public ObservableCollection<ChplSection> Sections { get; } = new();

    public void SetProductContext(PolishDrugRegistryItem product)
    {
        if (IsBusy) return;
        SelectedProductContext = new ChplProductContext
        {
            RplProductId = product.Id,
            ProductName = product.ProductName,
            ActiveSubstanceText = product.ActiveSubstanceText,
            Strength = product.Strength,
            PharmaceuticalForm = product.PharmaceuticalForm,
            ChplUrl = product.ChplUrl
        };

        StatusMessage = string.IsNullOrWhiteSpace(product.ChplUrl)
            ? MedCompare.Localization.DiagnosticText.Get("Wybrano produkt RPL: {0}. Wybierz lokalny plik ChPL PDF.", product.ProductName)
            : MedCompare.Localization.DiagnosticText.Get("Wybrano produkt RPL: {0}. Możesz pobrać ChPL z linku lub wybrać lokalny PDF.", product.ProductName);
    }

    [RelayCommand(CanExecute = nameof(CanWork))]
    private async Task DownloadAndImportChplAsync()
    {
        if (IsBusy) return;
        var context = SelectedProductContext;
        if (context is null || string.IsNullOrWhiteSpace(context.ChplUrl))
        { StatusMessage = MedCompare.Presentation.UiLanguage.Current["Wybierz produkt z linkiem ChPL lub otwórz lokalny PDF."]; return; }
        await RunOperationAsync(async token =>
        {
            StatusMessage = MedCompare.Presentation.UiLanguage.Current["Pobieranie ChPL PDF…"];
            var pdf = await _chplPdfDownloader.DownloadAsync(context.ChplUrl, context.RplProductId, token);
            SelectedPdfPath = pdf.LocalFilePath;
            await ExtractCoreAsync(token);
            if (_currentDocument?.Sections.Count > 0) await SaveCoreAsync(token);
        });
    }

    [RelayCommand]
    private void OpenRawTextWindow()
    {
        if (IsBusy) return;
        if (string.IsNullOrWhiteSpace(RawText))
        {
            StatusMessage = MedCompare.Presentation.UiLanguage.Current["Brak surowego tekstu do pokazania."];
            return;
        }

        var window = new RawChplTextWindow(RawText)
        {
            Owner = System.Windows.Application.Current.MainWindow
        };

        window.ShowDialog();
    }

    [RelayCommand(CanExecute = nameof(CanWork))]
    private async Task SelectPdfAsync()
    {
        if (IsBusy) return;
        var dialog = new OpenFileDialog
        {
            Title = MedCompare.Localization.DiagnosticText.Get("Wybierz plik ChPL PDF"),
            Filter = MedCompare.Localization.DiagnosticText.Get("PDF files (*.pdf)|*.pdf|All files (*.*)|*.*")
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        SelectedPdfPath = dialog.FileName;

        await ExtractAndParseAsync();
    }

    [RelayCommand(CanExecute = nameof(CanWork))]
    private Task ExtractAndParseAsync() => RunOperationAsync(ExtractCoreAsync);

    private async Task ExtractCoreAsync(CancellationToken token)
    {
        _currentDocument = null;
        _currentFileHash = null;
        RawText = string.Empty;
        Sections.Clear();
        SelectedSection = null;
        if (string.IsNullOrWhiteSpace(SelectedPdfPath))
        { StatusMessage = MedCompare.Presentation.UiLanguage.Current["Nie wybrano pliku PDF."]; return; }


        StatusMessage = MedCompare.Presentation.UiLanguage.Current["Odczytywanie PDF i parsowanie sekcji ChPL..."];
        ChplImportDiagnostics.Write($"PDF extraction started: {SelectedPdfPath}");

        var filePath = SelectedPdfPath;

        _currentFileHash = await ComputeFileHashAsync(filePath, token);

        var extractedText = await Task.Run(
            () => _pdfTextExtractor.ExtractText(filePath, token), token);

        RawText = extractedText;
        ChplImportDiagnostics.Write($"PDF text extracted. Characters: {RawText.Length}");

        var parsedSections = await Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            var sections = _sectionParser.ParseSections(extractedText);
            token.ThrowIfCancellationRequested();
            _tagger.TagSections(sections);
            return sections;
        }, token);
        token.ThrowIfCancellationRequested();

        Sections.Clear();

        foreach (var section in parsedSections)
        {
            Sections.Add(section);
        }

        _currentDocument = new ChplDocument
        {
            RplProductId = SelectedProductContext?.RplProductId,
            SourceFile = Path.GetFileName(filePath),
            DocumentType = "ChPL",
            Language = "pl",
            ProductName = SelectedProductContext?.ProductName ?? ExtractProductNameFromFileName(filePath),
            ActiveSubstanceText = SelectedProductContext?.ActiveSubstanceText,
            ChplUrl = SelectedProductContext?.ChplUrl,
            ParsedAt = DateTime.UtcNow,
            Sections = parsedSections
        };
        ChplImportDiagnostics.Write($"Document model created. Sections: {_currentDocument.Sections.Count}");

        SelectedSection = Sections.FirstOrDefault();

        StatusMessage = Sections.Count == 0
            ? MedCompare.Localization.DiagnosticText.Get("Nie wykryto sekcji ChPL. PDF może być skanem; aplikacja nie ma OCR. Sprawdź surowy tekst.")
            : MedCompare.Localization.DiagnosticText.Get("Wykryto sekcje: {0}. Liczba znaków: {1:N0}.", Sections.Count, RawText.Length);
    }

    [RelayCommand(CanExecute = nameof(CanWork))]
    private Task SaveToKnowledgeBaseAsync() => RunOperationAsync(SaveCoreAsync);

    private async Task SaveCoreAsync(CancellationToken token)
    {
        if (_currentDocument is null || _currentDocument.Sections.Count == 0)
        { StatusMessage = MedCompare.Presentation.UiLanguage.Current["Najpierw wybierz i poprawnie sparsuj PDF z sekcjami ChPL."]; return; }
        token.ThrowIfCancellationRequested();


        StatusMessage = MedCompare.Presentation.UiLanguage.Current["Zapisywanie ChPL do Knowledge Base..."];
        ChplImportDiagnostics.Write($"Knowledge Base save started. File hash: {_currentFileHash ?? "none"}; Sections: {_currentDocument.Sections.Count}");

        var result = await _knowledgeBaseIngestionService.IngestChplDocumentAsync(
            _currentDocument,
            SelectedPdfPath,
            _currentFileHash, token);

        if (result.WasAlreadyImported)
        {
            ChplImportDiagnostics.Write($"Knowledge Base import skipped: document {result.ChplDocumentId} already exists.");
            StatusMessage =
                MedCompare.Localization.DiagnosticText.Get("Ten dokument jest już w Knowledge Base. ID dokumentu: {0}.", result.ChplDocumentId);
            return;
        }

        StatusMessage = MedCompare.Localization.DiagnosticText.Get("ChplSavedSummary",
            result.ChplDocumentId, result.SectionsSaved, result.ChunksSaved, result.ReviewStatus);
        ChplImportDiagnostics.Write($"Knowledge Base save completed. Document: {result.ChplDocumentId}; Sections: {result.SectionsSaved}; Chunks: {result.ChunksSaved}; Status: {result.ReviewStatus}");
    }

    private CancellationTokenSource? _operationCancellation;
    private bool _cancellable = true;
    public bool CanWork => !IsBusy;
    public bool CanCancelOperation => IsBusy && _cancellable;

    private async Task RunOperationAsync(Func<CancellationToken, Task> operation, bool cancellable = true)
    {
        if (IsBusy) return;
        using var cancellation = new CancellationTokenSource();
        _operationCancellation = cancellation;
        _cancellable = cancellable;
        IsBusy = true;
        try { await operation(cancellation.Token); }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        { StatusMessage = MedCompare.Presentation.UiLanguage.Current["Anulowano operację ChPL. Zapis już zakończony nie jest cofany."]; }
        catch (OperationCanceledException)
        { StatusMessage = MedCompare.Presentation.UiLanguage.Current["Przekroczono czas pobierania ChPL. Sprawdź połączenie i spróbuj ponownie."]; }
        catch (Exception ex)
        {
            ChplImportDiagnostics.Write("ChPL operation failed.", ex);
            StatusMessage = ex switch
            {
                FileNotFoundException => MedCompare.Localization.DiagnosticText.Get("Nie znaleziono pliku PDF. Wybierz istniejący plik."),
                UnauthorizedAccessException => MedCompare.Localization.DiagnosticText.Get("Brak dostępu do pliku lub katalogu. Sprawdź uprawnienia."),
                System.Net.Http.HttpRequestException => MedCompare.Localization.DiagnosticText.Get("Nie udało się pobrać ChPL. Sprawdź połączenie i adres dokumentu."),
                _ => MedCompare.Localization.DiagnosticText.Get("Nie udało się przetworzyć ChPL: {0}", ex.Message)
            };
        }
        finally { _operationCancellation = null; IsBusy = false; }
    }

    [RelayCommand(CanExecute = nameof(CanCancelOperation))]
    private void CancelOperation()
    {
        _operationCancellation?.Cancel();
        StatusMessage = MedCompare.Presentation.UiLanguage.Current["Anulowanie… odczyt PDF zatrzyma się na najbliższej granicy strony."];
    }

    [RelayCommand(CanExecute = nameof(CanWork))]
    private async Task ExportJsonAsync()
    {
        if (IsBusy) return;
        if (_currentDocument is null)
        {
            StatusMessage = MedCompare.Presentation.UiLanguage.Current["Najpierw wybierz i sparsuj PDF."];
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = MedCompare.Localization.DiagnosticText.Get("Zapisz sekcje ChPL jako JSON"),
            Filter = MedCompare.Localization.DiagnosticText.Get("JSON files (*.json)|*.json"),
            FileName = BuildOutputFileName(".json")
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            await RunOperationAsync(async _ =>
            {
                await _jsonExporter.ExportAsync(_currentDocument, dialog.FileName);
                StatusMessage = MedCompare.Localization.DiagnosticText.Get("Zapisano JSON: {0}", dialog.FileName);
            }, cancellable: false);
        }
        catch (Exception ex)
        {
            ChplImportDiagnostics.Write("PDF extraction or parsing failed.", ex);
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Nie udało się zapisać JSON: {0}", ex.Message);
            MessageBox.Show(StatusMessage, MedCompare.Localization.DiagnosticText.Get("Błąd eksportu"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    [RelayCommand(CanExecute = nameof(CanWork))]
    private async Task ExportCsvAsync()
    {
        if (IsBusy) return;
        if (_currentDocument is null)
        {
            StatusMessage = MedCompare.Presentation.UiLanguage.Current["Najpierw wybierz i sparsuj PDF."];
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = MedCompare.Localization.DiagnosticText.Get("Zapisz sekcje ChPL jako CSV"),
            Filter = MedCompare.Localization.DiagnosticText.Get("CSV files (*.csv)|*.csv"),
            FileName = BuildOutputFileName(".csv")
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            await RunOperationAsync(async _ =>
            {
                await _csvExporter.ExportAsync(_currentDocument, dialog.FileName);
                StatusMessage = MedCompare.Localization.DiagnosticText.Get("Zapisano CSV: {0}", dialog.FileName);
            }, cancellable: false);
        }
        catch (Exception ex)
        {
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Nie udało się zapisać CSV: {0}", ex.Message);
            MessageBox.Show(StatusMessage, MedCompare.Localization.DiagnosticText.Get("Błąd eksportu"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    [RelayCommand(CanExecute = nameof(CanWork))]
    private void Clear()
    {
        if (IsBusy) return;
        SelectedPdfPath = null;
        RawText = string.Empty;
        SelectedSection = null;
        StatusMessage = MedCompare.Localization.DiagnosticText.Get("Wyczyszczono dane ChPL.");

        Sections.Clear();

        _currentDocument = null;
        _currentFileHash = null;
        SelectedProductContext = null;
    }

    private string BuildOutputFileName(string extension)
    {
        var baseName = string.IsNullOrWhiteSpace(SelectedPdfPath)
            ? "chpl_export"
            : Path.GetFileNameWithoutExtension(SelectedPdfPath);

        return $"{baseName}_sections{extension}";
    }
    private static string? ExtractProductNameFromFileName(string filePath)
    {
        var fileName = Path.GetFileNameWithoutExtension(filePath);

        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        var cleaned = fileName
            .Replace("Charakterystyka-", "", StringComparison.OrdinalIgnoreCase)
            .Replace("Charakterystyka", "", StringComparison.OrdinalIgnoreCase)
            .Replace("ChPL", "", StringComparison.OrdinalIgnoreCase)
            .Replace("_", " ")
            .Replace("-", " ")
            .Trim();

        var parts = cleaned
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(part => !LooksLikeDateOrDocumentId(part))
            .ToList();

        if (parts.Count == 0)
        {
            return null;
        }

        return string.Join(" ", parts);
    }

    private static bool LooksLikeDateOrDocumentId(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (value.Any(char.IsDigit))
        {
            return true;
        }

        if (value.Equals("N", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return value.Length <= 1;
    }
    private static async Task<string> ComputeFileHashAsync(string filePath, CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(filePath);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);

        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
