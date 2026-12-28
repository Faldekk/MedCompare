# Prosty start / Quick start

## Polski

W Visual Studio otwieraj [MedCompare.sln](../../MedCompare.sln). Wszystkie polecenia wykonuj z katalogu repozytorium, nie z `docs/`. Launcher: `scripts/Start-ClinicDaddy.ps1`; Compose: `deploy/docker/`.

Przykłady można uruchamiać poleceniem `pwsh -File` w PowerShell 7 zamiast `powershell -File`. Nie zmieniaj polityki wykonywania skryptów; launcher jej nie obchodzi.

WPF działa na Windows. Docker uruchamia **oddzielne API odczytowe**, nie okno WPF. API nie jest jeszcze pełnym backendem RAG dla desktopu. Ollama może działać lokalnie; nie trzeba uruchamiać jej drugi raz w Dockerze.

### Desktop — jeden skrypt

Najpierw można wykonać **kontrolę tylko do odczytu**, bez uruchamiania WPF, Docker i Ollama:

```powershell
$check = .\scripts\Start-ClinicDaddy.ps1 -Mode Check -DataRoot C:\ClinicDaddyCopy -AppDirectory C:\MedCompareBuild
$check.Checks | Format-Table Name, State, Message -Wrap
if (!$check.Ready) { Write-Warning 'Popraw zgłoszone błędy przed uruchomieniem.' }
```

Tryb `Check` niczego nie buduje, nie pobiera, nie tworzy konfiguracji/bazy/indeksu i nie przyjmuje `-Prepare`. Zwraca `Ready` i listę `pass`/`warning`/`error`; błędne lub niedozwolone ścieżki mogą rzucić wyjątek. Sam kod wyjścia nie zastępuje odczytu `Ready`. Sprawdza nagłówek pliku SQLite, wymagane pliki SQL/EXE/config i runtime — **nie** integralność/schemat bazy, kompletność wszystkich DLL, działanie modelu ani poprawność kliniczną. Obecność `coreclr.dll` jest tylko ostrzeżeniem o lokalnym runtime, nie testem jego sprawności. Brak cache jest ostrzeżeniem, nie zakazem korzystania z FTS. Pełne liczniki i hashe cache sprawdzaj w [Database Status](../development/DATABASE_STATUS.md).

English: `-Mode Check` is a read-only prerequisite check with a structured `Ready` result and per-check states. It never starts the app/services, creates files or downloads dependencies. It is not a SQLite integrity audit, binary-completeness test or model check. Inspect `Ready`; a zero shell exit code alone is not proof of readiness. Unsafe active-profile paths are rejected. `-Prepare` is not allowed in this mode.

Profil musi zawierać `data/medcompare.db` z kopią bazy. Launcher odrzuca standardowy aktywny profil `%LocalAppData%/ClinicDaddy`, nie kopiuje go automatycznie i nie tworzy pustej bazy. WPF może zapisywać wyłącznie w wskazanym profilu testowym (migracje, historia, preferencje). Nie wskazuj innej aktywnej bazy pod własną ścieżką.

Jednorazowe przygotowanie developerskiego buildu (SDK .NET 10; restore może wymagać internetu):

```powershell
powershell -File .\scripts\Start-ClinicDaddy.ps1 -Mode Desktop -DataRoot C:\ClinicDaddyCopy -Prepare
```

Kolejne uruchomienia **offline, bez builda i pobierania**:

```powershell
powershell -File .\scripts\Start-ClinicDaddy.ps1 -Mode Desktop -DataRoot C:\ClinicDaddyCopy
```

Domyślny build: `.local/reports/launcher/desktop`. Można użyć istniejącego developerskiego buildu przez `-AppDirectory`. Dla buildu framework-dependent wymagany .NET 10 Desktop Runtime; SDK jest potrzebne tylko z `-Prepare`. Skrypt nie tworzy ZIP-a ani instalatora.

Modele `qwen3:8b` i `embeddinggemma` trzeba wcześniej pobrać w Ollama. Przy kolejnym starcie nie są pobierane. Bez Ollama nadal działają funkcje bazy i checker. Indeks jest przypisany również do ścieżki korpusu oraz endpointu/modelu; przeniesienie profilu może wymagać nowego indeksowania. Nie zmieniaj endpointu tylko po to, aby skorzystać z Dockera, jeśli lokalna Ollama już działa.

Nowa konfiguracja desktopu powstaje z `appsettings.example.json`, domyślnie bez dopuszczenia `needs_review`. Istniejąca konfiguracja buildu nie jest nadpisywana. Tryb roboczy można ustawić świadomie w konfiguracji osobnego podglądu; nie zmienia to statusów źródeł.

### Docker — API na kopii

Wymagany uruchomiony silnik Docker Desktop. Wskaż samodzielny snapshot wyeksportowany narzędziem `tools/MedCompare.Snapshot` (bez WAL/SHM), nie bazę otwartego WPF.

Pierwsze przygotowanie obrazu (może wymagać internetu):

```powershell
powershell -File .\scripts\Start-ClinicDaddy.ps1 -Mode Backend -SnapshotPath C:\Copies\snapshot.db -Prepare
```

Kolejne uruchomienie offline, tylko z lokalnym obrazem:

```powershell
powershell -File .\scripts\Start-ClinicDaddy.ps1 -Mode Backend -SnapshotPath C:\Copies\snapshot.db
```

Skrypt czeka na `/readyz`, odpytuje APAP i porównuje SHA-256 kopii. API: `http://127.0.0.1:18080/healthz`; opcjonalnie `-Port 18081`. Kopia jest montowana read-only. Projekt w Docker Desktop: `clinicdaddy`. Nie ma endpointów importu/zapisu ani montowania aktywnej bazy.

```powershell
powershell -File .\scripts\Start-ClinicDaddy.ps1 -Mode Status
powershell -File .\scripts\Start-ClinicDaddy.ps1 -Mode Stop
```

Stop zachowuje bazy, obrazy i wolumeny. Nie używa `down -v`. Brak obrazu lub niedziałający silnik kończy się komunikatem; zwykły start nigdy nie wywołuje builda/pull.

### Opcjonalna Ollama w Dockerze

```powershell
powershell -File .\scripts\Start-ClinicDaddy.ps1 -Mode Ollama -Prepare
docker compose -p clinicdaddy -f deploy/docker/compose.yaml exec ollama ollama pull embeddinggemma
docker compose -p clinicdaddy -f deploy/docker/compose.yaml exec ollama ollama pull qwen3:8b
powershell -File .\scripts\Start-ClinicDaddy.ps1 -Mode Ollama
```

Tylko jawne `-Prepare`/`pull` wymagają sieci. Kontenerowa Ollama ma oddzielne modele i endpoint `http://127.0.0.1:11435/`; nie korzysta automatycznie z modeli hosta. Zmiana endpointu zmienia tożsamość indeksu. Nie pobieraj ani nie zmieniaj modeli podczas indeksowania.

Jeśli Windows blokuje skrypty, nie obchodź automatycznie polityki bezpieczeństwa. Użyj zatwierdzonego środowiska PowerShell lub ręcznych poleceń opisanych w [DOCKER_SETUP.md](DOCKER_SETUP.md) i [Readme.md](../architecture/IMPLEMENTATION.md).

## English

WPF remains a Windows desktop app; Docker exposes a separate read-only snapshot API, not the desktop UI or a complete RAG server. `Start-ClinicDaddy.ps1` provides Desktop, Backend, Ollama, Status and Stop modes.

Use the commands above with an explicit copied profile (`data/medcompare.db`) or standalone exported snapshot. `-Prepare` explicitly permits build/restore/image downloads. Subsequent startup omits that flag and uses existing binaries/images with `--no-build --pull never`. Models must already be downloaded for offline RAG. No cloud service is required. Local Ollama can be reused without Docker.

The launcher rejects the standard active profile, does not discover/copy active databases, leaves existing desktop configuration intact, injects the copied profile only into the child process, mounts the API snapshot read-only and verifies its hash after readiness/API checks. Custom-path active databases must not be supplied as copies. Stop preserves model volumes and data. Nothing is packaged into a portable ZIP.
