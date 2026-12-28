# Plan poprawy MedCompare / Improvement plan

Stan weryfikacji: 2026-12-28. Punkt odniesienia handoffu: commit `41247ee`. Poniższe rozróżnia zatwierdzony kod, bieżące zmiany lokalne i wyniki uruchomienia na konkretnej kopii. Nie jest potwierdzeniem, że zmiany lokalne zostały już wypchnięte na GitHub.

Nowe testy API offline zostały zatwierdzone jako `718a95d`; seria do `e4e716b` (wraz z poprawką PS 5.1 w `Start-ClinicDaddy.ps1`, `Publish-Portable.ps1` i mapą P3.1) przeszła hostowane Windows CI [52192937578](https://github.com/Faldekk/MedCompare/actions/runs/52192937578): build **0 błędów/ostrzeżeń**, **203 zaliczone, 0 błędów, 12 operacyjnych pominiętych**, `Test-Launcher.ps1` i `Test-PublishPortable.ps1` zielone ([Testy backendu](Backend/README.md)). Poprawka zgodności PowerShell 5.1 w `Start-ClinicDaddy.ps1` i CWD w `Test-CI.ps1`: `3bda81b`. Rozszerzenie `Publish-Portable.ps1` (ZIP, SHA-256, manifest, kontrole kompletności + test strażników bez pakowania): `9fec7ea`. Mapa migracji P3.1 (tylko odczyt): `2e3cbd8` (`documentation/MIGRATION_MAP_P31.md`).

> **Uwaga środowiskowa (2026-12-28):** lokalnie `dotnet --list-sdks` zwraca wyłącznie `8.0.418` i `11.0.101` (katalogi `10.0.202` / `10.0.301` zawierają tylko pozostałości `Roslyn`), a `global.json` celowo blokuje przejście do SDK 11. Silnik Docker Desktop nie był uruchomiony (`dockerDesktopLinuxEngine`). Z tego powodu nie modyfikowano źródeł C#/XAML bez lokalnego builda .NET 10; weryfikacja zmian skryptów odbyła się na Windows PowerShell 5.1.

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

- [x] Read-only preflight `Start-ClinicDaddy.ps1 -Mode Check`: opublikowany `2a040bf`, hosted CI zielony (198/12 i przypadki launchera); poprawka zgodności Windows PowerShell 5.1 (`Test-FullyQualifiedPath`) zatwierdzona w `3bda81b`, wszystkie przypadki `Test-Launcher.ps1` zielone na PS 5.1. Nie uruchamia usług ani nie tworzy plików; sprawdzenie nagłówka nie jest audytem integralności SQLite.

- [x] Jeden launcher offline-first z jawnym `-Prepare`, profil kopii, API read-only, kontrola readiness i hasha.
- [x] Istnieje skrypt publikacji portable z jawnym snapshotem; nie pisać drugiego konkurencyjnego skryptu.
- [x] Rozszerzono istniejący `Publish-Portable.ps1` (`9fec7ea`) o archiwum ZIP, `.sha256`, `release-manifest.json` (wersja/commit, hashe EXE, konfiguracji, SQL i bazy, jawny `sourceLicenseStatus: "unverified"`), kontrolę kompletności oraz blokadę plików prywatnych/sidecarów i zgodność PS 5.1/7. Testy składni i strażników (`Test-PublishPortable.ps1`) podpięto do `Test-CI.ps1`. **Nie wykonano faktycznego pakowania ani publikacji bazy.**
- [ ] Pakować bazę dopiero po weryfikacji praw; alternatywnie paczka bez danych z instrukcją legalnego pozyskania.
- [ ] Test clean Windows bez SDK. Dotychczasowy lokalny test self-contained i Windows Home bez Sandbox nie zaliczają tej bramki.
- [x] Database Status: opublikowany `c4b7c29`, hosted CI zielony (198/12). Ścieżki, 12 tabel, obserwowane źródła/importy i jawne ograniczenia manifestu/digestu. Test kopii bazy i indeksu: SHA-256 bez zmian, bez Ollama. [Zakres i ograniczenia](documentation/DATABASE_STATUS.md). Nowy test ekranowy pozostaje osobnym krokiem.
- [ ] Jeśli importer ma wrócić: powtarzalne wejścia, manifest, raport błędów, idempotencja i lista trwałych pominięć. Nie przywracać wyłączonego importu EMA/DDInter bez osobnego zakresu.
- [x] Automatyczne testy rzeczywistych endpointów API na syntetycznej kopii przez transport w pamięci: 5 scenariuszy, walidacja query, readiness, brak tras zapisu/RAG i SHA-256 bez zmian. Wspólny runner offline, bez portów/Docker/Ollama.
- [ ] Aktualny build/test kontenera i Scout przed wydaniem; testy transportu w pamięci nie zastępują tej bramki. Nie prezentować historycznego skanu jako bieżącego wyniku.

**Gotowe, gdy:** użytkownik może uruchomić przygotowaną aplikację offline i wie, jakich danych/modeli brakuje, a paczka daje się odtworzyć z kontrolowanych wejść.

## P3 — kontrolowane porządki i rozwój

- [ ] Duże bloby Git: najpierw backup/bundle, lista dotkniętych refs i uzgodnienie z użytkownikami klonów.
- [ ] Dopiero po osobnej zgodzie rozważyć filter-repo/force push i instrukcję ponownego klonowania. Brak tej operacji nie blokuje naprawy logiki ani CI.
- [ ] Techniczny rename w oddzielnym etapie: assembly, namespace, XAML, skrypty, Docker i kompatybilność istniejącego katalogu danych. Nie przenosić automatycznie aktywnej bazy.
- [ ] Nowy Drug Explorer / RPL → Interaction Checker po P0/P1, z testami niejednoznacznych składów.
- [ ] Dalsze wydzielanie API/workerów: trwałe zadania, retry, limity, anulowanie, jeden właściciel zapisu. Nie uruchamiać niezależnych pisarzy SQLite.
- [ ] Uwierzytelnianie i limity przed wystawieniem API poza localhost.

## Kolejność proponowanych PR-ów

### P3.1 — docelowy układ projektów i spójna nazwa MedCompare

Dopisane na podstawie handoffu o `DrugCompare.sln`, zweryfikowane odczytowo 2026-12-28. **To plan, nie rozpoczęta migracja.** Nie mieszać go z lokalnymi testami API/P2 ani przenosić ignorowanych baz, raportów, modeli i backupów razem z katalogiem aplikacji.

#### Porównanie z aktualnym stanem

- **Nieaktualne:** SQL-e nie są już blokadą. W Git jest pięć plików schematu/migracji, z wąskimi wyjątkami `.gitignore`; schema bootstrap i świeży klon zostały sprawdzone.
- **Baseline istnieje, lecz trzeba go odnowić przed migracją:** opublikowany `2a040bf` przeszedł Windows CI (198 zaliczonych, 12 operacyjnych pominiętych). Bieżący lokalny kandydat z testami API przeszedł świeży klon (203/12, 0 błędów/ostrzeżeń). Najpierw zatwierdzić zakres P2 i uzyskać zielony CI; nie przedstawiać lokalnego kandydata jako opublikowanego baseline.
- **Potwierdzone:** solution folder `Source` zawiera App/Tests i folder `Backend`; nie zmienia fizycznych ścieżek. Usunięcie go to porządek w widoku IDE, nie naprawa błędu składni/kompilacji.
- **Potwierdzone:** mieszane nazwy DrugCompare/ClinicDaddy/MedCompare oraz zagnieżdżenie Tests/Backend wewnątrz katalogu WPF. Core/Sqlite linkują źródła z Application/Features/Infrastructure; WPF wyklucza je ręcznie.
- **Potwierdzone pozostałości:** wpisy `data2/**` i root `PolishDrugRegistryRepositoryTests.cs` w csproj; wskazane ścieżki obecnie nie istnieją. Faktyczny plik testowy jest w `DrugCompare.Tests/`. Usunąć zbędne wpisy po weryfikacji nowego układu, nie usuwać działającego testu.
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

1. [ ] Ustalić czysty baseline na Windows dla zatwierdzonego HEAD: Debug/Release, pełne testy offline, WPF XAML/layout, API w pamięci, preflight i świeży klon. Zapisać SHA i liczniki; nie uruchamiać modeli ani używać aktywnej bazy.
2. [x] Spisać mapę starych → nowych ścieżek, zależności i właścicieli plików ([documentation/MIGRATION_MAP_P31.md](documentation/MIGRATION_MAP_P31.md), commit `2e3cbd8`). SQL-e przypisać do `MedCompare.Sqlite` z jednym źródłem prawdy i zachowanym `database/...` w outputach; zapisano GUID-y, `InternalsVisibleTo`, nieaktualne wykluczenia `.csproj` oraz wszystkie ścieżki skryptów/CI/Docker/dokumentacji.
3. [ ] Przenieść **wersjonowane** projekty przez `git mv` do `src/`, `tools/`, `tests/`; poprawić root solution i ProjectReference. Nie wykonywać rekurencyjnego przeniesienia całego starego katalogu z lokalnymi danymi. Usunąć wrapper `Source` albo zastąpić logicznymi folderami zgodnymi z układem. Zachować sześć projektów i ich konfiguracje/GUID-y.
4. [ ] Przenieść fizycznie współdzielone źródła do Core/Sqlite zamiast `<Compile Include="../../..." Link=...>`. Modele/kontrakty i czyste usługi do Core, adaptery SQLite do Sqlite, UI i usługi Windows do App. Nie wprowadzać zależności Core → WPF/Host ani cykli. Usunąć ręczne wykluczenia tylko wtedy, gdy ich przyczyna faktycznie znika; outputy/raporty nadal muszą pozostać poza kompilacją.
5. [ ] W oddzielnym kroku spójnie zmienić nazwy projektów/assembly/RootNamespace oraz przestrzenie nazw, `x:Class`, XML namespaces, URI zasobów XAML, nazwy embedded resources, friend assemblies i odwołania testów. Zmienić nazwę solution na `MedCompare.sln`; nie zostawiać drugiego konkurencyjnego głównego rozwiązania.
6. [ ] Ustalić kompatybilność istniejącego profilu `%LocalAppData%/ClinicDaddy`, `CLINICDADDY_*`, preferencji i launcherów. Rename kodu **nie upoważnia do przeniesienia danych**. Nie zmieniać klucza korpusu indeksu opartego na ścieżce ani identyfikatorów/migracji danych tylko z powodu brandingu. Preferować zachowanie ścieżek i jawne aliasy zgodności zamiast cichej migracji profilu.
7. [ ] Poprawić ścieżki w launcherze/Check, Test-CI/Test-Offline/Test-CleanClone, Publish-Portable, workflow GitHub Actions, Dockerfile COPY/context, Compose, `.dockerignore`/`.gitignore`, konfiguracji przykładowej i dokumentacji PL/EN. Szczególnie usunąć założenie testów CI, że App jest jednym katalogiem pod rootem.
8. [ ] Po każdym etapie build/test offline. Na końcu świeży klon bez ignorowanych plików: Debug/Release, testy, kopiowanie SQL, bootstrap pustej bazy, WPF resources/layout, API i preflight. Osobno kontrola, że stare nazwy pozostały tylko w udokumentowanej kompatybilności/historii.

**Gotowe dla refaktoryzacji kodu:** jeden `MedCompare.sln`, sześć projektów w docelowych miejscach, brak linkowanych źródeł poza projektami i zbędnych wykluczeń WPF, zielony świeży klon/CI, zachowane granice Core/Sqlite/App/Host i dotychczasowe dane użytkownika nietknięte.

**Osobna bramka dystrybucji:** po aktualizacji ścieżek `Publish-Portable.ps1` musi przejść dozwolone kontrole statyczne/preflight; faktyczne publish/ZIP i test czystego Windows dopiero po osobnej zgodzie na pakowanie i wyjaśnieniu praw do seed danych. Nie oznaczać publikacji jako przetestowanej na podstawie samego builda. Wymóg handoffu „Publish-Portable works” pozostaje otwarty do tej weryfikacji.

English: plan a staged layout/name migration, not an immediate move. The SQL blocker is already resolved. Preserve project GUIDs, data-profile compatibility and offline safety; move tracked sources into their owning projects before removing exclusions. Validate each stage and a fresh clone. Portable execution remains a separately authorized release gate.

### Główna kolejność etapów

1. **P0.1:** wersjonowane SQL + pełny bazowy DDL + testy świeżego środowiska.
2. **P0.2:** deterministyczny wybór interakcji + zgodność normalizacji + regresja kopii.
3. **P0.3:** zatwierdzenie dokumentacji/manifestu, decyzje licencyjne i screenshoty.
4. **P1:** Windows CI oparte na czystym checkout.
5. **P2:** stan danych i powtarzalna publikacja, dopiero po zgodzie na pakowanie.
6. **P3:** historia Git i branding jako osobne, kontrolowane operacje.

## English summary

The handoff correctly identifies missing tracked SQL and nondeterministic ID lookup. The snapshot audit found 627,553 canonical, unique pairs with no duplicate/conflicting/self/orphan rows and no direction mismatch in a 100-pair repository sample. However, 65 stored substance keys conflict with the current hyphen-to-space input normalization. Treat schema reproducibility and name/selection semantics as P0.

Root README cleanup and a read-only external dataset manifest are local changes, not yet proof of an updated published branch. Published DDInter 2.0 terms specify CC BY-NC-SA 4.0; specific dump provenance, other data licences and the author's code licence are separate decisions. Windows CI follows schema repair. Packaging, history rewrite, force push, technical renaming and new product features are not authorized merely by this plan.
