# Database Status — offline read-only diagnostics

## Widok / UI

W zakładce **Zarządzanie danymi** używany jest teraz wspólny `DatabaseStatusView`, zamiast starego bloku trzech liczników. Pokazuje rozstrzygniętą bezwzględną ścieżkę bazy, katalog danych i rozmiar głównego pliku (bez WAL/SHM), 12 tabel, zapisane etykiety źródeł/wersji oraz zakresy importu. Brakująca tabela jest `Brak tabeli`, nie zerem. Source/version to obserwacje, a nie zweryfikowane publikacje; zakres dat jest surowy/leksykograficzny i nie oznacza daty wydania upstream. Etykiety są ograniczone do 8 najliczniejszych wartości na tabelę.

Nie wdrożono automatycznego zatwierdzania manifestów: panel jawnie informuje, że nie ma zweryfikowanego manifestu powiązanego z tą bazą. Dokumentacja/rejestr licencyjny repozytorium i manifest historycznego snapshotu nie są przedstawiane jako dowód pochodzenia dowolnego wybranego pliku. Zmiany nie zapisują statusów pochodzenia, nie migrują bazy i nie dopisują audytu samego odświeżenia. Odczyt działa w tle i ma anulowanie; poprzedni odczyt po anulowaniu jest oznaczony jako potencjalnie nieaktualny.

## Wektory bez Ollama

Przycisk **Sprawdź indeks offline (bez Ollama)** odczytuje lokalne pliki, nie wywołuje `api/tags` ani `api/embed`, nie tworzy i nie buduje indeksu. Diagnostyka pokazuje:

- ścieżkę indeksu, istnienie/rozmiar, model skonfigurowany i stan włączenia wyszukiwania wektorowego;
- liczbę fragmentów reviewed/verified/needs_review oraz unikalnych treści/kontekstów według tej samej funkcji hash co indeksowanie;
- liczbę zapisów w całym pliku i osobno partycje pasujące do ścieżki wybranej bazy;
- zgodne, brakujące i nieaktualne hashe oraz pokrycie fragmentów dla każdej pasującej partycji.

Klucz cache zawiera endpoint, digest i wersję algorytmu, ale nie wystarcza do potwierdzenia, że digest odpowiada obecnie zainstalowanemu modelowi o danej nazwie. **Offline nie deklarujemy tej zgodności**, nie weryfikujemy matematycznej jakości/wymiarów każdego zapisanego wektora ani trafności retrieval. To odczyt pokrycia hashów, nie test modelu. Różne partycje nie są sumowane do pozornego pokrycia jednego modelu. Wektory innej ścieżki kopii nie są przypisywane do bieżącej; FTS pozostaje oddzielnym mechanizmem.

## Weryfikacja na kopii — 2026-12-27

Bez uruchamiania WPF ani Ollama użyto standalone `reports/snapshots/docker-standalone-20261222-153104.db` i indeksu **testowego** profilu `reports/portable-acceptance-20261222-184559/search/embeddings.db`, nie aktywnego profilu użytkownika. Raport lokalny: `reports/database-status-copy-check.json`. SHA-256 obu plików przed/po identyczne. Diagnostyka nie tworzyła sidecarów ani indeksu; profil z istniejącym WAL nie był otwierany jako źródło bazy.

Zaobserwowano: 107 165 leków, 3 628 substancji, 88 392 powiązania, 627 553 interakcje, 34 222 kody ICD, 22 785 rekordów RPL, 6 255 dokumentów ChPL, 78 665 sekcji i 282 678 fragmentów. W tej historycznej kopii brak tabeli synonimów został prawidłowo pokazany jako brak, nie zero.

Korpus: 282 678 kwalifikowanych fragmentów i 195 816 unikalnych treści. Plik indeksu: 195 816 zapisów **dla innej ścieżki korpusu**; zero partycji dla standalone snapshotu. To oczekiwane rozróżnienie kopii, nie dowód pustego pliku indeksu ani polecenie ponownego indeksowania. Nie przepisywano klucza korpusu i nie sprawdzano pytań na modelu.

Powtórzenie z katalogu aplikacji (wszystkie ścieżki bezwzględne; raport musi być nowy):

```powershell
dotnet run --project Backend/Snapshot/ClinicDaddy.Snapshot.csproj -c Release -- status C:\Copies\snapshot.db C:\Copies\embeddings.db C:\Reports\new-status.json
```

Narzędzie odrzuca standardowy aktywny profil, linki/junctions, istniejący raport oraz pliki z WAL/SHM. Nie eksportuje/importuje ani nie pakuje bazy. Nieistniejący indeks jest dozwolony jako stan diagnostyczny i nie jest tworzony.

Regresja offline: **198 zaliczonych, 12 operacyjnych pominiętych; build 0 błędów/ostrzeżeń**. Nowe testy: ścieżki/liczniki/etykiety, brak tabeli vs zero, anulowanie, brak indeksu, właściwy/obcy korpus, nieaktualne hashe, błędny schemat indeksu, niezmienność plików i handler zabraniający HTTP. Test zasobów/layoutu ładuje widok z syntetycznym kontekstem przy 620×480, 900×600 i 1100×760, bez produkcyjnego App. Nie wykonano nowej próby na ekranie użytkownika ani hosted CI dla tych jeszcze lokalnych zmian.

English: Database Status now exposes the resolved database path, twelve table counts and observed provenance labels, without treating import dates or labels as verified releases. Vector diagnostics are strictly offline/read-only and show per-corpus cached-hash coverage, not verified compatibility with the current Ollama model. Snapshot/index hashes stayed unchanged during the copied-data check. A wrong-corpus cache is not reported as empty or fully covered. This is technical diagnostics, not clinical or licence clearance.
