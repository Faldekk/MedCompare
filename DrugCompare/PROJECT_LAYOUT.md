# Układ projektu

| Katalog | Odpowiedzialność |
| --- | --- |
| `Application/` | Modele, kontrakty i logika aplikacyjna. |
| `Backend/` | Core i Sqlite współdzielone przez WPF; odczytowy Host oraz eksporter Snapshot. |
| `Features/` | Widoki i ViewModele modułów funkcjonalnych. |
| `Infrastructure/` | SQLite, integracje i trwałe ustawienia. |
| `Presentation/`, `Views/`, `ViewModels/` | Wspólne elementy WPF oraz ekran główny. |
| `database/` | Schemat i migracje SQLite. |
| `DrugCompare.Tests/` | Regresja i jawnie włączane testy operacyjne. |
| `scripts/` | Skrypty budowania i publikowania. |
| `documentation/` | Indeks dokumentacji oraz raporty i checkpointy techniczne. |
| `reports/launcher/desktop/` | Bieżący developerski build uruchamiany launcherem. |
| `reports/archive/previews/` | Nieaktywne starsze buildy podglądu, zachowane bez kasowania. |
| `data/` | Lokalna baza startowa; nie wersjonować danych użytkownika. |
| `reports/archive/rag/` | Zakończone raporty pytań, interakcji i indeksowania. |
| `reports/archive/database/` | Zakończone audyty bazy. |
| `reports/archive/inventory/` | Historyczne eksporty list leków. |

`App.xaml`, `MainWindow.xaml` i `DrugCompare.csproj` pozostają w katalogu aplikacji. Jedyny `DrugCompare.sln` jest poziom wyżej, w katalogu repozytorium, i zawiera wszystkie 6 projektów. Nie ma drugiego rozwiązania wewnątrz katalogu aplikacji. Foldery `Source` i `Backend` w rozwiązaniu są logiczne; nie zmieniają ścieżek plików.

Główne instrukcje (`Readme.md`, `QUICKSTART.md`, `DOCKER_SETUP.md`) pozostają w katalogu głównym. Historyczne kontrole RAG, UI, portable i Scout znajdują się w `documentation/checkpoints/`; pełny indeks: [documentation/README.md](documentation/README.md). Istniejący lokalny `docs/` zawiera starsze niewersjonowane notatki — nie przenoszono ani nie usuwano ich automatycznie.

## Praca operacyjna

Raporty lokalne nie są częścią kodu produkcyjnego i są wyłączone z Git.
Podczas trwającego importu katalogi `chpl-import-*` muszą pozostać w katalogu głównym:
proces odczytuje poprzednie raporty błędów przed każdą następną partią.
Także bieżących plików `rag-after-complete-import-*` nie należy przenosić do zakończenia procesu.

Porządkowanie archiwum nie usuwa raportów. Nie przenosi baz, backupów, migracji,
konfiguracji ani aktywnych katalogów `bin`/`obj`. `artifacts` i `sqlite_export`
pozostawiono bez zmian do osobnego sprawdzenia zawartości i powiązań.
