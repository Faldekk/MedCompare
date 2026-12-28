# Układ projektu

| Katalog | Odpowiedzialność |
| --- | --- |
| `../src/MedCompare.App/` | WPF: Features, Application, Infrastructure, Presentation, Views i ViewModels. |
| `../src/MedCompare.Core/` | Fizyczne źródła modeli, kontraktów, dokumentów i logiki RAG; bez linkowania spoza projektu. |
| `../src/MedCompare.Sqlite/` | Adaptery SQLite oraz jedyne źródło schematu i migracji w `database/`. |
| `../src/MedCompare.Host/` | API odczytowe na osobnym snapshocie. |
| `../tools/MedCompare.Snapshot/` | Eksporter, jawny bootstrap i audyt kopii. |
| `../tests/MedCompare.Tests/` | Regresja i jawnie włączane testy operacyjne. |
| `Backend/` | Instrukcje backendu i Dockerfile; projekty znajdują się już w `../src/` i `../tools/`. |
| `scripts/` | Skrypty budowania i publikowania. |
| `documentation/` | Indeks dokumentacji oraz raporty i checkpointy techniczne. |
| `reports/launcher/desktop/` | Bieżący developerski build uruchamiany launcherem. |
| `reports/archive/previews/` | Nieaktywne starsze buildy podglądu, zachowane bez kasowania. |
| `data/` | Lokalna baza startowa; nie wersjonować danych użytkownika. |
| `reports/archive/rag/` | Zakończone raporty pytań, interakcji i indeksowania. |
| `reports/archive/database/` | Zakończone audyty bazy. |
| `reports/archive/inventory/` | Historyczne eksporty list leków. |

`App.xaml`, `MainWindow.xaml` i `MedCompare.App.csproj` znajdują się w `../src/MedCompare.App/`. Jedyny `MedCompare.sln` jest poziom wyżej, w katalogu repozytorium, i zawiera wszystkie 6 projektów. Usunięto logiczne wrappery Source/Backend z rozwiązania; GUID-y pozostały bez zmian. Assembly i namespace są ujednolicone do MedCompare; klient to `MedCompare.App.exe`. Lokalne dane/config, raporty i stare bin/obj pozostały w dotychczasowym miejscu — nie przenoszono ich razem z kodem. Skrypty/launcher w `DrugCompare/`, profil ClinicDaddy i zmienne CLINICDADDY_* nadal stanowią warstwę zgodności.

Główne instrukcje (`Readme.md`, `QUICKSTART.md`, `DOCKER_SETUP.md`) pozostają w katalogu głównym. Historyczne kontrole RAG, UI, portable i Scout znajdują się w `documentation/checkpoints/`; pełny indeks: [documentation/README.md](documentation/README.md). Istniejący lokalny `docs/` zawiera starsze niewersjonowane notatki — nie przenoszono ani nie usuwano ich automatycznie.

## Praca operacyjna

Raporty lokalne nie są częścią kodu produkcyjnego i są wyłączone z Git.
Podczas trwającego importu katalogi `chpl-import-*` muszą pozostać w katalogu głównym:
proces odczytuje poprzednie raporty błędów przed każdą następną partią.
Także bieżących plików `rag-after-complete-import-*` nie należy przenosić do zakończenia procesu.

Nie usuwać raportów, aktywnych baz, migracji ani używanych katalogów `bin`/`obj`
przy porządkowaniu kodu. `artifacts/` pozostaje ignorowanym wyjściem przyszłych
publikacji, nie magazynem źródeł: stare buildy i ZIP-y przeniesiono do Kosza.
Trzy różne historyczne zestawy danych portable zachowano osobno w ignorowanym
`reports/archive/portable-data-cleanup-*/`, z konfiguracją, plikami WAL/SHM
i manifestem sum kontrolnych. Nie otwierano ani nie przenoszono aktywnego profilu.
`sqlite_export/` zawiera wejściowe CSV i pozostaje bez zmian; nie jest kodem PostgreSQL.
