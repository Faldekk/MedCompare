# ICD-11 2026-01: dostarczony PL prerelease i oficjalne EN

## Źródła i wynik

PL: archiwum dostarczone przez użytkownika (`icd11_2026-01_pl_in.xml`), metadane XML: release `2026-01`, data `2026-01-17`, `availableLanguages=pl`, prerelease PL. **Nie oznaczamy tego tłumaczenia jako zatwierdzonego wydania WHO PL.** Archiwum zawiera tylko polski XML, bez wersji angielskiej.

EN: [oficjalny arkusz WHO dla MMS 2026-01](https://icdcdn.who.int/static/releasefiles/2026-01/SimpleTabulation-ICD-11-MMS-en.zip), dostępny z [przeglądarki WHO](https://icd.who.int/browse/2026-01/mms/en). Odczytano tekstową tabulację, bez wykonywania formuł arkusza. EN zawiera nazwy i hierarchię, **nie pełne definicje**. Nie kopiujemy definicji PL do EN ani nie tłumaczymy ich modelem.

| Język | Rekordy | Z kodem | Duplikaty kodów |
| --- | ---: | ---: | ---: |
| PL prerelease | 37 211 | 35 692 | 0 |
| EN WHO | 37 052 | 35 664 | 0 |

Import na nowej kopii, transakcyjny, z integralnością/FK i kontrolą niezmienności źródłowej kopii. Stara tabela `icd_codes` z **34 222 rekordami** jest zachowana. Nowe tabele `icd11_releases` / `icd11_terms` rozdzielają release, język i URI; przechowują oryginalny rekord XML/TSV, relacje rodziców i hash źródła. Nie wymuszamy zgodności liczby rekordów obu wydań i nie scalaliśmy kodów z różnych języków w jeden nadpisywany wiersz.

SHA-256 PL ZIP: `25C18F34113AD49A2168411D05CED6B54EBAE30A8D4983813B678627744A51C4`.

SHA-256 EN ZIP: `77A0F14266EDBD14063D17C043F25C74F99B4951532CD2E566B68C3B9A98B537`.

Źródłowa kopia: `2038868FE66A7985576614A079B8D6DEFFDC1C81F2D860E7FBAF3A0AF06AAE76` (niezmieniona). Końcowy raport roboczy: `.local/reports/icd11-import-v1.json`. Nowy profil deweloperski: `.local/profiles/icd11-2026-01/data/medcompare.db`. Pliki źródłowe i baza nie trafiają do Git.

WHO: [licencja i zasady wykorzystania ICD-11](https://www.who.int/about/policies/publishing/copyright), CC BY-ND 3.0 IGO. Zachowujemy kody, nazwy, wersję, źródło oraz oryginalne rekordy; nie deklarujemy praw do dowolnej redystrybucji zmodyfikowanych danych lub niezatwierdzonego tłumaczenia. Przetwarzanie lokalne nie jest kliniczną walidacją.

## UI i języki

- W module ICD można osobno wybrać język **danych** `pl` / `en`; wyniki i działy są filtrowane po języku, bez cichego mieszania wydań. PL ma widoczne oznaczenie PRERELEASE. Starsza baza bez nowych tabel nadal pozwala użyć legacy w trybie PL, oznaczanego jako język nieweryfikowany. Wybranie EN w takiej bazie zgłasza brak wydania, zamiast pokazać legacy jako angielskie dane.
- W **Ustawieniach** są dwa przyciski wyboru języka interfejsu: `Polski · PL` / `English · EN`, z natychmiastową zmianą i zapisem w `ui-language.json` odizolowanego profilu. Lokalizacja obejmuje wszystkie główne widoki, dialogi, etykiety dostępności i komunikaty diagnostyczne usług. Zmiana nagłówków RAG zachowuje oryginalne cytaty i tekst modelu. Nie są to dwa oddzielne projekty ani bazy nadpisujące się nawzajem. [Szczegóły lokalizacji](../architecture/LOCALIZATION.md).
- Zakazane DTD/zewnętrzne encje XML, limity rozmiaru, parametryzowane inserty i brak wykonywania zawartości ZIP/arkusza. Normalizacja prezentacji wcięć EN nie zmienia oryginalnego zapisanego rekordu.

## English

User-provided Polish prerelease and official WHO English MMS 2026-01 were imported into a new isolated copy: 37,211 PL / 37,052 EN entities (35,692 / 35,664 coded), zero duplicate codes within either language. The 34,222 legacy rows and original backup were preserved. PL remains explicitly prerelease; English simple tabulation has no full definitions. Data languages are selected separately from UI language. PL/EN interface localization covers the main desktop modules, dialogs, accessibility labels and service diagnostics; clinical quotations and model prose remain verbatim. Legacy records are not silently presented as English when the English release is missing. This localization follow-up did not open the active database, call Ollama/OCR, package, commit or push.
