# Windows / .NET 10 offline CI

Workflow: `.github/workflows/windows-offline.yml` w katalogu głównym repozytorium. Zdarzenia: push, pull request i ręczne workflow_dispatch. Runner: `windows-2025`. SDK: stabilne `10.0.x`; `global.json` pozwala na najnowszy stabilny feature band w obrębie .NET 10, bez przejścia do .NET 11.

Pipeline wywołuje `DrugCompare/scripts/Test-CI.ps1`:

Po migracji układu projekty znajdują się w `src/MedCompare.*`, `tools/MedCompare.Snapshot` i `tests/MedCompare.Tests`. Entry pointy skryptów i TRX nadal są w `DrugCompare/`, więc polecenie workflow pozostaje bez zmian. Strażnik sprawdza sześć wpisów solution i referencje projektów, własność C# oraz SQL-e w `src/MedCompare.Sqlite/database/`. Namespace/assembly oraz jedyny solution są już ujednolicone do MedCompare; profile danych pozostają bez zmian. Root `.gitignore` zawiera wąski wyjątek katalogu `MedCompare.Sqlite`, który na Windows kolidował z maską plików `*.sqlite`.

1. Weryfikuje SDK 10 i pięć wymaganych SQL-i w Git.
2. Czyści wszystkie procesowe flagi `CLINICDADDY_*`, aby nie dziedziczyć opt-in importu, indeksowania ani testów live.
3. Przywraca zależności NuGet i buduje wszystkie sześć projektów root solution w Release, z `IncludeBundledDatabase=false` i `IncludeLocalConfiguration=false`.
4. Sprawdza kopiowanie schematu i migracji do wyjścia WPF, testów i narzędzia Snapshot.
5. Uruchamia wspólny `Test-Offline.ps1 -NoBuild -NoRestore`: fixture i tymczasowe bazy, bez startu produkcyjnego App i bez faktycznych wywołań Ollama.
6. Weryfikuje raport TRX: są zaliczone testy, a testy z klas katalogu `Operations` pozostały niewykonane.
7. Uruchamia `Test-Launcher.ps1` bez `SnapshotPath`: syntetyczne pliki i negatywne przypadki preflight, bez startu aplikacji, kontenera i modeli. Fixture z samym nagłówkiem SQLite służy wyłącznie do testu kontroli plików — nie jest prawdziwą bazą kliniczną i nie przechodzi pełnej walidacji SQLite.

Testy backendu `BackendApiTests` używają transportu ASP.NET w pamięci (bez portu) i syntetycznych SQLite, nie silnika Docker. Główny zestaw offline obejmuje też te testy; nie nazywamy tego testem kontenera lub skanem Scout.

Workflow ma tylko `contents: read`, nie zachowuje poświadczeń checkout, nie korzysta z sekretów ani cache bazy. Oficjalne akcje są przypięte do pełnych SHA. Jedynym uploadem są raporty `*.trx` z retencją 7 dni; nie ma buildu release, portable, kontenera, ZIP-a aplikacji ani publikacji bazy. Upload raportu nie jest pakowaniem aplikacji. Nie używa się `pull_request_target` ani runnera self-hosted.

„Offline” dotyczy testowanego działania aplikacji: bez realnego modelu, importów i zewnętrznych datasetów. Checkout, instalacja SDK, NuGet restore i upload TRX wymagają sieci. Błędy składni YAML, uprawnienia GitHub i działanie hostowanego runnera można ostatecznie potwierdzić dopiero po publikacji workflow; lokalny świeży klon sprawdza ten sam skrypt CI, nie udaje wykonanego runu GitHub Actions.

Lokalnie z root repo, z zainstalowanym SDK .NET 10:

```powershell
pwsh -NoProfile -File DrugCompare/scripts/Test-CI.ps1
pwsh -NoProfile -File DrugCompare/scripts/Test-CleanClone.ps1
```

Fresh-clone verifier tworzy prywatny indeks i tymczasowy commit kandydata z bieżących zmian; nie zmienia main ani indeksu użytkownika. Klon nie zawiera ignorowanych danych/configów. Po przebiegu sprawdza też jawne utworzenie pustego schematu i read-only audyt tej pustej bazy. Raporty zostają w ignorowanym `DrugCompare/reports/clean-clone-*`; tymczasowy ref jest usuwany z kontrolą oczekiwanego SHA.

Źródła konfiguracji: [GitHub: build and test .NET](https://docs.github.com/en/actions/tutorials/build-and-test-code/net), [setup-dotnet](https://github.com/actions/setup-dotnet), [Microsoft dotnet-install](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-install-script). Nie ma zależności od aktywnej bazy użytkownika ani lokalnej instalacji Ollama.

English: Windows-hosted CI restores and builds the complete .NET 10 solution and runs offline fixture tests. SQL tracking/output guards and skipped operational-test checks are shared with local fresh-clone verification. Only TRX results are uploaded; no database, local configuration, model, packaging or deployment is included. A local pass is not a hosted GitHub Actions run.

Pierwszy run hostowany został następnie potwierdzony: [52165098144](https://github.com/Faldekk/MedCompare/actions/runs/52165098144), commit `39bd1a1`, success; 172 zaliczone, 12 operacyjnych pominiętych, build 0 błędów/ostrzeżeń. Informacje poniżej opisują wcześniejszy etap lokalny, nie bieżący brak CI.

## Wynik lokalny — 2026-12-27

Końcowy świeży klon: `reports/clean-clone-20261227-210702-2c068a41/result.json`. SDK 10.0.405 przygotowano w ignorowanym `reports/dotnet10`, ponieważ system udostępniał tylko SDK 8 i 11. PATH/DOTNET_ROOT zmieniono wyłącznie w procesie weryfikacji, bez konfiguracji systemowej. Build sześciu projektów: 0 błędów/ostrzeżeń; testy: **172 passed, 12 skipped, 0 failed**. Guard potwierdził niewykonanie wszystkich 12 testów operacyjnych. Pięć SQL-i było wersjonowanych i skopiowanych do wymaganych outputów, a bootstrap i audyt pustego schematu przeszły. Brak lokalnej bazy/configu w klonie. Nie uruchomiono Ollama, importu, indeksowania ani pakowania. Workflow nie był jeszcze wykonywany na GitHubie.
