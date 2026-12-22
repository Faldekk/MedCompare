# Docker Scout — lista poprawek i punkt wznowienia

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
