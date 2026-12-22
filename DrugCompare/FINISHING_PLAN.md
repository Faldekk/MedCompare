# Plan domknięcia / Completion plan

## P0 — bieżące dane i RAG / Current data and RAG

- [x] Indeks ukończony: 195816 unikalnych wektorów, pokrycie 282678/282678 chunków. Nie powtarzać importu ani pełnego indeksowania bez potrzeby.
- [x] Potwierdzono pokrycie przez `GetCoverageAsync`, nie tylko licznik postępu.
- [x] Kontrole integralności, kluczy obcych i FTS przeszły po imporcie.
- [x] Trzy pytania na rzeczywistej Ollama przeszły: ibuprofen/ketorolac, Ibuprom/diclofenac, amlodipine/clarithromycin. Raporty pozostają lokalne w ignorowanym `reports/`.
- [ ] Sprawdzić pozostałe braki importu względem aktualnej bazy. Przejście 20 partii nie oznacza przejścia całego rejestru; pominięcia mogą się powtarzać.
- [ ] Uzupełnić selekcję kolejnych partii o trwałą listę pominiętych pozycji i ich przyczyn, aby nie wybierać ich ponownie w każdej partii.
- [ ] Rozdzielić niedostępne PDF, brak sekcji/OCR i błędy dekodowania. Nie nadawać automatycznie statusu zatwierdzenia.
- [ ] Przeprowadzić przegląd znaczenia dowodów i rozszerzać katalog klas wyłącznie z jawnym źródłem i testami negatywnymi; zachować rozróżnienie postaci i drogi podania.

## P1 — aplikacja / Application acceptance

- [ ] Pełna regresja Release oraz manualne testy UI przy małym oknie, długich odpowiedziach, anulowaniu i awarii Ollama.
- [ ] Backup/restore: test na kopii danych, także blokady SQLite i kopia przed nadpisaniem.
- [ ] Test pierwszego uruchomienia bez bazy i brakujących modeli; czytelne instrukcje bazy startowej i jej pochodzenia/licencji.
- [ ] Test portable na czystym Windows bez SDK .NET.
- [ ] Spójny branding ClinicDaddy, informacje o wersji i ograniczeniach klinicznych.

## P2 — porządki / Repository cleanup

- [ ] Po końcowych testach przenieść zakończone raporty, zachowując ich manifesty i ścieżki do backupów.
- [x] Wydzielono testy kontraktowe i operacyjne, zachowując kompilację i regresję.
- [ ] Ujednolicić odpowiedzialności `Features`, wspólnych `Views` i `ViewModels`, bez masowego przenoszenia XAML na ślepo.
- [x] README PL/EN opisuje aktualną architekturę, stan danych i granice backendu.

## P3 — Docker / Backend extraction

1. Obecny projekt `net10.0-windows` z `UseWPF=true` pozostaje klientem Windows. Backend używa `net10.0`; Docker SDK/ASP.NET 10. WPF nie jest serwisem Linux.
2. Etap przygotowany: `compose.yaml` uruchamia wyłącznie Ollama, na localhost:11435, z osobnym wolumenem modeli. Nie montuje aktywnej bazy ani nie zmienia usług hosta.
3. Wykonano: niezależny `Backend/Core`, adaptery `Backend/Sqlite`, host API odczytowego i eksporter snapshotów. WPF używa tych samych bibliotek; zachowuje wyłączne prawo zapisu aktywnej bazy.
4. Wydzielić API/worker do importu, indeksowania i retrieval. Dodać trwały rejestr zadań, postęp, anulowanie, limity, retry i idempotencję.
5. Określić jednego właściciela zapisów SQLite. Nie udostępniać jednego aktywnego pliku niezależnym pisarzom WPF i kontenera; alternatywnie zaplanować osobną migrację do serwera bazy.
6. Przed wystawieniem API poza localhost: uwierzytelnianie, autoryzacja, limity zasobów, zasady danych pacjentów i sekretów.
7. Dockerfile, build Linux i test HTTP kontenera na kopii przeszły. Snapshot eksportowany ze źródła WAL jest normalizowany do samodzielnego pliku DELETE. Pozostaje weryfikacja restartu i aktualizacji. Host nie wykonuje migracji.
8. Przypiąć sprawdzony obraz Ollama do wersji/digestu przed wydaniem; `latest` jest wyłącznie domyślną konfiguracją startową.

Nie wdrożono jeszcze konteneryzacji całej aplikacji ani migracji danych.

## English summary

The import batch loop and embedding index completed: 6255 documents, 282678 chunks and 195816 unique vectors, with full chunk coverage. Integrity checks and the three live Ollama regression questions passed after retrieval filtering was fixed. Remaining priorities are clinical evidence review, unresolved import errors, portable Windows acceptance and manual UI checks.

The base Compose file runs Ollama; overlays add a read-only snapshot API. Core and SQLite libraries are extracted and shared by WPF and Host. WPF remains the only active database writer. The exporter creates a new, integrity-checked snapshot. Local build, regression and HTTP checks passed; Docker image/runtime validation is blocked by the unavailable engine. Authentication, workers and container acceptance remain outstanding. Never mount the live desktop database into an independent writer container.
