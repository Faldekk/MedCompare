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
| `data/` | Lokalna baza startowa; nie wersjonować danych użytkownika. |
| `reports/archive/rag/` | Zakończone raporty pytań, interakcji i indeksowania. |
| `reports/archive/database/` | Zakończone audyty bazy. |
| `reports/archive/inventory/` | Historyczne eksporty list leków. |

`App.xaml`, `MainWindow.xaml`, plik projektu i rozwiązania pozostają w katalogu głównym zgodnie z obecnym układem WPF.

## Praca operacyjna

Raporty lokalne nie są częścią kodu produkcyjnego i są wyłączone z Git.
Podczas trwającego importu katalogi `chpl-import-*` muszą pozostać w katalogu głównym:
proces odczytuje poprzednie raporty błędów przed każdą następną partią.
Także bieżących plików `rag-after-complete-import-*` nie należy przenosić do zakończenia procesu.

Porządkowanie archiwum nie usuwa raportów. Nie przenosi baz, backupów, migracji,
konfiguracji ani aktywnych katalogów `bin`/`obj`. `artifacts` i `sqlite_export`
pozostawiono bez zmian do osobnego sprawdzenia zawartości i powiązań.
