# Lokalizacja PL/EN / PL/EN localization

## Zakres / Scope

Przełącznik **Ustawienia → Polski / English** obejmuje nawigację, Evidence Assistant, Interaction Checker, RPL, ChPL Navigator, ICD, zarządzanie danymi, Database Status, historię, dziennik i ustawienia. Tłumaczone są również dialogi, opisy dostępności, komunikaty walidacji, importu, kopii zapasowych, dopasowania substancji, połączenia Ollama i indeksu.

The Settings language selector covers the desktop modules, dialogs, accessibility labels and application-owned service diagnostics. Changing language does not repeat a search, database operation, import, indexing task or model request.

Nie tłumaczymy automatycznie / Not automatically translated:

- dokumentów, nazw leków/substancji i dosłownych cytatów / documents, medication names and verbatim quotations;
- tekstu wygenerowanego przez model / model-generated prose;
- zapisanych identyfikatorów, etykiet severity/review i metadanych pochodzenia / stored identifiers, severity/review labels and provenance metadata;
- szczegółów technicznych pochodzących z wyjątków systemowych lub zewnętrznych usług / original technical details from system or external-service exceptions.

Język **danych ICD** wybiera się oddzielnie. Brak angielskiego wydania w starszej bazie daje jawny komunikat, nie cichy fallback do danych legacy. PL pozostaje oznaczone jako prerelease; zmiana interfejsu nie zmienia statusu wydania ani weryfikacji danych.

## Odpowiedzialności / Responsibilities

- `MedCompare.App/Presentation/UiLanguage*.cs`: słowniki etykiet PL/EN, wybór języka i zapis `ui-language.json` w katalogu profilu. Zapis jest atomowy; awaria zapisu nie wyłącza zmiany w bieżącej sesji i jest widoczna w Ustawieniach. Niepoprawny JSON nie blokuje startu.
- `MedCompare.App/Presentation/UiMessageExtension.cs`: wiązanie wartości diagnostycznej wraz z językiem. Odświeża istniejące statusy i formatowane etykiety, bez wywoływania komend biznesowych. Logika `DataTrigger` nadal używa oryginalnych wartości.
- `MedCompare.Core/DiagnosticText.cs`: wspólne komunikaty aplikacji bez zależności od WPF. Argumenty przekazywane są oddzielnie od szablonów; nie są traktowane jako instrukcje formatowania. Domyślny język to PL; klient WPF ustawia EN/PL dla swojego procesu.
- `RagAnswerFormatter`: lokalizuje nagłówki, opisy źródeł i ograniczenia, ale zachowuje cytaty. Analiza braków źródeł przechowuje oryginalny tekst modelu oddzielnie od nagłówków i kontekstowych dokumentów.
- `EvidenceAssistantViewModel`: zachowuje ostatnią odpowiedź i źródła do ponownego formatowania po zmianie języka. Słaby handler zdarzenia nie wymusza ponownego zapytania do Ollama ani odczytu bazy.

Existing diagnostics are matched against complete, explicitly registered templates. The adapter does not perform substring translation of arbitrary medical text. Unknown technical messages remain verbatim. Numeric/date formatting for newly produced messages follows the selected UI language; stored source values remain unchanged.

Na runtime .NET 10 wykryto utratę grupy przechwytywania przez `NonBacktracking` dla szablonu zakończonego nowymi liniami. Dopasowanie używa teraz zwykłego regex z limitem 20 ms i wspólnym budżetem 100 ms dla komunikatu/rekurencji. Przekroczenie limitu zachowuje oryginalny tekst. Testy są wykonywane na docelowym .NET 10; sam odczyt DLL z PowerShell na nowszym runtime nie wystarcza do wykrycia tej regresji.

English RAG queries also need retrieval normalization, not just translated labels. The FTS adapter removes common English question words and maps a controlled set of topic words to PL/EN prefixes. Product/substance names and stored passages remain unchanged. Intent tests cover both languages, Polish inflections and overdose precedence over general dosage.

## Dodawanie komunikatów / Adding messages

1. Dodaj parę PL/EN do właściwego słownika. Identyfikatory domenowe i SQL pozostaw niezależne od języka.
2. Dla wartości dynamicznych użyj tego samego zestawu znaczników `{0}`, `{1}` w obu wersjach oraz `DiagnosticText.Get(key, arguments)`; nie składaj zdań z tłumaczonych urywków.
3. Etykietę XAML podepnij przez `UiText`; diagnostykę przez `UiMessage`. `Format` służy wyłącznie do opisu wartości, nie do tłumaczenia zawartości dokumentu. Nie nakładaj konwertera na warunki sterujące aplikacją.
4. Sprawdź obie wersje, brakujące klucze i zachowanie argumentów. Sam poprawny build nie potwierdza układu ekranu ani poprawności klinicznej.

## Weryfikacja lokalna / Local verification

- Release `MedCompare.sln`: **0 błędów / 0 ostrzeżeń**.
- Kontrola słownika w pamięci, bez bazy/modelu: **383 komunikaty diagnostyczne**, zgodne argumenty i przejścia PL → EN → PL.
- Audyt **316 odwołań do kluczy XAML**: bez brakujących kluczy; 732 znane klucze łącznie w słownikach, bez duplikatów wewnątrz słowników UI.
- Sprawdzenie formattera na danych syntetycznych: angielskie nagłówki, niezmienione cytaty i tekst modelu. Żaden model nie był wywoływany.
- Kolejna regresja offline: **373/373 PASS**, dodatkowo **48/48 dwukrotnie** dla lokalizacji/wyszukiwania i **5/5** Python vocabulary. Testy operational/live były jawnie wyłączone w regresji offline.
- Test ekranowy nadal nie został wykonany: helper computer-use zgłaszał os error 267. Testy widoków nie zastępują ręcznego odbioru skalowania.
- Raporty lokalne: `.local/reports/ui-localization-check.json`, `.local/reports/offline-regression-summary.json` i `.local/reports/offline-final/`. Są ignorowane przez Git.

Offline regression did not open the active/developer database or call Ollama. Separately authorised RAG smoke checks use new read-only copies and the existing local model; see [verification scope](../development/REGRESSION_AND_RAG.md). No import, index build, packaging, commit or push. The verified regression output is `.local/builds/offline-regression`; existing desktop previews were not overwritten.
