# Mapa migracji P3.1 — układ projektów i nazwa MedCompare / P3.1 migration map

> Status: **tylko dokumentacja (etap 2 z planu P3.1).** Żadne pliki nie zostały jeszcze przeniesione ani przemianowane. Migracja kodu i nazw wymaga sprawnego `.NET 10 SDK` (lokalnie lub w osobnym PR na GitHub Actions) oraz potwierdzonego baseline P2.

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

Obecne `<Compile Include="../../..." Link="...">` i odpowiadające ręczne `<Compile Remove="...">` w `DrugCompare.csproj`:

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
Przenieść `DrugCompare/database/schema_sqlite.sql` i `DrugCompare/database/migrations/*.sql` (5 plików wersjonowanych) do `src/MedCompare.Sqlite/database/` z zachowaniem `CopyToOutputDirectory="PreserveNewest"` i `CopyToPublishDirectory="PreserveNewest"`, dzięki czemu w katalogach wyjściowych App, Tests i Snapshot nadal powstaje `database/...`.

**Friend assemblies (`src/MedCompare.Core/AssemblyInfo.cs`):**
Po etapie rename (etap 5) zaktualizować:
- `[assembly: InternalsVisibleTo("DrugCompare")]` → `"MedCompare.App"`
- `[assembly: InternalsVisibleTo("ClinicDaddy.Backend.Sqlite")]` → `"MedCompare.Sqlite"`

**Embedded resource w `MedCompare.Tests`:**
- `..\App.xaml` (`LogicalName="DrugCompare.Tests.AppTheme.xaml"`) → `..\..\src\MedCompare.App\App.xaml` (nazwa logiczna do uzgodnienia razem z kodem testu w etapie 5).

## 4. Nieaktualne wpisy w `DrugCompare.csproj` do usunięcia w etapie 3/4

Ścieżki zweryfikowane jako nieistniejące na dysku:
- `data2/**` (`Compile Remove`, `EmbeddedResource Remove`, `None Remove`, `Page Remove` — linie 27–30)
- `PolishDrugRegistryRepositoryTests.cs` (`Compile Remove` — linia 34; faktyczny plik to `DrugCompare/DrugCompare.Tests/PolishDrugRegistryRepositoryTests.cs`)

Wykluczenia `Backend\**` i `DrugCompare.Tests\**` znikną naturalnie po wyniesieniu projektów poza katalog WPF. Wykluczenia lokalnych katalogów `reports\**` pozostawić (albo przenieść zgodnie z `.gitignore`).

## 5. Ścieżki do zaktualizowania poza `.csproj` (etap 7)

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

Read-only migration map for P3.1 stage 2. No files were moved or renamed. Preserves all 6 project GUIDs and `SolutionGuid`, keeps the acyclic dependency graph, maps every linked source glob and SQL asset to its owning project (`MedCompare.Core` / `MedCompare.Sqlite`), lists verified stale `.csproj` exclusions (`data2/**`, root `PolishDrugRegistryRepositoryTests.cs`), enumerates every script/CI/Docker/doc path requiring updates, and locks user-profile (`%LocalAppData%\ClinicDaddy`, `CLINICDADDY_*`) compatibility. Actual code moves/renames remain gated on an available `.NET 10 SDK` (or dedicated CI-validated PR) and a published green P2 baseline.
