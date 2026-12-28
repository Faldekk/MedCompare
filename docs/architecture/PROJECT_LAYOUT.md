# Układ projektu / Project layout

Polecenia wykonuj z root repo. Jedno [MedCompare.sln](../../MedCompare.sln), sześć projektów, bez linkowanych źródeł C#.

| Katalog | Odpowiedzialność |
| --- | --- |
| `src/MedCompare.App/` | Klient WPF, MVVM i usługi desktopowe. |
| `src/MedCompare.Core/` | Modele, kontrakty, dokumenty, resolver i logika RAG; bez WPF. |
| `src/MedCompare.Sqlite/` | Adaptery SQLite i jedyne źródło SQL w `database/`. |
| `src/MedCompare.Host/` | API odczytowe na oddzielnym snapshocie. |
| `tools/MedCompare.Snapshot/` | Eksport, bootstrap i audyt kopii. |
| `tests/MedCompare.Tests/` | Testy offline; operacyjne domyślnie pomijane. |
| `scripts/` | Launcher, testy, walidacja i jawna publikacja. |
| `deploy/docker/` | Dockerfile oraz Compose; kontekst builda to root repo. |
| `docs/architecture/`, `docs/guides/` | Architektura i instrukcje produktu. |
| `docs/data/`, `docs/development/` | Pochodzenie, schemat, testy i diagnostyka. |
| `docs/plans/`, `docs/checkpoints/` | Osobne plany i historyczne notatki agentów. |
| `.local/` | Ignorowane dane, konfiguracja, raporty i archiwum. |
| `.dotnet/` | Opcjonalne lokalne SDK, nigdy w Git ani obrazie Dockera. |
| `artifacts/` | Ignorowane wyniki przyszłej, jawnie zleconej publikacji. |

Stary `DrugCompare/` usunięto. Lokalne pozostałości zachowano w `.local/legacy-workspace/`; nie skasowano baz ani historycznych plików. Część raportów jest w `.local/reports/`. Archiwalne polecenia nie są bieżącą instrukcją startu.

Jedyny wzorzec konfiguracji: root `appsettings.example.json`. Opcjonalne developerskie `.local/appsettings.json` i `.local/data/medcompare.db` są kopiowane do outputu zgodnie z właściwościami csproj. Build/test offline ustawia `IncludeLocalConfiguration=false` i `IncludeBundledDatabase=false`, więc ich nie czyta. Aktywny profil `%LocalAppData%/ClinicDaddy` i `CLINICDADDY_*` pozostają bez zmian.

English: code, deployment, documentation and agent notes have separate owners. Run commands from repository root. The retired nested directory is gone; local material is preserved under ignored `.local/`, not deleted. Offline CI excludes local configuration/data. No active-profile migration or packaging is implied.
