# Pochodzenie danych i ograniczenia / Data provenance & limitations

## Status

Aktualizacja: **2026-12-27**. To rejestr potwierdzonych informacji i braków, nie prawna zgoda na wydanie bazy. W P0.3 odczytano wyłącznie cztery lokalne CSV i oficjalne strony warunków; nie otwierano żadnej bazy, nie uruchamiano Ollama, importu ani pakowania. Wcześniejszy [manifest kopii](datasets/audited-snapshot.manifest.json) pozostaje historycznym dowodem konkretnego snapshotu, bez przepisywania pól `unverified` na podstawie samej nazwy źródła.

Nowy [rejestr artefaktów](datasets/local-artifacts.review.json) zawiera rozmiary, SHA-256 i liczniki rzeczywiście sparsowanych rekordów CSV. Są to hashe lokalnych pochodnych plików, **nie potwierdzone hashe pobranych oryginałów**. Pełny łańcuch upstream → transformacja → import → wiersze SQLite pozostaje nieudokumentowany. **Dystrybucja połączonej bazy pozostaje zablokowana do wyjaśnienia pochodzenia i uprawnień**; nie oznacza to stwierdzenia, że każde użycie wszystkich źródeł jest zabronione. Wybór licencji kodu nadal należy do autora — nie dodano arbitralnie MIT ani innej licencji.

## Dostępne informacje / Available evidence

| Obszar | Co wiadomo z kodu i testów | Czego brakuje |
| --- | --- | --- |
| `active_substances`, leki i powiązania | Snapshot etykietuje substancje DDInter 2.0, leki EMA. Lokalny CSV `ema_*`: 112 942 wiersze, tylko kolumny nazwy/składu/producenta. | Plik nazwany EMA nie zawiera URL ani wersji dowodzących wyłącznego pochodzenia z EMA; nie przypisujemy automatycznie całego pliku warunkom EMA. |
| `substance_interactions` | CSV DDInter: 160 235 wierszy z DDInter ID i severity. Wcześniejszy snapshot: 627 553 par lokalnych ID; po upstream ID/źródle 160 235 grup i 0 konfliktów severity. | Oryginalnego URL/wydania, daty pobrania, wersji importera i dowodu zgodności rekord-po-rekordzie CSV z importem; równa liczba grup nie wystarcza. |
| `icd_codes` | CSV: 34 222 wiersze; etykieta `2023-01 PRERELEASE PL`. Oficjalny materiał CeZ opisuje polską wersję 2023-01 jako prerelease. | Potwierdzenia, że ten konkretny CSV jest wiernym eksportem wskazanego wydania/tłumaczenia; etykieta nie jest datą pobrania ani bieżącym stanem wdrożenia. |
| `polish_drug_registry_items` | CSV: 22 785 wierszy; `source_file` wskazuje XML z etykietą `20260613_6.0.0`. | Oryginalnego XML, URL, checksumy upstream i warunków konkretnego zasobu. `2026-06-13` jest odczytem etykiety pliku, nie niezależnie zweryfikowaną datą publikacji. |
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

W audytowanej kopii: 627 553 rekordy = 627 553 unikalne pary **lokalnych ID**; wszystkie mają mniejszy ID jako pierwsze. Dokładne powtórzenia, konflikty severity w tej granicy, pary własne/NULL i brakujące substancje: 0. Nie jest to dowód dotyczący przyszłych importów ani dowód braku zdublowanych tożsamości substancji: późniejszy audyt wykazał 1 689 grup po dwa lokalne ID z tym samym DDInter ID. Po grupowaniu upstream ID/źródło pozostaje 160 235 grup i 0 konfliktów severity. Resolver obsługuje zgodne tożsamości bez scalania bazy. Wszystkie 65 nazw z myślnikiem przeszły próby; [szczegóły P0.2](../development/INTERACTION_LOOKUP.md). Danych nie przepisywano.

Zapytanie obsługuje oba kierunki, ale nie potwierdza normalizacji przechowywanych danych. Audyt na jawnej kopii powinien osobno policzyć:

1. rekordy i unikalne pary po uporządkowaniu identyfikatorów substancji;
2. pary odwrócone A–B/B–A i dokładne powtórzenia w obrębie tego samego źródła;
3. odmienne severity lub opisy tej samej pary w obrębie jednego źródła;
4. różnice między niezależnymi źródłami, które nie muszą oznaczać duplikatu;
5. brakujące powiązania/FK oraz pary substancji z samą sobą.

Nie usuwać automatycznie powtórzeń i konfliktów: można stracić informację kliniczną albo pochodzenie. Obecny `LIMIT 1` jest poprzedzony wspólnym rankingiem severity i stabilnym tie-breakerem źródło/ID. Jest to polityka prezentacji, nie kliniczne rozstrzygnięcie sprzecznych źródeł.

## Granice użycia

- Brak wyniku oznacza brak dopasowanego rekordu/dowodu, nie brak ryzyka.
- System nie wykonuje indywidualnej oceny dawki, wieku, ciąży, funkcji nerek/wątroby ani całego kontekstu pacjenta. Fragment ChPL może omawiać te kwestie, ale jego obecność nie tworzy pełnego mechanizmu oceny.
- Nie potwierdzono kompletnego pokrycia interakcji z żywnością, suplementami i wszystkimi postaciami/drogami podania.
- Severity DDInter nie jest automatycznie przeciwwskazaniem i pozostaje oddzielone od odpowiedzi Ollama.
- Parser nie ma OCR. Skany, wadliwe PDF i błędnie rozpoznane sekcje mogą pozostać bez użytecznego tekstu.
- `needs_review` oznacza niezweryfikowane źródło; opt-in w trybie roboczym nie podnosi jego statusu.
- Weryfikacja identyfikatorów, dosłowności cytatu i pokrycia indeksu nie jest walidacją kliniczną.

## Zweryfikowane warunki upstream

| Źródło | Potwierdzone warunki / dowód | Wniosek dla projektu |
| --- | --- | --- |
| DDInter 2.0 | [Oficjalne terms](https://ddinter2.scbdd.com/terms/): CC BY-NC-SA 4.0 i dodatkowe postanowienia serwisu. | Uznanie autorstwa, ograniczenie NC i warunki SA muszą być sprawdzone przy planowanym użyciu; nie deklarować komercyjnej swobody ani przypisywać tej licencji kodowi. Brak wersji oryginalnego eksportu. |
| WHO ICD-11 | [Oficjalna licencja API/klasyfikacji](https://icd.who.int/docs/icd-api/license/): CC BY-ND 3.0 IGO, odsyła do szczegółowych terms. | Nie zastępować licencją ogólnych publikacji WHO. Sprawdzić wymagane oznaczenia, zakaz adaptacji i warunki konkretnej edycji. |
| Polskie ICD-11 | [CeZ FAQ z 2024 r.](https://www.cez.gov.pl/sites/default/files/paragraph.attachments.field_attachments/2024-06/Odpowiedzi%20na%20najcz%C4%99%C5%9Bciej%20zadawane%20pytania_0.pdf) potwierdza historyczny prerelease 2023-01. [Opublikowany na gov.pl dokument dotyczący praw tłumaczenia](https://www.gov.pl/attachment/fa7cee77-1366-49a0-bb92-9bd7127440be), pkt 2.2 i 8: CC BY-ND 4.0 dla publikowanego tłumaczenia, odrębnie od licencji WHO. Dokument zawiera oznaczenie `TR/24/XXX`; nie uznajemy go za dowód podpisanej umowy dla lokalnego CSV. | RSK w odczycie live zwracał stronę 404, mimo indeksowanego komunikatu o CC BY-ND 4.0. Warunki rodziny tłumaczenia są udokumentowane, ale nie potwierdzono oryginalnego pliku i integralności tej lokalnej wersji. Nie deklarować obecnego statusu wdrożenia w Polsce na podstawie historycznego FAQ. |
| EMA | [Legal notice](https://www.ema.europa.eu/en/about-us/about-website/legal-notice): reprodukcja materiałów EMA z atrybucją, także komercyjna; wyłączenia dla treści osób trzecich. | Nie jest to uniwersalna licencja CC ani zgoda na każdy CSV oznaczony EMA. Trzeba ustalić rzeczywiste pliki i prawa do materiałów zewnętrznych. |
| RPL | [URPL](https://www.gov.pl/web/urpl/rejestr-produktow-leczniczych3) i [CeZ — publikacja XML/CSV/XLSX](https://www.cez.gov.pl/pl/page/o-nas/aktualnosci/wdrozenie-nowej-wersji-rejestru-produktow-leczniczych-rpl) potwierdzają oficjalne źródło rejestru. | Nie potwierdzono warunków konkretnego eksportu; [katalog datasetu 397](https://dane.gov.pl/pl/dataset/397,rejestr-produktow-leczniczych) nie był dostępny przez użyte narzędzia, a API miało błąd rozwiązywania hosta. To ograniczenie tej weryfikacji, nie dowód braku praw. Nie nadajemy domyślnie CC0/CC BY. |
| ChPL/ulotki i chunki | Publiczne linki do dokumentów nie ustalają praw do każdej treści. Warunki materiałów osób trzecich mogą być odrębne od portalu. | Przed wydaniem sprawdzić każdy korpus: wydawcę/podmiot, URL, wersję, hash PDF i prawa do tekstu/pochodnych. Ekstrakcja, chunkowanie i embedding nie usuwają praw do materiału. |

Nie pobierano nowych dokumentów/dumpów i nie kopiowano tekstów licencji do repo. To przegląd techniczno-dokumentacyjny, nie opinia prawna; przy wątpliwościach potrzebne jest potwierdzenie wydawcy lub kompetentna ocena prawna. [Disclaimer](../../DISCLAIMER.md) nie legalizuje redystrybucji.

### Bramka wydania danych

Przed dołączeniem jakiegokolwiek datasetu do wydania trzeba powiązać lokalny SHA z oryginalnym artefaktem (URL, wydanie, data pobrania), zapisać rewizję transformacji/importera i zmiany, potwierdzić zgodność treści, przypisać właściwe warunki i notices, oraz osobno ocenić redystrybucję, użycie komercyjne i przetwarzanie do wyszukiwania/RAG. Nie publikować czterech lokalnych CSV ani całej bazy tylko dlatego, że kod jest publiczny. Nie zmieniano uprawnień ani statusów rekordów.

## English

## ChEBI — źródło dodatkowego słownika nazw / vocabulary source

EMBL-EBI ChEBI release 258: [oficjalne informacje i CC BY 4.0](https://www.ebi.ac.uk/chebi/about), [plik README wydania](https://ftp.ebi.ac.uk/pub/databases/chebi/flat_files/README), aktualizacja wskazana w nim: 2026-12-17. [Manifest pobranych plików i sum SHA-256](datasets/chebi-258.manifest.json) oraz [reguły importera](../guides/RPL_CHEBI_MAPPING.md) dokumentują pochodzenie. Użyto wyłącznie dokładnej tożsamości jednego sprawdzonego rekordu po obu stronach; zachowano dowody nazw i ChEBI ID. Brak wywodzenia równoważności soli/rodzica lub leczenia na podstawie wspólnej nazwy handlowej.

Atrybucja: ChEBI data from EMBL-EBI, https://www.ebi.ac.uk/chebi, release 258, CC BY 4.0. MedCompare tworzy ograniczony, konserwatywny wyciąg mapowań nazw; nie jest to kliniczna walidacja ani rekomendacja ChEBI dla tej aplikacji. Pobrania i szczegółowy raport pozostają lokalne. Licencja tego słownika nie zamyka praw do DDInter/RPL/EMA ani dystrybucji scalonej bazy.

English: ChEBI 258 is a pinned, attributed external vocabulary source, not a licence for the combined database or project code. Source hashes, exact checked-name policy and per-entry evidence are recorded. Only a new snapshot was modified; original backup and active desktop data were not replaced.

## Earlier provenance review — English

### Additional URPL/FDA identity bridge

Latest complementary source: [NCBI PubChem](https://pubchem.ncbi.nlm.nih.gov/pug_rest/PUG_REST.html), exact compound synonyms, global complete-name lookups and full InChIKey matched to a pinned FDA chemical CID. [Method/results](../guides/RPL_PUBCHEM_MAPPING.md), [URL/checksum manifest](datasets/pubchem-fda-v1.manifest.json). 183 names / 353 aliases added only to a new snapshot; backup unchanged. PubChem aggregates third-party contributions: [submission policy](https://pubchem.ncbi.nlm.nih.gov/docs/data-submission-policy) and [citation guidance](https://pubchem.ncbi.nlm.nih.gov/citations.html) do not provide blanket combined-database redistribution clearance. No clinical annotations, raw responses or complete databases are included in Git. These structural/name-linkage checks are not clinical validation; ambiguous and qualified forms remain excluded from this method.

[Mapping guide](../guides/RPL_URPL_UNII_MAPPING.md) and [pinned metadata](datasets/urpl-unii-20260804.manifest.json): native URPL Ph.Eur.12.1 bilingual nomenclature rows plus FDA UNII archives dated 2026-08-04. FDA UNII public-domain/CC0 status is described by [openFDA](https://open.fda.gov/data/unii/). The URPL list is auxiliary official nomenclature, not a licence for the complete pharmacopoeia or transformed database. No blanket redistribution permission is asserted. Raw PDFs, ZIPs and extracted full tables are not committed. UNII existence is not regulatory approval. Exact chemical identity and qualified-form safeguards are data-linkage checks, not clinical validation. Only a new snapshot gained 104 ingredient names / 198 aliases; backup hash and all previously resolved products were preserved.

This review identifies four local CSV artifacts by SHA-256 and parsed row count, but does not establish their original download URLs, release dates, importer revisions or row-level lineage into SQLite. P0.3 did not open any database. The earlier snapshot manifest remains historical evidence and is not retroactively marked verified. Combined-database distribution remains gated pending rights and artifact-chain clearance; the author has not selected a code licence.

Schema migrations are already tracked separately from dataset releases. Extend and verify existing metadata before designing an additional manifest. Keep source-file checksums distinct from a final SQLite snapshot hash: the latter belongs in an external manifest, not inside the file whose checksum it describes.

Published terms differ: DDInter has non-commercial/share-alike requirements; WHO ICD-11 and the published Polish translation have distinct no-derivatives terms; EMA permissions exclude third-party material. RPL publication is confirmed, but dataset-specific reuse terms were not retrievable in this review. A licence statement for a source family is not clearance of a transformed local export. Per-document rights remain necessary for ChPL and derived text/indexes. The primary-source links above are the evidence, not a blanket legal permission.

Earlier pair/name audits and deterministic ordering are documented separately. Missing records, unsupported patient context, incomplete routes/dosages and non-OCR extraction remain limitations. This is an educational prototype, not a clinically validated system.
