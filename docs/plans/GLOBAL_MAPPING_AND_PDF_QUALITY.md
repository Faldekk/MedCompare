# Globalne mapowanie RPL i jakość PDF / Global RPL mapping and PDF quality

## Zakres

Mapujemy **wszystkie unikalne składniki RPL**, nie pojedyncze produkty ani pary interakcji. Jedno zatwierdzone powiązanie nazwy służy każdemu produktowi zawierającemu tę substancję. To nie jest poszerzanie zakresu DDInter ani kliniczna walidacja.

Aktywna baza, obecne wektory i otwarty podgląd UI pozostają poza operacją. Wdrożono import ChEBI **na nowej kopii**; nie uruchomiono OCR ani reindeksacji. Wyniki pierwszego audytu poniżej są baseline; wynik po imporcie: [instrukcja ChEBI](../guides/RPL_CHEBI_MAPPING.md).

## 1. Audyt całego katalogu — wykonany

`MedCompare.Snapshot audit-rpl-mapping <absolute-copy> <new-absolute-report.json>`

- Resolver ładuje katalog raz w transakcji odczytowej i buduje wspólne indeksy nazw. Tryb zbiorczy stosuje te same reguły co UI, nie uproszczone LIKE ani osobną heurystykę.
- Raport zawiera liczniki, każdą unikalną nazwę składu, statusy, kandydatów, liczbę dotkniętych preparatów i przykłady produktów. Nieparsowalne/brakujące składy są oddzielnie.
- Tylko dla jednoskładnikowych pozycji raport dodaje propozycje z dokładnego znormalizowanego dopasowania nazwy produktu w lokalnym `drugs`. Zachowuje źródłowe ID/nazwy/etykiety. Są **niezatwierdzone**: taka sama nazwa handlowa nie dowodzi równoważności substancji, rynku ani postaci chemicznej.
- Odrzuca aktywną domyślną ścieżkę i nadpisanie raportu; sprawdza SHA-256 kopii przed/po. Nie zapisuje synonimów.

Odczytana kopia: 22 785 produktów; 83 w pełni rozpoznane, 55 częściowo, 22 636 nierozpoznanych, 11 bez składu. 4 429 unikalnych znormalizowanych nazw składników: 40 rozpoznanych i 4 389 nierozpoznanych. Dla 922 nazw znaleziono wyłącznie doradcze propozycje. Nazwa „rozpoznana” oznacza lokalną tożsamość, nie medyczne zatwierdzenie. Liczby produktów i składników nie są zamienne.

Zbiorczy audyt potwierdził, że lokalne nazwy handlowe mogą generować sprzeczne propozycje. Nie wolno ich masowo promować do aliasów. Nie należy też automatycznie usuwać łacińskich końcówek ani utożsamiać soli, hydratów, estrów i złożonych mieszanin z substancją macierzystą.

## 2. Globalny słownik — pierwsze źródło wdrożone, braki jawne

- [x] Pełne pokrycie i kolejka braków, z wpływem na liczbę preparatów.
- [x] Źródło: ChEBI 258 (CC BY 4.0), dokładne nazwy po obu stronach tego samego sprawdzonego rekordu; bez przejść między solą/rodzicem. Manifest publicznych plików i atrybucji w docs/data/datasets.
- [x] Raport mapowań zawiera nazwę, ID ChEBI, lokalne ID, rekordy dowodowe, wersję, checksumy i decyzję. Konkurencyjne rekordy blokują mapowanie.
- [x] Oddzielne wyniki przyjęte/pominięte, brak domniemania bezpieczeństwa.
- [x] Dry-run i importer do nowego pliku, źródłowa kopia jako backup, transakcja, testy rollback/idempotencji i brak scalania ID.
- [x] Cały katalog przed/po, testy ViewModeli na kopii: APAP i Aspirin, integralność i FK. Bez podmiany aktywnego profilu.
- [x] Sklasyfikowano 4034 braki; URPL/FDA UNII dodały 104 nazwy / 198 aliasów na kolejnej nowej kopii. Pełne produkty: 4709 → 6983, częściowe: 1734. Integralność/FK i hash backupu sprawdzone. [Reguły i źródła](../guides/RPL_URPL_UNII_MAPPING.md).
- [x] PubChem/FDA: 183 kolejne nazwy / 353 aliasy; pełne produkty 6983 → 8695. Cały katalog i integralność/FK sprawdzone na nowej kopii. [Dowody, ograniczenia i instrukcja](../guides/RPL_PUBCHEM_MAPPING.md).
- [ ] Pozostałe 3747 nazw wymagają kolejnych dowodów; nie osłabiać zasad soli/niejednoznaczności. Osobna decyzja o użyciu nowej kopii w UI i dystrybucji.
- [x] Lokalna partia soli/hydratów: 40 rekordów GSRS, 37 odrębnych postaci na nowej kopii, 22 nazwy / 43 powiązania lokalnych ID wyłącznie do przeglądu. [Zakres i ograniczenia](../guides/RPL_CHEMICAL_FORMS.md). Bez nowych aliasów i bez zwiększania deklarowanego pokrycia.
- [x] Jawny transfer postać → zakres DDInter: osobny stan resolvera, podgląd postaci/rodzica/źródła, checkbox i przycisk potwierdzenia, ponowna kontrola fingerprintu, zachowanie pochodzenia w Checkerze. Test wszystkich 22 nazw i Bisocard/Metformax/Foradil na osobnej kopii; 1339 kompletnych produktów czeka na potwierdzenie. Bez zwykłych aliasów, bez klinicznej równoważności i bez automatycznych migracji aktywnej bazy.

## 3. PDF: OCR nie zastępuje wektorów

Przepływ docelowy:

```text
PDF → tekst natywny lub OCR wybranych stron → układ/sekcje → chunki → FTS + wektory → źródła odpowiedzi
```

W kodzie `PdfTextExtractor` obecnie zbiera `page.Text` i oddziela strony pustymi liniami. `ChplSectionParser` rozpoznaje numerowane sekcje i polskie nagłówki. Ingestion dzieli tekst **wewnątrz sekcji**, akapitami i limitem 1200 znaków z nakładką 150. OCR sam nie rozwiąże granic zdań, kolumn, tabel ani zależności ostrzeżeń od kolejnego akapitu.

Kolejność prac do rozważenia, bez masowego przetwarzania teraz:

1. Zestaw PDF testowych: tekstowe, skany, mieszane strony, dwie kolumny, tabele, nagłówki i przypisy. Zachować źródło oraz hash dokumentu; bez danych pacjentów.
2. Diagnostyka **per strona**: ilość i czytelność tekstu, znaki zastępcze, powtarzane nagłówki, kolejność słów. Dobry PDF tekstowy nie powinien być pogarszany przez OCR.
3. Porównać ekstrakcję uwzględniającą układ z obecnym `page.Text`. Dopiero dla pustych/uszkodzonych stron opcjonalny lokalny OCR z językiem PL, limitami zasobów, timeoutem i anulowaniem.
4. Zachować numer strony, metodę ekstrakcji, wersję narzędzia i położenie tekstu. Niska jakość OCR oznacza przegląd, nie automatyczne zatwierdzenie danych.
5. Poprawić chunking po sekcjach/akapitach/zdaniach; nie rozdzielać automatycznie warunku od ostrzeżenia. Sprawdzić tabelki i listy oraz mapowanie cytatu z powrotem do strony.
6. Benchmark źródeł i cytatów przed/po na małym korpusie. Nowy tekst/chunki zmieniają hashe, więc wymagają osobnego indeksu testowego; nie nadpisywać aktualnych wektorów.

Wniosek: zostawiamy FTS i wektory. Najpierw mierzymy i poprawiamy wejściowy tekst/strukturę; model ani embedding nie naprawią brakującego tekstu skanu.

## English

Whole-catalog audit and a conservative ChEBI 258 importer are implemented. The new snapshot gains 355 ingredient names / 691 alias rows and 4,709 fully resolvable products (83 before). All 22,785 products were processed, but 100% coverage is not claimed. Source hashes, exact checked identities, backup preservation and tests are documented in the mapping guide. Product-name proposals remain advisory; they are not imported.

OCR is an extraction fallback for scanned or damaged pages, not a vector-search replacement or a chunker. Keep native extraction for good text PDFs, assess layout/page quality, retain page provenance, then improve section/sentence-aware chunks. Benchmark on a small separate corpus before rebuilding any embedding index. No OCR engine installation, model call, corpus import or reindexing has been performed here.
