# Backend — etap 1 / Stage 1

## Automatyczne testy API offline — 2026-12-28

`BackendApiTests` używa `Microsoft.AspNetCore.TestHost`: tych samych mapowań endpointów co zwykły `Program`, ale transportu w pamięci, bez Kestrela na porcie, Docker i modeli. `BackendApplication.Create` wydziela jedynie konfigurację/startup do przetestowania; nie dodaje endpointów ani pisarza bazy.

Pięć scenariuszy: health vs readiness bez snapshotu, ograniczone wyniki rejestru/podpowiedzi i SHA-256 kopii, niepoprawne query/limit, brak tabeli rejestru z ogólnym komunikatem 503, oraz odrzucenie standardowej aktywnej ścieżki przed dostępem do pliku. POST zwraca 405, nieistniejące `/api/rag` 404; zapytanie wyglądające jak SQL pozostaje parametrem. Fixture to nowa syntetyczna baza tymczasowa, bez datasetów i danych pacjentów; przed/po odczytach hash pliku pozostaje zgodny. Testowa konfiguracja jawnie nadpisuje ścieżkę snapshotu i nie korzysta z konfiguracji produkcyjnej bazy.

Pełny przebieg: `pwsh -File scripts/Test-CI.ps1` z katalogu aplikacji. Testy API mają kategorię `Deterministic`, więc wchodzą także do runnera `Test-Offline.ps1 -ContractsOnly`. Restore zależności może wymagać sieci; same testy nie wykonują zewnętrznych żądań HTTP. Nie jest to nowy test obrazu Docker, Scout, uwierzytelniania sieciowego ani klinicznej poprawności danych. Historyczne wyniki kontenera poniżej nie zaliczają bieżącej bramki wydania.

English: five offline API tests run the production route setup through an in-memory ASP.NET transport and synthetic read-only SQLite fixtures. They cover readiness, query bounds, sanitized errors, unsupported writes/routes and unchanged snapshot hashes. No Docker engine, listening port, active database or Ollama is involved. Container build/Scout verification remains separate.

Weryfikacja lokalna i świeży klon kandydata: **203 zaliczone, 12 operacyjnych pominiętych; build 6 projektów: 0 błędów/ostrzeżeń**, preflight zielony. Raport: `reports/clean-clone-20261228-004104-38ed3b1b/result.json`. Nowe testy mają osobny tymczasowy content root, aby nie czytać lokalnych `appsettings.json` spoza fixture. Te zmiany nie były jeszcze commitowane/pushowane ani wykonywane przez hosted CI.

## Audyt datasetów i manifest kopii

Narzędzie Snapshot obsługuje także odczytowy audyt par i manifest JSON, bez migracji i zmiany rekordów:

```powershell
dotnet run --project ../tools/MedCompare.Snapshot/MedCompare.Snapshot.csproj -c Release -- audit C:\Copies\snapshot.db C:\Reports\new-manifest.json
```

Polecenie wykonuj z katalogu aplikacji. Wymaga samodzielnej kopii bez WAL/SHM oraz nowego pliku wyjściowego. Porównuje hash przed/po i nie uruchamia produkcyjnego inicjalizatora. [Format manifestu, wyniki i ograniczenia](../documentation/datasets/README.md). To nie jest narzędzie deduplikacji ani zatwierdzania danych klinicznych.

## Runtime .NET 10 LTS

Wszystkie projekty backendu używają `net10.0`, WPF i testy `net10.0-windows`. Docker buduje przez oficjalne SDK 10 i uruchamia ASP.NET 10; aktualny domyślny wariant obrazu bazuje na Ubuntu. Warstwa APT aktualizuje pakiety w tej samej dystrybucji. Nie dodano migracji bazy ani nowego właściciela zapisów. Starsze sekcje poniżej opisują historię wydzielania backendu; bieżący wynik Scout i digest są w [DOCKER_SCOUT_FIXES.md](../documentation/checkpoints/DOCKER_SCOUT_FIXES.md).

All backend projects target `net10.0`; WPF/tests target `net10.0-windows`. Docker uses the official SDK/ASP.NET 10 images (currently Ubuntu-based). Distro updates stay within the base release. No database migration or write ownership change is introduced. Historical extraction notes below may mention earlier framework versions; see the linked Scout checkpoint for current image results.

## Zweryfikowany Docker / Verified Docker

Build obrazu i uruchomienie projektu Compose `clinicdaddy` przeszły. Backend jest dostępny na `http://127.0.0.1:18080`. Test kontenera: health/ready 200, rejestr APAP 3 wyniki, podpowiedzi `ibu` 8 wyników, nieprawidłowe filtry 400, POST 405. SHA256 zamontowanego snapshotu przed i po testach jest identyczne. Aktywna baza nie była otwierana ani montowana.

Eksporter po SQLite Backup API ustawia **wyłącznie w nowym pliku docelowym** `journal_mode=DELETE`. Jest to konieczne dla samodzielnego pliku montowanego read-only: snapshot odziedziczony z WAL może wymagać sąsiednich plików WAL/SHM i zwracać błąd otwarcia w kontenerze. Stary snapshot można ponownie wyeksportować do nowego pliku bez otwierania aktywnej bazy. Test kontraktowy sprawdza eksport ze źródła WAL i brak sidecarów w wyniku.

Image build and Compose project `clinicdaddy` startup passed. Container HTTP checks passed (200/400/405), with an unchanged snapshot SHA256. The active database was neither opened nor mounted. The exporter now converts only the new destination to DELETE journal mode, producing a standalone read-only snapshot without WAL/SHM dependencies. Earlier engine-unavailable notes below describe the previous validation stage, not the current status.

## Etap 2 — adaptery SQLite i API odczytowe / SQLite adapters and read API

`../src/MedCompare.Sqlite` zawiera fizyczne źródła adapterów w `SQLite/`, jedyne źródło SQL w `database/` i buduje niezależną bibliotekę `net10.0`. `../src/MedCompare.Core` zawiera modele, kontrakty, dokumenty i logikę RAG. Żaden z tych projektów nie linkuje plików C# spoza swojego katalogu. WPF referencjonuje biblioteki; zachowuje lokalną konfigurację, migracje i wyłączne zarządzanie zapisami aktywnej bazy. Host nie rejestruje migracji, importu, historii zapisu ani restore. Polecenia poniżej nadal uruchamia się z katalogu `DrugCompare/`; kontekst Docker jest poziom wyżej, z allowlistą backendu w root `.dockerignore`.

`SnapshotExport` używa SQLite Backup API ze źródłem `Mode=ReadOnly`, tworzy wyłącznie nowy plik (istniejący cel powoduje błąd) i sprawdza jego integralność. Nie używaj zwykłego kopiowania aktywnej bazy z pominięciem WAL.

```powershell
dotnet run --project ../tools/MedCompare.Snapshot/MedCompare.Snapshot.csproj -c Release -- C:/absolute/source.db C:/absolute/new-snapshot.db
$env:Snapshot__Path = 'C:/absolute/new-snapshot.db'
dotnet run --project ../src/MedCompare.Host/MedCompare.Host.csproj -c Release --urls http://127.0.0.1:18080
```

API wymaga absolutnej ścieżki do istniejącej kopii. Fabryka snapshotów nie tworzy ani nie seeduje bazy; odrzuca standardową ścieżkę aktywnej bazy i symlinki oraz wymusza `ReadOnly`, prywatny cache i brak poolingu. Dla niestandardowej aktywnej bazy ustaw również `Snapshot__ActiveDatabasePath`, aby jawnie ją wykluczyć. Samą inną nazwą pliku nie można dowieść, że nie jest hardlinkiem aktywnej bazy — używaj eksportera i read-only mountu, nie aliasów tego samego pliku.

| Endpoint | Kontrakt |
| --- | --- |
| `GET /healthz` | Żywotność procesu i tryb dostępu. |
| `GET /readyz` | Faktyczny odczyt tabeli rejestru; 503 bez dostępnego snapshotu. |
| `GET /api/capabilities` | Brak klinicznych operacji zapisu. |
| `GET /api/registry?q=APAP&limit=20` | Rejestr; zapytanie 2–120 znaków, limit 1–100. |
| `GET /api/medications/suggestions?q=ibu` | Do ośmiu podpowiedzi z rozpoznanym składem. |

Brak konfiguracji snapshotu: odczyt API zwraca 503. Nieprawidłowy filtr: 400. Brak endpointów POST/PUT/DELETE; POST do trasy GET zwraca 405. Błędy bazy nie ujawniają ścieżek w odpowiedzi. API jest przeznaczone wyłącznie dla localhost; nie wystawiaj go publicznie bez autoryzacji i limitów ruchu.

Docker:

```powershell
docker build -f Backend/Dockerfile -t clinicdaddy-backend:local ..
$env:SNAPSHOT_FILE = 'C:/absolute/new-snapshot.db'
docker compose -f compose.yaml -f compose.backend.yaml -f compose.snapshot.yaml config
docker compose -f compose.yaml -f compose.backend.yaml -f compose.snapshot.yaml up --build -d
```

Snapshot jest montowany tylko do odczytu; brak automatycznego tworzenia ścieżki bind mount. Nie montuj aktywnej bazy. Weryfikacja lokalna: pełny build i 149 testów przeszły, 9 operacyjnych pominiętych; sprawdzono HTTP, odmowę zapisu SQLite i niezmienność hasha snapshotu. Build Dockera został wywołany, ale silnik `dockerDesktopLinuxEngine` nie działał — obraz i jego działanie w kontenerze **nie są jeszcze potwierdzone**.

### English — stage 2

SQLite adapters and SQL assets now belong to the independent net10.0 project `../src/MedCompare.Sqlite`, referenced by WPF and Host. Assembly identities now follow MedCompare.*; user-profile compatibility remains unchanged. The desktop retains active-database write ownership. Host only exposes bounded GET registry/suggestion queries; it never initializes, migrates or writes the clinical database.

Use the snapshot exporter above: SQLite Backup API reads the source in read-only mode, reserves a new destination without overwriting and checks integrity. Configure an absolute `Snapshot__Path`, optionally `Snapshot__ActiveDatabasePath` for a custom desktop location. The snapshot factory never falls back to the desktop database; symlinks and the configured active path are rejected. SQLite read-only mode and the read-only Docker mount are independent safeguards. Do not substitute a hardlink or the live database.

Local build/regression and HTTP smoke checks passed; the snapshot hash remained unchanged. Docker configuration validated, but the actual image build was blocked because Docker Desktop's Linux engine was unavailable. Container build/runtime validation remains outstanding. The earlier stage-one description below is historical.

## Etap 1 — historia / Stage 1 — history

`Core` jest biblioteką `net8.0` bez WPF. Kompiluje modele, kontrakty, modele dokumentów oraz implementacje RAG. Źródła są tymczasowo podłączone jako linked files z dotychczasowych katalogów: jedna implementacja, brak kopiowania klas. WPF wyklucza je ze swojej kompilacji i używa `ProjectReference` do Core. Zachowano namespace, aby nie zmieniać bindingów i kontraktów UI. Nazwa namespace `Features.ChPLNavigator.Models` pozostaje przejściowa; nie oznacza zależności od UI.

SQLite, import i ViewModele pozostają w procesie desktopowym. Core nie referencjonuje WPF ani SQLite. Widoczność wewnętrznych pomocników dla obecnych adapterów SQLite zachowano przez `InternalsVisibleTo("DrugCompare")`.

`Host` jest niezależnym ASP.NET Core hostem: `/healthz` i `/api/capabilities`. Nie ma dostępu do bazy ani klinicznych endpointów. WPF nadal działa lokalnie i nie wymaga uruchomienia hosta. Celowo nie dodano otwartego HTTP API przyjmującego dowolne źródła lub wykonującego import/restore.

```powershell
dotnet build ../MedCompare.sln -c Release
dotnet run --project ../src/MedCompare.Host/MedCompare.Host.csproj --urls http://127.0.0.1:18080
docker compose -f compose.yaml -f compose.backend.yaml config
docker compose -f compose.yaml -f compose.backend.yaml up --build -d
```

Ostatnie polecenie uruchamia kontenery; nie zostało wykonane w ramach tej zmiany. Host kontenerowy pracuje bez roota, z read-only filesystem, bez capabilities i bez montowania bazy. Przed produkcją przypnij wersje/digesty obrazów.

Następny etap: wydzielenie adapterów SQLite i parsera, jawne ścieżki danych zamiast profilu Windows, API odczytowe na kopii bazy, autoryzacja i dopiero potem decyzja o jednym właścicielu zapisów. Nie wolno uruchomić niezależnego importera kontenerowego na aktywnym pliku WPF.

## English

Core is a WPF-free net8.0 library compiling shared models, contracts and RAG implementations through linked source files. The desktop references that assembly and keeps the existing namespaces/UI. SQLite adapters and write ownership remain in the desktop process.

Host is a runnable ASP.NET Core foundation with health/capability endpoints only. It has no database access or clinical API. The Compose overlay binds it to localhost:18080, with a non-root, read-only container and no database mount. Container execution has not been validated yet. This is an incremental extraction, not a completed backend migration; read-only adapters, authenticated APIs and write ownership are subsequent acceptance gates.
