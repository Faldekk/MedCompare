# Portable .NET 10 — checkpoint odbioru

## Próba testu czystego Windows — ZABLOKOWANA

W kolejnej próbie sprawdzono hosta przed uruchomieniem izolowanego środowiska. `Win32_OperatingSystem` wskazuje **Microsoft Windows 11 Home**, wersja `10.0.26300`, x64. `Get-Command WindowsSandbox.exe` nie znalazło programu. Kontrola funkcji `Containers-DisposableClientVM` przez `Get-WindowsOptionalFeature -Online` zwróciła wymóg podniesienia uprawnień, a nie potwierdzenie dostępności funkcji. [Microsoft potwierdza, że Windows Sandbox nie jest obsługiwany w Windows Home](https://learn.microsoft.com/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-overview).

Nie uruchomiono Windows Sandbox ani czystego Windows bez SDK. Nie zmieniano funkcji systemu, edycji/licencji Windows, zabezpieczeń ani zainstalowanych SDK/runtime. Nie otwierano aktywnej bazy i nie montowano żadnych katalogów w VM. Dotychczasowy lokalny test self-contained poniżej zachowuje ważność, ale **bramka czystego systemu pozostaje otwarta**. ZIP do przekazania na właściwy host pozostaje ten sam; jego SHA256 ponownie potwierdzono.

Do wznowienia potrzebny jest host Pro/Enterprise/Education z dostępnym Sandbox albo osobna czysta maszyna Windows x64. Nie instalować VM/hypervisora ani nie pobierać systemu/licencji bez decyzji użytkownika. Na dostępnym środowisku:

1. Udostępnić wyłącznie dedykowany katalog zawierający ZIP, tylko do odczytu. Nie mapować repozytorium, `%LocalAppData%`, profilu użytkownika ani aktywnej bazy. Wyłączyć sieć i współdzielenie schowka w konfiguracji Sandbox.
2. Skopiować ZIP do katalogu wewnątrz gościa i tam rozpakować. Potwierdzić hash ZIP i brak globalnych .NET SDK oraz runtime przed testem; nie instalować .NET.
3. Uruchomić EXE z rozpakowanej paczki z `CLINICDADDY_DATA_ROOT` wskazującym nowy katalog **wewnątrz gościa**. Sprawdzić startup i rejestr APAP (22 pozycje w tej wersji korpusu), nawigację modułów i czyste zamknięcie. Brak Ollama przy wyłączonej sieci jest oczekiwany, nie powodem instalowania jej do testu startu.
4. Zachować rzeczywiste wyniki/logi z gościa po przeglądzie prywatności; dopiero na ich podstawie oznaczyć test jako zaliczony. Nie zastępować tej bramki kolejnym uruchomieniem na obecnym hoście z SDK.

English: clean-Windows/Sandbox acceptance is blocked on this Windows 11 Home host. Sandbox is unsupported on Home and its executable was not found. The optional-feature query also required elevation; no system changes or SDK removals were made. No clean guest was started and the active database was not accessed. Resume on a supported Sandbox host or an approved clean Windows VM, sharing only the package read-only and keeping all test writes inside the guest.

## Potwierdzony wynik lokalny

Data: 2026-12-22. Windows x64, wydanie self-contained, bez publikacji danych do Git/registry. To test lokalny na komputerze z zainstalowanymi SDK, **nie test na świeżej maszynie Windows**.

- ZIP: `artifacts/ClinicDaddy-net10-win-x64-20261222-185000.zip`.
- Rozmiar: **419254935 bajtów** (około 400 MiB), 431 wpisów.
- SHA256: `4FDDCCF36B539D7EEAD40FC152854ABC27405D1A225EF2440C9D5F143C0617BE`.
- TFM: `net10.0`; runtime dołączony: Microsoft.NETCore.App i Microsoft.WindowsDesktop.App **10.0.16**.
- Zawiera EXE, hostfxr/hostpolicy/coreclr, biblioteki WPF, zależności natywne SQLite, schemat i cztery migracje oraz bazę startową z jawnie wskazanego snapshotu.
- Konfiguracja w paczce jest identyczna z `appsettings.example.json`. Nie dołączono lokalnego `appsettings.json`, `user-settings.json`, logów ani katalogów bin/obj/reports.

## Izolacja danych

Źródłem był wyłącznie `reports/snapshots/docker-standalone-20261222-153104.db`, nie aktywna baza. Eksporter SQLite utworzył nowy plik docelowy i potwierdził integralność. Źródłowy SHA256 przed/po pozostał:

`8C94DD68B3E7B2B95D2C542FDE4A3D2E2D6CBF5C9230F60B9C33EED3D1D31A73`

Baza zawarta w końcowym ZIP po eksporcie ma SHA256:

`640D9900B93F142A84ADC8068E3D44E4D329B860E78C8BBF94AAAC5AC164C0AC`

SQLite Backup API może zmieniać metadane pliku, dlatego różnica hashy nowego eksportu nie oznacza zmiany źródła. Test WPF używał osobnej zapisywalnej kopii w `reports/portable-acceptance-20261222-184559/data/medcompare.db`. Startup mógł wykonać migracje i utworzyć WAL/SHM wyłącznie tej kopii. Nie otwierano ani nie montowano aktywnej bazy i nie sterowano istniejącym oknem użytkownika.

Dodano `CLINICDADDY_DATA_ROOT`, ustawiane tylko w środowisku testowego procesu. Wspólne domyślne ścieżki bazy, ustawień, embeddingów, pobranych ChPL i backupów używają tego katalogu. Brak zmiennej zachowuje dotychczasowe `%LocalAppData%/ClinicDaddy`. Wymagana jest ścieżka absolutna. Jawne niestandardowe ścieżki w konfiguracji nadal są wiążące — izolacja testowa zakłada czystą przykładową konfigurację, a nie dowolny plik użytkownika.

## Wykonane testy

1. `Publish-Portable.ps1` wykonał self-contained publish `win-x64` na .NET 10. Użyto `-SeedDatabasePath` wskazującego snapshot; skrypt nie publikował bazy ani konfiguracji z lokalnego projektu.
2. Sprawdzono wymagane pliki oraz `includedFrameworks` w runtimeconfig. Przy pierwszym uruchomieniu załadowane `hostfxr.dll` i `coreclr.dll` pochodziły z katalogu paczki. Testowy proces miał DOTNET_ROOT/DOTNET_ROOT_X64 skierowane na nieistniejący katalog i DOTNET_MULTILEVEL_LOOKUP=0. Nie zastępuje to pełnego testu czystego Windows, ale potwierdza użycie dołączonego runtime.
3. Przez Windows Computer Use wybrano okno na podstawie pełnej ścieżki EXE paczki, nie samego tytułu. Evidence Assistant i Interaction Checker otworzyły się; w rejestrze APAP zwrócił **22 produkty** z kopii. Nie generowano odpowiedzi RAG i nie uruchamiano importu/indeksowania.
4. Wykryto i naprawiono zbyt duży startowy rozmiar okna. `MainWindow` dopasowuje pierwsze wyświetlenie do obszaru roboczego ekranu, bez blokowania późniejszej zmiany rozmiaru.
5. Zbudowano końcową paczkę z tą poprawką, utworzono ZIP, rozpakowano go do nowego katalogu i uruchomiono EXE z rozpakowanego ZIP na tym samym izolowanym profilu. Okno mieściło się na ekranie; APAP ponownie zwrócił 22 wyniki. Log: utworzenie DI, migracje, pokazanie okna, zakończenie **exit code 0**. Brak startup-error.log.
6. Końcowy ZIP zachował hash i nie zawiera logów z testów. Testowe okna zamknięto, istniejącej aplikacji użytkownika nie zamykano.
7. Regresja po zmianach: **151 zaliczonych, 9 operacyjnych pominiętych**, runtime .NET 10; plik TRX w ignorowanym TestResults.

## Jak odtworzyć pakowanie

Z katalogu aplikacji, z istniejącym zweryfikowanym snapshotem poza katalogiem docelowym:

```powershell
./scripts/Publish-Portable.ps1 -SeedDatabasePath ./reports/snapshots/docker-standalone-20261222-153104.db -OutputPath ./artifacts/ClinicDaddy-net10-win-x64-new
Compress-Archive -LiteralPath ./artifacts/ClinicDaddy-net10-win-x64-new -DestinationPath ./artifacts/ClinicDaddy-net10-win-x64-new.zip
```

Nie używać `-Clean` bez świadomej decyzji o zastąpieniu wskazanego katalogu. Skrypt odrzuca standardową ścieżkę aktywnej bazy i końcowy symlink; nie dowodzi odrębności hardlinków/aliasów katalogów. Wskazywać wyłącznie znany eksport. Nie zmieniać polityki PowerShell, jeśli system zablokuje skrypt.

Do izolowanego uruchomienia użyć ProcessStartInfo z `UseShellExecute=false` i ustawić `Environment['CLINICDADDY_DATA_ROOT']` na nowy katalog testowy **tylko dla tego procesu**. Nie uruchamiać paczki bez izolacji w celu tego testu: standardowy start korzysta z istniejącego profilu użytkownika.

## Co dalej

- [ ] Czysty Windows x64/VM bez SDK i globalnego .NET: rozpakowanie i start, rejestr, ustawienia, historia oraz ponowne uruchomienie. Nie usuwać SDK/runtime z komputera roboczego na potrzeby testu.
- [ ] Osobny test backup/restore na jednorazowej kopii, brakującej/uszkodzonej bazy i modelu; nie na danych użytkownika.
- [ ] Dokumentacja licencji/pochodzenia bazy startowej przed dystrybucją poza lokalne testy. ZIP zawiera duży lokalny korpus, nie został opublikowany jako GitHub Release.
- [ ] Pozostałe CVE i kontrola zasobów/auth backendu: [DOCKER_SCOUT_FIXES.md](DOCKER_SCOUT_FIXES.md).

English: a .NET 10.0.16 self-contained Windows x64 ZIP was built, extracted and tested through the real WPF UI against a separate writable database copy. APAP lookup returned 22 products and both test runs exited cleanly. The source snapshot remained unchanged; the live database/profile was not used. Bundled runtime loading was confirmed, but clean-Windows-without-SDK acceptance remains outstanding. Packaging now requires an explicit seed snapshot and uses sanitized example configuration. `CLINICDADDY_DATA_ROOT` redirects default data locations only for explicitly isolated processes.
