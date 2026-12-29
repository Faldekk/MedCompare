# RPL → URPL → FDA UNII: kolejne mapowania / Additional mappings

## Zakres / Scope

Po ChEBI pozostały **4034 unikatowe znormalizowane nazwy składników**, nie 4034 produkty. Audyt obejmuje cały katalog 22 785 produktów. Importer dodaje wyłącznie aliasy do istniejących substancji; nie dodaje interakcji, nie scala ID, nie zmienia dokumentów ani wektorów.

Rozłączna klasyfikacja wcześniejszych braków:

| Kategoria | Nazwy |
| --- | ---: |
| Brak dokładnego mostu nazw | 3821 |
| Tożsamość słownikowa nieudowodniona lokalnie | 183 |
| Niejednoznaczność poprzedniego słownika | 17 |
| Niesprawdzony rekord/nazwa ChEBI | 10 |
| Brak deklaracji konkretnej substancji | 3 |
| **Razem** | **4034** |

Pomocnicze tagi nazw: 2873 pozostałe, 605 potencjalnych soli/hydratów/kompleksów, 205 biologicznych, 349 materiałów naturalnych/ekstraktów, 3 niespecyficzne. Tagi są heurystyką kolejki prac, **nie dowodem tożsamości chemicznej**; nakładają się i nie sumują do liczby nazw.

## Źródła i ograniczenia / Sources and limits

- URPL: [zestawienie nazw Farmakopei Europejskiej 12.1 i Farmakopei Polskiej](https://www.gov.pl/attachment/02a54d5e-1a74-4c4a-88ba-52d17ad84d64), 138 stron. [Objaśnienia](https://www.gov.pl/attachment/250b3389-3617-4c99-af97-a39b20034b85): zestawienie pomocnicze, nie zamiennik oryginalnej farmakopei. Publiczna dostępność nie stanowi deklaracji CC0 ani zgody na redystrybucję całego PDF/bazy.
- FDA: [GSRS/UNII](https://www.fda.gov/industry/fda-data-standards-advisory-board/fdas-global-substance-registration-system), [archiwum](https://precision.fda.gov/uniisearch/archive), wydanie plików **2026-08-04**. [openFDA UNII](https://open.fda.gov/data/unii/) opisuje dane UNII jako public domain/CC0. UNII nie oznacza zatwierdzenia leku ani klinicznej walidacji dopasowania.
- Sumy źródeł: [manifest](../data/datasets/urpl-unii-20260804.manifest.json). Bez surowych pobrań, PDF, pełnej wyciągniętej tabeli i bazy w Git. Data pliku/metadanych nie jest deklaracją daty wydania wszystkich danych.

Wyłącznie natywna ekstrakcja tabel (`pdfplumber`), **bez OCR i bez modelu**. Parser rozpoznaje trzy kolumny i jawną granicę angielski/francuski; nie skleja urwanych wierszy między stronami ani nie usuwa kwalifikatorów. Oględziny renderowanych stron uzupełniają testy parsera. Wymaga ściśle przypiętego PDF oraz jego SHA-256.

Dokładna nazwa łacińska → jawny angielski wiersz URPL → dokładna nazwa FDA → jeden UNII → dokładna lokalna nazwa tego samego UNII. Tylko `chemical` / `INGREDIENT SUBSTANCE`. Bez fuzzy match, tłumaczenia końcówek, aktywnego ugrupowania ani relacji sól–rodzic. Konkurencyjne rekordy blokują mapowanie. Wcześniejsze 17 niejednoznaczności ChEBI pozostaje do przeglądu. Przy jawnej soli/hydracie odmienna lokalna etykieta blokuje import, nawet jeśli może być poprawnym synonimem — nie ma lokalnego dowodu strukturalnego.

## Odtworzenie / Reproduction

Przygotuj osobny katalog zawierający `titles.pdf`, `entries.json`, `UNIIs.zip`, `UNII_Data.zip`, `source.manifest.json`. Nazwy wpisów ZIP i wersja znajdują się w manifeście. Pobierz dwa archiwa z datowanego katalogu FDA `https://precision.fda.gov/uniisearch/archive/2026-08-04/` (pliki `UNIIs_20260804.zip`, `UNII_Data_20260804.zip`). Nie akceptuj innego hasha pod tym samym wydaniem.

```powershell
python tools/vocabulary/extract_urpl_titles.py --help
python -m unittest discover -s tools/vocabulary -p "test_*.py"
dotnet run --project tools/MedCompare.Snapshot -c Release -- plan-rpl-urpl-unii C:\Copies\source.db C:\Vocabulary C:\Reports\chebi-plan.json C:\Reports\new-plan.json
dotnet run --project tools/MedCompare.Snapshot -c Release -- map-rpl-urpl-unii C:\Copies\source.db C:\Copies\new.db C:\Vocabulary C:\Reports\chebi-plan.json C:\Reports\new-applied.json
```

Raport ChEBI musi odnosić się do tego samego fingerprintu katalogu. Zmieniony katalog wymaga świeżego audytu, nie ponownego importu. Nowe ścieżki bazy i raportu są obowiązkowe. Aktywny domyślny profil, junctiony i nadpisanie istniejących plików są odrzucane. Źródłowa kopia pozostaje backupem; jej hash jest porównywany przed/po. Aliasowanie jest transakcyjne; `integrity_check`, `foreign_key_check`, liczba produktów i zachowanie wszystkich wcześniejszych pełnych dopasowań są sprawdzane przed raportem sukcesu.

104 dopuszczone nazwy obejmują m.in. Ethinylestradiolum, Ibuprofenum, Valsartanum, Alprazolamum, Telmisartanum i Pregabalinum. Wpływ per składnik nie jest sumą unikatowych produktów — produkt może mieć kilka składników. Raport JSON przechowuje każdą decyzję, strony/wiersze URPL, linie/nazwy FDA, UNII, lokalne ID i hashe.

Wynik na nowej kopii: **104 nazwy / 198 aliasów**, pełne produkty **4709 → 6983** (+2274), częściowe 1734, nierozpoznane 14 057, bez składu 11. Ponowny audyt: **3930 brakujących nazw, 0 nowych propozycji**. Kontrole integralności i FK przeszły; SHA-256 źródłowej kopii pozostał niezmieniony. Regresja offline: 304 testy zaliczone, 14 operacyjnych pominiętych; parser: 4/4. Surowe raporty robocze i nowa baza pozostają lokalne w `.local/reports/`, nie są częścią dystrybucji.

## English

All 4,034 outstanding ingredient names are classified. Exact native URPL bilingual rows bridge Latin names to FDA English names; a single precise chemical UNII must also identify an existing local canonical name. This proposes 104 additional names. Ambiguity, biological/non-specific records, unsupported salt/hydrate equivalence and missing local identity remain blocked. No model, OCR, document import, embedding rebuild or active-profile change is involved. Tests use synthetic inputs; whole-catalog acceptance runs on a newly created snapshot, preserving the source backup. CI tests parsing without downloading source documents or requiring PDF libraries. This is data-linkage work, not medical validation or a promise of complete interaction coverage.
