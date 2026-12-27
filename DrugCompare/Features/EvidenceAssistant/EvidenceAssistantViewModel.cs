using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DrugCompare.Application.Models.Rag;
using DrugCompare.Application.Services.Contracts.Rag;
using DrugCompare.Application.Services.Contracts.KnowledgeBase;
using DrugCompare.Presentation;
using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using DrugCompare.Application.Services.Implementations.Rag;
using Microsoft.Extensions.Configuration;

namespace DrugCompare.Features.EvidenceAssistant;

public sealed partial class EvidenceAssistantViewModel : ObservableObject
{
    private readonly IRagRetriever _ragRetriever;
    private readonly IKnowledgeBaseReviewService _reviewService;
    private readonly IRagAnswerService _ragAnswerService;
    private readonly IOllamaStatusService _ollamaStatusService;
    private readonly WebDocumentLauncher _documentLauncher;
    private readonly IEvidenceInteractionService? _evidenceInteractionService;
    private readonly IMedicationSuggestionService? _medicationSuggestions;
    private readonly IEmbeddingIndexService? _embeddingIndex;
    private CancellationTokenSource? _firstSuggestionCancellation, _secondSuggestionCancellation;
    private bool _choosingSuggestion;

    public EvidenceAssistantViewModel(IRagRetriever ragRetriever, IKnowledgeBaseReviewService reviewService,
        IRagAnswerService ragAnswerService, IOllamaStatusService ollamaStatusService,
        WebDocumentLauncher? documentLauncher = null, IConfiguration? configuration = null,
        IEvidenceInteractionService? evidenceInteractionService = null,
        IMedicationSuggestionService? medicationSuggestions = null, IEmbeddingIndexService? embeddingIndex = null)
    {
        _ragRetriever = ragRetriever;
        _reviewService = reviewService;
        _ragAnswerService = ragAnswerService;
        _ollamaStatusService = ollamaStatusService;
        _documentLauncher = documentLauncher ?? new WebDocumentLauncher();
        _evidenceInteractionService = evidenceInteractionService;
        _medicationSuggestions = medicationSuggestions;
        _embeddingIndex = embeddingIndex;
        AllowsUnreviewed = RagSourcePolicy.AllowsUnreviewed(configuration);
        IncludeNeedsReview = AllowsUnreviewed;
        Results.CollectionChanged += (_, _) => OnPropertyChanged(nameof(SourcesSummary));
    }

    [ObservableProperty]
    private string query = string.Empty;
    [ObservableProperty] private string firstMedication = string.Empty;
    [ObservableProperty] private string secondMedication = string.Empty;
    [ObservableProperty] private string interactionAssessment = string.Empty;
    partial void OnQueryChanged(string value) => InvalidatePairAnswer();
    partial void OnFirstMedicationChanged(string value) { InvalidatePairAnswer(); _ = RefreshMedicationSuggestionsAsync(value, true); }
    partial void OnSecondMedicationChanged(string value) { InvalidatePairAnswer(); _ = RefreshMedicationSuggestionsAsync(value, false); }

    public ObservableCollection<MedicationSuggestion> FirstMedicationSuggestions { get; } = [];
    public ObservableCollection<MedicationSuggestion> SecondMedicationSuggestions { get; } = [];
    [ObservableProperty] private string suggestionStatus = "Wpisz co najmniej 2 znaki; podpowiedzi obejmują substancje i nazwy handlowe z rozpoznanym składem.";
    [ObservableProperty] private string embeddingStatus = "Indeks wektorowy: zbuduj lub uaktualnij przed pierwszym użyciem.";

    private async Task RefreshMedicationSuggestionsAsync(string text, bool first)
    {
        var previous = first ? _firstSuggestionCancellation : _secondSuggestionCancellation;
        previous?.Cancel();
        previous?.Dispose();
        var cancellation = new CancellationTokenSource();
        if (first) _firstSuggestionCancellation = cancellation; else _secondSuggestionCancellation = cancellation;
        var list = first ? FirstMedicationSuggestions : SecondMedicationSuggestions;
        list.Clear();
        if (_choosingSuggestion || _medicationSuggestions is null || text.Trim().Length < 2) return;
        try
        {
            var token = cancellation.Token;
            await Task.Delay(250, token);
            var suggestions = await _medicationSuggestions.SearchAsync(text, token);
            token.ThrowIfCancellationRequested();
            if (text != (first ? FirstMedication : SecondMedication)) return;
            foreach (var item in suggestions) list.Add(item);
            SuggestionStatus = suggestions.Count == 0 ? "Brak podpowiedzi dla wpisanej nazwy. Nie oznacza to braku leku ani interakcji." : "Wybierz podpowiedź, aby wstawić dokładną nazwę z bazy.";
        }
        catch (OperationCanceledException) { }
        catch (Exception) { SuggestionStatus = "Nie udało się pobrać podpowiedzi. Możesz wpisać pełną nazwę ręcznie."; }
    }

    [RelayCommand] private void ChooseFirstMedication(string name) => ChooseMedication(name, true);
    [RelayCommand] private void ChooseSecondMedication(string name) => ChooseMedication(name, false);
    private void ChooseMedication(string name, bool first)
    {
        if (IsBusy) return;
        _choosingSuggestion = true;
        try { if (first) FirstMedication = name; else SecondMedication = name; }
        finally { _choosingSuggestion = false; }
        (first ? FirstMedicationSuggestions : SecondMedicationSuggestions).Clear();
    }

    [RelayCommand(IncludeCancelCommand = true, CanExecute = nameof(CanWork))]
    private async Task DiagnoseEmbeddingIndexAsync(CancellationToken cancellationToken)
    {
        if (_embeddingIndex is null || IsBusy) return;
        IsBusy = true;
        EmbeddingStatus = "Sprawdzanie źródeł i zgodności indeksu z bazą oraz modelem…";
        try { EmbeddingStatus = await Task.Run(() => _embeddingIndex.DiagnoseAsync(cancellationToken), cancellationToken); }
        catch (OperationCanceledException) { EmbeddingStatus = "Sprawdzanie indeksu anulowane."; }
        catch (Exception ex) { EmbeddingStatus = $"Nie udało się sprawdzić indeksu: {ex.Message}. Sprawdź model embeddingów i wskazaną bazę."; }
        finally { IsBusy = false; }
    }

    [RelayCommand(IncludeCancelCommand = true, CanExecute = nameof(CanWork))]
    private async Task BuildEmbeddingIndexAsync(string? section, CancellationToken cancellationToken)
    {
        if (_embeddingIndex is null || IsBusy) return;
        IsBusy = true;
        EmbeddingStatus = "Odczytywanie źródeł i szukanie brakujących wektorów. Duża baza może wymagać chwili; możesz anulować.";
        try
        {
            var progress = new Progress<EmbeddingIndexProgress>(p => EmbeddingStatus = p.Message);
            await Task.Run(() => _embeddingIndex.BuildAsync(section == "all" ? null : "4.5",
                progress, cancellationToken), cancellationToken);
            EmbeddingStatus = _embeddingIndex.SearchStatus;
        }
        catch (OperationCanceledException) { EmbeddingStatus = "Indeksowanie anulowane. Ukończone partie zachowano; można wznowić."; }
        catch (Exception ex) { EmbeddingStatus = $"Nie udało się zbudować indeksu: {ex.Message}. FTS nadal dostępne."; }
        finally { IsBusy = false; }
    }
    private void InvalidatePairAnswer()
    {
        InteractionAssessment = string.Empty;
        GeneratedAnswer = string.Empty;
    }

    [ObservableProperty]
    private string productName = string.Empty;

    [ObservableProperty]
    private string sectionNumber = string.Empty;

    [ObservableProperty]
    private bool includeNeedsReview;

    [ObservableProperty]
    private string statusMessage = "Gotowe.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    [NotifyCanExecuteChangedFor(nameof(SearchCommand))]
    [NotifyCanExecuteChangedFor(nameof(ClearCommand))]
    [NotifyCanExecuteChangedFor(nameof(ChangeReviewStatusCommand))]
    [NotifyCanExecuteChangedFor(nameof(GenerateRagAnswerCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckOllamaStatusCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckMedicationPairCommand))]
    [NotifyCanExecuteChangedFor(nameof(BuildEmbeddingIndexCommand))]
    [NotifyCanExecuteChangedFor(nameof(DiagnoseEmbeddingIndexCommand))]
    private bool isBusy;

    public bool CanEdit => !IsBusy;
    private bool CanWork() => !IsBusy;
    private bool CanCheckOllama() => !IsBusy && !IsCheckingOllama;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckOllamaStatusCommand))]
    private bool isCheckingOllama;

    [ObservableProperty] private string ollamaStatusText = "Połączenie z Ollama nie zostało jeszcze sprawdzone.";
    [ObservableProperty] private bool isGenerating;
    [ObservableProperty] private string ragActivity = "";

    [RelayCommand(CanExecute = nameof(CanCheckOllama))]
    private async Task CheckOllamaStatusAsync()
    {
        try { await UpdateOllamaStatusAsync(CancellationToken.None); }
        catch (Exception ex) { OllamaStatusText = $"Nie udało się sprawdzić połączenia: {ex.Message}"; }
    }

    private async Task<OllamaStatus> UpdateOllamaStatusAsync(CancellationToken cancellationToken)
    {
        IsCheckingOllama = true;
        OllamaStatusText = "Sprawdzanie Ollama i dostępności modelu...";
        try
        {
            var status = await _ollamaStatusService.CheckAsync(cancellationToken);
            OllamaStatusText = status.Message;
            return status;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            OllamaStatusText = "Sprawdzanie połączenia anulowane.";
            throw;
        }
        finally { IsCheckingOllama = false; }
    }

    [ObservableProperty]
    private KnowledgeChunkResult? selectedResult;

    [ObservableProperty]
    private string reviewerName = string.Empty;

    [ObservableProperty]
    private string reviewNote = string.Empty;

    [ObservableProperty]
    private string generatedAnswer = string.Empty;

    public ObservableCollection<KnowledgeChunkResult> Results { get; } = new();
    public bool AllowsUnreviewed { get; }
    public string SourcePolicyNotice => AllowsUnreviewed
        ? "Tryb roboczy: needs_review są dopuszczone do RAG. Odpowiedzi mogą bazować na niezweryfikowanym odczycie dokumentów."
        : "RAG używa tylko reviewed/verified. needs_review służą wyłącznie do przeglądu.";
    public string SourcesSummary
    {
        get
        {
            var approved = Results.Count(source => RagSourcePolicy.IsAllowed(source.ReviewStatus, AllowsUnreviewed));
            return $"Widoczne: {Results.Count}. Dopuszczone do odpowiedzi modelu: {approved}. " +
                $"Wykluczone z generowania: {Results.Count - approved}. " +
                SourcePolicyNotice;
        }
    }

    [RelayCommand(CanExecute = nameof(CanWork))]
    private async Task SearchAsync()
    {
        InteractionAssessment = string.Empty;
        Results.Clear();
        SelectedResult = null;
        GeneratedAnswer = string.Empty;

        if (string.IsNullOrWhiteSpace(Query))
        {
            StatusMessage = "Wpisz pytanie albo frazę do wyszukania.";
            return;
        }

        try
        {
            IsBusy = true;
            StatusMessage = "Wyszukiwanie źródeł w lokalnej bazie...";

            var options = new RagRetrievalOptions
            {
                Limit = 20,
                IncludeNeedsReview = IncludeNeedsReview,
                IncludeReviewed = true,
                IncludeVerified = true,
                ProductName = string.IsNullOrWhiteSpace(ProductName) ? null : ProductName,
                SectionNumber = string.IsNullOrWhiteSpace(SectionNumber) ? null : SectionNumber
            };

            var results = await _ragRetriever.RetrieveAsync(Query, options);
            if (_embeddingIndex is not null) EmbeddingStatus = _embeddingIndex.SearchStatus;

            foreach (var result in results)
            {
                Results.Add(result);
            }

            StatusMessage = results.Count == 0
                ? IncludeNeedsReview
                    ? "Nie znaleziono źródeł pasujących do pytania i filtrów. Brak danych nie oznacza bezpieczeństwa."
                    : "Nie znaleziono zatwierdzonych źródeł. Zaznacz opcję źródeł wymagających weryfikacji, aby sprawdzić także dokumenty needs_review."
                : $"Znaleziono źródeł: {results.Count}.";
            GeneratedAnswer = "Wykonano tylko wyszukiwanie źródeł — Ollama nie została wywołana. " +
                "Aby wygenerować odpowiedź, użyj przycisku „Zapytaj Ollama (RAG)”.\n\n" + StatusMessage;
        }
        catch (Exception ex)
        {
            StatusMessage = $"Błąd wyszukiwania: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanWork))]
    private void Clear()
    {
        FirstMedication = string.Empty;
        SecondMedication = string.Empty;
        InteractionAssessment = string.Empty;
        Query = string.Empty;
        ProductName = string.Empty;
        SectionNumber = string.Empty;
        Results.Clear();
        SelectedResult = null;
        StatusMessage = "Wyczyszczono.";
        GeneratedAnswer = string.Empty;
    }

    [RelayCommand(CanExecute = nameof(CanWork))]
    private async Task ChangeReviewStatusAsync(string? status)
    {
        if (SelectedResult is null)
        {
            StatusMessage = "Wybierz źródło do weryfikacji.";
            return;
        }

        try
        {
            IsBusy = true;
            await _reviewService.ReviewDocumentForChunkAsync(SelectedResult.Id, status ?? string.Empty, ReviewerName, ReviewNote);
            StatusMessage = $"Dokument źródłowy oznaczono jako: {status}.";
            await SearchAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Nie udało się zmienić statusu: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void OpenSelectedSource()
    {
        if (string.IsNullOrWhiteSpace(SelectedResult?.SourceUrl))
        {
            StatusMessage = "Wybrane źródło nie ma adresu URL.";
            return;
        }

        try
        {
            _documentLauncher.Open(SelectedResult.SourceUrl);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Nie udało się otworzyć źródła: {ex.Message}";
        }
    }

    [RelayCommand(CanExecute = nameof(CanWork), IncludeCancelCommand = true)]
    private async Task GenerateRagAnswerAsync(CancellationToken cancellationToken)
    {
        if (IsBusy) return;
        InteractionAssessment = string.Empty;
        if (string.IsNullOrWhiteSpace(Query) && !string.IsNullOrWhiteSpace(FirstMedication) && !string.IsNullOrWhiteSpace(SecondMedication))
            Query = $"Czy można łączyć {FirstMedication} z {SecondMedication}?";
        WriteRagUiLog($"Generate requested. Existing results={Results.Count}.");
        if (string.IsNullOrWhiteSpace(Query))
        {
            GeneratedAnswer = string.Empty;
            StatusMessage = "Wpisz pytanie przed uruchomieniem RAG.";
            return;
        }

        DispatcherTimer? timer = null;
        try
        {
            IsBusy = true;
            GeneratedAnswer = string.Empty;
            EvidenceInteractionAssessment? assessment = null;
            if (_evidenceInteractionService is not null)
            {
                StatusMessage = "Rozpoznawanie leków i sprawdzanie pary w lokalnej bazie interakcji…";
                try
                {
                    assessment = await _evidenceInteractionService.CheckAsync(Query, FirstMedication, SecondMedication, cancellationToken);
                    InteractionAssessment = assessment.Message;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    InteractionAssessment = "Nie udało się sprawdzić pary w bazie interakcji. Nie interpretuj tego jako braku interakcji.";
                    WriteRagUiLog("Interaction check failed.", ex);
                    throw;
                }
                if (assessment.Requested && !assessment.Resolved)
                {
                    Results.Clear();
                    SelectedResult = null;
                    StatusMessage = "Doprecyzuj parę leków. Nie wygenerowano odpowiedzi dla nierozpoznanego zestawu.";
                    GeneratedAnswer = assessment.Message;
                    return;
                }
            }
            StatusMessage = "Przygotowywanie lokalnych źródeł dla RAG...";

            // Always retrieve for the current question and filters.
            Results.Clear();
            SelectedResult = null;
            var options = new RagRetrievalOptions
            {
                Limit = 20,
                IncludeNeedsReview = IncludeNeedsReview,
                IncludeReviewed = true,
                IncludeVerified = true,
                ProductName = string.IsNullOrWhiteSpace(ProductName) ? null : ProductName,
                SectionNumber = string.IsNullOrWhiteSpace(SectionNumber) ? null : SectionNumber
            };
            var retrieved = await RetrieveForQuestionAsync(options, assessment, cancellationToken);
            if (_embeddingIndex is not null) EmbeddingStatus = _embeddingIndex.SearchStatus;
            foreach (var source in retrieved) Results.Add(source);
            WriteRagUiLog($"Automatic retrieval completed. Results={Results.Count}.");

            var approvedSources = Results
                .Where(source => RagSourcePolicy.IsAllowed(source.ReviewStatus, AllowsUnreviewed))
                .ToList();

            if (approvedSources.Count == 0)
            {
                // Show why an existing document cannot be used; never adapt its review status.
                if (!IncludeNeedsReview)
                {
                    options.IncludeNeedsReview = true;
                    var diagnosticSources = await RetrieveForQuestionAsync(options, assessment, cancellationToken);
                    Results.Clear();
                    foreach (var source in diagnosticSources) Results.Add(source);
                }
                WriteRagUiLog("No reviewed or verified sources. Ollama call skipped.");
                StatusMessage = $"Znalezione źródła: {Results.Count}; dopuszczone do RAG: 0. " +
                    "Model nie został wywołany. Widoczne dokumenty wymagają weryfikacji albo zmiany filtrów.";
                GeneratedAnswer = "Ollama nie została wywołana: brak źródeł dopuszczonych w bieżącym trybie, pasujących do pytania i filtrów. " +
                    SourcePolicyNotice + " " +
                    "Sprawdź filtry i dostępne dokumenty; zatwierdzenie wymaga rzeczywistego przeglądu treści. " +
                    "To komunikat aplikacji, nie odpowiedź modelu.";
                return;
            }

            var connection = await UpdateOllamaStatusAsync(cancellationToken);
            if (!connection.IsReady)
            {
                StatusMessage = connection.Message + " Możesz nadal przeglądać wyszukane źródła.";
                GeneratedAnswer = "Nie uzyskano odpowiedzi modelu. " + connection.Message;
                return;
            }
            cancellationToken.ThrowIfCancellationRequested();
            IsGenerating = true;
            var elapsed = Stopwatch.StartNew();
            RagActivity = "Oczekiwanie na odpowiedź modelu • 0 s";
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) => RagActivity = $"Oczekiwanie na odpowiedź modelu • {elapsed.Elapsed.TotalSeconds:0} s";
            timer.Start();
            StatusMessage = "Redagowanie odpowiedzi przez Ollama na podstawie znalezionych źródeł...";
            WriteRagUiLog($"Ollama call started. Approved sources={approvedSources.Count}.");
            var answer = await _ragAnswerService.GenerateAsync(Query, approvedSources, cancellationToken);
            WriteRagUiLog($"Ollama call completed. Findings={answer.Findings.Count}; insufficient={answer.InsufficientEvidence}.");
            GeneratedAnswer = answer.Summary;
            if (answer.Findings.Count > 0)
                GeneratedAnswer = (answer.ExtractiveEvidence
                    ? "Oryginalne fragmenty ChPL wybrane przez model dla tej pary (bez automatycznej interpretacji):"
                    : "Wnioski modelu z wybranych fragmentów (nie pełny przegląd ChPL):") + Environment.NewLine + Environment.NewLine
                    + string.Join(Environment.NewLine + Environment.NewLine, answer.Findings.Select(finding => answer.ExtractiveEvidence
                        ? $"• {finding.EvidenceQuote} [źródła: {string.Join(", ", finding.SourceIds)}]"
                        : $"• {finding.Claim} [źródła: {string.Join(", ", finding.SourceIds)}]\nFragment źródła: {finding.EvidenceQuote}"));
            StatusMessage = answer.InsufficientEvidence
                ? (answer.ModelWasCalled ? "Model zgłosił brak wystarczających źródeł." : "Brak dowodu odpowiadającego na pytanie. Ollama nie została wywołana.")
                : "Sprawdzono identyfikatory i dosłowność cytatów. Zgodność znaczenia wniosków wymaga oceny człowieka.";
            if (!string.IsNullOrWhiteSpace(answer.EvidenceContextNote))
                GeneratedAnswer += Environment.NewLine + Environment.NewLine + answer.EvidenceContextNote;
            if (string.IsNullOrWhiteSpace(GeneratedAnswer))
                GeneratedAnswer = "Brak wystarczających dowodów dotyczących tej odpowiedzi w dostarczonych fragmentach. Sprawdź ręcznie sekcję 4.5 ChPL i wynik checkera. Brak dowodu nie oznacza bezpieczeństwa. To komunikat aplikacji, nie odpowiedź modelu.";
            if (answer.Findings.Count > 0 && approvedSources.Take(4).Any(source => source.ReviewStatus == "needs_review"))
            {
                GeneratedAnswer = "UWAGA: odpowiedź oparta również na źródłach needs_review — treść niezweryfikowana.\n\n" + GeneratedAnswer;
                StatusMessage = "Odpowiedź modelu ze źródeł roboczych. Cytaty sprawdzone technicznie; treść i interpretacja wymagają weryfikacji.";
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            StatusMessage = "Generowanie anulowane. Wyszukane źródła pozostają dostępne.";
            GeneratedAnswer = StatusMessage;
        }
        catch (RagServiceException ex)
        {
            WriteRagUiLog("Generate failed.", ex);
            StatusMessage = ex.Message;
            GeneratedAnswer = "Nie uzyskano odpowiedzi modelu. " + ex.Message;
            if (ex.Kind is RagFailureKind.Connection or RagFailureKind.ModelMissing or RagFailureKind.Disabled)
                OllamaStatusText = ex.Message;
        }
        catch (Exception ex)
        {
            WriteRagUiLog("Generate failed.", ex);
            StatusMessage = $"Lokalny RAG nie jest dostępny: {ex.Message}";
            GeneratedAnswer = StatusMessage;
        }
        finally
        {
            timer?.Stop();
            IsGenerating = false;
            RagActivity = "";
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanWork))]
    private async Task CheckMedicationPairAsync()
    {
        if (IsBusy) return;
        InteractionAssessment = string.Empty;
        GeneratedAnswer = string.Empty;
        Results.Clear();
        SelectedResult = null;
        if (_evidenceInteractionService is null)
        { StatusMessage = "Usługa sprawdzania par nie jest dostępna."; return; }
        if (string.IsNullOrWhiteSpace(Query) && !string.IsNullOrWhiteSpace(FirstMedication) && !string.IsNullOrWhiteSpace(SecondMedication))
            Query = $"Czy można łączyć {FirstMedication} z {SecondMedication}?";
        IsBusy = true;
        try
        {
            var assessment = await _evidenceInteractionService.CheckAsync(Query, FirstMedication, SecondMedication);
            InteractionAssessment = assessment.Requested ? assessment.Message : "Podaj parę leków w pytaniu lub dwóch polach doprecyzowania.";
            StatusMessage = "Wykonano sprawdzenie lokalnego checkera. Ollama nie została wywołana.";
        }
        catch (Exception ex)
        {
            WriteRagUiLog("Standalone pair check failed.", ex);
            InteractionAssessment = "Nie udało się sprawdzić pary. Brak wyniku nie oznacza bezpieczeństwa.";
            StatusMessage = "Błąd sprawdzania pary w bazie interakcji.";
        }
        finally { IsBusy = false; }
    }

    private static void WriteRagUiLog(string message, Exception? exception = null)
    {
        try
        {
            var line = $"[{DateTimeOffset.Now:O}] {message}";
            if (exception is not null) line += Environment.NewLine + exception;
            File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "rag-ui.log"), line + Environment.NewLine);
        }
        catch
        {
            // Diagnostics must not affect the UI command.
        }
    }

    private async Task<IReadOnlyList<KnowledgeChunkResult>> RetrieveForQuestionAsync(RagRetrievalOptions options,
        EvidenceInteractionAssessment? assessment, CancellationToken cancellationToken)
    {
        if (assessment?.Resolved != true) return await _ragRetriever.RetrieveAsync(Query, options, cancellationToken);
        // A document for one drug need not contain the name of the other drug.
        // Retrieve separately and interleave so the first four sources do not all belong to one side.
        var groups = new List<IReadOnlyList<KnowledgeChunkResult>>();
        // Never silently replace interaction evidence with indications/pharmacology.
        var interactionOptions = new RagRetrievalOptions
        {
            Limit = 50, RequiredInteractionSubstances = assessment.Substances.Select(s => s.Name).ToArray(), IncludeNeedsReview = options.IncludeNeedsReview,
            IncludeReviewed = options.IncludeReviewed, IncludeVerified = options.IncludeVerified,
            ProductName = options.ProductName, SectionNumber = "4.5"
        };
        foreach (var substance in assessment.Substances.Take(8))
        {
            var sources = await _ragRetriever.RetrieveAsync("interakcje " + substance.Name, interactionOptions, cancellationToken);
            if (sources.Count == 0) sources = await _ragRetriever.RetrieveAsync(substance.Name, interactionOptions, cancellationToken);
            groups.Add(sources);
        }
        var combined = new List<KnowledgeChunkResult>();
        for (var index = 0; index < options.Limit && combined.Count < options.Limit; index++)
            foreach (var group in groups)
                if (index < group.Count && combined.All(item => item.Id != group[index].Id) && combined.Count < options.Limit)
                    combined.Add(group[index]);
        foreach (var source in combined)
            source.RequiredInteractionSubstances = assessment.Substances.Select(s => s.Name).ToArray();
        return combined;
    }
}
