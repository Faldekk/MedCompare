# Plan poprawy MedCompare / Improvement plan

Stan weryfikacji: 2026-12-27. Punkt odniesienia handoffu: commit `41247ee`. Poniższe rozróżnia zatwierdzony kod, bieżące zmiany lokalne i wyniki uruchomienia na konkretnej kopii. Nie jest potwierdzeniem, że zmiany lokalne zostały już wypchnięte na GitHub.

Ostatnia lokalna regresja po rozszerzeniu Database Status: **198 zaliczonych, 12 operacyjnych pominiętych, 0 błędów**; build 6 projektów bez ostrzeżeń. Zmiany P2 pozostają lokalne. Opublikowany `661fa5e` (golden set) przeszedł hosted CI: 191/12. Test nowego statusu na kopii bazy i indeksie profilu testowego: hashe obu plików bez zmian, bez Ollama. [Szczegóły](documentation/DATABASE_STATUS.md).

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
| SQL nie jest wersjonowany | Naprawione lokalnie: wąskie wyjątki `.gitignore`, pięć SQL-i sprawdzonych w świeżym klonie kandydata. |
| Schemat pozwala odtworzyć wszystkie tabele | Tak dla nowej pustej bazy: migracja `000_core_schema` uzupełnia tabele podstawowe; brak seed danych pozostaje jawny. |
| `LIMIT 1` po ID jest niedeterministyczny | **Potwierdzone w kodzie.** Brak `ORDER BY`; ścieżka po nazwach ma ranking severity, ale także wymaga stabilnego tie-breakera i spójnej obsługi zapisu severity. |
| Duplikaty w rzeczywistych danych | **Nie znaleziono w audytowanej kopii.** 627 553 rekordy = 627 553 nieukierunkowane pary; wszystkie a&lt;b; duplikatów, konfliktów, par własnych, NULL i brakujących substancji: 0. |
| Symetria zapytań | Zapis kanoniczny nie wymaga osobnych rekordów B–A. Próba 100 par przez rzeczywiste repozytorium: 0 różnic między A–B i B–A. |
| Normalizacja myślników | **Potwierdzony problem P0.** 65/3 628 zapisanych `normalized_name` nie odpowiada transformacji fallbacku; wszystkie 65 zawierają myślnik zamieniany na spację. Nie oznacza to awarii ścieżki po ID. |
| README root jest nieaktualny / pusty `select` | Poprawione **lokalnie**: root README PL/EN opisuje .NET 10, SQLite, RAG i Docker; pusty plik usunięto. Pozostaje commit i weryfikacja opublikowanej gałęzi. |
| Dwa rozwiązania / brak summary | Już rozwiązane w `41247ee`: jeden główny `DrugCompare.sln`, 6 projektów, krótkie summary [1]/[2], źródła poniżej i DDInter osobno. |
| Wersjonowanie bazy nie istnieje | Częściowo błędne: istnieje `schema_migrations`. Brakowało kompletnego manifestu pochodzenia datasetów; narzędzie i manifest odczytowy dodano lokalnie. |
| Należy deduplikować PostgreSQL/SQLite | **Nieaktualne.** SQLite jest runtime aplikacji; nie znaleziono obecnych repozytoriów PostgreSQL. |
| Licencja DDInter znana wyłącznie z third party | Sprawdzono pierwotne [warunki DDInter 2.0](https://ddinter2.scbdd.com/terms/): CC BY-NC-SA 4.0. Pochodzenie konkretnego eksportu i pozostałe licencje nadal wymagają weryfikacji. |
| Duże pliki historyczne | Potwierdzono 3 bloby: EXE 71 960 313 B i dwa ZIP-y 97 680 055 B / 87 509 787 B. Lokalne loose objects to ok. 244 MiB, nie potwierdzono wartości 153 MB z handoffu. Historia nie została zmieniona. |
| CI / licencja kodu | Dodano lokalnie Windows/.NET 10 workflow i wspólny skrypt CI; świeży klon przechodzi 172 testy, 12 live pominiętych. Pierwszy run hostowany czeka na publikację. Wybór licencji kodu nadal należy do autora. |

Dowód danych: [manifest audytowanej kopii](documentation/datasets/audited-snapshot.manifest.json), [format i powtórzenie audytu](documentation/datasets/README.md). Hash przed/po: `8C94DD68B3E7B2B95D2C542FDE4A3D2E2D6CBF5C9230F60B9C33EED3D1D31A73`. To wynik tej kopii, nie gwarancja dotycząca przyszłych importów ani aktywnej bazy użytkownika.

## P0.1 — odtwarzalny schemat i świeży clone

- [x] Przejrzeć lokalne SQL-e pod kątem danych, dumpów i sekretów; zawierają DDL i triggery FTS.
- [x] Dodać wąskie wyjątki od `*.sql`, bez odblokowywania eksportów.
- [x] Dodać definicje ChPL/RAG i migracje 002–004.
- [x] Uzupełnić bazowy DDL: PK, FK, indeksy i reguły NULL, bez danych klinicznych.
- [x] Jawny bootstrap nowej bazy; zwykły desktop nadal wymaga datasetu.
- [x] Testy inicjalizacji, ponownego startu, aktualizacji i rollbacku migracji; świeży klon przechodzi build oraz regresję.

**Gotowe, gdy:** checkout/clone bez lokalnych plików ignorowanych buduje wszystkie 6 projektów i przechodzi testy; jawna baza tymczasowa otrzymuje cały wymagany schemat; migracje są idempotentne. Desktop bez seed datasetu pokazuje czytelny błąd, nie pozornie działającą pustą aplikację.

## P0.2 — deterministyczne interakcje i zgodność nazw

Kod i audyt P0.2 domknięte lokalnie: wspólny ranking, tie-breaker źródło/ID, symetria i nieinwazyjna normalizacja. Początkowa blokada 64 par została wyjaśniona: duplikaty mają zgodne tożsamości DDInter. Resolver dopuszcza teraz te równoważne lokalne ID bez scalania i nadal odrzuca rzeczywiste niejednoznaczności. Sprawdzono 65/65 nazw na niezmienionej kopii (SHA-256 zgodny przed/po, integrity_check=ok): 520/520 prób po nazwach zgodnych z ID i 65 symetrycznych par po ID. Regresja: **170 zaliczonych, 12 pominiętych, 0 błędów**. [Reguły, ograniczenia i raport audytu](documentation/INTERACTION_LOOKUP.md).

- [x] Wspólny ranking severity dla ID, nazw i sortowania, z case/whitespace i nieznanymi wartościami.
- [x] Stabilny tie-breaker źródło/ID; nie jest klinicznym rozstrzygnięciem konfliktu.
- [x] Fixture symetrii, konfliktów, źródeł, NULL i unknown.
- [x] Wspólna normalizacja wejścia i zapisanych kluczy, bez zmiany danych.
- [x] Audyt kolizji 65 nazw na kopii; aktywna baza nietknięta.
- [x] Niezależne testy myślników oraz rzeczywiste ścieżki ID/nazwy sprawdzone na kopii.
- [x] Wyjaśniono lokalne duplikaty na kopii: 1 689 grup po dwa ID, wspólne DDInter ID/nazwy, równe liczby referencji. Nowy resolver dopuszcza równoważne ID bez scalania. 65/65 nazw i 520 prób po nazwach zgodnych z ID; 160 235 grup para-upstream/źródło bez konfliktów severity. Hash kopii bez zmian. Szczegóły w `documentation/INTERACTION_LOOKUP.md`.
- [ ] Pozostaje osobny UX dla rzeczywiście sprzecznych/brakujących upstream ID i odtworzenie historycznego importu; nie jest to powód blokowania rozpoznanych równoważnych rekordów DDInter.

**Gotowe, gdy:** wynik nie zależy od kolejności INSERT ani kierunku pary; testy konfliktów wybierają jawnie określony wynik; 65 wskazanych nazw ma sprawdzoną ścieżkę dopasowania bez utraty ID i bez klinicznego komunikatu „bezpieczne”.

## P0.3 — pochodzenie, uprawnienia i dokumentacja portfolio

- [x] Root README poprawiony lokalnie; dokument implementacyjny wskazuje dokument główny.
- [x] Dodano jawne ograniczenia, rozróżnienie importu/weryfikacji oraz zakresu offline.
- [x] Audyt snapshotu i zewnętrzny manifest v1 z checksumą, migracjami, licznikami i etykietami źródeł; bez dopisywania danych do SQLite.
- [x] Zmiany P0/P1 zatwierdzone i wypchnięte jako `39bd1a1`; hosted Windows CI zielony (172/12). Bieżące uzupełnienia P0.3 są lokalne do osobnej publikacji.
- [ ] Potwierdzić konkretne pliki wejściowe: źródło, upstream release/dump date, hash, importer i warunki redystrybucji.
- [ ] Uzupełnić brakujące metadane importu w nowym przepływie. `schema_migrations` nadal służy wyłącznie wersji schematu.
- [x] Przejrzano warunki DDInter, WHO ICD-11, polskiego tłumaczenia i EMA. Dla RPL potwierdzono publikację rejestru, ale nie warunki konkretnego zasobu. Rozdzielono potwierdzone warunki rodziny źródła od niepotwierdzonego pochodzenia lokalnego artefaktu; rejestr CSV zawiera hashe i liczniki. Szczegóły: `documentation/DATA_PROVENANCE.md`.
- [ ] Autor wybiera licencję **kodu**; dodać LICENSE, informację o zależnościach i odrębne notices danych.
- [x] Dodano root SECURITY.md i DISCLAIMER.md PL/EN: granice WPF/API/RAG, zasady danych pacjentów i raportowania, brak obietnic klinicznych/regulacyjnych. Skill define-security-policy wskazał wymóg jawnego opisu invariants i ograniczeń; nie dodano wykluczeń klas podatności.
- [ ] Autor wybiera prywatny kanał zgłoszeń; GitHub private vulnerability reporting było wyłączone w czasie odczytu. Nie publikować exploit details i nie deklarować nieistniejącego kanału/SLA.
- [ ] Wstawić 1–2 zanonimizowane screenshoty rzeczywistego UI, bez fikcyjnych odpowiedzi, danych pacjentów i prywatnych ścieżek.
- [ ] Uzgodnić branding. Do czasu technicznego rename'u dokumentować różnicę MedCompare / ClinicDaddy / DrugCompare; nie robić masowej zmiany namespace'ów w PR ze schematem.
- [ ] About GitHub: krótki opis prototypu/offline WPF, bez deklaracji uniwersalnego narzędzia dla lekarzy.

**Gotowe, gdy:** świeży odbiorca widzi zgodne z kodem możliwości i ograniczenia, a każdy dataset ma sprawdzalne pochodzenie albo jawny status nieustalony. Brak uprawnień jest bramką blokującą dystrybucję bazy.

## P1 — CI i powtarzalne testy

- [x] Windows runner + .NET 10, root `DrugCompare.sln`, restore/build/test; `global.json` blokuje niejawne przejście do SDK 11.
- [x] Wszystkie `CLINICDADDY_*` flagi operacyjne wyłączone; bez Ollama, produkcyjnej bazy, modeli i sekretów.
- [x] Testy fixture/temp SQLite; test WPF nie uruchamia produkcyjnego App/startupu.
- [x] Wymagane SQL-e wersjonowane i sprawdzane w outputach WPF, testów i Snapshot.
- [x] TRX jako jedyny artifact, uprawnienie contents:read, pełne SHA akcji, brak importów/pakowania/publikacji.
- [x] Workflow opublikowany; pierwszy hosted run [52165098144](https://github.com/Faldekk/MedCompare/actions/runs/52165098144) dla `39bd1a1` zielony: 172 zaliczone, 12 operacyjnych pominiętych, build 0 błędów/ostrzeżeń.
- [x] Golden set kontraktów RAG: 17 niezależnie opisanych przypadków JSON (ID/statusy/cytaty/negacja/brak dowodów) i 2 scenariusze ViewModelu DDInter osobno. Wyłącznie syntetyczne źródła i atrapy. Nie jest to kliniczny benchmark ani dowód rozumienia znaczenia przez model. Szczegóły w `DrugCompare.Tests/README.md`.
- [x] Testy live pozostają opt-in; wspólny skrypt CI czyści flagi i sprawdza TRX, że 12 testów operacyjnych nie wykonano. Nowych testów nie uzależniono od Ollama/snapshotu.

**Gotowe, gdy:** czysty checkout przechodzi powtarzalny Windows CI bez lokalnych danych autora. Zielony test cytatów nie jest określany jako walidacja kliniczna.

## P2 — DX, dystrybucja i stan bazy

- [x] Lokalny read-only preflight `Start-ClinicDaddy.ps1 -Mode Check`: pliki/config/runtime/nagłówek kopii, rozróżnienie ostrzeżeń i błędów; bez uruchamiania WPF/Docker/Ollama, tworzenia plików i pobierania. Testy launchera dodane do wspólnego CI. Na wcześniejszej kopii testowej: Ready=true z ostrzeżeniem o braku cache; nie jest to dowód integralności bazy ani test modelu. Zmiany lokalne, bez nowego hosted runu.

- [x] Jeden launcher offline-first z jawnym `-Prepare`, profil kopii, API read-only, kontrola readiness i hasha.
- [x] Istnieje skrypt publikacji portable z jawnym snapshotem; nie pisać drugiego konkurencyjnego skryptu.
- [ ] Rozszerzyć istniejący publish o ZIP, SHA-256, manifest wersji aplikacji/danych i kontrolę kompletności. Bez prywatnych ustawień.
- [ ] Pakować bazę dopiero po weryfikacji praw; alternatywnie paczka bez danych z instrukcją legalnego pozyskania.
- [ ] Test clean Windows bez SDK. Dotychczasowy lokalny test self-contained i Windows Home bez Sandbox nie zaliczają tej bramki.
- [x] Database Status: rzeczywista ścieżka/katalog danych, liczniki 12 tabel, zaobserwowane źródła/wersje/importy i jawny brak zweryfikowanego manifestu; diagnostyka indeksu bez Ollama, z partycjami/hashami i bez deklaracji zgodności z aktualnym digestem. Test kopii i indeksu: SHA-256 bez zmian; 198/12 offline. [Zakres i ograniczenia](documentation/DATABASE_STATUS.md). Zmiany lokalne, bez nowego testu ekranowego/hosted CI.
- [ ] Jeśli importer ma wrócić: powtarzalne wejścia, manifest, raport błędów, idempotencja i lista trwałych pominięć. Nie przywracać wyłączonego importu EMA/DDInter bez osobnego zakresu.
- [ ] Aktualny build/test API/Scout przed wydaniem; nie prezentować historycznego skanu jako bieżącego wyniku.

**Gotowe, gdy:** użytkownik może uruchomić przygotowaną aplikację offline i wie, jakich danych/modeli brakuje, a paczka daje się odtworzyć z kontrolowanych wejść.

## P3 — kontrolowane porządki i rozwój

- [ ] Duże bloby Git: najpierw backup/bundle, lista dotkniętych refs i uzgodnienie z użytkownikami klonów.
- [ ] Dopiero po osobnej zgodzie rozważyć filter-repo/force push i instrukcję ponownego klonowania. Brak tej operacji nie blokuje naprawy logiki ani CI.
- [ ] Techniczny rename w oddzielnym etapie: assembly, namespace, XAML, skrypty, Docker i kompatybilność istniejącego katalogu danych. Nie przenosić automatycznie aktywnej bazy.
- [ ] Nowy Drug Explorer / RPL → Interaction Checker po P0/P1, z testami niejednoznacznych składów.
- [ ] Dalsze wydzielanie API/workerów: trwałe zadania, retry, limity, anulowanie, jeden właściciel zapisu. Nie uruchamiać niezależnych pisarzy SQLite.
- [ ] Uwierzytelnianie i limity przed wystawieniem API poza localhost.

## Kolejność proponowanych PR-ów

1. **P0.1:** wersjonowane SQL + pełny bazowy DDL + testy świeżego środowiska.
2. **P0.2:** deterministyczny wybór interakcji + zgodność normalizacji + regresja kopii.
3. **P0.3:** zatwierdzenie dokumentacji/manifestu, decyzje licencyjne i screenshoty.
4. **P1:** Windows CI oparte na czystym checkout.
5. **P2:** stan danych i powtarzalna publikacja, dopiero po zgodzie na pakowanie.
6. **P3:** historia Git i branding jako osobne, kontrolowane operacje.

## English summary

The handoff correctly identifies missing tracked SQL and nondeterministic ID lookup. The snapshot audit found 627,553 canonical, unique pairs with no duplicate/conflicting/self/orphan rows and no direction mismatch in a 100-pair repository sample. However, 65 stored substance keys conflict with the current hyphen-to-space input normalization. Treat schema reproducibility and name/selection semantics as P0.

Root README cleanup and a read-only external dataset manifest are local changes, not yet proof of an updated published branch. Published DDInter 2.0 terms specify CC BY-NC-SA 4.0; specific dump provenance, other data licences and the author's code licence are separate decisions. Windows CI follows schema repair. Packaging, history rewrite, force push, technical renaming and new product features are not authorized merely by this plan.
