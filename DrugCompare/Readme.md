# MedCompare

> Dokument główny projektu: [MedCompare — README repozytorium](../README.md). Ten plik jest szczegółową instrukcją implementacji. Solution to MedCompare.sln, assembly i namespace używają MedCompare, a klient uruchamia się jako MedCompare.App.exe. ClinicDaddy/CLINICDADDY_* pozostają wyłącznie warstwą zgodności istniejących profili, zmiennych i nazw operacyjnych; katalog DrugCompare/ zachowuje skrypty i dokumentację.

> Canonical project overview: [repository README](../README.md). This file contains implementation details. Dataset provenance and known gaps: [DATA_PROVENANCE.md](documentation/DATA_PROVENANCE.md).

Lokalna aplikacja desktopowa WPF (.NET 10 LTS, Windows) do przeglądania rejestru leków, ICD, interakcji i dokumentów ChPL, z wyszukiwaniem hybrydowym i opcjonalną Ollama.

**Język / Language:** [Polski](#polski) · [English](#english)

> Narzędzie pomocnicze, nie klinicznie zwalidowany system. Brak wyniku nie potwierdza bezpieczeństwa terapii. Import nie oznacza zatwierdzenia treści.

## Polski

Dokumentacja uzupełniająca i checkpointy: [documentation/README.md](documentation/README.md).

### Szybki start offline

Jeden launcher dla WPF, odczytowego API Docker i opcjonalnej Ollama: [QUICKSTART.md](QUICKSTART.md). `Start-ClinicDaddy.ps1` domyślnie nie pobiera ani nie buduje; jednorazowe przygotowanie wymaga jawnego `-Prepare`. Testuj na osobnym profilu/snapshotcie, nie aktywnej bazie.

### Wydzielenie backendu — aktualizacja

Etap 2: adaptery SQLite kompiluje osobny `../src/MedCompare.Sqlite`; korzystają z niego WPF oraz Host. API odczytuje wyłącznie wskazany snapshot (`Snapshot__Path`, `Mode=ReadOnly`), bez migracji i endpointów zapisu. Narzędzie `../tools/MedCompare.Snapshot` tworzy nową spójną kopię przez SQLite Backup API, bez nadpisywania, z trybem DELETE dla samodzielnego pliku. Build .NET 10: bez ostrzeżeń; regresja 149 zaliczonych, 9 pominiętych. Build Dockera, test API na kopii i restart przeszły; hash kopii jest niezmieniony. Scout: 0 Critical, 0 High, 21 Medium, 3 Low (nie zero CVE). Szczegóły: [Backend/README.md](Backend/README.md), [checkpoint Scout](documentation/checkpoints/DOCKER_SCOUT_FIXES.md).

Modele, kontrakty i implementacje RAG znajdują się fizycznie w `../src/MedCompare.Core` (`net10.0`, bez WPF), a adaptery w `../src/MedCompare.Sqlite/SQLite`. Nie ma linkowania źródeł C# spoza tych projektów; pilnuje tego test CI. WPF i testy używają `net10.0-windows`, biblioteki i narzędzia backendu `net10.0`; Docker używa SDK/ASP.NET 10. WPF zachowuje UI oraz własność zapisów aktywnej bazy; host odczytuje osobny snapshot przez bibliotekę adapterów. Pełny zakres operacji aplikacji nie został jeszcze udostępniony przez API.

### Status projektu

Projekt jest przygotowywany do MVP. Nazwa produktu to ClinicDaddy; projekt, namespace i EXE nadal nazywają się DrugCompare. Dokumentacja opisuje bieżącą architekturę, nie dziennik kolejnych prób.

Ostatni potwierdzony stan lokalnego korpusu: **6255 dokumentów ChPL, 282678 chunków, 195816 unikalnych wektorów**. Indeks pokrył wszystkie zaimportowane chunki; `integrity_check` indeksu zwrócił `ok`. To lokalny snapshot, nie gwarancja kompletności ani aktualności całego rejestru. Dokumenty robocze nadal wymagają przeglądu.

Po powiększeniu bazy poprawiono dobór dowodów: przydatność dla pary jest sprawdzana przed top-K rankingu i fuzją, a nie dopiero po odrzuceniu pozostałych kandydatów. Trzy pytania live (ibuprofen/ketorolac, amlodypina/klarytromycyna, Ibuprom/diclofenac) przeszły ostatnią próbę. Raporty historyczne są w `reports/archive/`; nie zastępują powtarzalnych testów.

### Funkcje

- Polski Rejestr Leków i ICD Looker;
- Interaction Checker, historia sprawdzeń i audyt;
- ChPL Navigator: pobieranie PDF, ekstrakcja tekstu, sekcje, zapis i eksport;
- Evidence Assistant: podpowiedzi leków, lokalny checker par, retrieval i dowody wybrane przez Ollama;
- trwałe ustawienia Ollama, diagnostyka bazy, backup i restore SQLite.

Ogólny import EMA/DDInter pozostaje wyłączony przez implementacje `DisabledDataManagement*`. Odczyt istniejących interakcji i osobny import ChPL działają niezależnie.

### Architektura

Jedno główne rozwiązanie znajduje się w katalogu repozytorium: [MedCompare.sln](../MedCompare.sln). Zawiera wszystkie 6 projektów w `../src/`, `../tests/` i `../tools/`; wrappery Source/Backend usunięto z Solution Explorer. Polecenia w tej dokumentacji wykonuj nadal z operacyjnego katalogu `DrugCompare/`, dlatego ścieżka rozwiązania to `../MedCompare.sln`. Nazwy assembly to MedCompare.*, namespace używają MedCompare.*, a klient uruchamia się jako `MedCompare.App.exe`. Odwołania XAML, zasób motywu testów i friend assemblies zostały zaktualizowane razem. Zachowano profil `%LocalAppData%/ClinicDaddy`, zmienne CLINICDADDY_* i dotychczasowe lokalne dane/config; nie przenoszono danych ani raportów.

Rozwiązanie zawiera WPF, testy oraz cztery projekty backendu: Core, Sqlite, Host i Snapshot. Współdzielone biblioteki zachowują jeden zestaw źródeł. Warstwy są podziałem odpowiedzialności, nie osobnymi mikroserwisami.

```text
MainWindow / XAML → ViewModele / polecenia MVVM
                         ↓
               kontrakty i usługi Application
                 ├─ repozytoria SQLite → dane lokalne
                 ├─ HTTP → PDF → tekst → sekcje → chunki
                 └─ FTS5 + embeddingi → RRF → kwalifikacja dowodów
                                            ↓
                              Ollama wybiera ID → walidacja → UI
```

| Katalog | Odpowiedzialność |
| --- | --- |
| `../src/MedCompare.App/Features/` | Widoki i ViewModele modułów. |
| `../src/MedCompare.App/` | Wspólne widoki, stan, zachowania WPF i usługi desktopowe. |
| `../src/MedCompare.Host/` | Odczytowy Host HTTP. |
| `../tools/MedCompare.Snapshot/` | Eksporter, jawny bootstrap i audyt kopii. |
| `../src/MedCompare.Core/` | Modele, kontrakty, dokumenty, polityka źródeł i walidacja RAG. |
| `../src/MedCompare.Sqlite/SQLite/` | Repozytoria, migracje, backup i baza wiedzy. |
| `../src/MedCompare.Sqlite/SQLite/Rag/` | FTS5, cache wektorów, ranking, rozpoznawanie par i podpowiedzi. |
| `../src/MedCompare.Sqlite/database/` | Jedyne źródło schematu i migracji. |
| `../tests/MedCompare.Tests/` | Testy kontraktów, integracji i stanów; `Operations/` zawiera narzędzia operacyjne. |
| `scripts/` | Publikacja i uruchamianie testów. |

`App.xaml.cs` składa zależności przez DI. Startup wczytuje konfigurację i preferencje, rozwiązuje ścieżkę bazy, wykonuje migracje, następnie pokazuje okno. Repozytoria otwierają połączenia dla operacji; singleton fabryki nie jest jednym wspólnym połączeniem. Część ViewModeli zależy od WPF — logika nie jest jeszcze gotową biblioteką serwerową Linux.

### Dane i RAG

#### Podsumowanie i cytowania w Evidence Assistant

Odpowiedź zaczyna się krótkim podsumowaniem: maksymalnie dwa kompletne fragmenty wybrane przez Ollama, z lokalnymi odnośnikami `[1]`, `[2]`. Podsumowanie jest **ekstrakcyjne**, nie swobodnie parafrazowane; aplikacja nie urywa warunków ani negacji, aby zmieścić tekst w limicie. Poniżej znajduje się lista „Źródła cytowane”: nazwa produktu, sekcja ChPL, status weryfikacji, oryginalny cytat i link dokumentu, jeżeli jest dostępny. Powtórne użycie tego samego fragmentu źródłowego zachowuje ten sam numer; techniczne ID chunków pozostają w oddzielnej tabeli wszystkich wyszukanych fragmentów.

DDInter ma osobny panel i nie jest dopisywany do odpowiedzi modelu jako jej część. Weryfikacja obejmuje dozwolone ID i dosłowność cytatów; nie stanowi walidacji klinicznej ani gwarancji kompletności. `needs_review` pozostają jawnie oznaczone. Brak dowodów, błąd lub anulowanie nie są zastępowane wymyślonym podsumowaniem. Numery cytowań dotyczą tylko bieżącej odpowiedzi.

Formatowanie sprawdza `RagAnswerFormatterTests`; test operacyjny `AdditionalRagDiagnostics` wymaga jawnego snapshotu i może korzystać z osobnego pełnego indeksu. Nie uruchamia importu ani ponownego indeksowania. Regresja tego etapu: 155 zaliczonych, 12 testów operacyjnych pominiętych.

Test rzeczywistej `qwen3:8b` na izolowanej kopii z indeksem `embeddinggemma`: ketorolac + diclofenac, Nurofen + diclofenac oraz clarithromycin + amlodipine zwróciły podsumowania i numerowane źródła (ok. 22–37 s). Dwa przypadki nierozpoznanych nazw poprawnie wymagały doprecyzowania bez wywołania modelu. Łącznie 5/5 oczekiwań technicznych; nie jest to potwierdzenie prawdziwości interpretacji klinicznej. Użyto jawnego trybu roboczego `AllowNeedsReview=true`, bez zmian statusów.

Korpus: `chpl_documents → chpl_sections → knowledge_chunks`, z indeksem `knowledge_chunks_fts`. Dane kliniczne pozostają źródłem prawdy. Osobny cache wektorów: `%LocalAppData%\ClinicDaddy\search\embeddings.db`.

- FTS i podobieństwo embeddingów tworzą niezależne listy, łączone przez Reciprocal Rank Fusion. Model embeddingowy: `embeddinggemma`; generator domyślnie `qwen3:8b`.
- Cache uwzględnia korpus, endpoint, digest modelu, wersję przetwarzania i hash treści. Filtry produktu, sekcji i aktualnego statusu są respektowane przy odczycie. Brak embeddingów powoduje fallback do FTS, nie potwierdzenie braku interakcji.
- Rozpoznane pary korzystają z sekcji 4.5. Model wybiera identyfikatory dowodów; aplikacja pobiera oryginalny cytat. Odpowiedzi o parach są ekstrakcyjne, bez niezweryfikowanej parafrazy.
- Jawny katalog ATC obejmuje obecnie ibuprofen, diclofenac i ketorolac w obsługiwanej regule NLPZ do stosowania ogólnoustrojowego. Wymaga odpowiedniego zdania ChPL, odrzuca analogie, trzeci lek i niezgodne dowody miejscowe. Wspólna klasa nie ustala severity ani przeciwwskazania.
- Wynik DDInter jest osobny od odpowiedzi Ollama. Nazwy handlowe wymagają rozpoznanego składu; podpowiedzi nie obejmują automatycznie całego rejestru.
- `Rag:AllowNeedsReview=true` jawnie dopuszcza robocze źródła z ostrzeżeniem. `rejected` są wykluczone. Statusów nie podnosi ani model, ani import.

Źródła mapowania: [ibuprofen M01AE01](https://atcddd.fhi.no/atc_ddd_index/?code=M01AE01), [diclofenac M01AB05](https://atcddd.fhi.no/atc_ddd_index/?code=M01AB05), [ketorolac M01AB15](https://atcddd.fhi.no/atc_ddd_index/?code=M01AB15). Nie jest to kompletny katalog klas leków.

### Uruchomienie i konfiguracja

Wymagany Windows i SDK obsługujące .NET 10 do budowania (zalecane SDK 10). Dla wydania zależnego od frameworka potrzebny jest aktualny .NET 10 Desktop Runtime; wydanie self-contained zawiera runtime. Przygotuj kompletną bazę startową z udokumentowanym pochodzeniem; projekt nie tworzy pełnego korpusu z pustej bazy. Ustaw `ConnectionStrings:DefaultConnection` w lokalnym `appsettings.json`. Dla domyślnej bazy aktywne dane są przechowywane w `%LocalAppData%\ClinicDaddy\data\medcompare.db`. Bazy i ustawienia użytkownika nie powinny trafiać do Git.

Skopiuj `appsettings.example.json` do `appsettings.json` przed pierwszym uruchomieniem. Przykład nie zawiera sekretów; domyślnie odrzuca źródła `needs_review`. Ich użycie wymaga świadomego włączenia `Rag:AllowNeedsReview`, nie zmiany statusów w bazie.

```powershell
dotnet restore ../MedCompare.sln
dotnet build ../MedCompare.sln -c Release
ollama pull embeddinggemma
ollama pull qwen3:8b
```

Konfiguracja używa `Rag:Ollama` (`Enabled`, `Endpoint`, `Model`, `TimeoutSeconds`) oraz `Rag:Embeddings` (`Enabled`, `Endpoint`, `Model`, opcjonalnie `IndexPath`). Domyślny endpoint hosta: `http://127.0.0.1:11434/`. Preferencje generatora można zapisać w UI; restart stosuje zmiany. Modele nie są automatycznie pobierane.

Indeksowanie uruchamiaj po imporcie z Evidence Assistant; można anulować i wznowić zapisane partie. Nie uruchamiaj drugiego indeksowania równolegle. Nie udostępniaj aktywnego pliku SQLite niezależnym pisarzom.

### Testy

```powershell
dotnet test ../tests/MedCompare.Tests/MedCompare.Tests.csproj -c Release --filter "TestCategory=Deterministic" --logger trx --results-directory TestResults
powershell -File scripts/Test-Offline.ps1
powershell -File scripts/Test-Offline.ps1 -ContractsOnly
```

Pierwsze polecenie uruchamia wyłącznie niezależne kontrakty i działa również przy zablokowanych skryptach PowerShell. Nie zmieniaj polityki wykonywania tylko na potrzeby runnera. Ostatnia pełna regresja: 149 zaliczonych, 9 testów środowiskowych pominiętych; raport TRX jest lokalnym wynikiem wykonania, nie oceną asystenta.

Skrypt izoluje testy od odziedziczonych flag operacyjnych. Testy używają fixture, atrap HTTP i tymczasowych baz, nie oceny przez model. Wynik zapisuje MSTest w `TestResults/*.trx`; kod wyjścia informuje o powodzeniu. Pierwszy restore NuGet może wymagać sieci. Testy live/operacyjne są domyślnie pomijane; ich jawne włączenie może uruchomić sieć lub zapis do lokalnej bazy. Szczegóły: [testy PL/EN](../tests/MedCompare.Tests/README.md).

Testy techniczne sprawdzają kontrakty, cytaty, filtry, ranking, anulowanie, historię, ustawienia, backupy, parser i układ WPF. Nie dowodzą poprawności klinicznej wniosków ani kompletności danych.

### Import, publikacja i pozostałe prace

Kontynuacja importu objęła 20 partii: +3789 dokumentów, 5466 pominięć (niekoniecznie unikalnych), 745 błędów — 615 odpowiedzi bez PDF, 129 bez sekcji, 1 błąd dekodowania. Każda partia miała backup i raport; import nie został utożsamiony z ukończeniem rejestru. Brak OCR i niedostępne źródła wymagają osobnej obsługi. Zachowuj manifesty również przy archiwizacji, żeby nie ponawiać stale tych samych pozycji.

Publikacja: `scripts/Publish-Portable.ps1` — najpierw sprawdź jego parametry. Nadal wymagany jest test gotowej paczki na czystym Windows. Pełny plan: [FINISHING_PLAN.md](FINISHING_PLAN.md); układ plików: [PROJECT_LAYOUT.md](PROJECT_LAYOUT.md).

Pakowanie wymaga teraz `-SeedDatabasePath` ze zweryfikowaną kopią, nie aktywną bazą; do paczki trafia konfiguracja przykładowa bez lokalnych preferencji. Lokalny test ZIP .NET 10 przeszedł na izolowanym profilu (APAP 22 wyniki, exit 0). Szczegóły i hash: [PORTABLE_ACCEPTANCE.md](documentation/checkpoints/PORTABLE_ACCEPTANCE.md). `CLINICDADDY_DATA_ROOT` pozwala przekierować domyślne ścieżki danych w osobnym procesie testowym, bez zmiany standardowego profilu.

Podstawowy Docker Compose uruchamia Ollama na localhost:11435. Nakładki dodają API na localhost:18080 i osobny snapshot montowany read-only. WPF pozostaje na Windows i jest jedynym właścicielem zapisów aktywnej bazy. Build/runtime kontenera wymaga jeszcze weryfikacji; publiczne API i worker zapisu nie są gotowe. Instrukcja: [DOCKER_SETUP.md](DOCKER_SETUP.md).

### Ograniczenia bezpieczeństwa

Nie wysyłaj danych identyfikujących pacjenta do niezatwierdzonego endpointu. Konfiguracja HTTP(S) może wskazywać serwer zdalny. Raporty i logi mogą zawierać ścieżki lokalne; nie publikuj ich bez przeglądu. Przywracanie danych wymaga sprawdzonej kopii i kopii przed nadpisaniem. Porządkowanie projektu nie jest zgodą na usuwanie baz i backupów.

## English

Supporting documentation and checkpoints: [documentation/README.md](documentation/README.md).

### Offline-first quick start

See [QUICKSTART.md](QUICKSTART.md) for a single Desktop/Docker launcher. Normal startup uses existing binaries/images without downloads or builds; initial setup explicitly uses `-Prepare`. WPF stays on Windows and the Docker API reads only a separate snapshot.

### Backend extraction update

Stage 2: SQLite adapters now compile in `../src/MedCompare.Sqlite`. WPF keeps active-database writes; Host exposes GET registry/suggestion endpoints against an explicitly configured read-only snapshot, without migrations or write APIs. `../tools/MedCompare.Snapshot` creates a consistent new standalone DELETE-mode copy through SQLite Backup API without overwriting. .NET 10 build, 149 regression tests (9 skipped), Docker build, HTTP checks and restart passed; the snapshot hash remained unchanged. Scout reports 0 Critical, 0 High, 21 Medium and 3 Low, not zero CVEs. See [backend documentation](Backend/README.md) and [Scout checkpoint](documentation/checkpoints/DOCKER_SCOUT_FIXES.md).

Models, contracts and RAG implementations physically belong to WPF-free `../src/MedCompare.Core`; adapters belong to `../src/MedCompare.Sqlite/SQLite`. Neither project links external C# sources, and CI guards this boundary. The desktop retains its UI and active-database write ownership; Host reads a separate snapshot through the extracted adapters. Not all desktop operations are exposed through APIs yet.

### Project status and features

ClinicDaddy is a Windows WPF application targeting .NET 10 LTS. WPF/tests target `net10.0-windows`, backend libraries/tools target `net10.0`, and Docker uses SDK/ASP.NET 10. The project, namespaces and executable retain the name DrugCompare. It provides Polish medicinal-product and ICD lookup, interaction checking/history, ChPL extraction and ingestion, an Evidence Assistant, settings, audit and SQLite backup/restore. General EMA/DDInter bulk import remains disabled; existing interaction data and the dedicated ChPL importer are separate.

The last verified local snapshot contains **6,255 documents, 282,678 chunks and 195,816 unique vectors**, with full imported-chunk coverage and an index integrity check of `ok`. This does not establish registry completeness or clinical validity. After fixing evidence selection before ranking limits, all three live interaction questions passed. Historical execution reports belong in `reports/archive/`, not in the operational instructions.

### Architecture

The only solution is [MedCompare.sln](../MedCompare.sln) at repository root and contains all six projects. Commands here run from the application directory, using `../MedCompare.sln`. Solution Explorer folders are logical; project files remain in their existing directories.

The solution contains WPF, tests and four backend projects: Core, Sqlite, Host and Snapshot. Shared libraries compile one source set, organized by responsibility rather than separate microservices. `App.xaml.cs` is the desktop DI composition root: configuration, database resolution and migrations precede window creation. Repositories open connections per operation.

| Area | Responsibility |
| --- | --- |
| `Features`, `Views`, `ViewModels`, `Presentation` | XAML modules, MVVM state and shared WPF behavior. |
| `Application` | Models, contracts, orchestration, source policy and validation. |
| `Backend` | Core/Sqlite libraries, read-only HTTP Host and Snapshot exporter. |
| `../src/MedCompare.Core` | Shared models, contracts, documents and RAG policy/validation. |
| `../src/MedCompare.Sqlite/SQLite` | SQL repositories, migrations, backup and knowledge ingestion. |
| `../src/MedCompare.Sqlite/SQLite/Rag` | FTS5, vector cache, hybrid ranking, pair resolution and name suggestions. |
| `MedCompare.Tests` | Deterministic contracts, integration/state tests and opt-in operations. |

The corpus is `chpl_documents → chpl_sections → knowledge_chunks`, with FTS5 alongside it. The clinical database remains authoritative. Embeddings are stored in a separate SQLite cache under the user's ClinicDaddy search directory.

### Retrieval and evidence

#### Short summaries and numbered citations

Evidence Assistant now begins with at most two complete source passages selected by Ollama, followed by local references such as `[1]`, `[2]`. This is an **extractive summary**, not unchecked medical paraphrasing; qualifiers and negations are not truncated. The cited-source list below includes product, ChPL section, review status, verbatim quotations and the document URL when available. Reused source fragments keep the same reference number. Technical chunk IDs remain in the separate retrieved-fragment table.

DDInter is displayed separately, not merged into model output. Citation membership and literal quotation checks do not establish clinical validity, completeness or entailment of any broader interpretation. Working sources retain their `needs_review` warning. Missing evidence, cancellation and errors are reported explicitly. Citation numbers apply only to the current answer. Formatter tests and opt-in real-Ollama snapshot diagnostics cover this flow; routine regression at this stage: 155 passed, 12 operational tests skipped.

Real `qwen3:8b` checks using an isolated database copy and its full `embeddinggemma` index passed all five technical scenarios: three cited answers (about 22–37 seconds) and two unresolved-name requests correctly stopped before model invocation. Working `needs_review` sources were explicitly allowed only in test configuration; statuses were not changed. This is not clinical validation.

FTS and `embeddinggemma` cosine rankings are combined through Reciprocal Rank Fusion. Current product, section and review filters are enforced. Cache identity includes corpus, endpoint, model digest, preprocessing version and content hash. Unavailable embeddings fall back to FTS.

For resolved medication pairs, usable evidence is qualified **before** semantic top-K and fusion, preventing unrelated documents from crowding it out. Pair retrieval uses section 4.5. Default generator `qwen3:8b` selects evidence IDs; application code supplies literal quotations. Pair output is extractive, not an unchecked medical paraphrase. DDInter results remain separate.

The explicit ATC catalogue currently supports systemic ibuprofen, diclofenac and ketorolac for the documented NSAID rule, with the references linked in the Polish section. A relevant coadministration passage is required; analogies, third-drug statements and incompatible topical evidence are rejected. Membership alone never establishes severity or a contraindication. Working mode may explicitly allow `needs_review` with a warning; rejected evidence is excluded and status is never automatically promoted.

### Setup and testing

Use Windows and an SDK supporting .NET 10 (SDK 10 recommended). Framework-dependent WPF builds require the current .NET 10 Desktop Runtime; self-contained packages include it. Configure a valid seed database with documented provenance through `ConnectionStrings:DefaultConnection`; an empty file is not a complete database. Build and model-install commands are listed above. Both generation and embedding endpoints default to localhost:11434. Ollama models are not downloaded automatically.

Copy `appsettings.example.json` to local `appsettings.json` before first startup. The example contains no secrets and rejects `needs_review` by default; enabling working sources is an explicit operator decision, not a database status promotion.

Run `scripts/Test-Offline.ps1` for routine regression or add `-ContractsOnly` for general deterministic contracts. The runner temporarily removes inherited operational flags, then restores them. Fixtures, HTTP doubles and temporary databases replace live dependencies; no AI judge is used. NuGet restore may need network initially. MSTest emits TRX results and a nonzero exit code on failure. See [test documentation](../tests/MedCompare.Tests/README.md).

The continued import added 3,789 documents over 20 batches, with backups and individual reports; 745 attempts failed and 5,466 skips may include repeated records. Do not equate that loop with full registry coverage. OCR, source availability, clinical review and currency remain separate work.

### Delivery and limitations

If Windows blocks PowerShell scripts, use the direct `dotnet test` command with `TestCategory=Deterministic` shown above. Do not change execution policy just to run the wrapper. The latest full regression produced 149 passes and 9 environment-dependent skips, recorded in a local TRX file.

Portable publishing uses `scripts/Publish-Portable.ps1`; inspect its parameters and test the package on a clean Windows system. [FINISHING_PLAN.md](FINISHING_PLAN.md) records remaining acceptance work. [PROJECT_LAYOUT.md](PROJECT_LAYOUT.md) describes directory ownership.

Packaging requires `-SeedDatabasePath` pointing to a verified copy, never the active database, and ships sanitized example configuration. The extracted .NET 10 ZIP passed a local isolated-profile WPF smoke test (APAP: 22 products; exit 0). See [portable acceptance](documentation/checkpoints/PORTABLE_ACCEPTANCE.md) for hashes and the remaining clean-Windows gate. `CLINICDADDY_DATA_ROOT` redirects default data locations for an explicitly isolated process without changing standard profile behavior.

Base Compose runs Ollama on localhost:11435; overlays add a read-only snapshot API on localhost:18080. WPF remains on Windows and owns active database writes. Container build/runtime validation is outstanding; public APIs and write workers require further controls. See [Docker setup](DOCKER_SETUP.md). Do not mount the live desktop SQLite file into an independent writer.

No missing result proves a combination safe. Technical tests are not clinical validation. Do not transmit identifiable patient data to unapproved endpoints. Review local paths and sensitive information before publishing reports or logs; preserve databases and backups during cleanup.
