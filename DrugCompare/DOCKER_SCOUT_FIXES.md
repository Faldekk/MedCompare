# Docker Scout — lista poprawek i punkt wznowienia

Najnowszy status testu czystego Windows: **zablokowany** — host ma Windows 11 Home, Windows Sandbox nie jest obsługiwany, nie uruchomiono czystego gościa. Nie zmieniano systemu i nie dotykano aktywnej bazy. Szczegóły blokady i procedura wznowienia: [PORTABLE_ACCEPTANCE.md](PORTABLE_ACCEPTANCE.md). Nie oznaczać tej bramki jako zaliczonej na podstawie wcześniejszego lokalnego testu self-contained.

Aktualizacja portable: paczka .NET 10 self-contained została zbudowana, rozpakowana i sprawdzona w WPF na kopii bazy; APAP 22 wyniki, exit 0, 151 testów zaliczonych / 9 pominiętych. Dokładny ZIP, hashe, izolacja i ograniczenie testu czystego Windows: [PORTABLE_ACCEPTANCE.md](PORTABLE_ACCEPTANCE.md). Zmiany wspólnych domyślnych ścieżek z tego etapu nie zostały jeszcze przebudowane w działającym obrazie backendu; ostatni wynik Scout poniżej dotyczy wskazanego digestu etapu migracji.

## Bieżący checkpoint — migracja .NET 10 LTS zakończona

Ta sekcja zastępuje status runtime i liczniki wcześniejszych etapów poniżej. Data: 2026-12-22. Poprzednie poprawki 14/14 zostały wypchnięte w commicie `1366f51`; migracja jest kolejnym etapem.

- WPF i testy: `net10.0-windows`; Core, Sqlite, Host, Snapshot: `net10.0`.
- Docker: SDK 10 / ASP.NET 10; runtime potwierdzony jako **10.0.16**, baza **Ubuntu 24.04.5 LTS**. APT aktualizuje pakiety w tej samej dystrybucji. Tagi .NET 10 nie korzystają z poprzedniego Debiana.
- Dokładny digest obrazu uruchomionego i przeskanowanego: `sha256:db2080791cbd3395e690bad09e5cb5140db136aa7c2a27586fc463af901da491`.
- Runtime bazowy: `sha256:48d998547a4ababd526e52f9d11420393ca8671648025978813ec7f46feae8b4`; SDK bazowy: `sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e`.
- Obraz `clinicdaddy-backend:net10-candidate` przypisano również do `clinicdaddy-backend:latest`; kontener `clinicdaddy-backend-1` działa w projekcie `clinicdaddy` na localhost:18080. Obraz przed migracją zachowano pod `clinicdaddy-backend:net8-security-baseline`.

| Scout pełny | .NET 8 po 14 poprawkach | .NET 10 |
| --- | ---: | ---: |
| Critical | 2 | 0 |
| High | 8 | 0 |
| Medium | 11 | 21 |
| Low | 44 | 3 |
| Razem | 65 | 24 |
| Z dostępną poprawką | 0 | 0 |

148 pakietów zindeksowanych. To porównanie obrazów na różnych dystrybucjach, nie dowód naprawy każdego starego CVE przez zmianę kodu. Pozostałe 24 zgłoszenia nadal są otwarte. Scout `--only-fixed` niczego nie zgłasza, ale pełny skan nie jest czysty.

Pozostałe zgłoszenia (wszystkie `not fixed` wg obecnego Scout dla Ubuntu):

| Pakiet źródłowy | Poziom | CVE |
| --- | --- | --- |
| shadow | Low | CVE-2024-56433 |
| gnupg2 | Low | CVE-2026-105712 |
| systemd | Low | CVE-2026-40228 |
| dash | Medium | CVE-2026-102473, CVE-2026-102474 |
| gcc-14 | Medium | CVE-2026-114690, CVE-2026-114691, CVE-2026-115455, CVE-2026-115456, CVE-2026-125709 |
| openssl | Medium | CVE-2026-121481, CVE-2026-95690 |
| glibc | Medium | CVE-2026-121757, CVE-2026-145112, CVE-2026-146837, CVE-2026-146838 |
| icu | Medium | CVE-2026-137326 |
| dpkg | Medium | CVE-2026-2219 |
| gnutls28 | Medium | CVE-2026-67693, CVE-2026-88647, CVE-2026-88648, CVE-2026-95184, CVE-2026-95209, CVE-2026-95210 |

Weryfikacja migracji:

- pełny Release build sześciu projektów: **0 błędów / 0 ostrzeżeń**;
- regresja wykonana na runtime .NET 10: **149 zaliczonych / 9 operacyjnych pominiętych**; NuGet bez znanych podatności;
- testy WPF tworzą wszystkie widoki bez uruchamiania produkcyjnego startupu, sprawdzają małe rozmiary, brak nakładania paneli, przewijanie długiej odpowiedzi i zwinięte/rozwijane filtry;
- frontend Evidence Assistant: opcjonalne filtry w expanderze, pole odpowiedzi 320px, ograniczenie szerokości formularza, wirtualizacja tabeli i nazwy accessibility; bez przebudowy logiki medycznej;
- Docker build z SDK 10: sukces; faktyczny runtime ASP.NET/Core 10.0.16;
- HTTP: health/ready 200, APAP 3 wyniki, `ibu` 8, błędne/za długie filtry 400, POST 405, próby SQL injection i odczytu ścieżki w `q` dały puste listy, bez wykonania instrukcji;
- restart i ponowna gotowość/odczyt: sukces;
- snapshot ten sam co wcześniej, read-only; SHA256 nadal `8C94DD68B3E7B2B95D2C542FDE4A3D2E2D6CBF5C9230F60B9C33EED3D1D31A73`; aktywnej bazy nie otwierano ani nie montowano;
- brak migracji danych, ponownego importu, indeksowania lub live Ollama. Nie uruchamiano produkcyjnego WPF na aktywnych danych ani nie wykonano jeszcze testu portable na czystym Windows.

Następny etap: ocena 24 pozostałych zgłoszeń/minimalnego obrazu, limity CPU/pamięci/PID i ruchu, cancellation/timeout rejestru, autoryzacja przed wyjściem poza localhost, przypięcie sprawdzonych bazowych digestów i cykliczny rescan. Ryzyko EOL .NET 8 dotyczy już tylko starego obrazu/historycznych paczek — należy je zastąpić, nie uznawać za zaktualizowane przez sam nowy checkout. Przy ponownym buildzie digest może się zmienić; aktualizować checkpoint po pomiarze.

English: migration to .NET 10 LTS is complete for all six projects and the running Docker backend. Full Scout is now 24 findings (0C/0H/21M/3L), with no fixable findings currently reported. Release build, 149 regression tests, WPF layout tests, snapshot-only HTTP checks and restart passed. Snapshot hash is unchanged; the live database was never opened or mounted. Clean-Windows portable acceptance and remaining CVE/resource/auth hardening are still pending. Older sections below are historical.

## Aktualizacja — 14/14 poprawek potwierdzone i uruchomione lokalnie

Stan po remediacji: 2026-12-22. `Backend/Dockerfile` aktualizuje zainstalowane pakiety z istniejących repozytoriów Debiana (`apt-get update` + `apt-get upgrade --no-install-recommends`). Nie dodano repozytoriów, nie zmieniono dystrybucji, nie wyłączono weryfikacji podpisów. Zaktualizowano 18 pakietów binarnych należących do sześciu rodzin z tabeli P1. Samo pobranie świeżego `aspnet:8.0` nie wystarczyło: upstream nadal wskazywał ten sam digest.

| Pomiar Scout | Przed | Po |
| --- | ---: | ---: |
| Wszystkie zgłoszenia | 79 | 65 |
| Critical | 2 | 2 |
| High | 14 | 8 |
| Medium | 16 | 11 |
| Low | 47 | 44 |
| Z dostępną poprawką (`--only-fixed`) | 14 | 0 |

Porównano identyfikatory CVE w wynikach SARIF: usunięto dokładnie wszystkie 14 pozycji z tabeli P1 poniżej; żadna z nich nie pozostała w nowym raporcie. **Nie jest to wynik zero CVE.** Komunikat „No vulnerable package detected” dotyczy wyłącznie filtra `--only-fixed`, nie całego obrazu.

Nowy obraz, również używany przez działający kontener `clinicdaddy-backend-1`:

`sha256:e3a4bf86c221a849c2086a89c905e89811445e37fbba17e783a8acd7b42ca322`

Tagi lokalne: `clinicdaddy-backend:security-candidate` i `clinicdaddy-backend:latest`. Poprzedni obraz zachowano pod `clinicdaddy-backend:scout-baseline`. Nie opublikowano obrazów w registry. Zmiana Dockerfile pozostaje zmianą checkoutu do osobnego commita; stan lokalnego wdrożenia potwierdzono przez `docker inspect`.

Wersje potwierdzone przez `dpkg-query` w uruchomionym kontenerze:

- libc6 i libc-bin: `2.36-9+deb12u15`;
- libpam0g: `1.5.2-6+deb12u3` (zaktualizowano także moduły/runtime PAM);
- zlib1g: `1:1.2.13.dfsg-1+deb12u1`;
- login i passwd: `1:4.13.1+dfsg1-0+deb12u1`;
- libzstd1: `1.5.4+dfsg2-5+deb12u1`;
- util-linux i jego zainstalowane biblioteki: `2.38.1-5+deb12u4`.

Weryfikacja wykonana:

- build `docker build --pull -f Backend/Dockerfile -t clinicdaddy-backend:security-candidate .` — sukces;
- Scout pełny, `--only-fixed`, SARIF przed/po — 14/14 usunięte; końcowy `--only-fixed --exit-code` zwrócił 0;
- health i readiness 200, rejestr APAP 3 wyniki, podpowiedzi `ibu` 8 wyników;
- brak `q`, pojedynczy znak, długość 121 i limity 0/101 — 400; POST — 405;
- próby SQL injection (`' OR 1=1 --`, fraza z DROP TABLE) i ścieżka `../../etc/passwd` w parametrze `q` — 200 z pustą listą w obu endpointach, bez błędu SQL i bez odczytu pliku; prawidłowe wyszukiwanie działało także po tych próbach;
- restart kontenera, ponowna gotowość i odczyt rejestru — sukces;
- SHA256 snapshotu nadal `8C94DD68B3E7B2B95D2C542FDE4A3D2E2D6CBF5C9230F60B9C33EED3D1D31A73`;
- pełna regresja offline: 149 zaliczonych, 9 operacyjnych pominiętych; NuGet nie zgłasza znanych podatności w sześciu projektach;
- UID 1654, read-only rootfs/mount, brak capabilities, no-new-privileges, port wyłącznie 127.0.0.1; brak appsettings, katalogu danych i socketa Dockera w `/app`/kontenerze.

Aktywnej bazy nie otwierano ani nie montowano. Nie wykonano importu, indeksowania ani testów live Ollama. Kontener pozostawiono uruchomiony na tej samej kopii read-only.

### Dalsze potencjalne ryzyka — nie zamknięte przez te 14 aktualizacji

1. **Runtime poza wsparciem:** według [polityki Microsoft](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) .NET 8 zakończył wsparcie 2026-11-10. Stan środowiska tej weryfikacji to 2026-12-22. Aktualizacja Debiana nie przywraca wsparcia runtime. Następny etap: zaplanować i przetestować przejście na wspierane LTS (np. .NET 10), osobno dla backendu i WPF; nie zmieniać tylko tagu obrazu bez zgodności TFM i testów.
2. **65 pozostałych zgłoszeń pakietów:** nadal otwarte 2 Critical / 8 High / 11 Medium / 44 Low. Dotychczasowe listy P0 i bazowe liczniki niżej są historyczne. Osiągalność CVE przez .NET API nie została udowodniona ani wykluczona; brak bezpośredniego wywołania Perla w Host nie uzasadnia automatycznego wyciszenia jego CVE.
3. **Zasoby i ruch:** `Memory=0`, brak PidsLimit w inspect; Compose nie ustala CPU/memory/PID ani limitu ruchu. Podpowiedzi i wyszukiwanie zawierają skany tekstu/LIKE, więc limit liczby wyników nie ogranicza kosztu równoległych zapytań. Nie przeprowadzano testu przeciążenia. Dodać limity i cancellation/timeout rejestru przed szerszym udostępnieniem.
4. **API bez uwierzytelniania:** obecnie wyłącznie localhost, brak endpointów zapisu i brak socketa Dockera. To ograniczenie ekspozycji, nie autoryzacja. Przed LAN/public: auth, dozwolone hosty, limity, polityka danych. Przegląd dotyczył Host, jego dwóch repozytoriów, fabryki snapshotów, Dockerfile, Compose i wykluczeń obrazu; nie był pełnym pentestem aplikacji.
5. **Powtarzalność poprawek:** warstwa APT może zostać użyta z cache. Do okresowego odświeżenia używać `docker build --pull --no-cache -f Backend/Dockerfile -t clinicdaddy-backend:security-candidate .`, ponownie Scout i testy. Docelowo przypiąć sprawdzone obrazy/digesty i automatyzować odświeżanie; sam pin nie zapewnia aktualności.
6. **Granica snapshotu:** parametry q są wiązane SQL, a read-only enforced zarówno przez SQLite, jak i mount. Fabryka odrzuca standardową aktywną ścieżkę i końcowy symlink; nie dowodzi odrębności hardlinków/aliasów katalogów. Ścieżka jest konfiguracją operatora, nie parametrem HTTP. Nadal używać eksportera i sprawdzonej odrębnej kopii; nie akceptować dowolnego pliku od zdalnego klienta.

Następna sesja: zacząć od runtime LTS/minimalnego obrazu oraz pozostałych Critical/High, nie powtarzać zamkniętych 14 bez nowego raportu. Przed dalszą zmianą sprawdzić aktualny digest i zachować ten wynik przed/po.

English update: all 14 fixable findings were removed and the updated image is running locally. Full Scout still reports 65 findings (2C/8H/11M/44L). API, invalid-input checks, parameterized-query probes, restart and unchanged snapshot hash passed; regression is 149 passed/9 skipped. No active database access. Remaining priorities: supported .NET LTS migration, residual CVE assessment, resource/rate limits and authentication before broader exposure. This was a targeted dependency remediation and boundary review, not a complete penetration test.

## Zacznij tutaj po powrocie

Cel kolejnej sesji: zmniejszyć podatności obrazu backendu, zachowując działający WPF i API read-only. **Nie importować ponownie danych, nie przebudowywać embeddingów, nie otwierać ani nie montować aktywnej bazy.** Ten dokument jest backlogiem z rzeczywistego Docker Scout, nie potwierdzeniem napraw ani kompletnego audytu aplikacji.

Stan pomiaru: 2026-12-22, Docker Scout 1.28.0, linux/amd64. Kod bazowy przed tym checkpointem: `2a94f90`; bieżący commit dodatkowo obejmuje poprawkę eksportu snapshotów i ten dokument.

- Projekt Compose: `clinicdaddy`, kontener: `clinicdaddy-backend-1`, pozostawiony uruchomiony.
- Obraz: `clinicdaddy-backend:latest`.
- Dokładny digest badanego obrazu: `sha256:b79c01c9046968293f164a22d4db81b4e82f947e005602d263cff2a0cf1a8498`.
- Runtime Dockerfile: `mcr.microsoft.com/dotnet/aspnet:8.0`, rozwiązany podczas builda do `sha256:dccacae9e0e103b5d3ba5fbe442dd8d3316b990cd8f2ec9be0a0ec9db0c0e520`.
- SDK builda: `sha256:1b955f179b02df4f0eb5fadedaa898cbe44d620a64aab52eec72c8e91d1355b5`.
- API: `http://127.0.0.1:18080`; brak publicznego bindu i brak endpointów zapisu.
- Snapshot lokalny, niewersjonowany: `reports/snapshots/docker-standalone-20261222-153104.db`.
- SHA256 snapshotu przed i po testach: `8C94DD68B3E7B2B95D2C542FDE4A3D2E2D6CBF5C9230F60B9C33EED3D1D31A73`.
- Kontener: UID 1654, read-only root filesystem i bind mount bazy, cap-drop ALL, no-new-privileges.

Nie zakładaj, że tag nadal wskazuje ten digest ani że lokalny snapshot istnieje na innym komputerze. Najpierw sprawdź stan. Nie publikuj obrazu do registry ani danych bez osobnego polecenia.

## Wynik Scout — historyczny baseline przed remediacją

146 pakietów, 18 pakietów z podatnościami, **79 zgłoszeń: 2 Critical / 14 High / 16 Medium / 47 Low**. Filtr `--only-fixed`: **14 zgłoszeń w 6 pakietach: 0 Critical / 6 High / 5 Medium / 3 Low**. Pozostałe 65 nie ma wskazanej poprawki dla tej dystrybucji w aktualnym raporcie. To klasyfikacja skanera; osiągalność przez API nie została potwierdzona. `not fixed` nie oznacza ani bezpieczeństwa, ani braku poprawki we wszystkich innych dystrybucjach.

### P1 — pakiety z podaną wersją poprawioną

Wersje są wartościami z raportu, nie gwarancją dostępności w skonfigurowanym repozytorium APT. Najpierw sprawdzić świeży oficjalny obraz .NET z `--pull`; jeśli nadal potrzebne, aktualizować pakiety w kontrolowanej warstwie obrazu. Nie podmieniać ręcznie bibliotek w działającym kontenerze.

| Pakiet źródłowy / obecna wersja | Wersja poprawiona wg Scout | CVE |
| --- | --- | --- |
| util-linux `2.38.1-5+deb12u3` | `2.38.1-5+deb12u4` | H: CVE-2026-53613, CVE-2026-53615; M: CVE-2026-13595, CVE-2026-27456 |
| glibc `2.36-9+deb12u14` | `2.36-9+deb12u15` | H: CVE-2026-136270; M: CVE-2026-115819, CVE-2026-121758; L: CVE-2026-126765 |
| pam `1.5.2-6+deb12u2` | `1.5.2-6+deb12u3` | H: CVE-2025-6020; M: CVE-2024-22365 |
| zlib `1:1.2.13.dfsg-1` | `1:1.2.13.dfsg-1+deb12u1` | H: CVE-2026-85091; L: CVE-2026-27171 |
| shadow `1:4.13+dfsg1-1+deb12u2` | `1:4.13.1+dfsg1-0+deb12u1` | H: CVE-2026-150246 |
| libzstd `1.5.4+dfsg2-5` | `1.5.4+dfsg2-5+deb12u1` | L: CVE-2026-124851 |

Nazwy powyżej mogą oznaczać pakiety źródłowe dystrybucji, nie nazwy instalowalne. Przed zmianą sprawdzić rzeczywiste pakiety binarne w SBOM/`dpkg-query`; np. glibc to biblioteki libc, shadow obejmuje narzędzia kont. Nie wykonywać na ślepo `apt install glibc shadow`.

### P0/P1 — Critical i pozostałe High bez podanej poprawki

- [ ] Perl: Critical **CVE-2026-151128, CVE-2026-151129**; High **CVE-2026-148636**. Sprawdzić możliwość użycia oficjalnego, minimalnego obrazu .NET bez Perla oraz zależności pakietów. Nie usuwać pakietów na siłę z pominięciem zależności.
- [ ] glibc: High **CVE-2026-146837, CVE-2026-84243, CVE-2026-146838**. Aktualizacja części CVE nie zamyka całego pakietu; sprawdzić nowszy wspierany wariant .NET/dystrybucji i ponownie przeskanować.
- [ ] OpenSSL: High **CVE-2026-107496, CVE-2026-84786, CVE-2026-107493**. Sprawdzić aktualizację oficjalnego runtime i status upstream; nie wyłączać TLS ani weryfikacji certyfikatów.
- [ ] zlib: High **CVE-2026-76844**. Po aktualizacji do wersji wskazanej dla pozostałych CVE nadal wymaga oddzielnej oceny.

Źródłem identyfikatorów i statusów jest [Docker Scout](https://scout.docker.com/), np. [CVE-2026-151128](https://scout.docker.com/v/CVE-2026-151128). Przed zmianami ponownie uruchomić skan; nie traktować historycznej listy jako aktualnej porady upstream.

### Pozostały backlog — komplet pakietów objętych zgłoszeniami

Liczby obejmują również CVE z tabeli poprawek powyżej; nie sumować ich ponownie.

| Pakiet | Critical | High | Medium | Low |
| --- | ---: | ---: | ---: | ---: |
| perl | 2 | 1 | 4 | 2 |
| glibc | 0 | 4 | 5 | 13 |
| openssl | 0 | 3 | 3 | 2 |
| util-linux | 0 | 2 | 2 | 2 |
| zlib | 0 | 2 | 0 | 1 |
| pam | 0 | 1 | 1 | 1 |
| shadow | 0 | 1 | 0 | 1 |
| gnutls28 | 0 | 0 | 0 | 7 |
| systemd | 0 | 0 | 0 | 4 |
| coreutils | 0 | 0 | 0 | 4 |
| libgcrypt20 | 0 | 0 | 0 | 2 |
| dash | 0 | 0 | 0 | 2 |
| tar | 0 | 0 | 1 | 1 |
| libzstd | 0 | 0 | 0 | 1 |
| diffutils | 0 | 0 | 0 | 1 |
| gcc-12 | 0 | 0 | 0 | 1 |
| apt | 0 | 0 | 0 | 1 |
| gnupg2 | 0 | 0 | 0 | 1 |

## Kolejność dalszych prac

1. Potwierdzić digest kontenera i snapshotu. Zebrać nowy raport Scout z obrazu lokalnego (bez skanowania katalogu z bazami).
2. Przebudować obraz z `--pull`, ponowić Scout i porównać wyniki. Nie nadpisywać starego baseline w tym dokumencie: dopisać nowy digest i tabelę przed/po.
3. Rozwiązać 14 zgłoszeń z dostępnymi poprawkami przez aktualizację wspieranego runtime/pakietów. Sprawdzić kandydatów APT, nie mieszać dystrybucji ani repozytoriów.
4. Ocenić oficjalny minimalny/chiseled wariant runtime jako alternatywę, zwłaszcza dla Perla. Potwierdzić kompatybilność .NET, natywnego SQLite, ICU/globalizacji, UID i read-only mountu. Nie zmieniać obrazu w ciemno.
5. Przypiąć zaakceptowany obraz .NET do sprawdzonego digestu i zaplanować regularne aktualizacje. Samo przypięcie starego digestu niczego nie naprawia.
6. Scout automatycznie rozpoznał bazę jako `debian:12-slim`. Jego sugestie migracji Debiana **nie są** zgodą na zastąpienie ASP.NET gołym Debianem. Zachować oficjalny runtime .NET; opcjonalnie zebrać rekomendacje z jawnym tagiem i provenance.
7. Powtórzyć build, regresję, HTTP oraz hash snapshotu. Ocenić restart/odtworzenie kontenera. Zaktualizować README PL/EN i ten backlog; nie deklarować „0 CVE”, jeśli skaner nadal je zgłasza.
8. Dla nieusuwalnych zgłoszeń udokumentować preconditions/osiągalność i decyzję. Nie dodawać globalnych wyciszeń. Nie wystawiać API publicznie bez auth i limitów.

## Polecenia wznowienia

Uruchamiać z katalogu aplikacji zawierającego `compose.backend.yaml`. Nie wymagają dostępu do aktywnej bazy. Scout może przesyłać metadane pakietów do Docker; plik bazy nie należy do obrazu.

```powershell
git status --short
docker info --format '{{.ServerVersion}}'
docker inspect clinicdaddy-backend-1 --format '{{.Image}}'
docker image inspect clinicdaddy-backend:latest --format '{{.Id}}'
docker scout cves local://clinicdaddy-backend:latest
docker scout cves local://clinicdaddy-backend:latest --only-fixed
docker scout recommendations local://clinicdaddy-backend:latest
docker build --pull -f Backend/Dockerfile -t clinicdaddy-backend:candidate .
docker scout cves local://clinicdaddy-backend:candidate
```

Po zaakceptowaniu zmian w Dockerfile uruchomić Compose na **istniejącej samodzielnej kopii**, nie na aktywnej bazie:

```powershell
$env:SNAPSHOT_FILE = (Resolve-Path 'reports/snapshots/docker-standalone-20261222-153104.db').Path
$before = (Get-FileHash -LiteralPath $env:SNAPSHOT_FILE -Algorithm SHA256).Hash
docker compose -p clinicdaddy -f compose.backend.yaml -f compose.snapshot.yaml up -d --build backend
docker compose -p clinicdaddy -f compose.backend.yaml -f compose.snapshot.yaml ps
Invoke-RestMethod 'http://127.0.0.1:18080/healthz'
Invoke-RestMethod 'http://127.0.0.1:18080/readyz'
Invoke-RestMethod 'http://127.0.0.1:18080/api/registry?q=APAP&limit=3'
Invoke-RestMethod 'http://127.0.0.1:18080/api/medications/suggestions?q=ibu'
$after = (Get-FileHash -LiteralPath $env:SNAPSHOT_FILE -Algorithm SHA256).Hash
if ($before -ne $after) { throw 'Snapshot changed' }
dotnet test DrugCompare.Tests/DrugCompare.Tests.csproj -c Release --filter 'FullyQualifiedName~SnapshotContractsTests'
```

Oczekiwane: health/ready 200, APAP 3 wyniki, `ibu` 8 podpowiedzi, `q=a` i `limit=101` zwracają 400, POST do rejestru 405. Baza ma pozostać read-only, hash identyczny. Testy offline uruchamiać bez odziedziczonych flag `CLINICDADDY_*` (runner `scripts/Test-Offline.ps1`; nie omijać polityki PowerShell).

## Co już działa / czego nie powtarzać

- Build obrazu Linux i test HTTP w kontenerze przeszły; backend pozostaje uruchomiony do podglądu w Docker Desktop.
- Naprawiono eksport WAL: SQLite Backup API tworzy nowy plik, następnie **wyłącznie cel** otrzymuje `journal_mode=DELETE`. Integralność sprawdzona; test obejmuje źródło WAL i brak docelowych sidecarów.
- Ostatnia pełna regresja: **149 zaliczonych, 9 operacyjnych pominiętych**. Nie uruchomiono ponownie importu, indeksowania ani testów live Ollama.
- Poprzednio poprawiono NuGet: `System.Text.Json 10.0.16`, `SQLitePCLRaw.bundle_e_sqlite3 2.1.14`; NuGet nie zgłaszał znanych podatności. Nie utożsamiać tego z czystym systemem operacyjnym obrazu.
- **14 poprawek z tabeli P1 zostało wdrożonych lokalnie i potwierdzonych w aktualizacji na początku dokumentu.** Pozostałe 65 zgłoszeń jest otwarte. Nie resetować danych ani zmniejszać zabezpieczeń w celu poprawienia licznika Scout.

## English handoff

Resume container dependency remediation, not data ingestion or embedding builds. The running image above has 79 Scout findings (2C/14H/16M/47L); 14 have reported fixes. This is a package inventory, not proof of API exploitability. Update the supported .NET runtime/base packages, investigate a minimal official runtime for Perl exposure, rescan, and preserve the read-only snapshot boundary. Never open or mount the live desktop database. Build and HTTP tests passed after standalone snapshot export was fixed; OS CVE remediation remains pending.
