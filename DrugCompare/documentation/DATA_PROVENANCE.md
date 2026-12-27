# Pochodzenie danych i ograniczenia / Data provenance & limitations

## Status

To rejestr potwierdzonych informacji i braków, nie manifest wydania upstream. Wykonano odczytowy audyt jawnej kopii, bez dostępu do aktywnej bazy, importu, migracji i zmiany statusów. [Manifest kopii](datasets/audited-snapshot.manifest.json) zawiera zweryfikowane liczniki, hash i zaobserwowane etykiety, ale nie rozstrzyga pochodzenia oryginalnych plików wejściowych.

## Dostępne informacje / Available evidence

| Obszar | Co wiadomo z kodu i testów | Czego brakuje |
| --- | --- | --- |
| `active_substances`, leki i powiązania | Lokalne przygotowane eksporty; nazwy i skład są używane do rozpoznawania par. | Przypisania rekordów do konkretnego eksportu/upstream, wersji i daty dumpu. |
| `substance_interactions` | Przetestowane wyniki zawierają oznaczenie DDInter 2.0; repozytorium wyszukuje A–B oraz B–A. | Dokładnego wydania plików wejściowych, checksumy, potwierdzonej kompletności, audytu duplikatów i konfliktów severity. |
| `icd_codes` | Historyczny lokalny eksport nazwany ICD-11 PL jest używany do wyszukiwania. | Dokładnej edycji ICD, pochodzenia tłumaczenia, daty eksportu i potwierdzonych warunków redystrybucji. |
| `polish_drug_registry_items` | Model przechowuje m.in. RPL ID, source/version, import time i URL-e ChPL/ulotki. | Zweryfikowanego manifestu konkretnego dumpu; sam `ImportedAt` nie jest datą publikacji upstream. |
| ChPL | Dokumenty, sekcje i chunki mają informacje źródłowe oraz status przeglądu; testy pracują na jawnej kopii. | Indywidualnej weryfikacji aktualności dokumentów i poprawności ekstrakcji. |

Nazwy lokalnych plików, np. `ema_drugs_active_substances_clean.csv`, `ddinter2_merged_unique.csv`, `icd11_pl_import.csv` i `rpl_polish_drug_registry_import.csv`, są wskazówką operacyjną — nie dowodem pochodzenia ani zgodą na redystrybucję. Eksporty nie są częścią wersjonowanego kodu.

## Wersja schematu a wersja datasetu

`SqliteDatabaseInitializer` ma już rejestr `schema_migrations`. Nie należy dodawać drugiego konkurencyjnego rejestru migracji tylko dlatego, że plan wymienia `schema_meta`.

Osobny przyszły manifest importu powinien zawierać:

- identyfikator źródła, nazwę i dokładne wydanie upstream;
- adres pochodzenia i warunki użycia/redystrybucji;
- datę wydania/eksportu upstream, jeżeli jest znana, oraz osobno czas pobrania/importu UTC;
- SHA-256 niezmiennego pliku wejściowego i wersję parsera/importera;
- liczbę odczytanych, zaimportowanych, pominiętych i błędnych rekordów;
- zakres danych, wynik walidacji i status kompletności — nigdy domyślne „kompletne”;
- powiązanie z migrowanym schematem oraz raportem błędów.

Model `DataSourceVersionItem` zawiera już część tych pól, m.in. `SourceUrl`, `Checksum`, `ImportedAt` i `RecordsImported`. Przed zmianą schematu trzeba sprawdzić, które istnieją w konkretnym snapshocie i które są faktycznie zasilane przez obecny import. Sam kontrakt C# nie dowodzi kompletnego wdrożenia metadanych.

Checksumę końcowego pliku SQLite należy umieszczać w **zewnętrznym manifeście snapshotu**. Zapisanie do tej samej bazy jej własnego checksumu zmienia plik i unieważnia wyliczony hash. Manifest importu może przechowywać hash oryginalnego CSV/PDF, nie samoodnoszący się hash zmiennej bazy.

## Kierunek par, duplikaty i konflikty

W audytowanej kopii: 627 553 rekordy = 627 553 unikalne pary; wszystkie mają mniejszy ID jako pierwsze. Duplikaty, konflikty severity, pary własne/NULL i brakujące substancje: 0. Repozytorium przeszło próbę 100 par A–B/B–A bez różnic. Nie jest to dowód dotyczący innych kopii lub przyszłych importów. Audyt nazw wykazał 65/3 628 kluczy z myślnikiem, niespójnych z obecną transformacją fallbacku po nazwach. Danych nie poprawiano automatycznie.

Zapytanie obsługuje oba kierunki, ale nie potwierdza normalizacji przechowywanych danych. Audyt na jawnej kopii powinien osobno policzyć:

1. rekordy i unikalne pary po uporządkowaniu identyfikatorów substancji;
2. pary odwrócone A–B/B–A i dokładne powtórzenia w obrębie tego samego źródła;
3. odmienne severity lub opisy tej samej pary w obrębie jednego źródła;
4. różnice między niezależnymi źródłami, które nie muszą oznaczać duplikatu;
5. brakujące powiązania/FK oraz pary substancji z samą sobą.

Nie usuwać automatycznie powtórzeń i konfliktów: można stracić informację kliniczną albo pochodzenie. Repozytorium używa `LIMIT 1` przy dopasowaniu; ewentualne konflikty wymagają osobnej polityki wyboru/wyświetlania, a nie założenia, że pierwszy rekord jest rozstrzygający.

## Granice użycia

- Brak wyniku oznacza brak dopasowanego rekordu/dowodu, nie brak ryzyka.
- System nie wykonuje indywidualnej oceny dawki, wieku, ciąży, funkcji nerek/wątroby ani całego kontekstu pacjenta. Fragment ChPL może omawiać te kwestie, ale jego obecność nie tworzy pełnego mechanizmu oceny.
- Nie potwierdzono kompletnego pokrycia interakcji z żywnością, suplementami i wszystkimi postaciami/drogami podania.
- Severity DDInter nie jest automatycznie przeciwwskazaniem i pozostaje oddzielone od odpowiedzi Ollama.
- Parser nie ma OCR. Skany, wadliwe PDF i błędnie rozpoznane sekcje mogą pozostać bez użytecznego tekstu.
- `needs_review` oznacza niezweryfikowane źródło; opt-in w trybie roboczym nie podnosi jego statusu.
- Weryfikacja identyfikatorów, dosłowności cytatu i pokrycia indeksu nie jest walidacją kliniczną.

## Zweryfikowane warunki upstream

Oficjalne [warunki DDInter 2.0](https://ddinter2.scbdd.com/terms/) wskazują CC BY-NC-SA 4.0. Nie zastępuje to powiązania konkretnego eksportu z wersją upstream ani sprawdzenia warunków pozostałych datasetów. Dlatego manifest nie nadaje całej połączonej bazie automatycznej licencji redystrybucyjnej. Licencję kodu wybiera autor oddzielnie.

## English

Exact upstream dump dates, editions and redistribution permissions have not yet been established by a verified per-import manifest. Runtime source labels and local filenames alone are insufficient evidence. Only the explicitly identified standalone snapshot was read for the audit; no active database was opened and no database was migrated.

Schema migrations are already tracked separately from dataset releases. Extend and verify existing metadata before designing an additional manifest. Keep source-file checksums distinct from a final SQLite snapshot hash: the latter belongs in an external manifest, not inside the file whose checksum it describes.

The repository queries both pair directions; dataset symmetry, duplicates and conflicting severities still require a dedicated read-only snapshot audit. Independent sources must not be deduplicated indiscriminately. Missing records, unsupported patient context, incomplete routes/dosages and non-OCR extraction are explicit limitations. This remains an educational prototype, not a clinically validated system.
