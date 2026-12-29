# RPL → ChEBI → substancje lokalne / Offline mapping workflow

## Źródło i reguły

Słownik: [EMBL-EBI ChEBI](https://www.ebi.ac.uk/chebi/about), wydanie **258**, aktualizacja upstream wskazana w README **2026-12-17**, **CC BY 4.0**. [Manifest sum SHA-256 i atrybucji](../data/datasets/chebi-258.manifest.json). ChEBI opisuje poziomy ręcznej kuracji w [oficjalnym przewodniku](https://www.ebi.ac.uk/training/online/courses/chebi-the-online-chemical-dictionary-for-small-molecules/what-is-chebi/where-does-the-data-come-from/).

Importer nie tłumaczy nazw modelem. Nazwa RPL i nazwa lokalna muszą dokładnie wskazywać jeden ten sam ChEBI ID. Wymaga rekordu 3-star/CHECKED oraz sprawdzonej nazwy/synonimu; konkurencyjne aktywne nazwy, także niesprawdzone, blokują jednoznaczność. Nie używa relacji rodzica, podobieństwa, końcówek łacińskich ani nazw handlowych. Nie scala lokalnych ID; równoważne duplikaty nadal podlegają produkcyjnym regułom DDInter/nazwy.

## Powtarzalne polecenia — root repo

Jednorazowo pobierz pliki na jawne żądanie (sieć potrzebna tylko przy braku plików):

```powershell
pwsh -File scripts/Get-ChebiVocabulary.ps1 -OutputDirectory C:\Copies\ChEBI-258
```

Pobieranie odmawia nadpisania pliku; każdy plik musi zgadzać się z przypiętym SHA-256. Jeżeli upstream zmieni zawartość `flat_files`, skrypt ma zakończyć się błędem, nie zaakceptować nowego wydania pod starym manifestem. Użyj archiwum odpowiedniego wydania lub osobno zweryfikuj nowy manifest. Nie przechowuj pobrań w Git.

Plan bez zapisu bazy:

```powershell
dotnet run --project tools/MedCompare.Snapshot -c Release -- plan-rpl-chebi C:\Copies\source.db C:\Copies\ChEBI-258 C:\Reports\new-plan.json
```

Import **wyłącznie do nowego pliku**:

```powershell
dotnet run --project tools/MedCompare.Snapshot -c Release -- map-rpl-chebi C:\Copies\source.db C:\Copies\new-mapped.db C:\Copies\ChEBI-258 C:\Reports\new-mapping-report.json
```

Wymagane ścieżki bezwzględne; rodzice katalogów docelowych muszą istnieć. Domyślny aktywny profil ClinicDaddy i dowiązania/junctions są odrzucane. Dla niestandardowego aktywnego profilu również nigdy nie podawaj go jako źródła. Źródło otwierane odczytowo pozostaje pre-change backupem, ze sprawdzonym SHA-256 przed/po. Snapshot powstaje przez SQLite Backup API, bez nadpisania. Aliasowe zapisy są w jednej transakcji; błąd wycofuje aliasy. Po sukcesie sprawdzane są cały katalog, brak utraty wcześniejszych rozpoznań, integralność i klucze obce.

Jeżeli narzędzie zgłosi błąd, nie używaj utworzonego pliku jako zaakceptowanej bazy: może być kopią z wycofanym importem albo nieprzyjętym wynikiem walidacji. Oryginał pozostaje zachowany. Narzędzie nie podmienia bazy aplikacji, nie otwiera drugiego pisarza aktywnych danych ani nie zmienia konfiguracji istniejącego UI.

## Zaobserwowany wynik na odrębnej kopii

Przejście przez wszystkie **22 785** produktów / **4 429** unikalnych nazw składników:

| Metryka | Przed | Po |
| --- | ---: | ---: |
| Produkty z pełnym lokalnym dopasowaniem składu | 83 | 4 709 |
| Produkty z częściowym dopasowaniem | 55 | 1 594 |
| Produkty bez rozpoznanego składnika | 22 636 | 16 471 |
| Produkty bez składu źródłowego | 11 | 11 |
| Rozpoznane unikalne nazwy składników | 40 | 395 |

355 nowych nazw → 691 aliasowych wierszy z powodu równoważnych lokalnych ID. Wszystkie 4 034 pozostałe nazwy nadal są raportowane, nie wymuszono dopasowań: 3 824 bez dokładnej nazwy w dopuszczonym słowniku, 183 z tożsamością nieobecną w lokalnym słowniku, 17 niejednoznacznych i 10 ze statusem kuracji niedopuszczającym automatycznego importu. To wynik konkretnej kopii i polityki, nie gwarancja kompletności RPL ani walidacja kliniczna.

Test ViewModeli na zmapowanej kopii: APAP 500 mg (`Paracetamolum` → `Acetaminophen`) i Aspirin 500 mg (`Acidum acetylsalicylicum` → `Acetylsalicylic acid`) mają pełny podgląd i transfer po potwierdzeniu, bez automatycznego sprawdzania w UI. Następnie osobny odczyt repozytorium porównuje wynik zapytania pary z wynikiem odwróconej pary. Nie zapisuje historii ani nie wywołuje modeli; hash zmapowanej kopii nie zmienia się. Brak wyniku nie oznacza bezpieczeństwa. Nie jest to ręczny test ekranowy.

Ta para w badanej kopii zwróciła jeden rekord z severity `Unknown`. Test potwierdza mapowanie i symetrię techniczną, nie kliniczną poprawność lub kompletność stopnia ryzyka. Słownik nazw nie uzupełnia brakującej wiedzy o interakcjach.

Szczegółowe raporty, pobrania i bazy pozostają w ignorowanym `.local/`. W repo jest tylko kod, syntetyczne testy i publiczne metadane źródła. CC BY 4.0 ChEBI nie nadaje praw do pozostałych połączonych datasetów. Nie dystrybuować scalonej bazy bez zamknięcia pozostałych kwestii prawnych.

## English

The entire snapshot catalog was processed, not 100% forcibly mapped. Exact checked ChEBI 258 correspondences added 355 names / 691 alias rows on a new copy, increasing fully resolvable products from 83 to 4,709. Unsupported, ambiguous or unreviewed names remain explicit; salts/parents are not collapsed. The original source is the retained unchanged backup. Imports are transactional, destination/report paths never overwrite existing files, and integrity/FK/coverage checks follow. Re-running on an already mapped source plans no new aliases.

Only initial vocabulary preparation uses the network. The import and desktop consumption remain offline. No active-profile replacement, Ollama calls, OCR, embedding updates or packaging are performed. Source attribution: EMBL-EBI ChEBI, https://www.ebi.ac.uk/chebi, release 258, CC BY 4.0; MedCompare extracts a conservative identity-name derivative, not clinical advice.
