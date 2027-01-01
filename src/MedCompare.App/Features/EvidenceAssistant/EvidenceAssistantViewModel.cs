using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MedCompare.Application.Models.Rag;
using MedCompare.Application.Services.Contracts.Rag;
using MedCompare.Application.Services.Contracts.KnowledgeBase;
using MedCompare.Presentation;
using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using MedCompare.Application.Services.Implementations.Rag;
using Microsoft.Extensions.Configuration;

namespace MedCompare.Features.EvidenceAssistant;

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
        System.ComponentModel.PropertyChangedEventManager.AddHandler(UiLanguage.Current, OnUiLanguageChanged, nameof(UiLanguage.Language));
    }

    [ObservableProperty]
    private string query = string.Empty;
    [ObservableProperty] private string firstMedication = string.Empty;
    [ObservableProperty] private string secondMedication = string.Empty;
    [ObservableProperty] private string interactionAssessment = string.Empty;
    partial void OnQueryChanged(string value) => InvalidatePairAnswer();
    // Track the whole operation, including cancellation/stale-response handling.
    internal Task FirstSuggestionsRefreshTask { get; private set; } = Task.CompletedTask;
    internal Task SecondSuggestionsRefreshTask { get; private set; } = Task.CompletedTask;
    partial void OnFirstMedicationChanged(string value) { InvalidatePairAnswer(); FirstSuggestionsRefreshTask = RefreshMedicationSuggestionsAsync(value, true); }
    partial void OnSecondMedicationChanged(string value) { InvalidatePairAnswer(); SecondSuggestionsRefreshTask = RefreshMedicationSuggestionsAsync(value, false); }

    public ObservableCollection<MedicationSuggestion> FirstMedicationSuggestions { get; } = [];
    public ObservableCollection<MedicationSuggestion> SecondMedicationSuggestions { get; } = [];
    [ObservableProperty] private string suggestionStatus = MedCompare.Localization.DiagnosticText.Get("Wpisz co najmniej 2 znaki; podpowiedzi obejmują substancje i nazwy handlowe z rozpoznanym składem.");
    [ObservableProperty] private string embeddingStatus = MedCompare.Localization.DiagnosticText.Get("Indeks wektorowy: zbuduj lub uaktualnij przed pierwszym użyciem.");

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
            SuggestionStatus = suggestions.Count == 0 ? MedCompare.Localization.DiagnosticText.Get("Brak podpowiedzi dla wpisanej nazwy. Nie oznacza to braku leku ani interakcji.") : MedCompare.Localization.DiagnosticText.Get("Wybierz podpowiedź, aby wstawić dokładną nazwę z bazy.");
        }
        catch (OperationCanceledException) { }
        catch (Exception) { SuggestionStatus = MedCompare.Localization.DiagnosticText.Get("Nie udało się pobrać podpowiedzi. Możesz wpisać pełną nazwę ręcznie."); }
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
        EmbeddingStatus = MedCompare.Localization.DiagnosticText.Get("Sprawdzanie źródeł i zgodności indeksu z bazą oraz modelem…");
        try { EmbeddingStatus = await Task.Run(() => _embeddingIndex.DiagnoseAsync(cancellationToken), cancellationToken); }
        catch (OperationCanceledException) { EmbeddingStatus = MedCompare.Localization.DiagnosticText.Get("Sprawdzanie indeksu anulowane."); }
        catch (Exception ex) { EmbeddingStatus = MedCompare.Localization.DiagnosticText.Get("Nie udało się sprawdzić indeksu: {0}. Sprawdź model embeddingów i wskazaną bazę.", ex.Message); }
        finally { IsBusy = false; }
    }

    [RelayCommand(IncludeCancelCommand = true, CanExecute = nameof(CanWork))]
    private async Task BuildEmbeddingIndexAsync(string? section, CancellationToken cancellationToken)
    {
        if (_embeddingIndex is null || IsBusy) return;
        IsBusy = true;
        EmbeddingStatus = MedCompare.Localization.DiagnosticText.Get("Odczytywanie źródeł i szukanie brakujących wektorów. Duża baza może wymagać chwili; możesz anulować.");
        try
        {
            var progress = new Progress<EmbeddingIndexProgress>(p => EmbeddingStatus = p.Message);
            await Task.Run(() => _embeddingIndex.BuildAsync(section == "all" ? null : "4.5",
                progress, cancellationToken), cancellationToken);
            EmbeddingStatus = _embeddingIndex.SearchStatus;
        }
        catch (OperationCanceledException) { EmbeddingStatus = MedCompare.Localization.DiagnosticText.Get("Indeksowanie anulowane. Ukończone partie zachowano; można wznowić."); }
        catch (Exception ex) { EmbeddingStatus = MedCompare.Localization.DiagnosticText.Get("Nie udało się zbudować indeksu: {0}. FTS nadal dostępne.", ex.Message); }
        finally { IsBusy = false; }
    }
    private void InvalidatePairAnswer()
    {
        _overviewData.Clear();
        MedicationOverview = string.Empty;
        _chemicalFormToken = null;
        ChemicalFormAcknowledged = false;
        OnPropertyChanged(nameof(RequiresChemicalFormConfirmation));
        InteractionAssessment = string.Empty;
        GeneratedAnswer = string.Empty;
    }

    [ObservableProperty] private string medicationOverview = string.Empty;
    private readonly List<(string Name, IReadOnlyList<KnowledgeChunkResult> Sources)> _overviewData = [];
    private void RenderMedicationOverview()
        => MedicationOverview = _overviewData.Count == 0 ? "" : MedCompare.Localization.DiagnosticText.Get("OverviewNotice") + "\n\n" +
            string.Join("\n\n", _overviewData.Select((row, i) => MedicationOverviewFormatter.Format(row.Name, row.Sources, AllowsUnreviewed, $"L{i + 1}.")));

    private async Task LoadMedicationOverviewAsync(IReadOnlyList<string> substances, CancellationToken token)
    {
        _overviewData.Clear();
        foreach (var name in substances.Distinct(StringComparer.OrdinalIgnoreCase).Take(4))
        {
            var sources = new List<KnowledgeChunkResult>();
            foreach (var section in new[] { "4.1", "5.1" })
                sources.AddRange(await _ragRetriever.RetrieveAsync(name, new RagRetrievalOptions { Limit = 50, SectionNumber = section, SingleIngredientOnly = true,
                    IncludeNeedsReview = IncludeNeedsReview, IncludeReviewed = true, IncludeVerified = true }, token));
            _overviewData.Add((name, sources));
        }
        RenderMedicationOverview();
    }

    private string? _chemicalFormToken;
    public bool RequiresChemicalFormConfirmation => _chemicalFormToken is not null;
    [ObservableProperty] private bool chemicalFormAcknowledged;

    private async Task<EvidenceInteractionAssessment> AssessPairAsync(CancellationToken token = default)
    {
        var result = await _evidenceInteractionService!.CheckConfirmedAsync(Query, FirstMedication, SecondMedication,
            ChemicalFormAcknowledged ? _chemicalFormToken : null, token);
        if (result.ChemicalFormConfirmationToken is { } pending)
        {
            if (_chemicalFormToken != pending) ChemicalFormAcknowledged = false;
            _chemicalFormToken = pending;
        }
        OnPropertyChanged(nameof(RequiresChemicalFormConfirmation));
        return result;
    }

    [ObservableProperty]
    private string productName = string.Empty;

    [ObservableProperty]
    private string sectionNumber = string.Empty;

    [ObservableProperty]
    private bool includeNeedsReview;

    [ObservableProperty]
    private string statusMessage = MedCompare.Presentation.UiLanguage.Current["Gotowe."];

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

    [ObservableProperty] private string ollamaStatusText = MedCompare.Localization.DiagnosticText.Get("Połączenie z Ollama nie zostało jeszcze sprawdzone.");
    [ObservableProperty] private bool isGenerating;
    [ObservableProperty] private string ragActivity = "";

    [RelayCommand(CanExecute = nameof(CanCheckOllama))]
    private async Task CheckOllamaStatusAsync()
    {
        try { await UpdateOllamaStatusAsync(CancellationToken.None); }
        catch (Exception ex) { OllamaStatusText = MedCompare.Localization.DiagnosticText.Get("Nie udało się sprawdzić połączenia: {0}", ex.Message); }
    }

    private async Task<OllamaStatus> UpdateOllamaStatusAsync(CancellationToken cancellationToken)
    {
        IsCheckingOllama = true;
        OllamaStatusText = MedCompare.Localization.DiagnosticText.Get("Sprawdzanie Ollama i dostępności modelu...");
        try
        {
            var status = await _ollamaStatusService.CheckAsync(cancellationToken);
            OllamaStatusText = status.Message;
            return status;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            OllamaStatusText = MedCompare.Localization.DiagnosticText.Get("Sprawdzanie połączenia anulowane.");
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

    private RagAnswer? _displayedAnswer;
    private IReadOnlyList<KnowledgeChunkResult> _displayedSources = [];
    private bool _renderingAnswer;

    partial void OnGeneratedAnswerChanged(string value)
    {
        if (_renderingAnswer) return;
        _displayedAnswer = null;
        _displayedSources = [];
    }

    private void OnUiLanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        RenderMedicationOverview();
        OnPropertyChanged(nameof(SourcePolicyNotice));
        OnPropertyChanged(nameof(SourcesSummary));
        if (_displayedAnswer is { } answer) DisplayAnswer(answer, _displayedSources);
        else GeneratedAnswer = UiLanguage.Current.TranslateDiagnostic(GeneratedAnswer);
    }

    private void DisplayAnswer(RagAnswer answer, IReadOnlyList<KnowledgeChunkResult> sources)
    {
        var text = RagAnswerFormatter.Format(answer, sources);
        if (string.IsNullOrWhiteSpace(text))
            text = MedCompare.Localization.DiagnosticText.Get("Brak wystarczających dowodów dotyczących tej odpowiedzi w dostarczonych fragmentach. Sprawdź ręcznie sekcję 4.5 ChPL i wynik checkera. Brak dowodu nie oznacza bezpieczeństwa. To komunikat aplikacji, nie odpowiedź modelu.");
        var cited = answer.Findings.SelectMany(finding => finding.SourceIds).ToHashSet();
        if (sources.Any(source => cited.Contains(source.Id) && source.ReviewStatus == "needs_review"))
            text = MedCompare.Localization.DiagnosticText.Get("UWAGA: odpowiedź oparta również na źródłach needs_review — treść niezweryfikowana.\n\n") + text;
        _displayedAnswer = answer;
        _displayedSources = sources;
        _renderingAnswer = true;
        try { GeneratedAnswer = text; }
        finally { _renderingAnswer = false; }
    }

    public ObservableCollection<KnowledgeChunkResult> Results { get; } = new();
    public bool AllowsUnreviewed { get; }
    public string SourcePolicyNotice => AllowsUnreviewed
        ? MedCompare.Localization.DiagnosticText.Get("RAG korzysta także z needs_review — bez ręcznego zatwierdzania chunków. Status weryfikacji pozostaje widoczny przy źródłach.")
        : MedCompare.Localization.DiagnosticText.Get("RAG używa tylko reviewed/verified. needs_review służą wyłącznie do przeglądu.");
    public string SourcesSummary
    {
        get
        {
            var approved = Results.Count(source => RagSourcePolicy.IsAllowed(source.ReviewStatus, AllowsUnreviewed));
            return MedCompare.Localization.DiagnosticText.Get("VisibleSourcesSummary",
                Results.Count, approved, Results.Count - approved, SourcePolicyNotice);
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
            StatusMessage = MedCompare.Presentation.UiLanguage.Current["Wpisz pytanie albo frazę do wyszukania."];
            return;
        }

        try
        {
            IsBusy = true;
            StatusMessage = MedCompare.Presentation.UiLanguage.Current["Wyszukiwanie źródeł w lokalnej bazie..."];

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
                    ? MedCompare.Localization.DiagnosticText.Get("Nie znaleziono źródeł pasujących do pytania i filtrów. Brak danych nie oznacza bezpieczeństwa.")
                    : MedCompare.Localization.DiagnosticText.Get("Nie znaleziono źródeł zgodnych z ręcznie zawężonym trybem reviewed/verified.")
                : MedCompare.Localization.DiagnosticText.Get("Znaleziono źródeł: {0}.", results.Count);
            GeneratedAnswer = MedCompare.Localization.DiagnosticText.Get("SourcesOnlyAnswer", StatusMessage);
        }
        catch (Exception ex)
        {
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Błąd wyszukiwania: {0}", ex.Message);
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
        StatusMessage = MedCompare.Presentation.UiLanguage.Current["Wyczyszczono."];
        GeneratedAnswer = string.Empty;
    }

    [RelayCommand(CanExecute = nameof(CanWork))]
    private async Task ChangeReviewStatusAsync(string? status)
    {
        if (SelectedResult is null)
        {
            StatusMessage = MedCompare.Presentation.UiLanguage.Current["Wybierz źródło do weryfikacji."];
            return;
        }

        try
        {
            IsBusy = true;
            await _reviewService.ReviewDocumentForChunkAsync(SelectedResult.Id, status ?? string.Empty, ReviewerName, ReviewNote);
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Dokument źródłowy oznaczono jako: {0}.", status);
            await SearchAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Nie udało się zmienić statusu: {0}", ex.Message);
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
            StatusMessage = MedCompare.Presentation.UiLanguage.Current["Wybrane źródło nie ma adresu URL."];
            return;
        }

        try
        {
            _documentLauncher.Open(SelectedResult.SourceUrl);
        }
        catch (Exception ex)
        {
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Nie udało się otworzyć źródła: {0}", ex.Message);
        }
    }

    [RelayCommand(CanExecute = nameof(CanWork), IncludeCancelCommand = true)]
    private async Task GenerateRagAnswerAsync(CancellationToken cancellationToken)
    {
        if (IsBusy) return;
        InteractionAssessment = string.Empty;
        if (string.IsNullOrWhiteSpace(Query) && !string.IsNullOrWhiteSpace(FirstMedication) && !string.IsNullOrWhiteSpace(SecondMedication))
            Query = MedCompare.Localization.DiagnosticText.Get("Czy można łączyć {0} z {1}?", FirstMedication, SecondMedication);
        WriteRagUiLog($"Generate requested. Existing results={Results.Count}.");
        if (string.IsNullOrWhiteSpace(Query))
        {
            GeneratedAnswer = string.Empty;
            StatusMessage = MedCompare.Presentation.UiLanguage.Current["Wpisz pytanie przed uruchomieniem RAG."];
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
                StatusMessage = MedCompare.Presentation.UiLanguage.Current["Rozpoznawanie leków i sprawdzanie pary w lokalnej bazie interakcji…"];
                try
                {
                    assessment = await AssessPairAsync(cancellationToken);
                    InteractionAssessment = assessment.Message;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    InteractionAssessment = MedCompare.Localization.DiagnosticText.Get("Nie udało się sprawdzić pary w bazie interakcji. Nie interpretuj tego jako braku interakcji.");
                    WriteRagUiLog("Interaction check failed.", ex);
                    throw;
                }
                if (assessment.Requested && !assessment.Resolved)
                {
                    Results.Clear();
                    SelectedResult = null;
                    StatusMessage = MedCompare.Presentation.UiLanguage.Current["Doprecyzuj parę leków. Nie wygenerowano odpowiedzi dla nierozpoznanego zestawu."];
                    GeneratedAnswer = assessment.Message;
                    return;
                }
            }
            StatusMessage = MedCompare.Presentation.UiLanguage.Current["Przygotowywanie lokalnych źródeł dla RAG..."];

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
                WriteRagUiLog("No allowed matching sources. Ollama call skipped.");
                StatusMessage = MedCompare.Localization.DiagnosticText.Get("NoEligibleSourcesStatus", Results.Count);
                GeneratedAnswer = MedCompare.Localization.DiagnosticText.Get("NoEligibleSourcesAnswer", SourcePolicyNotice);
                return;
            }

            var connection = await UpdateOllamaStatusAsync(cancellationToken);
            if (!connection.IsReady)
            {
                StatusMessage = MedCompare.Localization.DiagnosticText.Get("OllamaConnectionStatus", connection.Message);
                GeneratedAnswer = MedCompare.Localization.DiagnosticText.Get("NoModelAnswer", connection.Message);
                return;
            }
            cancellationToken.ThrowIfCancellationRequested();
            IsGenerating = true;
            var elapsed = Stopwatch.StartNew();
            RagActivity = MedCompare.Localization.DiagnosticText.Get("Oczekiwanie na odpowiedź modelu • 0 s");
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) => RagActivity = MedCompare.Localization.DiagnosticText.Get("Oczekiwanie na odpowiedź modelu • {0:0} s", elapsed.Elapsed.TotalSeconds);
            timer.Start();
            StatusMessage = MedCompare.Presentation.UiLanguage.Current["Redagowanie odpowiedzi przez Ollama na podstawie znalezionych źródeł..."];
            WriteRagUiLog($"Ollama call started. Approved sources={approvedSources.Count}.");
            var answer = await _ragAnswerService.GenerateAsync(Query, approvedSources, cancellationToken);
            WriteRagUiLog($"Ollama call completed. Findings={answer.Findings.Count}; insufficient={answer.InsufficientEvidence}.");
            DisplayAnswer(answer, approvedSources);
            try { await LoadMedicationOverviewAsync(answer.AnalyzedSubstances, cancellationToken); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { WriteRagUiLog("Medicine overview unavailable.", ex); MedicationOverview = MedCompare.Localization.DiagnosticText.Get("OverviewFailed"); }
            StatusMessage = answer.InsufficientEvidence
                ? (answer.ModelWasCalled ? MedCompare.Localization.DiagnosticText.Get("Model zgłosił brak wystarczających źródeł.") : MedCompare.Localization.DiagnosticText.Get("Brak dowodu odpowiadającego na pytanie. Ollama nie została wywołana."))
                : MedCompare.Localization.DiagnosticText.Get("Sprawdzono identyfikatory i dosłowność cytatów. Zgodność znaczenia wniosków wymaga oceny człowieka.");
            var citedSourceIds = answer.Findings.SelectMany(finding => finding.SourceIds).ToHashSet();
            if (approvedSources.Any(source => citedSourceIds.Contains(source.Id) && source.ReviewStatus == "needs_review"))
            {
                StatusMessage = MedCompare.Presentation.UiLanguage.Current["Odpowiedź modelu ze źródeł roboczych. Cytaty sprawdzone technicznie; treść i interpretacja wymagają weryfikacji."];
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            StatusMessage = MedCompare.Presentation.UiLanguage.Current["Generowanie anulowane. Wyszukane źródła pozostają dostępne."];
            GeneratedAnswer = StatusMessage;
        }
        catch (RagServiceException ex)
        {
            WriteRagUiLog("Generate failed.", ex);
            StatusMessage = ex.Message;
            GeneratedAnswer = MedCompare.Localization.DiagnosticText.Get("NoModelAnswer", ex.Message);
            if (ex.Kind is RagFailureKind.Connection or RagFailureKind.ModelMissing or RagFailureKind.Disabled)
                OllamaStatusText = ex.Message;
        }
        catch (Exception ex)
        {
            WriteRagUiLog("Generate failed.", ex);
            StatusMessage = MedCompare.Localization.DiagnosticText.Get("Lokalny RAG nie jest dostępny: {0}", ex.Message);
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
        { StatusMessage = MedCompare.Presentation.UiLanguage.Current["Usługa sprawdzania par nie jest dostępna."]; return; }
        if (string.IsNullOrWhiteSpace(Query) && !string.IsNullOrWhiteSpace(FirstMedication) && !string.IsNullOrWhiteSpace(SecondMedication))
            Query = MedCompare.Localization.DiagnosticText.Get("Czy można łączyć {0} z {1}?", FirstMedication, SecondMedication);
        IsBusy = true;
        try
        {
            var assessment = await AssessPairAsync();
            InteractionAssessment = assessment.Requested ? assessment.Message : MedCompare.Localization.DiagnosticText.Get("Podaj parę leków w pytaniu lub dwóch polach doprecyzowania.");
            StatusMessage = MedCompare.Presentation.UiLanguage.Current["Wykonano sprawdzenie lokalnego checkera. Ollama nie została wywołana."];
        }
        catch (Exception ex)
        {
            WriteRagUiLog("Standalone pair check failed.", ex);
            InteractionAssessment = MedCompare.Localization.DiagnosticText.Get("Nie udało się sprawdzić pary. Brak wyniku nie oznacza bezpieczeństwa.");
            StatusMessage = MedCompare.Presentation.UiLanguage.Current["Błąd sprawdzania pary w bazie interakcji."];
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
            if (sources.Count == 0)
            {
                // Keep individual 4.5 documents visible even when none explicitly covers the pair.
                // Pair qualification is retained for generation; this is not evidence of safety.
                sources = await _ragRetriever.RetrieveAsync(substance.Name,new RagRetrievalOptions
                { Limit=10,IncludeNeedsReview=options.IncludeNeedsReview,ProductName=options.ProductName,SectionNumber="4.5" },cancellationToken);
            }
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
