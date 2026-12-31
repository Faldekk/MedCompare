# Plan poprawy MedCompare / Improvement plan

## Bieżące zmiany lokalne: start i ICD PL/EN

**Najnowszy checkpoint — próby ekranowe i opis leków:** computer-use działa po przywróceniu brakującego katalogu roboczego. W UI pokazano podgląd soli Warfin, potwierdzenie i odpowiedź Ollama z cytowaniami; Xanax+Ibuprofen otrzymał modelową analizę braków źródeł (nie deklarację bezpieczeństwa). Naprawiono rozpoznawanie polskich nazw amlodypiny i klarytromycyny, następnie w UI uzyskano odpowiedź dla obu substancji z dwoma źródłami. Dodano oddzielny opis leków z fragmentów 4.1/5.1 nad panelem odpowiedzi i źródeł; wyklucza preparaty wieloskładnikowe i nie stanowi dowodu interakcji. Końcowy build `medicine-overview-v2`: 0 błędów/ostrzeżeń, **403/403 offline**. Ostatnie korekty wyboru fragmentów v2 sprawdzone automatycznie; demonstracja ekranowa dotyczyła v1. Bez aktywnej bazy i pakowania; dane, modele oraz raporty lokalne nie są częścią commita.

**Najnowszy checkpoint — Warfin bez aliasu soli:** na nowej kopii dodano osobną relację GSRS warfaryna sodowa → warfaryna (0 nowych aliasów). Evidence Assistant używa resolvera RPL, pokazuje źródło i wymaga potwierdzenia postaci; edycja pytania/leków i zmiana dowodów unieważniają zgodę. Rzeczywisty RAG Warfin+Ibuprofen po potwierdzeniu: 2 ustalenia, oba składniki, 0 błędów cytatów; DDInter osobno Major. 395 testów offline, integralność ok, FK 0. Test ekranowy nadal zablokowany błędem computer-use 267. [Przepływ i raport](../development/WARFIN_FORM_MAPPING.md). Bez aktywnej bazy, pakowania, commita i pusha.

**Najnowszy checkpoint — rewizje istniejących sekcji:** nowa kopia i nienaruszony backup. Coldrex 4.2 skorygowany z błędnego przypisania treści; stary zapis/chunk wycofane, lecz zachowane. Warfin nie miał wcześniejszego ChPL w kopii (sprostowanie poprzedniego wniosku); dodano dokument, 13 sekcji i 40 chunków. 393/393 offline, integralność ok, FK 0. Ollama dla warfaryna+ibuprofenum w obu kolejnościach: odpowiedzi, oba składniki, 0 błędów cytatów. Dodatkowy test nazwy Warfin ujawnił brak mapowania do Checkera — nadal do poprawy bez robienia soli zwykłym aliasem. [Porównanie, backup i ograniczenia](../development/CHPL_SECTION_REVISIONS.md). Bez aktywnej bazy, pakowania, commita i pusha.

**Najnowszy checkpoint — rzeczywiste ChPL:** sprawdzono Sachol, Coldrex MaxGrip i Warfin, w tym OCR pierwszych stron i render źródłowy. Naprawiono spłaszczanie wierszy i nagłówki `4.5.`. Na nowej kopii dodano 22 brakujące sekcje / 38 chunków; istniejące częściowe sekcje nie zostały zastąpione. Warfin pominięty przy zapisie (inny hash). Integralność ok, FK 0, idempotencja ok, 389/389 offline. RAG na osobnym eksporcie: obie substancje Warfarin + Ibuprofen, 2 ustalenia; pozostałe próby i ograniczenia: [raport](../development/OCR_REAL_CHPL.md). Bez aktywnej bazy, pakowania, commita i pusha.

**Aktualizacja OCR:** na ponowne polecenie dodano lokalny fallback Poppler + Tesseract PL/EN do ekstrakcji ChPL, również importu z RPL. Anulowanie, timeout procesu, limit strony/obrazu i brak cichego przyjęcia częściowego dokumentu. [Konfiguracja i ograniczenia](../guides/OFFLINE_OCR.md). Realny test sztucznego skanu odczytał oba wiersze PL/EN. 387/387 offline przed końcową korektą komunikatu i detekcji skanu z nagłówkiem; końcowy build 0 błędów/ostrzeżeń. Ollama na osobnym snapshocie: warfaryna+ibuprofen 2 ustalenia, amlodypina+klarytromycyna 2, Xanax+ibuprofen niewystarczające dowody; 0 błędów cytatów. Nie jest to walidacja kliniczna. Test sterowania ekranem nadal zablokowany (os error 267). Bez aktywnej bazy, pakowania, commita i pusha.

**Najnowszy checkpoint — para warfaryna / ibuprofenum:** uzupełniono potwierdzony alias na nowej kopii, bez scalania i bez zmian aktywnej bazy. Cały zestaw substancji jest jawny w żądaniu do Ollama i nagłówku odpowiedzi; niepełna para nie przechodzi do analizy jednego leku. **384/384 offline**, build 0 błędów/ostrzeżeń; realny model: oba składniki, 4 wysłane źródła, 2 cytowane fragmenty, DDInter osobno Major. Bez walidacji klinicznej. OCR wstrzymany po wyjaśnieniu, że problem dotyczył pary, nie skanów. Lokalny launcher wskazuje `.local/profiles/warfarin-pair-fix` i `.local/builds/pair-context-fix`; starego okna nie restartowano. [Raport i ograniczenia](../development/REGRESSION_AND_RAG.md). Bez aktywnej bazy, pakowania, commita i pusha.

Diagnoza pytania „Czy można łączyć Xanax z Ibuprofen?”: filtr pary usuwał wszystkie indywidualne fragmenty 4.5 (5 wyników dla każdej substancji bez filtra, 0 z filtrem). Nie był to blok statusu needs_review. Dodano kontekstowe pobieranie fragmentów osobnych leków; przy braku dowodu dla pary Ollama może odpowiedzieć wyłącznie analizą braków, z `insufficientEvidence=true` i bez ustaleń klinicznych. Rzeczywista próba na kopii: `ModelWasCalled=True`, 4 źródła needs_review, odpowiedź modelu wskazująca brak fragmentu opisującego parę. Nie oznacza braku interakcji. Build do `.local/builds/desktop-pair-fix`; skróty używają tego katalogu po ponownym uruchomieniu. Bez aktywnej bazy i publikowania.

RAG: `needs_review` domyślnie dopuszczone na poziomie wyszukiwania, generatora i walidacji źródeł; bez ręcznego przeglądania wszystkich chunków. Statusy źródeł nie są masowo zmieniane. `rejected` i nieznane statusy nadal wykluczone; cytowania sprawdzane, DDInter osobno. Opcjonalne ręczne `Rag:AllowNeedsReview=false` zachowuje tryb ścisły. W kopii deweloperskiej włączono generowanie Ollama, bez wywołania modelu, pobierania modeli i przebudowy indeksu.

Docker odtworzony po naprawieniu starego mounta i entrypointu; działa na kopii read-only, localhost:18080. `Start-MedCompare.cmd` / `Start-Backend.cmd` oraz zadania VS Code używają `MedCompare.Launcher` (.NET 10), bez obchodzenia blokady skryptów PowerShell. Jedna lokalna konfiguracja: `.local/launch.json`.

[Import ICD](../data/ICD11_PL_EN.md): 37 211 rekordów PL prerelease / 37 052 EN WHO, 35 692 / 35 664 z kodem, zero duplikatów kodów w językach, stara tabela 34 222 rekordów zachowana. Nowy profil `.local/profiles/icd11-2026-01`. **Punkt 4 — lokalizacja PL/EN domknięta w kodzie:** widoki, dialogi, etykiety dostępności oraz diagnostyka RAG/Ollama, indeksu, importu, resolvera i backupu. Statusy oraz nagłówki RAG odświeżają się po zmianie języka bez ponownego wywołania usług; dokumenty, cytaty i tekst modelu pozostają oryginalne. Przełącznik jest w Ustawieniach, osobny wybór języka danych w ICD. EN nie pokazuje po cichu danych legacy. [Architektura lokalizacji](../architecture/LOCALIZATION.md). Release całego rozwiązania: 0 błędów / 0 ostrzeżeń; kontrola 383 komunikatów i 316 odwołań XAML bez braków. Kolejna [regresja i oddzielne próby RAG](../development/REGRESSION_AND_RAG.md): **373/373 offline**, **48/48 dwukrotnie**, Python **5/5**; rzeczywisty Ollama na kopiach: **4/4 techniczne próby PL/EN** na tym samym poprawionym buildzie. Poprawiono regex .NET 10 gubiący argumenty oraz klasyfikator/FTS dla EN. Cytaty bez problemów technicznych; nie jest to walidacja kliniczna. Kopie i źródłowy backup mają niezmienione hashe, wcześniejsze pełne PRAGMA kopii: ok. Bez aktywnej bazy, importu, indeksowania/OCR, paczki portable, commita i pusha. Sprawdzone binaria są w `.local/builds/offline-regression`; istniejące podglądy nie zostały nadpisane. Test ekranowy nadal do wykonania (blokada computer-use os error 267).

Stan weryfikacji: 2026-12-28. Punkt odniesienia handoffu: commit `41247ee`. Poniższe rozróżnia zatwierdzony kod, bieżące zmiany lokalne i wyniki uruchomienia na konkretnej kopii. Nie jest potwierdzeniem, że zmiany lokalne zostały już wypchnięte na GitHub.

**Aktualny stan lokalny P3.1:** ukończono układ src/tests/tools oraz rename do `MedCompare.sln`, MedCompare.* assembly i namespace, z poprawionymi XAML, friend assemblies, zasobem testów, launcherem i Docker entrypointem. Nie ma drugiego głównego rozwiązania. Profil ClinicDaddy, CLINICDADDY_* i identyfikatory danych/migracji pozostają bez zmian. Naprawiono również odtworzony błąd restore: host widział SDK 8/11, a SDK 10 było tylko w ignorowanym katalogu; global.json obsługuje teraz opcjonalne lokalne SDK, host i dotychczasową lokalizację zgodności, bez przejścia na .NET 11 i bez zmiany PATH/systemu. Poniższe starsze checkpointy dokumentują przebieg; nie są twierdzeniem, że rename nadal czeka. Commit/push/hosted CI i bramki wydania nie zostały wykonane przez samą migrację kodu.

**Końcowa weryfikacja kodu P3.1:** kandydat `8ee7903cdf4e558418afb7fb4334a19b3411b09a`, raport `reports/clean-clone-20261228-015056-f89d2c8c/result.json`, Debug TRX w `debug-test-results/`. Świeży klon MedCompare.sln: Release/Debug po **203 zaliczone, 12 operacyjnych pominiętych, 0 błędów testów**; Release build 0 ostrzeżeń/błędów. Testy obejmują XAML/view loading, motyw embedded po rename, API w pamięci, bootstrap pustej syntetycznej bazy i integralność, 5 wersjonowanych SQL-i/outputy, preflight nowego EXE i guardy publikacji. Odrębnie w oryginalnym repo zwykłe systemowe `dotnet --version` wybiera 10.0.405, a restore/build/test przechodzą bez ustawiania PATH; SDK nadal nie jest globalnie instalowane ani wersjonowane. Końcowy klon korzystał z jawnego procesowego SDK 10, jak środowisko CI — nie zawiera ignorowanych SDK/danych/configów. Późniejsze zmiany dotyczą wyłącznie opisów/checkpointu. Nie wykonano startu produkcyjnego UI, modelu, kontenera ani publish/ZIP. W edytorze otworzyć MedCompare.sln i przeładować workspace po wcześniejszym błędzie SDK.

Opublikowany baseline: **`e6f59a4`**, seria `2a040bf..e6f59a4`, zweryfikowany czysty HEAD przed bieżącymi poprawkami dokumentacji/szablonu. [Hosted Windows CI 52193420924](https://github.com/Faldekk/MedCompare/actions/runs/52193420924): success, **203 zaliczone, 12 operacyjnych pominiętych, build 0 błędów/ostrzeżeń**. Wynik nie oznacza wykonanego pakowania, testu modelu ani aktualnego skanu Docker Scout.

| Commit | Zweryfikowany zakres |
| --- | --- |
| `718a95d` | Testy endpointów przez TestHost w pamięci, bez portów/Docker/modeli, na syntetycznej SQLite. |
| `3bda81b` | Helper ścieżek zgodny z PS 5.1/7 oraz CWD Test-CI ustawiony na repo root dla global.json. |
| `9fec7ea` | Istniejący Publish-Portable rozszerzony o ZIP/SHA-256/manifest i strażników; testy nie wykonują publish/ZIP. |
| `2e3cbd8` | [Mapa migracji P3.1](MIGRATION_MAP_P31.md), etap 2, bez przenosin kodu. |
| `e4e716b` | Stan planu i opis środowiska; [ówczesny CI](https://github.com/Faldekk/MedCompare/actions/runs/52192937578) zielony. |
| `e6f59a4` | SQLite provider w kanonicznym example, test prawdziwego example, blokady seed/junction/ZIP, UTF-8 bez BOM, gitDirty i brak prywatnych/sidecar plików. |

> **Środowisko:** stabilne SDK 10.0.405 jest lokalnie w ignorowanym reports/dotnet10. global.json obsługuje opcjonalne .dotnet/, instalację hosta i dotychczasową lokalizację zgodności, bez przejścia na SDK 11. Zwykły restore/build działa bez ręcznej zmiany PATH w repo. Izolowane świeże klony otrzymują SDK 10 procesowo, jak runner CI. Obecna sesja używa PS 7.7.0; powtórkę PS 5.1 blokowała polityka wykonywania, której nie zmieniano. Nie sprawdzano silnika Docker.

**Bieżące poprawki uzgodnienia (lokalne):** rootowy `appsettings.example.json` nie zawiera już PostgreSQL i odpowiada kanonicznemu example aplikacji; nowy test wymusza zgodność. Świeży klon kandydata `dc763a9bc49143798b863960eee692ffc913b53f` przeszedł weryfikację opisaną w `reports/clean-clone-20261228-012125-a7fed65e/result.json`. Release i Debug: po **203 zaliczone / 12 operacyjnych pominiętych**, build Release 0 błędów/ostrzeżeń, preflight i strażnicy publikacji w PS 7 zielone. Debug TRX: ten sam katalog, `debug-test-results/`. Powtórka PS 5.1 była zablokowana przez politykę wykonywania, bez jej obchodzenia; nie nazywać jej zaliczonym rerunem. Nie uruchomiono pakowania, aplikacji/modelu ani aktywnej bazy.

## Zasady wykonania

- Nigdy nie używać aktywnej bazy do testów, audytów, publikacji ani jako zapisywalnego montowania Dockera.
- Nie wykonywać importu, pełnego indeksowania ani pakowania tylko po to, aby sprawdzić build.
- Nie usuwać automatycznie duplikatów, nie podnosić statusów źródeł i nie traktować braku wyniku jako bezpieczeństwa.
- DDInter pozostaje oddzielone od wypowiedzi modelu; cytaty muszą być dosłowne, a `needs_review` jawne.
- Osobny commit/PR na każdy etap; zakres zmian i raport testów mają być możliwe do odtworzenia.
- Licencja kodu nie oznacza licencji na połączoną bazę danych.
- Przepisywanie historii i force push wymagają oddzielnej, wyraźnej zgody oraz backupu.

## Zweryfikowany stan i porównanie handoffu

| Twierdzenie / zadanie | Weryfikacja obecnego stanu |
| --- | --- |
| SQL nie jest wersjonowany | Nieaktualne: pięć SQL-i jest w Git; schema/bootstrap i dystrybucja do outputów są kontrolowane w CI. |
| Schemat pozwala odtworzyć wszystkie tabele | Tak dla nowej pustej bazy: migracja `000_core_schema` uzupełnia tabele podstawowe; brak seed danych pozostaje jawny. |
| `LIMIT 1` po ID jest niedeterministyczny | Naprawione i opublikowane: wspólny ranking severity oraz stabilny tie-breaker źródło/ID w obu ścieżkach. To polityka prezentacji, nie kliniczne rozstrzyganie konfliktu. |
| Duplikaty w rzeczywistych danych | Historyczna kopia: 627 553 unikalne pary lokalnych ID, ale 1 689 zdublowanych lokalnych tożsamości substancji. Po upstream ID/źródle: 160 235 grup i 0 konfliktów severity. Nie utożsamiać braku powtórzonych par lokalnych ID z brakiem duplikatów tożsamości. |
| Symetria zapytań | Zapis kanoniczny nie wymaga osobnych rekordów B–A. Próba 100 par przez rzeczywiste repozytorium: 0 różnic między A–B i B–A. |
| Normalizacja myślników | Naprawiona w kodzie bez przepisywania bazy: wspólna normalizacja po obu stronach i rozpoznawanie równoważnych DDInter ID. Audyt 65 nazw / 520 wariantów przeszedł na kopii; rzeczywiste niejednoznaczności nadal wymagają osobnego UX. |
| README root jest nieaktualny / pusty `select` | Poprawione i opublikowane w serii od 39bd1a1: README PL/EN, SECURITY/DISCLAIMER, usunięty pusty select. Bieżące uzupełnienia planu są lokalne. |
| Dwa rozwiązania / brak summary | Już rozwiązane w `41247ee`: jeden główny `DrugCompare.sln`, 6 projektów, krótkie summary [1]/[2], źródła poniżej i DDInter osobno. |
| Wersjonowanie bazy nie istnieje | Istnieje schema_migrations; opublikowano narzędzie audytu, historyczny manifest snapshotu i rejestr lokalnych CSV. Pełny łańcuch upstream/importu oraz prawa do redystrybucji pozostają niepotwierdzone. |
| Należy deduplikować PostgreSQL/SQLite | **Nieaktualne.** SQLite jest runtime aplikacji; nie znaleziono obecnych repozytoriów PostgreSQL. |
| Licencja DDInter znana wyłącznie z third party | Sprawdzono pierwotne [warunki DDInter 2.0](https://ddinter2.scbdd.com/terms/): CC BY-NC-SA 4.0. Pochodzenie konkretnego eksportu i pozostałe licencje nadal wymagają weryfikacji. |
| Duże pliki historyczne | Potwierdzono 3 bloby: EXE 71 960 313 B i dwa ZIP-y 97 680 055 B / 87 509 787 B. Lokalne loose objects to ok. 244 MiB, nie potwierdzono wartości 153 MB z handoffu. Historia nie została zmieniona. |
| CI / licencja kodu | Windows/.NET 10 CI działa; baseline e6f59a4: 203/12, 0 błędów/ostrzeżeń. Licencja kodu i prywatny kanał bezpieczeństwa nadal wymagają decyzji autora. |

Dowód danych: [manifest audytowanej kopii](../data/datasets/audited-snapshot.manifest.json), [format i powtórzenie audytu](../data/datasets/README.md). Hash przed/po: `8C94DD68B3E7B2B95D2C542FDE4A3D2E2D6CBF5C9230F60B9C33EED3D1D31A73`. To wynik tej kopii, nie gwarancja dotycząca przyszłych importów ani aktywnej bazy użytkownika.

## P0.1 — odtwarzalny schemat i świeży clone

- [x] Przejrzeć lokalne SQL-e pod kątem danych, dumpów i sekretów; zawierają DDL i triggery FTS.
- [x] Dodać wąskie wyjątki od `*.sql`, bez odblokowywania eksportów.
- [x] Dodać definicje ChPL/RAG i migracje 002–004.
- [x] Uzupełnić bazowy DDL: PK, FK, indeksy i reguły NULL, bez danych klinicznych.
- [x] Jawny bootstrap nowej bazy; zwykły desktop nadal wymaga datasetu.
- [x] Testy inicjalizacji, ponownego startu, aktualizacji i rollbacku migracji; świeży klon przechodzi build oraz regresję.

**Gotowe, gdy:** checkout/clone bez lokalnych plików ignorowanych buduje wszystkie 6 projektów i przechodzi testy; jawna baza tymczasowa otrzymuje cały wymagany schemat; migracje są idempotentne. Desktop bez seed datasetu pokazuje czytelny błąd, nie pozornie działającą pustą aplikację.

## P0.2 — deterministyczne interakcje i zgodność nazw

Kod i audyt P0.2 domknięte lokalnie: wspólny ranking, tie-breaker źródło/ID, symetria i nieinwazyjna normalizacja. Początkowa blokada 64 par została wyjaśniona: duplikaty mają zgodne tożsamości DDInter. Resolver dopuszcza teraz te równoważne lokalne ID bez scalania i nadal odrzuca rzeczywiste niejednoznaczności. Sprawdzono 65/65 nazw na niezmienionej kopii (SHA-256 zgodny przed/po, integrity_check=ok): 520/520 prób po nazwach zgodnych z ID i 65 symetrycznych par po ID. Regresja: **170 zaliczonych, 12 pominiętych, 0 błędów**. [Reguły, ograniczenia i raport audytu](../development/INTERACTION_LOOKUP.md).

- [x] Wspólny ranking severity dla ID, nazw i sortowania, z case/whitespace i nieznanymi wartościami.
- [x] Ranking wydzielony do Core (`InteractionSeverity.GetRank`) i użyty także przez podsumowania/audyt/raport UI oraz zapis historii; usunięto trzy lokalne kopie mapowania. Unknown/NULL/inne mają rangę 0, A ma 1, bez zmiany oryginalnych etykiet ani historycznych danych. Dodano testy kultur, SQL po ID/nazwach oraz UI i historii na bazach syntetycznych.
- [x] Stabilny tie-breaker źródło/ID; nie jest klinicznym rozstrzygnięciem konfliktu.
- [x] Fixture symetrii, konfliktów, źródeł, NULL i unknown.
- [x] Wspólna normalizacja wejścia i zapisanych kluczy, bez zmiany danych.
- [x] Audyt kolizji 65 nazw na kopii; aktywna baza nietknięta.
- [x] Niezależne testy myślników oraz rzeczywiste ścieżki ID/nazwy sprawdzone na kopii.
- [x] Wyjaśniono lokalne duplikaty na kopii: 1 689 grup po dwa ID, wspólne DDInter ID/nazwy, równe liczby referencji. Nowy resolver dopuszcza równoważne ID bez scalania. 65/65 nazw i 520 prób po nazwach zgodnych z ID; 160 235 grup para-upstream/źródło bez konfliktów severity. Hash kopii bez zmian. Szczegóły w `documentation/INTERACTION_LOOKUP.md`.
- [x] UI pokazuje typowany powód zatrzymania dopasowania: niejednoznaczna nazwa oraz sprzeczne/brakujące/nieprawidłowe ID DDInter. Nie dodaje takiej substancji automatycznie, nie wykonuje sprawdzenia ani zapisu historii dla nierozstrzygniętego wpisu i nie sugeruje bezpieczeństwa. Zgodne aliasy DDInter i jawne lokalne ID pozostają obsługiwane. Testy obejmują repozytorium, ViewModel, raport i widoczną kontrolkę WPF.
- [ ] Odtworzenie historycznego importu i naprawa rzeczywistych konfliktów danych wymagają osobnego zakresu oraz kontrolowanych wejść. Nowy komunikat UI nie scala rekordów ani nie zmienia upstream ID.

**Gotowe, gdy:** wynik nie zależy od kolejności INSERT ani kierunku pary; testy konfliktów wybierają jawnie określony wynik; 65 wskazanych nazw ma sprawdzoną ścieżkę dopasowania bez utraty ID i bez klinicznego komunikatu „bezpieczne”.

## P0.3 — pochodzenie, uprawnienia i dokumentacja portfolio

- [x] Root README PL/EN poprawiony i opublikowany; dokument implementacyjny wskazuje dokument główny.
- [x] Dodano jawne ograniczenia, rozróżnienie importu/weryfikacji oraz zakresu offline.
- [x] Audyt snapshotu i zewnętrzny manifest v1 z checksumą, migracjami, licznikami i etykietami źródeł; bez dopisywania danych do SQLite.
- [x] P0/P1 i dokumentacja P0.3 opublikowane; obecny baseline e6f59a4 obejmuje SECURITY.md, DISCLAIMER.md i przegląd pochodzenia/licencji. Bieżące poprawki uzgodnienia handoffu pozostają lokalne.
- [ ] Potwierdzić konkretne pliki wejściowe: źródło, upstream release/dump date, hash, importer i warunki redystrybucji.
- [ ] Uzupełnić brakujące metadane importu w nowym przepływie. `schema_migrations` nadal służy wyłącznie wersji schematu.
- [x] Przejrzano warunki DDInter, WHO ICD-11, polskiego tłumaczenia i EMA. Dla RPL potwierdzono publikację rejestru, ale nie warunki konkretnego zasobu. Rozdzielono potwierdzone warunki rodziny źródła od niepotwierdzonego pochodzenia lokalnego artefaktu; rejestr CSV zawiera hashe i liczniki. Szczegóły: `documentation/DATA_PROVENANCE.md`.
- [ ] Autor wybiera licencję **kodu**; dodać LICENSE, informację o zależnościach i odrębne notices danych.
- [x] Dodano root SECURITY.md i DISCLAIMER.md PL/EN: granice WPF/API/RAG, zasady danych pacjentów i raportowania, brak obietnic klinicznych/regulacyjnych. Skill define-security-policy wskazał wymóg jawnego opisu invariants i ograniczeń; nie dodano wykluczeń klas podatności.
- [ ] Autor wybiera prywatny kanał zgłoszeń; GitHub private vulnerability reporting było wyłączone w czasie odczytu. Nie publikować exploit details i nie deklarować nieistniejącego kanału/SLA.
- [ ] Wstawić 1–2 zanonimizowane screenshoty rzeczywistego UI, bez fikcyjnych odpowiedzi, danych pacjentów i prywatnych ścieżek.
- [x] Ujednolicono nazwę kodu/UI/solution do MedCompare. ClinicDaddy/CLINICDADDY_* i operacyjny katalog DrugCompare/ pozostają jawnie opisaną kompatybilnością istniejących danych, nie otwartym zadaniem rename.
- [ ] About GitHub: krótki opis prototypu/offline WPF, bez deklaracji uniwersalnego narzędzia dla lekarzy.

**Gotowe, gdy:** świeży odbiorca widzi zgodne z kodem możliwości i ograniczenia, a każdy dataset ma sprawdzalne pochodzenie albo jawny status nieustalony. Brak uprawnień jest bramką blokującą dystrybucję bazy.

## P1 — CI i powtarzalne testy

- [x] Windows runner + .NET 10, root `MedCompare.sln` po migracji, restore/build/test; `global.json` blokuje niejawne przejście do SDK 11.
- [x] Wszystkie `CLINICDADDY_*` flagi operacyjne wyłączone; bez Ollama, produkcyjnej bazy, modeli i sekretów.
- [x] Testy fixture/temp SQLite; test WPF nie uruchamia produkcyjnego App/startupu.
- [x] Wymagane SQL-e wersjonowane i sprawdzane w outputach WPF, testów i Snapshot.
- [x] TRX jako jedyny artifact, uprawnienie contents:read, pełne SHA akcji, brak importów/pakowania/publikacji.
- [x] Workflow opublikowany; pierwszy hosted run [52165098144](https://github.com/Faldekk/MedCompare/actions/runs/52165098144) dla `39bd1a1` zielony: 172 zaliczone, 12 operacyjnych pominiętych, build 0 błędów/ostrzeżeń.
- [x] Golden set kontraktów RAG: 17 niezależnie opisanych przypadków JSON (ID/statusy/cytaty/negacja/brak dowodów) i 2 scenariusze ViewModelu DDInter osobno. Wyłącznie syntetyczne źródła i atrapy. Nie jest to kliniczny benchmark ani dowód rozumienia znaczenia przez model. Szczegóły w `../tests/MedCompare.Tests/README.md`.
- [x] Testy live pozostają opt-in; wspólny skrypt CI czyści flagi i sprawdza TRX, że 12 testów operacyjnych nie wykonano. Nowych testów nie uzależniono od Ollama/snapshotu.

**Gotowe, gdy:** czysty checkout przechodzi powtarzalny Windows CI bez lokalnych danych autora. Zielony test cytatów nie jest określany jako walidacja kliniczna.

## P2 — DX, dystrybucja i stan bazy

- [x] Read-only preflight `Start-ClinicDaddy.ps1 -Mode Check`: opublikowany `2a040bf`, hosted CI zielony (198/12 i przypadki launchera); poprawka zgodności Windows PowerShell 5.1 (`Test-FullyQualifiedPath`) zatwierdzona w `3bda81b`, wszystkie przypadki `Test-Launcher.ps1` zielone na PS 5.1. Nie uruchamia usług ani nie tworzy plików; sprawdzenie nagłówka nie jest audytem integralności SQLite.

- [x] Jeden launcher offline-first z jawnym `-Prepare`, profil kopii, API read-only, kontrola readiness i hasha.
- [x] Istnieje skrypt publikacji portable z jawnym snapshotem; nie pisać drugiego konkurencyjnego skryptu.
- [x] Rozszerzono istniejący `Publish-Portable.ps1` (`9fec7ea`) o archiwum ZIP, `.sha256`, `release-manifest.json` (wersja/commit, hashe EXE, konfiguracji, SQL i bazy, jawny `sourceLicenseStatus: "unverified"`), kontrolę kompletności oraz blokadę plików prywatnych/sidecarów i zgodność PS 5.1/7. Testy składni i strażników (`Test-PublishPortable.ps1`) podpięto do `Test-CI.ps1`. **Nie wykonano faktycznego pakowania ani publikacji bazy.**
- [ ] Pakować bazę dopiero po weryfikacji praw; alternatywnie paczka bez danych z instrukcją legalnego pozyskania.
- [ ] Test clean Windows bez SDK. Dotychczasowy lokalny test self-contained i Windows Home bez Sandbox nie zaliczają tej bramki.
- [x] Database Status: opublikowany `c4b7c29`, hosted CI zielony (198/12). Ścieżki, 12 tabel, obserwowane źródła/importy i jawne ograniczenia manifestu/digestu. Test kopii bazy i indeksu: SHA-256 bez zmian, bez Ollama. [Zakres i ograniczenia](../development/DATABASE_STATUS.md). Nowy test ekranowy pozostaje osobnym krokiem.
- [ ] Jeśli importer ma wrócić: powtarzalne wejścia, manifest, raport błędów, idempotencja i lista trwałych pominięć. Nie przywracać wyłączonego importu EMA/DDInter bez osobnego zakresu.
- [x] Automatyczne testy rzeczywistych endpointów API na syntetycznej kopii przez transport w pamięci: 5 scenariuszy, walidacja query, readiness, brak tras zapisu/RAG i SHA-256 bez zmian. Wspólny runner offline, bez portów/Docker/Ollama.
- [ ] Aktualny build/test kontenera i Scout przed wydaniem; testy transportu w pamięci nie zastępują tej bramki. Nie prezentować historycznego skanu jako bieżącego wyniku.

**Gotowe, gdy:** użytkownik może uruchomić przygotowaną aplikację offline i wie, jakich danych/modeli brakuje, a paczka daje się odtworzyć z kontrolowanych wejść.

## P3 — kontrolowane porządki i rozwój

- [ ] Duże bloby Git: najpierw backup/bundle, lista dotkniętych refs i uzgodnienie z użytkownikami klonów.
- [ ] Dopiero po osobnej zgodzie rozważyć filter-repo/force push i instrukcję ponownego klonowania. Brak tej operacji nie blokuje naprawy logiki ani CI.
- [x] Techniczny rename zakończony lokalnie: assembly, namespace, XAML, skrypty i Docker entrypoint używają MedCompare; profil danych i zmienne CLINICDADDY_* zachowano bez migracji.
- [ ] Drug Explorer / RPL → Interaction Checker: [szczegółowa lista etapów i bramek](DRUG_EXPLORER_API_ROADMAP.md), od typowanego wyboru i tożsamości datasetu przez resolver składu do wspólnych przypadków użycia API. Sama lista nie oznacza wdrożonego przekazania między widokami.
- [ ] Dalsze wydzielanie API/workerów: trwałe zadania, retry, limity, anulowanie, jeden właściciel zapisu. Nie uruchamiać niezależnych pisarzy SQLite.
- [ ] Uwierzytelnianie i limity przed wystawieniem API poza localhost.

## Kolejność proponowanych PR-ów

### P3.1 — docelowy układ projektów i spójna nazwa MedCompare

Dopisane na podstawie handoffu o `DrugCompare.sln`, zaktualizowane 2026-12-28 po serii do e6f59a4. **Układ projektów wdrożony lokalnie:** sześć projektów w `src/`, `tests/`, `tools/`, ze źródłami fizycznie przypisanymi do właścicieli. Wszystkie pięć SQL-i należy do Sqlite. Nazwy projektów/assembly i namespace są ujednolicone do MedCompare; jedyny solution to MedCompare.sln. API/P2 jest już opublikowane; migracja układu jeszcze nie. Nie przenoszono ignorowanych baz, raportów, modeli ani backupów.

#### Porównanie z aktualnym stanem

- **Nieaktualne:** SQL-e nie są już blokadą. W Git jest pięć plików schematu/migracji, z wąskimi wyjątkami `.gitignore`; schema bootstrap i świeży klon zostały sprawdzone.
- **Baseline przed publikacją migracji:** e6f59a4 ma zielony hosted Windows CI (203/12). Migracja ma osobny zielony świeży klon Debug/Release (203/12); publikacja i hosted run nowego SHA są osobną kontrolą poniżej.
- **Naprawione:** usunięto logiczne wrappery Source/Backend z rozwiązania; GUID-y sześciu projektów i SolutionGuid zachowano.
- **Naprawione:** projekty znajdują się w src/tests/tools; C# jest fizycznie w projektach właścicielach, bez linkowania Core/Sqlite i dawnych wykluczeń WPF. Solution/assembly/namespace używają MedCompare.
- **Usunięte pozostałości:** martwe wykluczenia data2/** i root PolishDrugRegistryRepositoryTests.cs; działający test jest w tests/MedCompare.Tests i pozostał w regresji.
- **Zachować:** istniejące unikalne GUID-y projektów i SolutionGuid. Wygląd identyfikatora nie jest powodem jego regenerowania.

#### Docelowa struktura

```text
MedCompare.sln
src/
  MedCompare.App/
  MedCompare.Core/
  MedCompare.Sqlite/
  MedCompare.Host/
tools/
  MedCompare.Snapshot/
tests/
  MedCompare.Tests/
```

#### Etapy — małe, osobno weryfikowane commity

**Historyczny checkpoint — układ przed rename:** kandydat `e8e545503ec3dc309b1cf6f913bff534c7d1c372`, raport `reports/clean-clone-20261228-014057-f65e72eb/result.json`; Debug TRX w `debug-test-results/`. Świeży klon: Release i Debug po **203 zaliczone / 12 operacyjnych pominiętych / 0 błędów testów**, build Release 0 ostrzeżeń/błędów. Wersjonowane 5 SQL-i znajduje się w nowej lokalizacji i wymaganych outputach; nowy pusty schemat i jego integralność, API w pamięci, XAML/view-loading, preflight, strażnicy publikacji i sześć projektów/referencji przeszły. Naprawiono wykrytą przez świeży klon kolizję maski `*.sqlite` z katalogiem `MedCompare.Sqlite`. Nie wykonano testu kontenera, publish/ZIP, wywołań modelu ani operacji na aktywnej bazie. Kod migracji pozostaje lokalny; końcowe poprawki opisów/checkpointu nastąpiły po tym kandydacie. Dalszy rename został już wykonany i opisany w końcowym checkpoincie na początku dokumentu; ten raport zachowuje wynik etapu pośredniego. Nie usuwać starych ignorowanych bin/obj/danych przy zatwierdzaniu przenosin.

**Checkpoint lokalny — własność źródeł:** świeży klon kandydata `6fe0fe0c615b698790a7a90b4aaf6e56f88da264` przeszedł Test-CI/Release oraz Debug: po 203 zaliczone, 12 pominiętych, 0 błędów testów. Build Release: 0 ostrzeżeń/błędów; wszystkie 5 SQL-i w outputach, bootstrap pustej syntetycznej bazy i audyt integralności zaliczone. Raport: `reports/clean-clone-20261228-013016-99b2a19d/result.json`, Debug: `debug-test-results/`. Test własności źródeł i strażnicy launchera/publikacji zielone w PS 7. Porównanie 101 przeniesionych plików z HEAD potwierdziło niezmienioną treść kodu poza kodowaniem/końcami linii. Nie testowano kontenera Docker ani pakowania; aktywna baza i Ollama nietknięte. Kandydat to lokalny obiekt weryfikacyjny, nie commit na main ani nowy hosted CI. Użytkownik polecił kontynuację po lokalnym baseline; commit/push i hosted CI pozostają do wykonania przed kolejnym etapem.

1. [x] Zweryfikowano baseline e6f59a4 i czysty klon kandydata migracji na Windows: Debug/Release po 203/12, XAML/view-loading, API w pamięci, SQL/bootstrap i preflight. Wyniki lokalne nie zastępują runu GitHub Actions dla publikowanego SHA.
2. [x] Spisać mapę starych → nowych ścieżek, zależności i właścicieli plików ([documentation/MIGRATION_MAP_P31.md](MIGRATION_MAP_P31.md), commit `2e3cbd8`). SQL-e przypisać do `MedCompare.Sqlite` z jednym źródłem prawdy i zachowanym `database/...` w outputach; zapisano GUID-y, `InternalsVisibleTo`, nieaktualne wykluczenia `.csproj` oraz wszystkie ścieżki skryptów/CI/Docker/dokumentacji.
3. [x] Lokalnie przenieść wybrane pliki projektów do `src/`, `tools/`, `tests/`; poprawić root solution i ProjectReference. Przeniesiono 214 jawnie wybranych plików, bez rekurencyjnego przenoszenia lokalnych danych/bin/obj. Zachowano sześć projektów, konfiguracje i GUID-y; usunięto wrappery Source/Backend. Nie zmieniano indeksu użytkownika; Git wykrywa przenosiny w kandydacie świeżego klonu.
4. [x] Lokalnie przypisać fizycznie źródła do Core/Sqlite zamiast zewnętrznych Compile Include. Modele/kontrakty i czyste usługi są w Core, adaptery i SQL w Sqlite, UI i usługi Windows w App; bez nowych zależności/cykli. Zniknęły ręczne wykluczenia WPF (Tests/Backend/reports są już poza projektem). SQL zachowuje `database/...` w outputach.
   - [x] Lokalny krok pośredni: fizyczna własność 101 plików C# w istniejących Core/Sqlite, bez zmian namespace/assembly; usunięte zewnętrzne Compile Include i odpowiadające wykluczenia WPF oraz martwe data2/root-test. Strażnik `Test-SourceOwnership.ps1` dołączony do Test-CI. Ten krok pośredni został następnie zastąpiony ukończonym układem i własnością SQL z punktów 3–4.
5. [x] Lokalnie zmieniono assembly/namespace na MedCompare.*, x:Class/XML namespaces, zasób motywu testów, friend assemblies i odwołania testów. Jedyny solution to MedCompare.sln, klient to MedCompare.App.exe, a Docker uruchamia MedCompare.Host.dll. Strażnik sprawdza zgodność nazw assembly z sześcioma projektami oraz brak drugiego rozwiązania.
6. [x] Zachowano profil `%LocalAppData%/ClinicDaddy`, CLINICDADDY_*, preferencje i operacyjne entrypointy launchera. Nie zmieniano klucza korpusu, identyfikatorów ani migracji danych i nie przenoszono żadnej bazy/configu. Testy ścieżek/preflight używają fixture; działanie na aktywnych danych pozostaje poza zakresem.
7. [x] Lokalnie: Poprawić ścieżki w launcherze/Check, Test-CI/Test-Offline/Test-CleanClone, Publish-Portable, workflow GitHub Actions, Dockerfile COPY/context, Compose, `.dockerignore`/`.gitignore`, konfiguracji przykładowej i dokumentacji PL/EN. Szczególnie usunąć założenie testów CI, że App jest jednym katalogiem pod rootem.
   - [x] Etap układu: ProjectReference, zasób App.xaml w testach, launcher Prepare, Publish-Portable, Test-CI, Test-CleanClone, kontrola sześciu projektów i referencji, Docker COPY/Compose context oraz root `.dockerignore` z allowlistą backendu. Poprawiono kolizję Windows `.gitignore`: `*.sqlite` ignorowało katalog `MedCompare.Sqlite`, więc dodano wąski wyjątek katalogu i pięciu SQL-i. README PL/EN i instrukcje uruchomienia zaktualizowane. Workflow nadal wywołuje istniejący `DrugCompare/scripts/Test-CI.ps1` i zbiera te same TRX — zmiana jego ścieżek nie była potrzebna. Finalny rename z punktu 5 i nazwy wynikowe zostały już zaktualizowane; nie jest to otwarte zadanie.
8. [x] Lokalnie: Po każdym etapie build/test offline. Na końcu świeży klon bez ignorowanych plików: Debug/Release, testy, kopiowanie SQL, bootstrap pustej bazy, WPF resources/layout, API i preflight. Osobno kontrola, że stare nazwy pozostały tylko w udokumentowanej kompatybilności/historii.

**Gotowe dla refaktoryzacji kodu:** jeden `MedCompare.sln`, sześć projektów w docelowych miejscach, brak linkowanych źródeł poza projektami i zbędnych wykluczeń WPF, zielony świeży klon/CI, zachowane granice Core/Sqlite/App/Host i dotychczasowe dane użytkownika nietknięte.

**Osobna bramka dystrybucji:** po aktualizacji ścieżek `Publish-Portable.ps1` musi przejść dozwolone kontrole statyczne/preflight; faktyczne publish/ZIP i test czystego Windows dopiero po osobnej zgodzie na pakowanie i wyjaśnieniu praw do seed danych. Nie oznaczać publikacji jako przetestowanej na podstawie samego builda. Wymóg handoffu „Publish-Portable works” pozostaje otwarty do tej weryfikacji.

English: the six-project src/tools/tests layout, SQL ownership and MedCompare assembly/namespace/solution rename are implemented locally. Project GUIDs, data-profile compatibility and offline safety remain intact. Normal SDK resolution is fixed without switching to .NET 11 or editing system settings. Publication/hosted CI, portable execution and Docker container testing are separate gates.

### Główna kolejność etapów

1. **P0.1:** wersjonowane SQL + pełny bazowy DDL + testy świeżego środowiska.
2. **P0.2:** deterministyczny wybór interakcji + zgodność normalizacji + regresja kopii.
3. **P0.3:** zatwierdzenie dokumentacji/manifestu, decyzje licencyjne i screenshoty.
4. **P1:** Windows CI oparte na czystym checkout.
5. **P2:** stan danych i powtarzalna publikacja, dopiero po zgodzie na pakowanie.
6. **P3:** historia Git i branding jako osobne, kontrolowane operacje.

## English summary

Global catalog work: [ChEBI workflow](../guides/RPL_CHEBI_MAPPING.md) processed all 22,785 products and added 355 names / 691 aliases on a new copy (83 → 4,709 fully resolved). [URPL/FDA follow-up](../guides/RPL_URPL_UNII_MAPPING.md) classified all 4,034 outstanding names and added 104 names / 198 aliases to another new snapshot: **6,983 fully resolved**, 1,734 partial, 14,057 unresolved and 11 without composition; 3,930 ingredient names remain. Source metadata, exact identity safeguards, integrity/FK and unchanged backup hash are recorded. Synthetic tests cover stale classification, changed input, ambiguity, qualified forms and transactional rollback. No active-profile replacement, OCR, Ollama, reindexing or packaging. Further coverage must not weaken salt/ambiguity rules.

Latest follow-up: [PubChem/FDA](../guides/RPL_PUBCHEM_MAPPING.md) adds 183 names / 353 aliases on another new copy, with exact synonyms, global complete-name uniqueness, FDA CID and full InChIKey agreement. Current coverage: **8695 full / 1707 partial / 12372 unresolved / 11 missing composition**; **3747 ingredient names remain**. Source backup unchanged, integrity/FK and no coverage regressions verified. Offline regression: 313 passed / 14 operational skipped; Python 5/5. No active profile, Ollama, OCR, vector rebuild or packaging. Contributor-specific rights still gate combined-database distribution.

Local-only chemical-form evidence: [GSRS salt/hydrate batch](../guides/RPL_CHEMICAL_FORMS.md), 40 records downloaded without network errors; 37 distinct forms staged on a new copy, including 22 names / 43 local-ID parent links for review. Three non-current/non-chemical records excluded. No new identity aliases or transfer approvals: coverage remains 8695 full / 3747 outstanding names. Production schema/resolver unchanged. Local regression 317 passed / 14 operational skipped; Python 5/5. No commit, push or hosted CI per user instruction. Runtime support requires a separate explicit form-aware mapping design, not salt-to-parent synonym substitution.

Latest local UI/resolver follow-up: the 22 form relationships now have a separate confirmation-required path, not aliases. Preview displays original form, parent, formula, UNIIs and GSRS source. Checkbox acknowledgement + explicit confirmation + fresh evidence fingerprint are mandatory; missing components/conflicts/changed evidence block transfer. Checker retains form provenance. Copy audit: 8695 ordinary-resolved products, 1339 confirmation-required, 1620 partial, 11120 unresolved, 11 missing composition; 22 conditional names and 3725 unmatched names. Acceptance: all 22 names plus Bisocard, Metformax 500 and Foradil ViewModel handoffs passed without changing snapshot SHA-256. WPF layout tested at 620×480 and 900×600. Local regression 321 passed / 15 operational skipped. No active DB, model/OCR, packaging, commit, push or hosted CI.

RPL UI milestone: composition preview, explicit confirmation with catalog recheck, cancellation/stale-result protection and navigation to Checker implemented. Product origins stay in the current case; repeated product additions are rejected and shared local IDs are not duplicated. Synthetic tests plus four real snapshot product/strength cases passed without changing snapshot SHA-256. No active database, model call, automatic interaction/history write or packaging. Manual visual acceptance and broader Explorer/API remain separate tasks.

Repository cleanup: scripts now belong to root `scripts/`, Docker assets to `deploy/docker/`, product documentation to `docs/architecture`, `docs/guides`, `docs/data`, `docs/development`; agent plans/checkpoints are separated under `docs/plans` and `docs/checkpoints`. The retired `DrugCompare/` directory was removed, local files preserved under ignored `.local/`, SDK moved to `.dotnet/`. CI checks the layout, script syntax and current-documentation links. No active-profile access or packaging.

Resolver milestone: Core selection contract and read-only RPL composition resolver completed; 282 offline tests passed, 12 operational tests skipped. Three products verified on an existing snapshot with unchanged SHA-256. Explicit Latin-name aliases are still missing in that snapshot; UI handoff/API wiring remain next. See `documentation/DRUG_EXPLORER_API_ROADMAP.md`. No active database, Ollama or packaging used.

Published baseline e6f59a4 passes Windows CI: 203 tests passed, 12 live tests skipped, zero build warnings/errors. SQL tracking/bootstrap, deterministic severity selection and separator-normalized substance lookup are implemented. The historical snapshot has unique local-ID interaction pairs but duplicated upstream substance identities; their non-destructive resolution is documented, not a new audit of active data.

API tests, read-only preflight, publish-script safeguards and the P3.1 migration map are published. Locally, projects and their 214 selected files now live in src/tools/tests, with one SQL owner and no external C# links. Fresh-clone offline verification passes 203 tests with 12 skipped; the MedCompare assembly/namespace/solution rename is complete locally. Publish guards are not proof that a package was built. Specific dataset lineage/rights, the author's code licence and a private reporting channel remain unresolved. An isolated SDK 10.0.405 is locally available despite the system-wide SDK list. No user data migration, packaging, history rewrite or force push was performed.
