using System.Globalization;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace MedCompare.Localization;

/// <summary>Application-owned messages only. Clinical quotations, identifiers and dataset values remain verbatim.</summary>
public static partial class DiagnosticText
{
    private static string _language = "pl";
    public static string Language
    {
        get => Volatile.Read(ref _language);
        set => Volatile.Write(ref _language, value == "en" ? "en" : "pl");
    }

    public static string Get(string key, params object?[] arguments)
    {
        var template = Messages.TryGetValue(key, out var message)
            ? Language == "en" ? message.En : message.Pl
            : key;
        return arguments.Length == 0 ? template
            : string.Format(CultureInfo.GetCultureInfo(Language == "en" ? "en-US" : "pl-PL"), template, arguments);
    }

    // Existing status values may have been produced before the user switched languages.
    // Match complete, explicitly registered messages only; never translate arbitrary substrings or clinical text.
    public static string TranslateExisting(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 65536) return value;
        // Initialise trusted templates outside the per-message matching budget.
        _ = Templates.Value;
        return TranslateExisting(value, 0, Stopwatch.GetTimestamp());
    }
    private static string TranslateExisting(string value, int depth, long started)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 65536 || depth > 3
            || Stopwatch.GetElapsedTime(started) > TimeSpan.FromMilliseconds(100)) return value;
        if (ExistingMessages.Value.TryGetValue(value, out var fixedMessage))
            return Language == "en" ? fixedMessage.En : fixedMessage.Pl;
        foreach (var template in Templates.Value)
        {
            if (Stopwatch.GetElapsedTime(started) > TimeSpan.FromMilliseconds(100)) return value;
            if (template.Language != Language) continue;
            Match match;
            try { match = template.Pattern.Match(value); }
            catch (RegexMatchTimeoutException) { return value; }
            if (!match.Success) continue;
            var arguments = template.Indices.Select(i => (object?)TranslateExisting(match.Groups["p" + i].Value, depth + 1, started)).ToArray();
            return string.Format(CultureInfo.InvariantCulture, template.Target, arguments);
        }
        if (value.Contains('\n'))
            return string.Join("\n", value.Split('\n').Select(line =>
            {
                var hasCr = line.EndsWith('\r');
                var translated = TranslateExisting(hasCr ? line[..^1] : line, depth + 1, started);
                return translated + (hasCr ? "\r" : "");
            }));
        return value;
    }

    private sealed record Template(Regex Pattern, string Target, int[] Indices, string Language);
    private static readonly Lazy<Dictionary<string, (string Pl, string En)>> ExistingMessages = new(() =>
    {
        var result = new Dictionary<string, (string Pl, string En)>(StringComparer.Ordinal);
        foreach (var message in RegisteredMessages)
        {
            if (Placeholder().IsMatch(message.Pl) || Placeholder().IsMatch(message.En)) continue;
            result.TryAdd(message.Pl, message);
            result.TryAdd(message.En, message);
        }
        return result;
    });

    private static readonly Lazy<Template[]> Templates = new(() =>
    {
        var result = new List<Template>();
        foreach (var message in RegisteredMessages)
        {
            Add(message.Pl, message.En, "en");
            Add(message.En, message.Pl, "pl");
        }
        return result.OrderByDescending(t => t.Pattern.ToString().Length).ToArray();

        void Add(string source, string target, string language)
        {
            var slots = Placeholder().Matches(source);
            if (slots.Count == 0) return;
            var pattern = new StringBuilder("\\A");
            var indices = new HashSet<int>();
            var end = 0;
            foreach (Match slot in slots)
            {
                pattern.Append(Regex.Escape(source[end..slot.Index]));
                var index = int.Parse(slot.Groups[1].Value, CultureInfo.InvariantCulture);
                pattern.Append("(?<p").Append(index).Append(">.*?)");
                indices.Add(index);
                end = slot.Index + slot.Length;
            }
            pattern.Append(Regex.Escape(source[end..])).Append("\\z");
            // Captures are already formatted numbers/dates: do not apply numeric format strings again.
            var targetWithoutFormats = Placeholder().Replace(target, m => "{" + m.Groups[1].Value + "}");
            // .NET 10 NonBacktracking can lose a capture before trailing newlines.
            // Use bounded matching and retain the original value on timeout instead of dropping an argument.
            result.Add(new(new Regex(pattern.ToString(), RegexOptions.Singleline | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(20)),
                targetWithoutFormats, Enumerable.Range(0, indices.Max() + 1).ToArray(), language));
        }
    });

    private static IEnumerable<(string Pl, string En)> RegisteredMessages => Messages.Values;

    [GeneratedRegex(@"\{(\d+)(?:,[^:}]+)?(?::[^}]+)?\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();

    private static readonly Dictionary<string, (string Pl, string En)> Messages = new(StringComparer.Ordinal)
    {
        ["OverviewIndications"]=("Zastosowanie — fragment ChPL:","Use — SmPC excerpt:"),
        ["OverviewAction"]=("Działanie — fragment ChPL:","Action — SmPC excerpt:"),
        ["OverviewSources"]=("Źródła opisu leku (nie dowód interakcji):","Medicine overview sources (not interaction evidence):"),
        ["OverviewMissing"]=("Brak dopasowanego krótkiego fragmentu 4.1/5.1. Opis nie został dopowiedziany.","No matching short section 4.1/5.1 excerpt. No description was invented."),
        ["OverviewNotice"]=("Krótko o lekach — fragmenty źródeł, nie zalecenie stosowania ani ocena bezpieczeństwa pary.","About the medicines — source excerpts, not a treatment recommendation or pair safety assessment."),
        ["OverviewFailed"]=("Opis leków chwilowo niedostępny. Odpowiedź o interakcji pozostaje poniżej.","Medicine overview is temporarily unavailable. The interaction answer remains below."),
        ["AnalyzedInteractionSet"] = ("Wspólnie analizowane substancje: {0}", "Substances analysed together: {0}"),
        ["InconsistentInteractionContext"] = ("Źródła wskazują różne lub niepełne zestawy substancji. Doprecyzuj oba leki; nie wygenerowano odpowiedzi dla pojedynczej strony.", "Sources contain conflicting or incomplete substance sets. Clarify both medicines; no single-sided answer was generated."),
        ["SourcesOnlyAnswer"] = ("Wykonano tylko wyszukiwanie źródeł — Ollama nie została wywołana. Aby wygenerować odpowiedź, użyj przycisku „Zapytaj Ollama (RAG)”.\n\n{0}", "Only source retrieval was performed — Ollama was not called. To generate an answer, use “Ask Ollama (RAG)”.\n\n{0}"),
        ["NoEligibleSourcesStatus"] = ("Znalezione źródła: {0}; dopuszczone do RAG: 0. Model nie został wywołany. Widoczne dokumenty wymagają weryfikacji albo zmiany filtrów.", "Sources found: {0}; eligible for RAG: 0. The model was not called. Review the visible documents or change the filters."),
        ["NoEligibleSourcesAnswer"] = ("Ollama nie została wywołana: brak źródeł dopuszczonych w bieżącym trybie, pasujących do pytania i filtrów. {0} Sprawdź filtry, nazwę produktu i dostępność dokumentów. To komunikat aplikacji, nie odpowiedź modelu.", "Ollama was not called: no eligible sources match the current question and filters. {0} Check filters, product name and document availability. This is an application message, not a model answer."),
        ["OllamaConnectionStatus"] = ("{0} Możesz nadal przeglądać wyszukane źródła.", "{0} You can still inspect the retrieved sources."),
        ["NoModelAnswer"] = ("Nie uzyskano odpowiedzi modelu. {0}", "No model answer was received. {0}"),
        ["AvailableFullNames"] = ("Dostępne pełne nazwy do wyboru: {0}", "Available full names to choose from: {0}"),
        ["DuplicateSubstanceMessage"] = ("{0}\nRozpoznano tę samą substancję w obu pozycjach. To możliwe dublowanie dawki, nie brak ryzyka; checker par nie ocenia takiego przypadku.", "{0}\nThe same substance was identified in both positions. This may duplicate a dose and does not imply absence of risk; the pair checker does not assess this case."),
        ["CheckerAssessment"] = ("CHECKER INTERAKCJI — wynik bazy, nie odpowiedź Ollama\n{0}\n\n{1}\nMajor/Moderate opisuje poziom interakcji, nie jest automatycznym rozstrzygnięciem przeciwwskazania. Interpretację należy porównać z ChPL.", "INTERACTION CHECKER — database result, not an Ollama answer\n{0}\n\n{1}\nMajor/Moderate describes interaction severity, not an automatic contraindication assessment. Compare the interpretation with the SmPC."),
        ["AtcClassEvidenceBasis"] = ("Reguła grupowa ChPL: {0} → NLPZ (M01A). Dotyczy stosowania ogólnoustrojowego; potwierdź postać i drogę podania. Nie jest to bezpośrednio opisana para ani automatyczna ocena przeciwwskazania.", "SmPC class rule: {0} → NSAIDs (M01A). Applies to systemic use; confirm the formulation and administration route. This is not a directly documented pair or an automatic contraindication assessment."),
        ["AtcMappingSources"] = ("{0}\nŹródła mapowania ATC: {1}", "{0}\nATC mapping sources: {1}"),
        ["LegacyIcdLanguageUnavailable"] = ("Ta kopia bazy nie zawiera angielskiego wydania ICD. Dane legacy nie zostaną pokazane jako angielskie. Wybierz profil z importem PL/EN.", "This database copy does not contain the English ICD release. Legacy records will not be presented as English. Select a profile with the PL/EN import."),
        ["Missing DefaultConnection connection string."] = ("Brakuje ciągu połączenia DefaultConnection.", "Missing DefaultConnection connection string."),
        ["Wybierz plik kopii zapasowej."] = ("Wybierz plik kopii zapasowej.", "Choose a backup file."),
        ["Cannot ingest ChPL document without parsed sections."] = ("Nie można importować ChPL bez rozpoznanych sekcji.", "Cannot ingest ChPL document without parsed sections."),
        ["Cannot ingest ChPL document without non-empty parsed sections."] = ("Nie można importować ChPL bez niepustych rozpoznanych sekcji.", "Cannot ingest ChPL document without non-empty parsed sections."),
        ["Each component must have a source name."] = ("Każdy składnik wymaga nazwy źródłowej.", "Each component must have a source name."),
        ["Supported ICD languages: pl, en."] = ("Obsługiwane języki ICD: pl, en.", "Supported ICD languages: pl, en."),
        ["Unsupported ICD language."] = ("Nieobsługiwany język ICD.", "Unsupported ICD language."),
        ["Interaction found between {0} and {1}. Severity: {2}. Match: {3}. Verify clinically."] = ("Rozpoznano interakcję między {0} a {1}. Ryzyko: {2}. Dopasowanie: {3}. Zweryfikuj klinicznie.", "Interaction found between {0} and {1}. Severity: {2}. Match: {3}. Verify clinically."),
        ["ID match"] = ("Dopasowanie po ID", "ID match"),
        ["name fallback"] = ("Dopasowanie po nazwie", "name fallback"),
        ["VisibleSourcesSummary"] = ("Widoczne: {0}. Dopuszczone do odpowiedzi modelu: {1}. Wykluczone z generowania: {2}. {3}", "Visible: {0}. Eligible for model answers: {1}. Excluded from generation: {2}. {3}"),
        ["DatabaseCountsSummary"] = ("Leki: {0:N0} | Substancje: {1:N0} | Powiązania: {2:N0} | Interakcje: {3:N0}", "Drugs: {0:N0} | Substances: {1:N0} | Relationships: {2:N0} | Interactions: {3:N0}"),
        ["HistorySavedSummary"] = ("{0} Zapisano w historii.", "{0} Saved to history."),
        ["HistoryFailedSummary"] = ("{0} Nie udało się zapisać historii. Wynik pozostaje dostępny; możesz wyeksportować raport.", "{0} Could not save history. The result remains available; you can export a report."),
        ["AmbiguousSubstanceSummary"] = ("Nie można jednoznacznie dopasować substancji „{0}”: {1}. Nie wybieramy rekordu automatycznie. Wyszukaj konkretny preparat i wybierz wykrytą substancję z lokalnym ID albo zweryfikuj dane źródłowe. Brak dopasowania nie oznacza braku interakcji ani bezpieczeństwa połączenia.", "Cannot unambiguously match substance “{0}”: {1}. No record is selected automatically. Find a specific product and select its detected substance with a local ID, or verify the source data. A missing match does not establish the absence of an interaction or the safety of a combination."),
        ["UnresolvedCompositionSummary"] = ("Nie udało się jednoznacznie rozpoznać składu dla: {0}. Podaj substancję czynną lub pełną nazwę produktu z lokalnego słownika.", "Could not unambiguously resolve the composition for: {0}. Enter an active substance or the full product name from the local dictionary."),
        ["ImportFinishedSummary"] = ("{0}Zapisano: {1}, pominięto: {2}, błędy: {3}.", "{0}Imported: {1}, skipped: {2}, failed: {3}."),
        ["CounterRefreshFailedSummary"] = ("{0} Nie udało się odświeżyć liczników: {1}", "{0} Could not refresh counts: {1}"),
        ["DataImportSummary"] = ("{0}: {1} | Plik: {2} | Rekordy: {3:N0} | Import: {4:yyyy-MM-dd HH:mm}", "{0}: {1} | File: {2} | Records: {3:N0} | Imported: {4:yyyy-MM-dd HH:mm}"),
        ["ChplSavedSummary"] = ("Zapisano do Knowledge Base. Dokument ID: {0}. Sekcje: {1}. Fragmenty: {2}. Status: {3}.", "Saved to the knowledge base. Document ID: {0}. Sections: {1}. Passages: {2}. Status: {3}."),
        ["Nie można uruchomić aplikacji. Szczegóły zapisano w startup-error.log.\n\n{0}"] = ("Nie można uruchomić aplikacji. Szczegóły zapisano w startup-error.log.\n\n{0}", "The application could not start. Details were saved in startup-error.log.\n\n{0}"),
        ["Błąd uruchamiania"] = ("Błąd uruchamiania", "Startup error"),
        ["Nieobsłużony błąd aplikacji. Szczegóły zapisano w startup-error.log.\n\n{0}"] = ("Nieobsłużony błąd aplikacji. Szczegóły zapisano w startup-error.log.\n\n{0}", "Unhandled application error. Details were saved in startup-error.log.\n\n{0}"),
        ["Błąd aplikacji"] = ("Błąd aplikacji", "Application error"),
        ["Rozwiń menu"] = ("Rozwiń menu", "Expand menu"),
        ["Zwiń menu"] = ("Zwiń menu", "Collapse menu"),
        ["Rozwiń menu nawigacyjne"] = ("Rozwiń menu nawigacyjne", "Expand navigation menu"),
        ["Zwiń menu nawigacyjne"] = ("Zwiń menu nawigacyjne", "Collapse navigation menu"),
        ["Nie wykryto sekcji ChPL. Dokument może wymagać OCR lub ręcznego importu."] = ("Nie wykryto sekcji ChPL. Dokument może wymagać OCR lub ręcznego importu.", "No SmPC sections detected. The document may require OCR or manual import."),
        ["Nieprawidłowy status review."] = ("Nieprawidłowy status review.", "Invalid review status."),
        ["Podaj osobę weryfikującą."] = ("Podaj osobę weryfikującą.", "Enter the reviewer's name."),
        ["Wybrano produkt RPL: {0}. Możesz pobrać ChPL z linku lub wybrać lokalny PDF."] = ("Wybrano produkt RPL: {0}. Możesz pobrać ChPL z linku lub wybrać lokalny PDF.", "RPL product selected: {0}. Download its SmPC or choose a local PDF."),
        ["Nie wykryto sekcji ChPL. PDF może być skanem; aplikacja nie ma OCR. Sprawdź surowy tekst."] = ("Nie wykryto sekcji ChPL po ekstrakcji tekstu/OCR. Sprawdź surowy tekst i jakość dokumentu.", "No SmPC sections detected after text extraction/OCR. Check the raw text and document quality."),
        ["Wykryto sekcje: {0}. Liczba znaków: {1:N0}."] = ("Wykryto sekcje: {0}. Liczba znaków: {1:N0}.", "Sections detected: {0}. Characters: {1:N0}."),
        ["Ten dokument jest już w Knowledge Base. ID dokumentu: {0}."] = ("Ten dokument jest już w Knowledge Base. ID dokumentu: {0}.", "This document is already in the knowledge base. Document ID: {0}."),
        ["Zapisano do Knowledge Base. Dokument ID: {0}. "] = ("Zapisano do Knowledge Base. Dokument ID: {0}. ", "Saved to the knowledge base. Document ID: {0}. "),
        ["Nie znaleziono pliku PDF. Wybierz istniejący plik."] = ("Nie znaleziono pliku PDF. Wybierz istniejący plik.", "PDF file not found. Choose an existing file."),
        ["Brak dostępu do pliku lub katalogu. Sprawdź uprawnienia."] = ("Brak dostępu do pliku lub katalogu. Sprawdź uprawnienia.", "Access to the file or directory was denied. Check permissions."),
        ["Nie udało się pobrać ChPL. Sprawdź połączenie i adres dokumentu."] = ("Nie udało się pobrać ChPL. Sprawdź połączenie i adres dokumentu.", "Could not download the SmPC. Check your connection and document URL."),
        ["Nie udało się przetworzyć ChPL: {0}"] = ("Nie udało się przetworzyć ChPL: {0}", "Could not process the SmPC: {0}"),
        ["Zapisano JSON: {0}"] = ("Zapisano JSON: {0}", "JSON saved: {0}"),
        ["Nie udało się zapisać JSON: {0}"] = ("Nie udało się zapisać JSON: {0}", "Could not save JSON: {0}"),
        ["Błąd eksportu"] = ("Błąd eksportu", "Export error"),
        ["Zapisano CSV: {0}"] = ("Zapisano CSV: {0}", "CSV saved: {0}"),
        ["Nie udało się zapisać CSV: {0}"] = ("Nie udało się zapisać CSV: {0}", "Could not save CSV: {0}"),
        ["Link ChPL musi być prawidłowym adresem HTTP lub HTTPS."] = ("Link ChPL musi być prawidłowym adresem HTTP lub HTTPS.", "The SmPC link must be a valid HTTP or HTTPS address."),
        ["Serwer ChPL zwrócił HTTP {0} ({1})."] = ("Serwer ChPL zwrócił HTTP {0} ({1}).", "The SmPC server returned HTTP {0} ({1})."),
        ["Link nie zwrócił pliku PDF ChPL. Wklej bezpośredni link do PDF, a nie stronę internetową."] = ("Link nie zwrócił pliku PDF ChPL. Wklej bezpośredni link do PDF, a nie stronę internetową.", "The link did not return an SmPC PDF. Paste a direct PDF link, not a web page."),
        ["Wpisz co najmniej 2 znaki; podpowiedzi obejmują substancje i nazwy handlowe z rozpoznanym składem."] = ("Wpisz co najmniej 2 znaki; podpowiedzi obejmują substancje i nazwy handlowe z rozpoznanym składem.", "Enter at least 2 characters; suggestions include substances and brands with a resolved composition."),
        ["Indeks wektorowy: zbuduj lub uaktualnij przed pierwszym użyciem."] = ("Indeks wektorowy: zbuduj lub uaktualnij przed pierwszym użyciem.", "Vector index: build or update before first use."),
        ["Brak podpowiedzi dla wpisanej nazwy. Nie oznacza to braku leku ani interakcji."] = ("Brak podpowiedzi dla wpisanej nazwy. Nie oznacza to braku leku ani interakcji.", "No suggestions for this name. This does not establish that the drug or interaction is absent."),
        ["Wybierz podpowiedź, aby wstawić dokładną nazwę z bazy."] = ("Wybierz podpowiedź, aby wstawić dokładną nazwę z bazy.", "Select a suggestion to insert the exact database name."),
        ["Nie udało się pobrać podpowiedzi. Możesz wpisać pełną nazwę ręcznie."] = ("Nie udało się pobrać podpowiedzi. Możesz wpisać pełną nazwę ręcznie.", "Could not load suggestions. You can enter the full name manually."),
        ["Sprawdzanie źródeł i zgodności indeksu z bazą oraz modelem…"] = ("Sprawdzanie źródeł i zgodności indeksu z bazą oraz modelem…", "Checking sources and index compatibility with the database and model…"),
        ["Nie udało się sprawdzić indeksu: {0}. Sprawdź model embeddingów i wskazaną bazę."] = ("Nie udało się sprawdzić indeksu: {0}. Sprawdź model embeddingów i wskazaną bazę.", "Could not inspect the index: {0}. Check the embedding model and selected database."),
        ["Odczytywanie źródeł i szukanie brakujących wektorów. Duża baza może wymagać chwili; możesz anulować."] = ("Odczytywanie źródeł i szukanie brakujących wektorów. Duża baza może wymagać chwili; możesz anulować.", "Reading sources and finding missing vectors. A large database may take a while; you can cancel."),
        ["Indeksowanie anulowane. Ukończone partie zachowano; można wznowić."] = ("Indeksowanie anulowane. Ukończone partie zachowano; można wznowić.", "Indexing cancelled. Completed batches were retained; indexing can be resumed."),
        ["Nie udało się zbudować indeksu: {0}. FTS nadal dostępne."] = ("Nie udało się zbudować indeksu: {0}. FTS nadal dostępne.", "Could not build the index: {0}. FTS remains available."),
        ["Połączenie z Ollama nie zostało jeszcze sprawdzone."] = ("Połączenie z Ollama nie zostało jeszcze sprawdzone.", "The Ollama connection has not been checked yet."),
        ["Nie udało się sprawdzić połączenia: {0}"] = ("Nie udało się sprawdzić połączenia: {0}", "Could not check the connection: {0}"),
        ["Sprawdzanie Ollama i dostępności modelu..."] = ("Sprawdzanie Ollama i dostępności modelu...", "Checking Ollama and model availability..."),
        ["Sprawdzanie połączenia anulowane."] = ("Sprawdzanie połączenia anulowane.", "Connection check cancelled."),
        ["RAG korzysta także z needs_review — bez ręcznego zatwierdzania chunków. Status weryfikacji pozostaje widoczny przy źródłach."] = ("RAG korzysta także z needs_review — bez ręcznego zatwierdzania chunków. Status weryfikacji pozostaje widoczny przy źródłach.", "RAG also uses needs_review sources without manual passage approval. Review status remains visible beside sources."),
        ["RAG używa tylko reviewed/verified. needs_review służą wyłącznie do przeglądu."] = ("RAG używa tylko reviewed/verified. needs_review służą wyłącznie do przeglądu.", "RAG uses reviewed/verified sources only. needs_review sources are available for inspection only."),
        ["Nie znaleziono źródeł pasujących do pytania i filtrów. Brak danych nie oznacza bezpieczeństwa."] = ("Nie znaleziono źródeł pasujących do pytania i filtrów. Brak danych nie oznacza bezpieczeństwa.", "No sources match the question and filters. Missing data does not establish safety."),
        ["Nie znaleziono źródeł zgodnych z ręcznie zawężonym trybem reviewed/verified."] = ("Nie znaleziono źródeł zgodnych z ręcznie zawężonym trybem reviewed/verified.", "No sources match the manually restricted reviewed/verified mode."),
        ["Znaleziono źródeł: {0}."] = ("Znaleziono źródeł: {0}.", "Sources found: {0}."),
        ["Wykonano tylko wyszukiwanie źródeł — Ollama nie została wywołana. "] = ("Wykonano tylko wyszukiwanie źródeł — Ollama nie została wywołana. ", "Only source retrieval was performed — Ollama was not called. "),
        ["Aby wygenerować odpowiedź, użyj przycisku „Zapytaj Ollama (RAG)”.\n\n"] = ("Aby wygenerować odpowiedź, użyj przycisku „Zapytaj Ollama (RAG)”.\n\n", "To generate an answer, use “Ask Ollama (RAG)”.\n\n"),
        ["Błąd wyszukiwania: {0}"] = ("Błąd wyszukiwania: {0}", "Search failed: {0}"),
        ["Dokument źródłowy oznaczono jako: {0}."] = ("Dokument źródłowy oznaczono jako: {0}.", "Source document marked as: {0}."),
        ["Nie udało się zmienić statusu: {0}"] = ("Nie udało się zmienić statusu: {0}", "Could not change review status: {0}"),
        ["Nie udało się otworzyć źródła: {0}"] = ("Nie udało się otworzyć źródła: {0}", "Could not open source: {0}"),
        ["Czy można łączyć {0} z {1}?"] = ("Czy można łączyć {0} z {1}?", "Can {0} be combined with {1}?"),
        ["Nie udało się sprawdzić pary w bazie interakcji. Nie interpretuj tego jako braku interakcji."] = ("Nie udało się sprawdzić pary w bazie interakcji. Nie interpretuj tego jako braku interakcji.", "Could not check the pair in the interaction database. Do not interpret this as an absence of interactions."),
        ["Znalezione źródła: {0}; dopuszczone do RAG: 0. "] = ("Znalezione źródła: {0}; dopuszczone do RAG: 0. ", "Sources found: {0}; eligible for RAG: 0. "),
        ["Model nie został wywołany. Widoczne dokumenty wymagają weryfikacji albo zmiany filtrów."] = ("Model nie został wywołany. Widoczne dokumenty wymagają weryfikacji albo zmiany filtrów.", "The model was not called. Review the visible documents or change the filters."),
        ["Ollama nie została wywołana: brak źródeł dopuszczonych w bieżącym trybie, pasujących do pytania i filtrów. "] = ("Ollama nie została wywołana: brak źródeł dopuszczonych w bieżącym trybie, pasujących do pytania i filtrów. ", "Ollama was not called: no eligible sources match the current question and filters. "),
        ["Sprawdź filtry, nazwę produktu i dostępność dokumentów. "] = ("Sprawdź filtry, nazwę produktu i dostępność dokumentów. ", "Check filters, product name and document availability. "),
        ["To komunikat aplikacji, nie odpowiedź modelu."] = ("To komunikat aplikacji, nie odpowiedź modelu.", "This is an application message, not a model answer."),
        [" Możesz nadal przeglądać wyszukane źródła."] = (" Możesz nadal przeglądać wyszukane źródła.", " You can still inspect the retrieved sources."),
        ["Nie uzyskano odpowiedzi modelu. "] = ("Nie uzyskano odpowiedzi modelu. ", "No model answer was received. "),
        ["Oczekiwanie na odpowiedź modelu • 0 s"] = ("Oczekiwanie na odpowiedź modelu • 0 s", "Waiting for the model • 0 s"),
        ["Oczekiwanie na odpowiedź modelu • {0:0} s"] = ("Oczekiwanie na odpowiedź modelu • {0:0} s", "Waiting for the model • {0:0} s"),
        ["Model zgłosił brak wystarczających źródeł."] = ("Model zgłosił brak wystarczających źródeł.", "The model reported insufficient sources."),
        ["Brak dowodu odpowiadającego na pytanie. Ollama nie została wywołana."] = ("Brak dowodu odpowiadającego na pytanie. Ollama nie została wywołana.", "No evidence answers the question. Ollama was not called."),
        ["Sprawdzono identyfikatory i dosłowność cytatów. Zgodność znaczenia wniosków wymaga oceny człowieka."] = ("Sprawdzono identyfikatory i dosłowność cytatów. Zgodność znaczenia wniosków wymaga oceny człowieka.", "Source identifiers and verbatim quotations were checked. A person must assess whether the conclusions are supported in meaning."),
        ["Brak wystarczających dowodów dotyczących tej odpowiedzi w dostarczonych fragmentach. Sprawdź ręcznie sekcję 4.5 ChPL i wynik checkera. Brak dowodu nie oznacza bezpieczeństwa. To komunikat aplikacji, nie odpowiedź modelu."] = ("Brak wystarczających dowodów dotyczących tej odpowiedzi w dostarczonych fragmentach. Sprawdź ręcznie sekcję 4.5 ChPL i wynik checkera. Brak dowodu nie oznacza bezpieczeństwa. To komunikat aplikacji, nie odpowiedź modelu.", "The supplied passages do not contain sufficient evidence for this answer. Check SmPC section 4.5 and the checker result manually. Missing evidence does not establish safety. This is an application message, not a model answer."),
        ["UWAGA: odpowiedź oparta również na źródłach needs_review — treść niezweryfikowana.\n\n"] = ("UWAGA: odpowiedź oparta również na źródłach needs_review — treść niezweryfikowana.\n\n", "WARNING: the answer also uses needs_review sources — content has not been verified.\n\n"),
        ["Lokalny RAG nie jest dostępny: {0}"] = ("Lokalny RAG nie jest dostępny: {0}", "Local RAG is unavailable: {0}"),
        ["Podaj parę leków w pytaniu lub dwóch polach doprecyzowania."] = ("Podaj parę leków w pytaniu lub dwóch polach doprecyzowania.", "Enter a drug pair in the question or in the two clarification fields."),
        ["Nie udało się sprawdzić pary. Brak wyniku nie oznacza bezpieczeństwa."] = ("Nie udało się sprawdzić pary. Brak wyniku nie oznacza bezpieczeństwa.", "Could not check the pair. A missing result does not establish safety."),
        ["ICD-11 2026-01 · PL PRERELEASE — tłumaczenie przed publikacją; nie traktuj jako zatwierdzonej wersji PL."] = ("ICD-11 2026-01 · PL PRERELEASE — tłumaczenie przed publikacją; nie traktuj jako zatwierdzonej wersji PL.", "ICD-11 2026-01 · PL PRERELEASE — pre-publication translation; do not treat as an approved Polish release."),
        ["Nie wykonano jeszcze sprawdzenia interakcji."] = ("Nie wykonano jeszcze sprawdzenia interakcji.", "No interaction check has been performed yet."),
        ["Zmieniono listę substancji. Sprawdź interakcje ponownie."] = ("Zmieniono listę substancji. Sprawdź interakcje ponownie.", "The substance list changed. Check interactions again."),
        ["Checker jest zajęty. Spróbuj ponownie po zakończeniu operacji."] = ("Checker jest zajęty. Spróbuj ponownie po zakończeniu operacji.", "The checker is busy. Try again after the operation finishes."),
        ["Nie dodano niepełnego lub niejednoznacznego składu."] = ("Nie dodano niepełnego lub niejednoznacznego składu.", "An incomplete or ambiguous composition was not added."),
        ["Zmieniono katalog. Wyczyść przypadek i wybierz produkty ponownie."] = ("Zmieniono katalog. Wyczyść przypadek i wybierz produkty ponownie.", "The catalogue changed. Clear the case and select the products again."),
        ["Ten produkt jest już dodany. Nie powielono składu."] = ("Ten produkt jest już dodany. Nie powielono składu.", "This product has already been added. Its composition was not duplicated."),
        ["Dodano skład: {0}. Sprawdź interakcje osobnym przyciskiem."] = ("Dodano skład: {0}. Sprawdź interakcje osobnym przyciskiem.", "Composition added: {0}. Run the interaction check separately."),
        ["Wpisz nazwę leku."] = ("Wpisz nazwę leku.", "Enter a drug name."),
        ["Wyszukiwanie w lokalnym słowniku leków…"] = ("Wyszukiwanie w lokalnym słowniku leków…", "Searching the local drug dictionary…"),
        ["Nie znaleziono leku w lokalnym słowniku. Dodaj substancję czynną ręcznie."] = ("Nie znaleziono leku w lokalnym słowniku. Dodaj substancję czynną ręcznie.", "Drug not found in the local dictionary. Add the active substance manually."),
        ["Błąd wyszukiwania leku: {0}. Spróbuj ponownie."] = ("Błąd wyszukiwania leku: {0}. Spróbuj ponownie.", "Drug search failed: {0}. Try again."),
        ["Wpisz nazwę substancji czynnej."] = ("Wpisz nazwę substancji czynnej.", "Enter an active substance name."),
        ["Nie znaleziono substancji czynnej. Sprawdź nazwę."] = ("Nie znaleziono substancji czynnej. Sprawdź nazwę.", "Active substance not found. Check the name."),
        ["Błąd dodawania substancji: {0}. Spróbuj ponownie."] = ("Błąd dodawania substancji: {0}. Spróbuj ponownie.", "Could not add substance: {0}. Try again."),
        ["Najpierw wybierz wykrytą substancję czynną."] = ("Najpierw wybierz wykrytą substancję czynną.", "Select a detected active substance first."),
        ["Brak wykrytych substancji do dodania."] = ("Brak wykrytych substancji do dodania.", "No detected substances to add."),
        ["Substancja jest już na liście: {0}."] = ("Substancja jest już na liście: {0}.", "This substance is already listed: {0}."),
        ["Wybierz substancję do usunięcia."] = ("Wybierz substancję do usunięcia.", "Select a substance to remove."),
        ["Usunięto substancję czynną."] = ("Usunięto substancję czynną.", "Active substance removed."),
        ["Do sprawdzenia interakcji wymagane są co najmniej dwie substancje czynne."] = ("Do sprawdzenia interakcji wymagane są co najmniej dwie substancje czynne.", "At least two active substances are required to check interactions."),
        ["Nie znaleziono znanej interakcji w lokalnej bazie. Brak danych nie oznacza, że połączenie jest bezpieczne."] = ("Nie znaleziono znanej interakcji w lokalnej bazie. Brak danych nie oznacza, że połączenie jest bezpieczne.", "No known interaction found in the local database. Missing data does not establish that the combination is safe."),
        ["Znalezione interakcje: {0}. Najwyższe ryzyko: {1}."] = ("Znalezione interakcje: {0}. Najwyższe ryzyko: {1}.", "Interactions found: {0}. Highest severity: {1}."),
        [" Nie udało się zapisać historii. Wynik pozostaje dostępny; możesz wyeksportować raport."] = (" Nie udało się zapisać historii. Wynik pozostaje dostępny; możesz wyeksportować raport.", " Could not save history. The result remains available; you can export a report."),
        ["Nie udało się sprawdzić interakcji. Wyniki nie są dostępne."] = ("Nie udało się sprawdzić interakcji. Wyniki nie są dostępne.", "Could not check interactions. Results are unavailable."),
        ["Błąd sprawdzania interakcji: {0}. Spróbuj ponownie."] = ("Błąd sprawdzania interakcji: {0}. Spróbuj ponownie.", "Interaction check failed: {0}. Try again."),
        ["Zapisano raport: {0}"] = ("Zapisano raport: {0}", "Report saved: {0}"),
        ["Błąd eksportu raportu: {0}"] = ("Błąd eksportu raportu: {0}", "Report export failed: {0}"),
        ["rekordy o tej nazwie mają różne identyfikatory DDInter"] = ("rekordy o tej nazwie mają różne identyfikatory DDInter", "records with this name have different DDInter identifiers"),
        ["wśród rekordów o tej nazwie brakuje identyfikatora DDInter potrzebnego do potwierdzenia tożsamości"] = ("wśród rekordów o tej nazwie brakuje identyfikatora DDInter potrzebnego do potwierdzenia tożsamości", "a DDInter identifier needed to confirm identity is missing among records with this name"),
        ["identyfikator DDInter wśród rekordów o tej nazwie ma nieprawidłowy format"] = ("identyfikator DDInter wśród rekordów o tej nazwie ma nieprawidłowy format", "a DDInter identifier among records with this name has an invalid format"),
        ["ten sam klucz wyszukiwania wskazuje różne nazwy substancji"] = ("ten sam klucz wyszukiwania wskazuje różne nazwy substancji", "the same lookup key refers to different substance names"),
        ["Nie można jednoznacznie dopasować substancji „{0}”: {1}. "] = ("Nie można jednoznacznie dopasować substancji „{0}”: {1}. ", "Cannot unambiguously match substance “{0}”: {1}. "),
        ["Nie wybieramy rekordu automatycznie. Wyszukaj konkretny preparat i wybierz wykrytą substancję z lokalnym ID albo zweryfikuj dane źródłowe. "] = ("Nie wybieramy rekordu automatycznie. Wyszukaj konkretny preparat i wybierz wykrytą substancję z lokalnym ID albo zweryfikuj dane źródłowe. ", "No record is selected automatically. Find a specific product and select its detected substance with a local ID, or verify the source data. "),
        ["Brak dopasowania nie oznacza braku interakcji ani bezpieczeństwa połączenia."] = ("Brak dopasowania nie oznacza braku interakcji ani bezpieczeństwa połączenia.", "A missing match does not establish the absence of an interaction or the safety of a combination."),
        ["Nie udało się zainicjować wyszukiwarki Polish Registry."] = ("Nie udało się zainicjować wyszukiwarki Polish Registry.", "Could not initialise Polish Registry search."),
        ["Błąd konfiguracji widoku"] = ("Błąd konfiguracji widoku", "View configuration error"),
        ["Wybierz produkt i sprawdź jego pełny skład przed dodaniem do Checkera."] = ("Wybierz produkt i sprawdź jego pełny skład przed dodaniem do Checkera.", "Select a product and check its full composition before adding it to the checker."),
        ["Wpisz co najmniej 2 znaki — podpowiedzi pochodzą z RPL."] = ("Wpisz co najmniej 2 znaki — podpowiedzi pochodzą z RPL.", "Enter at least 2 characters — suggestions come from RPL."),
        ["Brak podpowiedzi RPL. Spróbuj innego fragmentu nazwy."] = ("Brak podpowiedzi RPL. Spróbuj innego fragmentu nazwy.", "No RPL suggestions. Try another part of the name."),
        ["Wybierz produkt lub substancję z RPL, aby wyszukać."] = ("Wybierz produkt lub substancję z RPL, aby wyszukać.", "Select an RPL product or substance to search."),
        ["Nie udało się pobrać podpowiedzi RPL. Możesz wyszukać ręcznie."] = ("Nie udało się pobrać podpowiedzi RPL. Możesz wyszukać ręcznie.", "Could not load RPL suggestions. You can search manually."),
        ["Brak dostępnego linku."] = ("Brak dostępnego linku.", "No link available."),
        ["Nie udało się otworzyć linku: {0}"] = ("Nie udało się otworzyć linku: {0}", "Could not open link: {0}"),
        ["Najpierw wybierz produkt z wyników."] = ("Najpierw wybierz produkt z wyników.", "Select a product from the results first."),
        ["Produkt przekazano do ChPL Navigator. Otwórz moduł ChPL Navigator i wybierz plik PDF."] = ("Produkt przekazano do ChPL Navigator. Otwórz moduł ChPL Navigator i wybierz plik PDF.", "Product sent to SmPC Navigator. Open SmPC Navigator and choose a PDF file."),
        ["Wyszukiwanie w Polskim Rejestrze Produktów Leczniczych..."] = ("Wyszukiwanie w Polskim Rejestrze Produktów Leczniczych...", "Searching the Polish Register of Medicinal Products..."),
        ["Katalog zmienił się podczas wyszukiwania. Wyszukaj produkt ponownie."] = ("Katalog zmienił się podczas wyszukiwania. Wyszukaj produkt ponownie.", "The catalogue changed during search. Search for the product again."),
        ["Nie znaleziono produktów. Zmień nazwę lub użyj jej fragmentu."] = ("Nie znaleziono produktów. Zmień nazwę lub użyj jej fragmentu.", "No products found. Change the name or use part of it."),
        ["Znaleziono {0} produktów."] = ("Znaleziono {0} produktów.", "Found {0} products."),
        ["Błąd wyszukiwania w rejestrze: {0}"] = ("Błąd wyszukiwania w rejestrze: {0}", "Registry search failed: {0}"),
        ["Podaj adres HTTP(S) Ollama bez hasła, parametrów ani fragmentu."] = ("Podaj adres HTTP(S) Ollama bez hasła, parametrów ani fragmentu.", "Enter an HTTP(S) Ollama address without a password, query parameters or fragment."),
        ["Podaj nazwę modelu bez spacji, np. qwen3:8b (maksymalnie 200 znaków)."] = ("Podaj nazwę modelu bez spacji, np. qwen3:8b (maksymalnie 200 znaków).", "Enter a model name without spaces, e.g. qwen3:8b (maximum 200 characters)."),
        ["Limit czasu musi wynosić od 30 do 600 sekund."] = ("Limit czasu musi wynosić od 30 do 600 sekund.", "The timeout must be between 30 and 600 seconds."),
        ["Pobierz brakujące dokumenty ChPL z linków zapisanych w rejestrze."] = ("Pobierz brakujące dokumenty ChPL z linków zapisanych w rejestrze.", "Download missing SmPC documents from registry links."),
        ["Anulowanie importu — już zapisane dokumenty pozostają w bazie."] = ("Anulowanie importu — już zapisane dokumenty pozostają w bazie.", "Cancelling import — documents already saved remain in the database."),
        ["{0}/{1} • {2} • zapisano: {3}, pominięto: {4}, błędy: {5}"] = ("{0}/{1} • {2} • zapisano: {3}, pominięto: {4}, błędy: {5}", "{0}/{1} • {2} • imported: {3}, skipped: {4}, failed: {5}"),
        ["Import anulowany. "] = ("Import anulowany. ", "Import cancelled. "),
        ["Import zakończony. "] = ("Import zakończony. ", "Import completed. "),
        ["Zapisano: {0}, pominięto: {1}, błędy: {2}."] = ("Zapisano: {0}, pominięto: {1}, błędy: {2}.", "Imported: {0}, skipped: {1}, failed: {2}."),
        ["Brak nowych dokumentów ChPL do pobrania."] = ("Brak nowych dokumentów ChPL do pobrania.", "No new SmPC documents to download."),
        [" Nie udało się odświeżyć liczników: {0}"] = (" Nie udało się odświeżyć liczników: {0}", " Could not refresh counts: {0}"),
        ["Import anulowany."] = ("Import anulowany.", "Import cancelled."),
        ["Import nie został ukończony: {0}"] = ("Import nie został ukończony: {0}", "Import did not complete: {0}"),
        ["Nie odczytano jeszcze stanu bazy. Użyj przycisku Odśwież stan."] = ("Nie odczytano jeszcze stanu bazy. Użyj przycisku Odśwież stan.", "Database status has not been read yet. Use Refresh status."),
        ["Wybierz zdarzenie, aby zobaczyć szczegóły."] = ("Wybierz zdarzenie, aby zobaczyć szczegóły.", "Select an event to view details."),
        ["Historia nie została jeszcze wczytana."] = ("Historia nie została jeszcze wczytana.", "History has not been loaded yet."),
        ["Dziennik nie został jeszcze wczytany."] = ("Dziennik nie został jeszcze wczytany.", "The audit log has not been loaded yet."),
        ["Powiązania: {0:N0} | "] = ("Powiązania: {0:N0} | ", "Relationships: {0:N0} | "),
        ["Stan bazy odczytany. Daty importu nie są datami publikacji źródeł."] = ("Stan bazy odczytany. Daty importu nie są datami publikacji źródeł.", "Database status loaded. Import dates are not source publication dates."),
        ["Odczyt stanu bazy anulowany; poprzedni odczyt może być nieaktualny."] = ("Odczyt stanu bazy anulowany; poprzedni odczyt może być nieaktualny.", "Database status read cancelled; the previous result may be outdated."),
        ["Stan bazy niedostępny — nie należy odczytywać tego jako pustej bazy."] = ("Stan bazy niedostępny — nie należy odczytywać tego jako pustej bazy.", "Database status unavailable — this does not mean the database is empty."),
        ["Nie udało się odczytać stanu bazy: {0}"] = ("Nie udało się odczytać stanu bazy: {0}", "Could not read database status: {0}"),
        ["Zapisz kopię bazy SQLite"] = ("Zapisz kopię bazy SQLite", "Save SQLite database backup"),
        ["Utworzono kopię bazy: {0}"] = ("Utworzono kopię bazy: {0}", "Database backup created: {0}"),
        ["Tworzenie kopii nie powiodło się: {0}"] = ("Tworzenie kopii nie powiodło się: {0}", "Backup failed: {0}"),
        ["Wybierz kopię SQLite do przywrócenia"] = ("Wybierz kopię SQLite do przywrócenia", "Choose a SQLite backup to restore"),
        ["Aktualna baza zostanie zastąpiona. Przed podmianą aplikacja utworzy automatyczną kopię bezpieczeństwa. Kontynuować?"] = ("Aktualna baza zostanie zastąpiona. Przed podmianą aplikacja utworzy automatyczną kopię bezpieczeństwa. Kontynuować?", "The current database will be replaced. The application will create a safety backup before replacement. Continue?"),
        ["Przywrócono bazę. Kopia sprzed przywrócenia: {0}. Uruchom aplikację ponownie."] = ("Przywrócono bazę. Kopia sprzed przywrócenia: {0}. Uruchom aplikację ponownie.", "Database restored. Pre-restore backup: {0}. Restart the application."),
        ["Przywracanie nie powiodło się: {0}"] = ("Przywracanie nie powiodło się: {0}", "Restore failed: {0}"),
        ["Nie znaleziono wyników w Knowledge Base."] = ("Nie znaleziono wyników w Knowledge Base.", "No knowledge base results found."),
        ["Znaleziono wyników: {0}."] = ("Znaleziono wyników: {0}.", "Results found: {0}."),
        ["Imported: {0:yyyy-MM-dd HH:mm}"] = ("Imported: {0:yyyy-MM-dd HH:mm}", "Imported: {0:yyyy-MM-dd HH:mm}"),
        ["Wczytywanie historii interakcji…"] = ("Wczytywanie historii interakcji…", "Loading interaction history…"),
        ["Brak zapisanych sprawdzeń interakcji."] = ("Brak zapisanych sprawdzeń interakcji.", "No interaction checks saved."),
        ["Wczytane sprawdzenia: {0}."] = ("Wczytane sprawdzenia: {0}.", "Checks loaded: {0}."),
        ["Nie udało się odświeżyć historii: {0}. Poprzednia lista pozostaje bez zmian. Spróbuj ponownie."] = ("Nie udało się odświeżyć historii: {0}. Poprzednia lista pozostaje bez zmian. Spróbuj ponownie.", "Could not refresh history: {0}. The previous list is unchanged. Try again."),
        ["Wczytywanie dziennika zdarzeń…"] = ("Wczytywanie dziennika zdarzeń…", "Loading audit log…"),
        ["Brak zapisanych zdarzeń."] = ("Brak zapisanych zdarzeń.", "No events saved."),
        ["Wczytane zdarzenia: {0}."] = ("Wczytane zdarzenia: {0}.", "Events loaded: {0}."),
        ["Nie udało się odświeżyć dziennika: {0}. Poprzednia lista pozostaje bez zmian. Spróbuj ponownie."] = ("Nie udało się odświeżyć dziennika: {0}. Poprzednia lista pozostaje bez zmian. Spróbuj ponownie.", "Could not refresh audit log: {0}. The previous list is unchanged. Try again."),
        ["Brak szczegółów."] = ("Brak szczegółów.", "No details available."),
        ["Zmiany zaczną działać po ponownym uruchomieniu aplikacji."] = ("Zmiany zaczną działać po ponownym uruchomieniu aplikacji.", "Changes take effect after restarting the application."),
        ["Limit czasu musi być liczbą całkowitą od 30 do 600."] = ("Limit czasu musi być liczbą całkowitą od 30 do 600.", "The timeout must be an integer between 30 and 600."),
        ["Zapisano ustawienia. Uruchom aplikację ponownie, aby je zastosować."] = ("Zapisano ustawienia. Uruchom aplikację ponownie, aby je zastosować.", "Settings saved. Restart the application to apply them."),
        ["Nie udało się zapisać ustawień. Sprawdź dostęp do pliku i wolne miejsce. Poprzedni zapis nie został celowo usunięty."] = ("Nie udało się zapisać ustawień. Sprawdź dostęp do pliku i wolne miejsce. Poprzedni zapis nie został celowo usunięty.", "Could not save settings. Check file access and free disk space. The previous saved file has not been deliberately removed."),
        ["Nie sprawdzono manifestu pochodzenia."] = ("Nie sprawdzono manifestu pochodzenia.", "The provenance manifest has not been checked."),
        ["Brak tabeli"] = ("Brak tabeli", "Table missing"),
        ["Brak zapisanej etykiety"] = ("Brak zapisanej etykiety", "No label recorded"),
        ["Nie zapisano"] = ("Nie zapisano", "Not recorded"),
        ["Niepotwierdzony łańcuch upstream"] = ("Niepotwierdzony łańcuch upstream", "Upstream provenance not confirmed"),
        ["Reguła grupowa ChPL: "] = ("Reguła grupowa ChPL: ", "SmPC class rule: "),
        [" → NLPZ (M01A). Dotyczy stosowania ogólnoustrojowego; potwierdź postać i drogę podania. Nie jest to bezpośrednio opisana para ani automatyczna ocena przeciwwskazania."] = (" → NLPZ (M01A). Dotyczy stosowania ogólnoustrojowego; potwierdź postać i drogę podania. Nie jest to bezpośrednio opisana para ani automatyczna ocena przeciwwskazania.", " → NSAIDs (M01A). Applies to systemic use; confirm the formulation and administration route. This is not a directly documented pair or an automatic contraindication assessment."),
        ["Generowanie odpowiedzi przez Ollama jest wyłączone."] = ("Generowanie odpowiedzi przez Ollama jest wyłączone.", "Ollama answer generation is disabled."),
        ["Adres Ollama w konfiguracji jest nieprawidłowy."] = ("Adres Ollama w konfiguracji jest nieprawidłowy.", "The configured Ollama address is invalid."),
        ["Model nie zachował ograniczenia: brak dowodu dla pary."] = ("Model nie zachował ograniczenia: brak dowodu dla pary.", "The model did not respect the limitation: no evidence for the pair."),
        ["Ollama — analiza braków źródeł, nie rozstrzygnięcie kliniczne:\n\n"] = ("Ollama — analiza braków źródeł, nie rozstrzygnięcie kliniczne:\n\n", "Ollama — evidence-gap analysis, not a clinical determination:\n\n"),
        ["\n\nDokumenty kontekstowe (nie cytowania potwierdzające parę):\n"] = ("\n\nDokumenty kontekstowe (nie cytowania potwierdzające parę):\n", "\n\nContext documents (not citations supporting the pair):\n"),
        ["Ollama nie została wywołana: brak wystarczającego fragmentu ChPL dotyczącego tego pytania i obu substancji (dla pary leków). Brak takiego dowodu nie oznacza bezpieczeństwa; sprawdź ręcznie ChPL i osobny wynik checkera."] = ("Ollama nie została wywołana: brak wystarczającego fragmentu ChPL dotyczącego tego pytania i obu substancji (dla pary leków). Brak takiego dowodu nie oznacza bezpieczeństwa; sprawdź ręcznie ChPL i osobny wynik checkera.", "Ollama was not called: no sufficient SmPC passage was found for this question and both substances (for a drug pair). Missing evidence does not establish safety; check the SmPC manually and consult the separate checker result."),
        ["Odpowiedź modelu została odrzucona, ponieważ nie przeszła kontroli źródeł. Spróbuj ponownie. Szczegóły: {0}"] = ("Odpowiedź modelu została odrzucona, ponieważ nie przeszła kontroli źródeł. Spróbuj ponownie. Szczegóły: {0}", "The model answer was rejected because source validation failed. Try again. Details: {0}"),
        ["\nŹródła mapowania ATC: "] = ("\nŹródła mapowania ATC: ", "\nATC mapping sources: "),
        ["Model {0} nie jest dostępny. Pobierz go: ollama pull {1}"] = ("Model {0} nie jest dostępny. Pobierz go: ollama pull {1}", "Model {0} is unavailable. Download it: ollama pull {1}"),
        ["Ollama zwróciła HTTP {0}. Sprawdź jej komunikaty i spróbuj ponownie."] = ("Ollama zwróciła HTTP {0}. Sprawdź jej komunikaty i spróbuj ponownie.", "Ollama returned HTTP {0}. Check its messages and try again."),
        ["Ollama nie wygenerowała odpowiedzi: {0}"] = ("Ollama nie wygenerowała odpowiedzi: {0}", "Ollama did not generate an answer: {0}"),
        ["Model zwrócił pustą odpowiedź. Spróbuj ponownie."] = ("Model zwrócił pustą odpowiedź. Spróbuj ponownie.", "The model returned an empty answer. Try again."),
        ["Model zwrócił nieprawidłową odpowiedź."] = ("Model zwrócił nieprawidłową odpowiedź.", "The model returned an invalid answer."),
        ["Ollama przekroczyła czas oczekiwania ({0:0} s). Pierwsze uruchomienie modelu może trwać dłużej. Spróbuj ponownie lub wybierz mniejszy model."] = ("Ollama przekroczyła czas oczekiwania ({0:0} s). Pierwsze uruchomienie modelu może trwać dłużej. Spróbuj ponownie lub wybierz mniejszy model.", "Ollama timed out ({0:0} s). The first model load can take longer. Try again or choose a smaller model."),
        ["Utracono połączenie z Ollama. Uruchom Ollama i sprawdź połączenie; wyszukane źródła pozostają dostępne."] = ("Utracono połączenie z Ollama. Uruchom Ollama i sprawdź połączenie; wyszukane źródła pozostają dostępne.", "Connection to Ollama was lost. Start Ollama and check the connection; retrieved sources remain available."),
        ["Model zwrócił odpowiedź w nieprawidłowym formacie. Spróbuj ponownie; wyszukane źródła pozostają dostępne."] = ("Model zwrócił odpowiedź w nieprawidłowym formacie. Spróbuj ponownie; wyszukane źródła pozostają dostępne.", "The model returned an incorrectly formatted answer. Try again; retrieved sources remain available."),
        ["Generowanie odpowiedzi jest wyłączone. Wyszukiwanie źródeł działa lokalnie."] = ("Generowanie odpowiedzi jest wyłączone. Wyszukiwanie źródeł działa lokalnie.", "Answer generation is disabled. Source search works locally."),
        ["Adres Ollama musi zaczynać się od http:// lub https://."] = ("Adres Ollama musi zaczynać się od http:// lub https://.", "The Ollama address must start with http:// or https://."),
        ["Ollama zwróciła HTTP {0}. Sprawdź jej adres i uruchom ją ponownie."] = ("Ollama zwróciła HTTP {0}. Sprawdź jej adres i uruchom ją ponownie.", "Ollama returned HTTP {0}. Check its address and restart it."),
        ["Serwer zwrócił nieprawidłową listę modeli."] = ("Serwer zwrócił nieprawidłową listę modeli.", "The server returned an invalid model list."),
        ["Ollama dostępna • model {0} jest zainstalowany."] = ("Ollama dostępna • model {0} jest zainstalowany.", "Ollama is available • model {0} is installed."),
        ["Ollama działa, ale brakuje modelu {0}. Pobierz go poleceniem: ollama pull {1}"] = ("Ollama działa, ale brakuje modelu {0}. Pobierz go poleceniem: ollama pull {1}", "Ollama is running, but model {0} is missing. Download it with: ollama pull {1}"),
        ["Ollama nie odpowiedziała w ciągu 5 sekund. Uruchom Ollama i sprawdź połączenie ponownie."] = ("Ollama nie odpowiedziała w ciągu 5 sekund. Uruchom Ollama i sprawdź połączenie ponownie.", "Ollama did not respond within 5 seconds. Start Ollama and check the connection again."),
        ["Brak połączenia z Ollama. Uruchom aplikację Ollama, a następnie sprawdź połączenie."] = ("Brak połączenia z Ollama. Uruchom aplikację Ollama, a następnie sprawdź połączenie.", "No connection to Ollama. Start Ollama, then check the connection."),
        ["Serwer nie zwrócił prawidłowej listy modeli Ollama. Sprawdź skonfigurowany adres."] = ("Serwer nie zwrócił prawidłowej listy modeli Ollama. Sprawdź skonfigurowany adres.", "The server did not return a valid Ollama model list. Check the configured address."),
        ["Nie można wyświetlić odpowiedzi z nieznanym źródłem."] = ("Nie można wyświetlić odpowiedzi z nieznanym źródłem.", "Cannot display an answer with an unknown source."),
        ["Podsumowanie wymaga cytatu i źródła dla każdego wniosku."] = ("Podsumowanie wymaga cytatu i źródła dla każdego wniosku.", "Each summary finding requires a quotation and a source."),
        ["Podsumowanie — najważniejsze fragmenty wybrane przez model:\n\n"] = ("Podsumowanie — najważniejsze fragmenty wybrane przez model:\n\n", "Summary — key passages selected by the model:\n\n"),
        ["Źródła cytowane:"] = ("Źródła cytowane:", "Cited sources:"),
        ["Ograniczenia: wybrane fragmenty, nie pełny przegląd ChPL. Podsumowanie jest ekstrakcyjne; nie stanowi samodzielnej oceny bezpieczeństwa."] = ("Ograniczenia: wybrane fragmenty, nie pełny przegląd ChPL. Podsumowanie jest ekstrakcyjne; nie stanowi samodzielnej oceny bezpieczeństwa.", "Limitations: selected passages, not a full SmPC review. This extractive summary is not an independent safety assessment."),
        ["Brakuje bazy startowej:\n{0}\n\n"] = ("Brakuje bazy startowej:\n{0}\n\n", "The starter database is missing:\n{0}\n\n"),
        ["Rozpakuj ponownie kompletną paczkę aplikacji, razem z katalogiem data i plikiem medcompare.db. "] = ("Rozpakuj ponownie kompletną paczkę aplikacji, razem z katalogiem data i plikiem medcompare.db. ", "Extract the complete application package again, including the data directory and medcompare.db. "),
        ["Nie twórz pustego pliku bazy."] = ("Nie twórz pustego pliku bazy.", "Do not create an empty database file."),
        ["Brakuje bazy danych:\n{0}\n\n"] = ("Brakuje bazy danych:\n{0}\n\n", "The database is missing:\n{0}\n\n"),
        ["Przywróć bazę z kopii zapasowej lub popraw ścieżkę DefaultConnection w appsettings.json. "] = ("Przywróć bazę z kopii zapasowej lub popraw ścieżkę DefaultConnection w appsettings.json. ", "Restore a database backup or correct DefaultConnection in appsettings.json. "),
        ["Nie znaleziono pliku migracji SQLite."] = ("Nie znaleziono pliku migracji SQLite.", "SQLite migration file not found."),
        ["Brak zweryfikowanego manifestu powiązanego z tą bazą. Etykiety poniżej pochodzą z rekordów; nie potwierdzają wydania ani praw do redystrybucji."] = ("Brak zweryfikowanego manifestu powiązanego z tą bazą. Etykiety poniżej pochodzą z rekordów; nie potwierdzają wydania ani praw do redystrybucji.", "No verified provenance manifest is linked to this database. The labels below come from records and do not confirm a release or redistribution rights."),
        ["Brak rekordów"] = ("Brak rekordów", "No records"),
        ["Nie znaleziono wybranej kopii bazy."] = ("Nie znaleziono wybranej kopii bazy.", "The selected database backup was not found."),
        ["Nie można przywrócić bazy z tego samego pliku."] = ("Nie można przywrócić bazy z tego samego pliku.", "Cannot restore the database from the same file."),
        ["Wybrany plik nie przeszedł kontroli integralności SQLite."] = ("Wybrany plik nie przeszedł kontroli integralności SQLite.", "The selected file failed SQLite integrity validation."),
        ["Zmieniono dataset katalogu. Wybierz produkt ponownie; lokalne ID nie zostały użyte."] = ("Zmieniono dataset katalogu. Wybierz produkt ponownie; lokalne ID nie zostały użyte.", "The catalogue dataset changed. Select the product again; local IDs were not used."),
        ["Nie znaleziono produktu RPL o wskazanym ID."] = ("Nie znaleziono produktu RPL o wskazanym ID.", "No RPL product found with this ID."),
        ["Brak składu produktu w RPL; nie można przekazać produktu do sprawdzania."] = ("Brak składu produktu w RPL; nie można przekazać produktu do sprawdzania.", "The RPL product has no composition; it cannot be sent to the checker."),
        ["Nieobsługiwany lub niepełny zapis składu RPL. Zweryfikuj dane źródłowe."] = ("Nieobsługiwany lub niepełny zapis składu RPL. Zweryfikuj dane źródłowe.", "Unsupported or incomplete RPL composition. Verify the source data."),
        ["Dokładna nazwa/klucz lokalny."] = ("Dokładna nazwa/klucz lokalny.", "Exact name/local key."),
        ["Jawne mapowanie z tabeli synonimów; nie tłumaczenie heurystyczne."] = ("Jawne mapowanie z tabeli synonimów; nie tłumaczenie heurystyczne.", "Explicit synonym table mapping; not a heuristic translation."),
        ["Brak ID DDInter potrzebnego do potwierdzenia równoważności duplikatów."] = ("Brak ID DDInter potrzebnego do potwierdzenia równoważności duplikatów.", "Missing DDInter ID required to confirm duplicate identity."),
        ["Nieprawidłowy format ID DDInter w grupie kandydatów."] = ("Nieprawidłowy format ID DDInter w grupie kandydatów.", "Invalid DDInter ID format in the candidate group."),
        ["Niejednoznaczne nazwy lub niepełne mapowanie synonimu."] = ("Niejednoznaczne nazwy lub niepełne mapowanie synonimu.", "Ambiguous names or incomplete synonym mapping."),
        ["Brak dokładnego dopasowania lub jawnego synonimu. Wymagane mapowanie danych, nie zgadywanie składu."] = ("Brak dokładnego dopasowania lub jawnego synonimu. Wymagane mapowanie danych, nie zgadywanie składu.", "No exact match or explicit synonym. Data mapping is required; composition is not guessed."),
        ["Postać sól/hydrat → substancja DDInter. Nie jest to synonim ani potwierdzenie równoważności/dawki. Wymaga osobnego potwierdzenia."] = ("Postać sól/hydrat → substancja DDInter. Nie jest to synonim ani potwierdzenie równoważności/dawki. Wymaga osobnego potwierdzenia.", "Salt/hydrate form → DDInter substance. This is not a synonym or confirmation of equivalence/dose. Separate confirmation is required."),
        ["Powiązanie postaci chemicznej nie ma pełnego, jednoznacznego dowodu. Nie wybrano substancji macierzystej."] = ("Powiązanie postaci chemicznej nie ma pełnego, jednoznacznego dowodu. Nie wybrano substancji macierzystej.", "The chemical form relationship lacks complete, unambiguous evidence. No parent substance was selected."),
        ["Sprawdź postać soli/hydratu i jej powiązanie z DDInter. Przekazanie wymaga jawnego potwierdzenia; nie oznacza równoważności klinicznej ani dawki."] = ("Sprawdź postać soli/hydratu i jej powiązanie z DDInter. Przekazanie wymaga jawnego potwierdzenia; nie oznacza równoważności klinicznej ani dawki.", "Check the salt/hydrate form and its DDInter relationship. Handoff requires explicit confirmation; it does not establish clinical or dose equivalence."),
        ["Pełny skład pola RPL został rozpoznany w lokalnym katalogu. Wynik nie ocenia bezpieczeństwa terapii."] = ("Pełny skład pola RPL został rozpoznany w lokalnym katalogu. Wynik nie ocenia bezpieczeństwa terapii.", "The full RPL composition field was resolved in the local catalogue. This result does not assess therapy safety."),
        ["Skład nie jest w pełni rozpoznany. Nie przekazuj rozpoznanego podzbioru jako całego produktu; brak dopasowania nie oznacza bezpieczeństwa."] = ("Skład nie jest w pełni rozpoznany. Nie przekazuj rozpoznanego podzbioru jako całego produktu; brak dopasowania nie oznacza bezpieczeństwa.", "The composition is not fully resolved. Do not send a resolved subset as the complete product; missing matches do not establish safety."),
        ["Niejednoznaczna nazwa — wymagane doprecyzowanie tożsamości substancji"] = ("Niejednoznaczna nazwa — wymagane doprecyzowanie tożsamości substancji", "Ambiguous name — clarify substance identity"),
        ["Nie znaleziono dokładnej nazwy w lokalnej bazie — wpis ręczny"] = ("Nie znaleziono dokładnej nazwy w lokalnej bazie — wpis ręczny", "Exact name not found in the local database — manual entry"),
        ["Partia musi liczyć od 1 do 500 produktów."] = ("Partia musi liczyć od 1 do 500 produktów.", "A batch must contain between 1 and 500 products."),
        ["Import ChPL jest już uruchomiony."] = ("Import ChPL jest już uruchomiony.", "An SmPC import is already running."),
        ["Nie znaleziono źródła dla wybranego chunku."] = ("Nie znaleziono źródła dla wybranego chunku.", "No source found for the selected passage."),
        ["FTS; indeks embeddingów nie został jeszcze sprawdzony."] = ("FTS; indeks embeddingów nie został jeszcze sprawdzony.", "FTS; the embedding index has not been checked yet."),
        ["FTS: brak indeksu embeddingów lub tryb wektorowy wyłączony."] = ("FTS: brak indeksu embeddingów lub tryb wektorowy wyłączony.", "FTS: no embedding index or vector search is disabled."),
        ["FTS: brak wektorów dla aktualnego modelu i filtrów. Zbuduj lub uaktualnij indeks."] = ("FTS: brak wektorów dla aktualnego modelu i filtrów. Zbuduj lub uaktualnij indeks.", "FTS: no vectors for the current model and filters. Build or update the index."),
        ["FTS awaryjne: embeddingi niedostępne ({0}). Sprawdź model {1} i indeks."] = ("FTS awaryjne: embeddingi niedostępne ({0}). Sprawdź model {1} i indeks.", "FTS fallback: embeddings unavailable ({0}). Check model {1} and the index."),
        ["Indeks: {0}/{1} unikalnych fragmentów (źródeł: {2})."] = ("Indeks: {0}/{1} unikalnych fragmentów (źródeł: {2}).", "Index: {0}/{1} unique passages (sources: {2})."),
        ["Indeks: {0}/{1} unikalnych fragmentów."] = ("Indeks: {0}/{1} unikalnych fragmentów.", "Index: {0}/{1} unique passages."),
        ["Indeks {0} gotowy: {1} unikalnych fragmentów, {2} źródeł; sekcja {3}."] = ("Indeks {0} gotowy: {1} unikalnych fragmentów, {2} źródeł; sekcja {3}.", "Index {0} ready: {1} unique passages, {2} sources; section {3}."),
        ["Diagnostyka offline — bez zapytań do Ollama, bez budowania indeksu."] = ("Diagnostyka offline — bez zapytań do Ollama, bez budowania indeksu.", "Offline diagnostics — no Ollama requests or index builds."),
        ["Baza źródeł: {0}"] = ("Baza źródeł: {0}", "Source database: {0}"),
        ["włączone"] = ("włączone", "enabled"),
        ["wyłączone"] = ("wyłączone", "disabled"),
        ["Fragmenty kwalifikowane do indeksu: {0:N0}; unikalne treści/konteksty: {1:N0}."] = ("Fragmenty kwalifikowane do indeksu: {0:N0}; unikalne treści/konteksty: {1:N0}.", "Passages eligible for indexing: {0:N0}; unique contents/contexts: {1:N0}."),
        ["Brak pliku indeksu. Diagnostyka nie tworzy go. FTS pozostaje dostępne."] = ("Brak pliku indeksu. Diagnostyka nie tworzy go. FTS pozostaje dostępne.", "No index file. Diagnostics do not create it. FTS remains available."),
        ["Wszystkie zapisy wektorowe w pliku (także inne korpusy): {0:N0}."] = ("Wszystkie zapisy wektorowe w pliku (także inne korpusy): {0:N0}.", "All vector records in the file (including other corpora): {0:N0}."),
        ["Brak zapisów dla ścieżki tej bazy. Wektory innej kopii nie są jej pokryciem."] = ("Brak zapisów dla ścieżki tej bazy. Wektory innej kopii nie są jej pokryciem.", "No records for this database path. Vectors from another copy do not count as coverage."),
        ["  Zgodne treści: {0:N0}/{1:N0}; fragmenty: {2:N0}/{3:N0}; brakujące treści: {4:N0}; nieaktualne hashe: {5:N0}."] = ("  Zgodne treści: {0:N0}/{1:N0}; fragmenty: {2:N0}/{3:N0}; brakujące treści: {4:N0}; nieaktualne hashe: {5:N0}.", "  Matching contents: {0:N0}/{1:N0}; passages: {2:N0}/{3:N0}; missing contents: {4:N0}; outdated hashes: {5:N0}."),
        ["Digest aktualnie zainstalowanego modelu nie został sprawdzony offline. Partycja cache nie dowodzi zgodności z bieżącym modelem ani poprawności wartości/wymiarów wektorów."] = ("Digest aktualnie zainstalowanego modelu nie został sprawdzony offline. Partycja cache nie dowodzi zgodności z bieżącym modelem ani poprawności wartości/wymiarów wektorów.", "The installed model digest was not checked offline. A cache partition does not prove compatibility with the current model or valid vector values/dimensions."),
        ["Pokrycie obejmuje needs_review; status dopuszczenia źródła do odpowiedzi jest osobną regułą. Brak wektorów nie wyłącza FTS."] = ("Pokrycie obejmuje needs_review; status dopuszczenia źródła do odpowiedzi jest osobną regułą. Brak wektorów nie wyłącza FTS.", "Coverage includes needs_review; source eligibility for answers is a separate policy. Missing vectors do not disable FTS."),
        ["Uzupełnij oba pola leków albo zostaw oba puste, aby rozpoznać parę z pytania."] = ("Uzupełnij oba pola leków albo zostaw oba puste, aby rozpoznać parę z pytania.", "Fill in both drug fields, or leave both blank to identify the pair from the question."),
        ["Nie udało się jednoznacznie rozpoznać składu dla: "] = ("Nie udało się jednoznacznie rozpoznać składu dla: ", "Could not unambiguously resolve the composition for: "),
        [". Podaj substancję czynną lub pełną nazwę produktu z lokalnego słownika."] = (". Podaj substancję czynną lub pełną nazwę produktu z lokalnego słownika.", ". Enter an active substance or the full product name from the local dictionary."),
        ["\nDostępne pełne nazwy do wyboru: "] = ("\nDostępne pełne nazwy do wyboru: ", "\nAvailable full names to choose from: "),
        ["Pytanie o interakcje pojedynczego leku: wyszukuję ChPL. Aby sprawdzić parę w checkerze, podaj dwie nazwy."] = ("Pytanie o interakcje pojedynczego leku: wyszukuję ChPL. Aby sprawdzić parę w checkerze, podaj dwie nazwy.", "Single-drug interaction question: searching the SmPC. Enter two names to check a pair."),
        ["Rozpoznane nazwy: {0}. Wskaż dokładnie dwa leki w polach powyżej (nazwa handlowa lub substancja)."] = ("Rozpoznane nazwy: {0}. Wskaż dokładnie dwa leki w polach powyżej (nazwa handlowa lub substancja).", "Names recognised: {0}. Specify exactly two drugs in the fields above (brand or substance)."),
        ["\nRozpoznano tę samą substancję w obu pozycjach. To możliwe dublowanie dawki, nie brak ryzyka; checker par nie ocenia takiego przypadku."] = ("\nRozpoznano tę samą substancję w obu pozycjach. To możliwe dublowanie dawki, nie brak ryzyka; checker par nie ocenia takiego przypadku.", "\nThe same substance was identified in both positions. This may duplicate a dose and does not imply absence of risk; the pair checker does not assess this case."),
        ["Brak rekordu tej pary w lokalnym checkerze. NIE oznacza to, że wolno łączyć te leki."] = ("Brak rekordu tej pary w lokalnym checkerze. NIE oznacza to, że wolno łączyć te leki.", "No record for this pair in the local checker. This does NOT mean the drugs can be combined."),
        ["{0} + {1}: {2}. Źródło: {3}."] = ("{0} + {1}: {2}. Źródło: {3}.", "{0} + {1}: {2}. Source: {3}."),
        ["CHECKER INTERAKCJI — wynik bazy, nie odpowiedź Ollama\n"] = ("CHECKER INTERAKCJI — wynik bazy, nie odpowiedź Ollama\n", "INTERACTION CHECKER — database result, not an Ollama answer\n"),
        ["\nMajor/Moderate opisuje poziom interakcji, nie jest automatycznym rozstrzygnięciem przeciwwskazania. Interpretację należy porównać z ChPL."] = ("\nMajor/Moderate opisuje poziom interakcji, nie jest automatycznym rozstrzygnięciem przeciwwskazania. Interpretację należy porównać z ChPL.", "\nMajor/Moderate describes interaction severity, not an automatic contraindication assessment. Compare the interpretation with the SmPC."),
        ["Wybrano produkt RPL: {0}. Wybierz lokalny plik ChPL PDF."] = ("Wybrano produkt RPL: {0}. Wybierz lokalny plik ChPL PDF.", "RPL product selected: {0}. Choose a local SmPC PDF."),
        ["Wybierz plik ChPL PDF"] = ("Wybierz plik ChPL PDF", "Choose an SmPC PDF"),
        ["PDF files (*.pdf)|*.pdf|All files (*.*)|*.*"] = ("Pliki PDF (*.pdf)|*.pdf|Wszystkie pliki (*.*)|*.*", "PDF files (*.pdf)|*.pdf|All files (*.*)|*.*"),
        ["Sekcje: {0}. Chunks: {1}. "] = ("Sekcje: {0}. Fragmenty: {1}. ", "Sections: {0}. Passages: {1}. "),
        ["Status: {0}."] = ("Status: {0}.", "Status: {0}."),
        ["Zapisz sekcje ChPL jako JSON"] = ("Zapisz sekcje ChPL jako JSON", "Save SmPC sections as JSON"),
        ["JSON files (*.json)|*.json"] = ("Pliki JSON (*.json)|*.json", "JSON files (*.json)|*.json"),
        ["Zapisz sekcje ChPL jako CSV"] = ("Zapisz sekcje ChPL jako CSV", "Save SmPC sections as CSV"),
        ["CSV files (*.csv)|*.csv"] = ("Pliki CSV (*.csv)|*.csv", "CSV files (*.csv)|*.csv"),
        ["Wyczyszczono dane ChPL."] = ("Wyczyszczono dane ChPL.", "SmPC data cleared."),
        ["Sprawdzanie indeksu anulowane."] = ("Sprawdzanie indeksu anulowane.", "Index inspection cancelled."),
        ["Widoczne: {0}. Dopuszczone do odpowiedzi modelu: {1}. "] = ("Widoczne: {0}. Dopuszczone do odpowiedzi modelu: {1}. ", "Visible: {0}. Eligible for model answers: {1}. "),
        ["Wykluczone z generowania: {0}. "] = ("Wykluczone z generowania: {0}. ", "Excluded from generation: {0}. "),
        ["ICD-11 MMS 2026-01 · English (WHO). English tabulation does not include full definitions."] = ("ICD-11 MMS 2026-01 · English (WHO). Angielska tabulacja nie zawiera pełnych definicji.", "ICD-11 MMS 2026-01 · English (WHO). English tabulation does not include full definitions."),
        ["Lek: {0}. Znalezione substancje czynne: {1}."] = ("Lek: {0}. Znalezione substancje czynne: {1}.", "Drug: {0}. Active substances found: {1}."),
        ["Wyszukiwanie substancji czynnej…"] = ("Wyszukiwanie substancji czynnej…", "Searching for an active substance…"),
        ["Substancje do sprawdzenia: {0}."] = ("Substancje do sprawdzenia: {0}.", "Substances to check: {0}."),
        ["Dodano: {0}."] = ("Dodano: {0}.", "Added: {0}."),
        ["Sprawdzanie interakcji substancji…"] = ("Sprawdzanie interakcji substancji…", "Checking substance interactions…"),
        ["Sprawdzanie interakcji…"] = ("Sprawdzanie interakcji…", "Checking interactions…"),
        ["Zapisywanie sprawdzenia w historii…"] = ("Zapisywanie sprawdzenia w historii…", "Saving the check to history…"),
        [" Zapisano w historii."] = (" Zapisano w historii.", " Saved to history."),
        ["Eksport raportu interakcji"] = ("Eksport raportu interakcji", "Export interaction report"),
        ["Plik tekstowy (*.txt)|*.txt|Wszystkie pliki (*.*)|*.*"] = ("Plik tekstowy (*.txt)|*.txt|Wszystkie pliki (*.*)|*.*", "Text file (*.txt)|*.txt|All files (*.*)|*.*"),
        ["MedCompare Interaction Report"] = ("MedCompare — raport interakcji", "MedCompare Interaction Report"),
        ["Generated at: {0:yyyy-MM-dd HH:mm:ss}"] = ("Utworzono: {0:yyyy-MM-dd HH:mm:ss}", "Generated at: {0:yyyy-MM-dd HH:mm:ss}"),
        ["Highest severity: {0}"] = ("Najwyższe ryzyko: {0}", "Highest severity: {0}"),
        ["Accepted active substances:"] = ("Zaakceptowane substancje czynne:", "Accepted active substances:"),
        ["  Database ID: {0}"] = ("  Lokalne ID: {0}", "  Database ID: {0}"),
        ["  DDInter ID: {0}"] = ("  ID DDInter: {0}", "  DDInter ID: {0}"),
        ["  Source: {0}"] = ("  Źródło: {0}", "  Source: {0}"),
        ["Detected interactions:"] = ("Wykryte interakcje:", "Detected interactions:"),
        ["Missing interaction data does not mean that the combination is safe."] = ("Brak danych o interakcji nie oznacza, że połączenie jest bezpieczne.", "Missing interaction data does not mean that the combination is safe."),
        ["  Severity: {0}"] = ("  Ryzyko: {0}", "  Severity: {0}"),
        ["  Message: {0}"] = ("  Komunikat: {0}", "  Message: {0}"),
        ["Medical disclaimer:"] = ("Zastrzeżenia medyczne:", "Medical disclaimer:"),
        ["This application is an educational clinical decision-support prototype."] = ("Aplikacja jest edukacyjnym prototypem wspierającym dostęp do informacji klinicznych.", "This application is an educational clinical decision-support prototype."),
        ["It does not replace physician or pharmacist judgment."] = ("Nie zastępuje oceny lekarza ani farmaceuty.", "It does not replace physician or pharmacist judgment."),
        ["Missing interaction data does not mean that a combination is safe."] = ("Brak danych o interakcji nie oznacza bezpieczeństwa połączenia.", "Missing interaction data does not mean that a combination is safe."),
        ["Every result must be clinically verified by qualified medical personnel."] = ("Każdy wynik wymaga weryfikacji przez wykwalifikowany personel medyczny.", "Every result must be clinically verified by qualified medical personnel."),
        ["Przygotowanie importu i kopii bazy..."] = ("Przygotowanie importu i kopii bazy...", "Preparing import and database backup..."),
        ["EMA import status not loaded."] = ("Nie wczytano stanu importu EMA.", "EMA import status not loaded."),
        ["DDInter import status not loaded."] = ("Nie wczytano stanu importu DDInter.", "DDInter import status not loaded."),
        ["Ready."] = ("Gotowe.", "Ready."),
        ["Odczytywanie stanu bazy (bez zmian danych)…"] = ("Odczytywanie stanu bazy (bez zmian danych)…", "Reading database status (without changing data)…"),
        ["Leki: {0:N0} | "] = ("Leki: {0:N0} | ", "Drugs: {0:N0} | "),
        ["Substancje: {0:N0} | "] = ("Substancje: {0:N0} | ", "Substances: {0:N0} | "),
        ["Interakcje: {0:N0}"] = ("Interakcje: {0:N0}", "Interactions: {0:N0}"),
        ["Loading data management status..."] = ("Wczytywanie stanu zarządzania danymi...", "Loading data management status..."),
        ["Data management status loaded."] = ("Wczytano stan zarządzania danymi.", "Data management status loaded."),
        ["EMA import status unavailable."] = ("Stan importu EMA jest niedostępny.", "EMA import status unavailable."),
        ["DDInter import status unavailable."] = ("Stan importu DDInter jest niedostępny.", "DDInter import status unavailable."),
        ["Data management loading failed: {0}"] = ("Nie udało się wczytać zarządzania danymi: {0}", "Data management loading failed: {0}"),
        ["SQLite database (*.db)|*.db"] = ("Baza SQLite (*.db)|*.db", "SQLite database (*.db)|*.db"),
        ["Przywracanie bazy"] = ("Przywracanie bazy", "Restore database"),
        ["Wpisz zapytanie."] = ("Wpisz zapytanie.", "Enter a query."),
        ["{0}: no import record found."] = ("{0}: brak zapisanych importów.", "{0}: no import record found."),
        ["File: {0} | "] = ("Plik: {0} | ", "File: {0} | "),
        ["Records: {0:N0} | "] = ("Rekordy: {0:N0} | ", "Records: {0:N0} | "),
        ["Complete form-aware preview required before explicit confirmation."] = ("Przed jawnym potwierdzeniem wymagany jest pełny podgląd postaci chemicznej.", "Complete form-aware preview required before explicit confirmation."),
        ["Question is required."] = ("Wpisz pytanie.", "Question is required."),
        ["{0}, sekcja {1}, status {2}, ID {3}"] = ("{0}, sekcja {1}, status {2}, ID {3}", "{0}, section {1}, status {2}, ID {3}"),
        ["[{0}] {1} — ChPL, sekcja {2}"] = ("[{0}] {1} — ChPL, sekcja {2}", "[{0}] {1} — SmPC, section {2}"),
        ["niepodana"] = ("niepodana", "not provided"),
        ["Status weryfikacji: {0}"] = ("Status weryfikacji: {0}", "Review status: {0}"),
        ["Model returned invalid findings."] = ("Model zwrócił nieprawidłowe wnioski.", "Model returned invalid findings."),
        ["An insufficient-evidence response cannot contain findings."] = ("Odpowiedź o niewystarczających dowodach nie może zawierać wniosków.", "An insufficient-evidence response cannot contain findings."),
        ["Model returned no source-backed findings."] = ("Model nie zwrócił wniosków opartych na źródłach.", "Model returned no source-backed findings."),
        ["Return at most four findings, without padding the answer."] = ("Zwróć najwyżej cztery wnioski, bez sztucznego wydłużania odpowiedzi.", "Return at most four findings, without padding the answer."),
        ["Every finding requires a claim and at least one source_id."] = ("Każdy wniosek wymaga treści oraz co najmniej jednego source_id.", "Every finding requires a claim and at least one source_id."),
        ["Model cited a source not supplied or not allowed by the configured review policy."] = ("Model zacytował źródło niedostarczone lub niedopuszczone przez politykę weryfikacji.", "Model cited a source not supplied or not allowed by the configured review policy."),
        ["Do not merge separate bullet points into one finding. Use a quote covering only one bullet point and preserve its conditions."] = ("Nie łącz odrębnych punktów listy w jeden wniosek. Użyj cytatu obejmującego jeden punkt i zachowaj jego warunki.", "Do not merge separate bullet points into one finding. Use a quote covering only one bullet point and preserve its conditions."),
        ["Duplicate evidenceQuote: combine the supported conditions into one finding. Do not add filler or repeated findings."] = ("Powtórzony evidenceQuote: połącz poparte warunki w jeden wniosek. Nie dodawaj powtórzeń ani pustych wniosków.", "Duplicate evidenceQuote: combine the supported conditions into one finding. Do not add filler or repeated findings."),
        ["Every finding requires a verbatim evidenceQuote from a cited, supplied fragment (at least 20 characters)."] = ("Każdy wniosek wymaga dosłownego evidenceQuote z cytowanego, dostarczonego fragmentu (minimum 20 znaków).", "Every finding requires a verbatim evidenceQuote from a cited, supplied fragment (at least 20 characters)."),
        ["(brak)"] = ("(brak)", "(missing)"),
        ["{0} → {1} (surowy zakres leksykograficzny; nie data publikacji)"] = ("{0} → {1} (surowy zakres leksykograficzny; nie data publikacji)", "{0} → {1} (raw lexicographic range; not a publication date)"),
        ["Sprzeczne identyfikatory DDInter; nie wybrano kandydata."] = ("Sprzeczne identyfikatory DDInter; nie wybrano kandydata.", "Conflicting DDInter identifiers; no candidate was selected."),
        ["Invalid embedding endpoint."] = ("Nieprawidłowy adres embeddingów.", "Invalid embedding endpoint."),
        ["Embedding index must be separate from the clinical database."] = ("Indeks embeddingów musi być oddzielny od bazy klinicznej.", "Embedding index must be separate from the clinical database."),
        ["Hybrydowe FTS + {0}: FTS {1}, wektorowe {2}; aktualne filtry i statusy zachowane."] = ("Hybrydowe FTS + {0}: FTS {1}, wektorowe {2}; aktualne filtry i statusy zachowane.", "Hybrid FTS + {0}: FTS {1}, vector {2}; current filters and statuses retained."),
        ["wszystkie"] = ("wszystkie", "all"),
        ["Missing embedding model {0}; run ollama pull {1}."] = ("Brak modelu embeddingów {0}; uruchom ollama pull {1}.", "Missing embedding model {0}; run ollama pull {1}."),
        ["Invalid embedding dimensions/values."] = ("Nieprawidłowe wymiary lub wartości embeddingów.", "Invalid embedding dimensions/values."),
        ["Indeks: {0}"] = ("Indeks: {0}", "Index: {0}"),
        ["Model skonfigurowany: {0}; wektorowe wyszukiwanie {1}."] = ("Model skonfigurowany: {0}; wektorowe wyszukiwanie {1}.", "Configured model: {0}; vector search {1}."),
        ["Plik indeksu istnieje: {0:N0} B (bez WAL/SHM)."] = ("Plik indeksu istnieje: {0:N0} B (bez WAL/SHM).", "Index file exists: {0:N0} B (excluding WAL/SHM)."),
        ["Partycja cache: {0}"] = ("Partycja cache: {0}", "Cache partition: {0}"),
    };
}
