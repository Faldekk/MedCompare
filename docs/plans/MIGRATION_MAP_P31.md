# Mapa migracji P3.1 — układ projektów i nazwa MedCompare / P3.1 migration map

> Status: **układ i rename wdrożone lokalnie.** Sześć projektów jest w `src/`, `tools/`, `tests/`; pięć SQL-i należy do `src/MedCompare.Sqlite/database/`. Jedynym rozwiązaniem jest `MedCompare.sln`; assembly, namespace i UI używają MedCompare. Zachowano GUID-y i istniejące profile ClinicDaddy/CLINICDADDY_*, bez przenoszenia danych. Restore zwykłym systemowym dotnet naprawiono przez SDK paths w global.json — SDK 8/11 nie zastępowały wymaganego SDK 10. Nie przenoszono lokalnych baz, bin/obj, raportów ani konfiguracji użytkownika.

Aktualizacja środowiska/baseline (2026-12-28): HEAD `e6f59a4` ma zielony [hosted CI 52193420924](https://github.com/Faldekk/MedCompare/actions/runs/52193420924), 203/12. W tej sesji dostępne jest odizolowane SDK `reports/dotnet10/dotnet.exe` 10.0.405 i PowerShell 7.7.0; nie potrzeba obchodzić global.json ani instalować SDK systemowo. Lokalny kandydat uzgodnienia handoffu przeszedł świeży klon Release oraz Debug (po 203 zaliczone, 12 operacyjnych pominiętych), bez aktywnej bazy/Ollama i bez faktycznego publish/ZIP. Bieżące poprawki configu/dokumentacji wymagają zatwierdzenia przed etapem przenosin. Systemowy PowerShell 5.1 odmówił ponownego wykonania skryptów z powodu polityki wykonywania — nie zmieniano jej ani nie obchodzono; wcześniejszy wynik PS 5.1 z handoffu jest historyczny.

## 1. Zachowywane identyfikatory (GUID)

Wszystkie istniejące GUID-y projektów i `SolutionGuid` w `DrugCompare.sln` muszą pozostać niezmienione:

| Obecny projekt | Docelowy projekt | Docelowa ścieżka | GUID projektu |
| --- | --- | --- | --- |
| `DrugCompare` | `MedCompare.App` | `src/MedCompare.App/MedCompare.App.csproj` | `{741F2E8B-BB2E-4A92-8020-AF3AC901850F}` |
| `ClinicDaddy.Backend.Core` | `MedCompare.Core` | `src/MedCompare.Core/MedCompare.Core.csproj` | `{AA328ED1-9A57-41A2-9FD4-01C70792411A}` |
| `ClinicDaddy.Backend.Sqlite` | `MedCompare.Sqlite` | `src/MedCompare.Sqlite/MedCompare.Sqlite.csproj` | `{ACE10A00-8221-4412-9123-111111111103}` |
| `ClinicDaddy.Backend.Host` | `MedCompare.Host` | `src/MedCompare.Host/MedCompare.Host.csproj` | `{ACE10A00-8221-4412-9123-111111111102}` |
| `ClinicDaddy.Snapshot` | `MedCompare.Snapshot` | `tools/MedCompare.Snapshot/MedCompare.Snapshot.csproj` | `{ACE10A00-8221-4412-9123-111111111104}` |
| `DrugCompare.Tests` | `MedCompare.Tests` | `tests/MedCompare.Tests/MedCompare.Tests.csproj` | `{BB24DDE9-801E-4F27-9ACF-4E25928C2634}` |

- `SolutionGuid`: `{E7B8AC85-AD6C-401C-AE1A-46207BB0140D}` (zachować w `MedCompare.sln`).
- Logiczne foldery rozwiązania `Source` (`{43CDB33A-45A8-FF78-71CB-E6AA7AD047E4}`) i `Backend` (`{590CD4E6-FA93-6855-A7C6-1A6BFC777BCE}`) można usunąć albo zastąpić folderami `src`, `tools`, `tests`.

## 2. Graf zależności (docelowy = obecny, bez cykli)

- `MedCompare.Core` (`net10.0`): brak referencji do projektów (pakiet `Microsoft.Extensions.Configuration`).
- `MedCompare.Sqlite` (`net10.0`): → `MedCompare.Core`.
- `MedCompare.Host` (`net10.0`, `Microsoft.NET.Sdk.Web`): → `MedCompare.Core`, `MedCompare.Sqlite`.
- `MedCompare.Snapshot` (`net10.0`): → `MedCompare.Sqlite`.
- `MedCompare.App` (`net10.0-windows`, WPF `WinExe`): → `MedCompare.Core`, `MedCompare.Sqlite`.
- `MedCompare.Tests` (`net10.0-windows`, WPF): → `MedCompare.App`, `MedCompare.Host`.

## 3. Fizyczne przeniesienie źródeł linkowanych (etap 4)

**Wykonane:** podkatalogi `Models`, `Contracts/Services`, `Contracts/Repositories`, `Rag`, `Documents` są fizycznie w `src/MedCompare.Core`, a `SQLite` w `src/MedCompare.Sqlite`. W projektach usunięto wszystkie linkowane `Compile Include` oraz odpowiadające wykluczenia WPF. Dockerfile kopiuje trzy projekty backendu z `src/`. `scripts/Test-SourceOwnership.ps1`, uruchamiany przez Test-CI, pilnuje granicy własności, sześciu wpisów solution i referencji projektów. Poniższa tabela zachowuje pierwotne ścieżki jako mapę historii. Finalne katalogi i nazwy plików projektów już wdrożono; nazwy assembly/namespace są ujednolicone do MedCompare.

Usunięte historyczne `<Compile Include="../../..." Link="...">` i odpowiadające ręczne `<Compile Remove="...">` w dawnym `DrugCompare.csproj`:

| Obecna lokalizacja | Obecny projekt linkujący | Docelowa lokalizacja |
| --- | --- | --- |
| `DrugCompare/Application/Models/**/*.cs` | `ClinicDaddy.Backend.Core` | `src/MedCompare.Core/Models/` |
| `DrugCompare/Application/Services/Contracts/**/*.cs` | `ClinicDaddy.Backend.Core` | `src/MedCompare.Core/Contracts/Services/` |
| `DrugCompare/Application/Repositories/Contracts/**/*.cs` | `ClinicDaddy.Backend.Core` | `src/MedCompare.Core/Contracts/Repositories/` |
| `DrugCompare/Application/Services/Implementations/Rag/**/*.cs` | `ClinicDaddy.Backend.Core` | `src/MedCompare.Core/Rag/` |
| `DrugCompare/Features/ChPLNavigator/Models/**/*.cs` | `ClinicDaddy.Backend.Core` | `src/MedCompare.Core/Documents/` |
| `DrugCompare/Infrastructure/SQLite/**/*.cs` | `ClinicDaddy.Backend.Sqlite` | `src/MedCompare.Sqlite/SQLite/` |
| `DrugCompare/Backend/Sqlite/SnapshotExport.cs` | `ClinicDaddy.Backend.Sqlite` | `src/MedCompare.Sqlite/SnapshotExport.cs` |
| `DrugCompare/Backend/Core/AssemblyInfo.cs` | `ClinicDaddy.Backend.Core` | `src/MedCompare.Core/AssemblyInfo.cs` |

**Właściciel SQL (jeden source of truth):**
Przeniesiono `DrugCompare/database/schema_sqlite.sql` i `DrugCompare/database/migrations/*.sql` (5 plików wersjonowanych w kandydacie świeżego klonu) do `src/MedCompare.Sqlite/database/` z zachowaniem `CopyToOutputDirectory="PreserveNewest"` i `CopyToPublishDirectory="PreserveNewest"`. W katalogach wyjściowych App, Tests i Snapshot nadal powstaje `database/...`; potwierdza to Test-CI.

**Friend assemblies (`src/MedCompare.Core/AssemblyInfo.cs`):**
Zaktualizowano w etapie rename:
- `[assembly: InternalsVisibleTo("DrugCompare")]` → `"MedCompare.App"`
- `[assembly: InternalsVisibleTo("ClinicDaddy.Backend.Sqlite")]` → `"MedCompare.Sqlite"`

**Embedded resource w `MedCompare.Tests`:**
- `..\App.xaml` (`LogicalName="DrugCompare.Tests.AppTheme.xaml"`) → `..\..\src\MedCompare.App\App.xaml` (nazwa logiczna do uzgodnienia razem z kodem testu w etapie 5).

## 4. Nieaktualne wpisy w `DrugCompare.csproj` do usunięcia w etapie 3/4

Ścieżki zweryfikowane jako nieistniejące na dysku:
- `data2/**` (`Compile Remove`, `EmbeddedResource Remove`, `None Remove`, `Page Remove` — linie 27–30)
- `PolishDrugRegistryRepositoryTests.cs` (`Compile Remove` — linia 34; faktyczny plik to `DrugCompare/DrugCompare.Tests/PolishDrugRegistryRepositoryTests.cs`)

Oba powyższe martwe zestawy wykluczeń zostały usunięte w lokalnym kroku własności źródeł. Faktycznego testu repozytorium RPL nie usunięto.

Wykluczenia `Backend\**` i `DrugCompare.Tests\**` znikną naturalnie po wyniesieniu projektów poza katalog WPF. Wykluczenia lokalnych katalogów `reports\**` pozostawić (albo przenieść zgodnie z `.gitignore`).

## 5. Ścieżki do zaktualizowania poza `.csproj` (etap 7)

**Aktualny stan:** poniższa tabela jest historyczną mapą zależności. Ścieżki projektów w launcherze/publish, Test-CI i Test-CleanClone zostały poprawione. Skrypty, raporty i Compose pozostają w `DrugCompare/`, więc workflow i Test-Offline zachowują swoje entrypointy. Docker buduje z root repo, kopiuje tylko trzy backendowe projekty, a root `.dockerignore` stosuje allowlistę i wykluczenia danych/configów/outputów. W Test-CI strażnik kontroluje sześć projektów, ich obecność w solution i wszystkie ProjectReference; SQL nadal jest sprawdzany jako pięć wersjonowanych plików. Po osobnym etapie rename DLL/EXE mają nazwy MedCompare.*, zgodnie ze zaktualizowanym launcherem, preflight i Docker entrypointem.

| Obszar / plik | Obecne założenie do zmiany |
| --- | --- |
| `.github/workflows/windows-offline.yml` | Wywołuje `./DrugCompare/scripts/Test-CI.ps1` i wgrywa `DrugCompare/TestResults/*.trx`. |
| `DrugCompare/scripts/Test-CI.ps1` | `$solution = DrugCompare.sln`; `git ls-files -- "DrugCompare/$file"`; ścieżki outputów `bin/Release/net10.0-windows`, `DrugCompare.Tests/bin/...`, `Backend/Snapshot/bin/...`; katalog `DrugCompare.Tests/Operations`. |
| `DrugCompare/scripts/Test-Offline.ps1` | Zakłada, że `$solutionPath` jest poziom wyżej niż `$projectRoot` (`DrugCompare.sln`). |
| `DrugCompare/scripts/Test-CleanClone.ps1` | Zakłada `$clonedApplication = Join-Path $clone 'DrugCompare'`, `Backend/Snapshot/ClinicDaddy.Snapshot.csproj` i `TestResults` wewnątrz `DrugCompare/`. |
| `DrugCompare/scripts/Test-Launcher.ps1` | Sprawdza `DrugCompare.exe` oraz 5 plików SQL. |
| `DrugCompare/scripts/Publish-Portable.ps1` | Wywołuje `DrugCompare.csproj`, `Backend/Snapshot/ClinicDaddy.Snapshot.csproj`, sprawdza `DrugCompare.exe` i 5 plików SQL. |
| `DrugCompare/scripts/Test-PublishPortable.ps1` | Ścieżka `artifacts` względem nowego położenia skryptów. |
| `DrugCompare/Start-ClinicDaddy.ps1` | Buduje `DrugCompare.csproj`, uruchamia `DrugCompare.exe`, wskazuje `compose.backend.yaml` / `compose.yaml` / `compose.snapshot.yaml`. |
| `DrugCompare/Backend/Dockerfile` | `COPY Backend/Core/...`, `Backend/Host/...`, `Backend/Sqlite/...`, `Application/`, `Infrastructure/SQLite/`, `database/`, `Features/ChPLNavigator/Models/`, `Backend/`, `dotnet restore/publish`, `ENTRYPOINT ["dotnet", "ClinicDaddy.Backend.Host.dll"]`. |
| `DrugCompare/compose*.yaml`, `.dockerignore`, `.gitignore` | Konteksty builda Dockera i wąskie wyjątki `*.sql` dla nowej ścieżki `src/MedCompare.Sqlite/database/`. |
| Dokumentacja | `README.md`, `DrugCompare/Readme.md`, `PROJECT_LAYOUT.md`, `QUICKSTART.md`, `Backend/README.md`, `documentation/OFFLINE_CI.md`, `FINISHING_PLAN.md`. |

## 6. Kompatybilność danych użytkownika (etap 6 — NIE zmieniać przy rename kodu)

- Profil `%LocalAppData%\ClinicDaddy` oraz `data\medcompare.db` pozostają bez automatycznej migracji i kopiowania.
- Zmienne środowiskowe `CLINICDADDY_*` (w tym `CLINICDADDY_DATA_ROOT`) zachować jako obsługiwane (ewentualnie dodać jawne aliasy w osobnym zadaniu).
- Nie zmieniać klucza korpusu indeksu wektorowego ani nazw/wersji migracji w `schema_migrations`.
- Nie przenosić lokalnych, ignorowanych katalogów (`data/`, `reports/`, `sqlite_export/`, `artifacts/`, modeli, backupów) przy `git mv`.

## English summary

The src/tools/tests layout, SQL ownership and MedCompare assembly/namespace/solution rename are implemented locally. Project GUIDs and ClinicDaddy data-profile/environment compatibility are preserved; no user data was moved. C# linking and WPF exclusions are gone. XAML, friend assemblies, test resources, launcher/publish/CI paths and Docker entrypoint/context are updated. Script entrypoints remain in DrugCompare/ for compatibility. SDK paths fix normal restore without a process-specific PATH. Actual packaging/container testing and hosted CI after publication remain separate gates.
