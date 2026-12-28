# Testy / Tests

## Synchronizacja podpowiedzi / Suggestion synchronization

Testy RPL i Evidence Assistant nie używają `Task.Delay` do zgadywania, kiedy odpowiedź jest gotowa. Atrapy usług udostępniają sygnały rozpoczęcia i sterowane przez test wyniki (`TaskCompletionSource`); test czeka na zakończenie całego zadania ViewModelu, także po odrzuceniu starej odpowiedzi. Sześć wariantów pokrywa obie kolejności odpowiedzi, oba pola Evidence Assistant i czyszczenie listy. Produkcyjny debounce pozostaje bez zmian. `WaitAsync` ma limit 10 sekund wyłącznie jako ochronę przed zawieszeniem — nie służy do ustalania kolejności operacji ani momentu asercji. Brak wywołań sieci, Ollama i bazy.

English: controlled service completions replace fixed sleeps. Tests await full ViewModel refresh completion, including stale-response rejection, for both reply orders and both Evidence Assistant fields. Ten-second watchdogs only bound hangs; the production debounce is unchanged.

Projekt: `tests/MedCompare.Tests/MedCompare.Tests.csproj` względem root repo. Poniższe polecenia zachowują operacyjny katalog roboczy `DrugCompare/`, tak jak główny README i skrypty; nie uruchamiaj testów live bez jawnej, osobnej kopii bazy. Assembly/namespace to `MedCompare.Tests`; zasób motywu XAML ma zgodną nazwę logiczną.

## API w pamięci, bez Docker

`BackendApiTests` obejmuje pięć scenariuszy rzeczywistego setupu endpointów (`BackendApplication.Create`) przez ASP.NET TestHost. Nie otwiera portu ani nie uruchamia kontenera/modelu. Konfiguracja wskazuje syntetyczne SQLite i osobny content root; zapytania nie zmieniają SHA-256. Pokrycie i ograniczenia: [Backend/README.md](../../DrugCompare/Backend/README.md). Pełny runner offline automatycznie wykonuje ten zestaw.

## Golden set RAG — offline, dane syntetyczne

`Fixtures/RagGoldenCases.json` zawiera 17 jawnych przypadków i oczekiwanych wyników. `RagGoldenSetTests` ładuje go jako osobne testy MSTest kategorii `Deterministic`. Fixture jest kopiowany do outputu; brak pliku, zduplikowane nazwy przypadków lub niezamierzone usunięcie przypadków zatrzymują zestaw.

Pokrycie: reviewed/verified, domyślne odrzucenie needs_review i jawny tryb roboczy, rejected/nieznany status, błędne/brakujące/powtórzone ID, zmieniona negacja w cytacie, krótki i powtórzony cytat, brak źródeł/wniosków, sprzeczny insufficient-evidence i null findings. Dopuszczone wyniki przechodzą także formatter: zachowany pełny syntetyczny warunek/negacja, lokalne [1], źródła poniżej, jawny status i brak niezweryfikowanej narracji modelu.

Dwa scenariusze `CheckerEvidenceStaysSeparateFromSourceSummaryEvenWithoutRagEvidence` sprawdzają ViewModel na atrapach usług: osobny wynik DDInter z dostępnymi źródłami RAG i bez nich. Brak źródeł nie uruchamia nawet atrapy generatora. Nie ma połączeń HTTP, bazy klinicznej ani rzeczywistej Ollama. To test kontraktów aplikacji, nie skuteczności modelu, rozumienia negacji ani klinicznej poprawności odpowiedzi. Pozostałe granice, m.in. kompletność cytowanych zdań przy wiązaniu evidence IDs, są pokryte w `OllamaServiceTests` z atrapą transportu.

English: 17 versioned JSON cases exercise review/citation contracts and extractive formatting, with two mocked ViewModel cases keeping DDInter separate. Tests use synthetic wording and fake services, not live model calls or patient data. Passing does not establish semantic entailment or clinical validity.

```powershell
pwsh -File DrugCompare/scripts/Test-Offline.ps1 -ContractsOnly
```

Polecenie powyżej wykonuje się z root repo; pełny `Test-CI.ps1` obejmuje te same nowe przypadki bez filtra.

## Diagnostyka bazy i rzeczywistej Ollama na kopii

`InspectLocalGroupEvidenceAndDatabase_ReadOnly` i testy live w `EvidenceInteractionTests` wymagają teraz jawnego `CLINICDADDY_TEST_DATABASE`. Nie wybierają automatycznie aktywnej bazy. Używać istniejącego, odrębnego snapshotu; test odrzuca standardową ścieżkę aktywnej bazy i działa w trybie read-only. Raport docelowy musi być nowym plikiem.

```powershell
$env:CLINICDADDY_TEST_DATABASE = (Resolve-Path './reports/snapshots/docker-standalone-20261222-153104.db').Path
$env:CLINICDADDY_GROUP_AUDIT = Join-Path (Get-Location) 'reports/database-new-audit.json'
dotnet test ../tests/MedCompare.Tests/MedCompare.Tests.csproj -c Release --filter 'FullyQualifiedName~InspectLocalGroupEvidenceAndDatabase_ReadOnly'
$env:CLINICDADDY_INTERACTION_OLLAMA_REPORT = Join-Path (Get-Location) 'reports/rag-new-live.json'
$env:CLINICDADDY_EXPECT_CLASS = '1'
dotnet test ../tests/MedCompare.Tests/MedCompare.Tests.csproj -c Release --filter 'FullyQualifiedName~ActualOllama_InteractionQuestions_ReadOnly'
```

Drugi test wywołuje prawdziwą lokalną Ollama i jawnie dopuszcza `needs_review` tylko w konfiguracji testu. To nie zmienia statusów w bazie ani konfiguracji aplikacji. Bez flagi HYBRID sprawdza samodzielny retrieval FTS i generowanie, bez budowania embeddingów. Nie ustawiaj `CLINICDADDY_BUILD_EMBEDDINGS` podczas tej kontroli. Po zakończeniu usuń flagi operacyjne przed zwykłą regresją lub użyj runnera offline. Inne starsze narzędzia operacyjne mogą mieć odrębne kontrakty — nie uruchamiaj ich masowo.

English: the database audit and EvidenceInteraction live tests now require an explicit snapshot through `CLINICDADDY_TEST_DATABASE`, never an implicit active database. The live test uses local Ollama in explicit unreviewed working mode without changing database review statuses. Without HYBRID it verifies standalone FTS generation, not full existing-vector-index coverage. Never enable index construction during a read-only audit.

## Powtarzalny przebieg / Reproducible run

Najprostszy niezależny zestaw, również gdy polityka Windows blokuje skrypty:

```powershell
dotnet test ../tests/MedCompare.Tests/MedCompare.Tests.csproj -c Release --filter "TestCategory=Deterministic" --logger trx --results-directory TestResults
```

Jeżeli system blokuje `.ps1`, nie zmieniaj automatycznie jego polityki. / If Windows blocks scripts, use the direct contract-test command above without changing execution policy.

```powershell
powershell -File scripts/Test-Offline.ps1
powershell -File scripts/Test-Offline.ps1 -ContractsOnly
```

Uruchamiaj z katalogu aplikacji. Skrypt usuwa flagi operacyjne tylko na czas procesu i potem je przywraca. Nie uruchamia importu, indeksowania ani rzeczywistej Ollama. Przy pierwszym odtworzeniu zależności NuGet może wymagać sieci; wykonanie testów nie wymaga modelu. Wynik i liczby testów zapisuje MSTest w `TestResults/*.trx`; kod wyjścia różny od zera oznacza błąd.

`Contracts/GeneralContractTests.cs` sprawdza zamkniętą macierz polityki statusów, identyfikatory i dosłowność cytatów, znane wartości wektorów oraz niezmienniki fuzji wyników dla stałych ziaren losowania. Dane są syntetyczne. Oczekiwany wynik jest wyliczany z jawnego kontraktu, nie oceniany przez model ani asystenta. Nie potwierdza to prawdziwości porad medycznych.

Pozostałe pliki sprawdzają repozytoria na tymczasowym SQLite, stany ViewModeli, anulowanie, historię, backupy, ustawienia, parser i układ WPF. Testy z `Operations/` oraz metody live wymagają jawnych flag; domyślnie są pomijane. Nie ustawiaj tych flag w zwykłym CI. Nowe testy mają używać fixture, atrap HTTP i tymczasowych baz, nigdy produkcyjnej bazy użytkownika.

## English

The commands above run reproducible tests without operational flags, real Ollama calls, imports or indexing. NuGet restore may require network access initially. MSTest writes machine-readable TRX results and a nonzero exit code indicates failure.

General contract tests use synthetic fixtures, an exhaustive status matrix, literal citation checks, known vector values and fixed-seed fusion invariants. No AI judge is involved. Other tests cover temporary SQLite repositories, ViewModel state, cancellation, history, backups, settings, parsing and WPF layout. Explicitly enabled operational/live tests are separate from routine regression. Technical correctness is not clinical validation.
