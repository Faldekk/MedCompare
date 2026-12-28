# MedCompare

An offline-first Windows desktop prototype for exploring medication data, known substance interactions and source-backed passages from medicinal-product documents.

Built as an educational C#/.NET project, not a clinically validated decision-support system or certified medical device. A missing interaction record does **not** mean a combination is safe.

[Disclaimer / Ograniczenia](DISCLAIMER.md) · [Security / Bezpieczeństwo](SECURITY.md) · [Data rights review / Prawa do danych](DrugCompare/documentation/DATA_PROVENANCE.md)

**Language / Język:** [English](#english) · [Polski](#polski)

---

## English

### What is implemented

- **Interaction Checker:** active-substance lookup, known interaction severity, case history and audit. DDInter results remain separate from model output.
- **Polish Drug Registry:** product/substance autocomplete, registry details and links to ChPL documents and leaflets.
- **ICD Looker:** lookup against an imported local code dataset.
- **ChPL Navigator:** document text extraction, section/chunk ingestion and product context.
- **Evidence Assistant:** FTS5 plus local embeddings, medication-name suggestions and optional Ollama generation.
- **Cited summaries:** at most two complete source passages selected by the model, with local references such as [1], [2]. The source list below includes product, section, review status, verbatim quote and a document URL when available.
- **Local operations:** settings, SQLite backup/restore and [Database Status](DrugCompare/documentation/DATABASE_STATUS.md): resolved path, twelve table counts, observed provenance labels and strictly offline vector-cache diagnostics. Import dates are not upstream release dates; cache coverage does not verify the currently installed model digest.

Summaries are **extractive**, not unchecked medical paraphrases. They preserve complete source passages rather than trimming conditions to fit a short answer. Technical chunk IDs remain in a separate retrieved-fragment table. Unknown or unsupported medication pairs ask for clarification instead of implying safety. Working `needs_review` evidence requires explicit opt-in and remains visibly labelled.

### Architecture and names

The stack is **.NET 10, WPF, MVVM, SQLite/FTS5 and local Ollama**. SQLite is the current application database; PostgreSQL belongs to the project's history and is not a supported runtime provider in the present code.

```text
MedCompare.sln                         One solution, six projects
src/
  MedCompare.App/                       Windows WPF client
  MedCompare.Core/                      Models, contracts and RAG services
  MedCompare.Sqlite/                    SQLite adapters and database/*.sql
  MedCompare.Host/                      Read-only HTTP API for a separate snapshot
tools/MedCompare.Snapshot/              Consistent standalone snapshot exporter
tests/MedCompare.Tests/                 Deterministic and opt-in operational tests
DrugCompare/
  Start-ClinicDaddy.ps1                  Offline-first launcher
  scripts/, documentation/              Operational entrypoints and documentation
```

**MedCompare** is now the solution, project, assembly and UI name: open `MedCompare.sln`, and the desktop executable is `MedCompare.App.exe`. Code namespaces use `MedCompare.*`. The old `DrugCompare/` directory remains an operational compatibility location for scripts, documentation and ignored local configuration/data. The existing `%LocalAppData%\ClinicDaddy` profile and `CLINICDADDY_*` variables remain supported without data migration; Docker image/Compose names also remain compatible.

WPF remains a Windows process. Docker exposes a **separate read-only snapshot API**, not the WPF window or the full desktop RAG workflow. The desktop retains ownership of its own database writes. Do not mount its active database into an independent writer.

Five offline [API contract tests](DrugCompare/Backend/README.md) exercise the production route setup through an in-memory transport and synthetic SQLite copies, including query validation, readiness, sanitized failures and unchanged snapshot hashes. Fresh-clone Debug and Release checks of the local src/tools/tests layout have **203 passed, 12 operational tests skipped** each. The layout migration is not yet published; these checks do not replace a current Docker build, Scout scan or visual desktop smoke test.

See the [implementation guide](DrugCompare/Readme.md), [project layout](DrugCompare/PROJECT_LAYOUT.md) and [supporting documentation](DrugCompare/documentation/README.md).

### Running locally and offline

Open the single root [MedCompare.sln](MedCompare.sln). The following commands run from repository root.

The canonical configuration template is [DrugCompare/appsettings.example.json](DrugCompare/appsettings.example.json); the root example is a compatibility mirror checked by CI. Both use SQLite, not the historical PostgreSQL setup. Examples are not personal configuration files and must not contain credentials.

**SDK resolution:** `global.json` requires a stable .NET 10 SDK (SDK 8 or 11 alone is insufficient). With a .NET 10+ host, SDK search uses the repository-local `.dotnet/`, the running host's installation, then the existing ignored `DrugCompare/reports/dotnet10/` compatibility location. No SDK binaries are committed. A fresh clone normally uses an installed .NET 10 SDK; alternatively install it in `.dotnet/`. Run `dotnet --version` and `dotnet restore MedCompare.sln` from repository root before reopening the solution. If an IDE cached a failed restore, reload its workspace after the SDK check succeeds. This uses the documented [global.json SDK paths mechanism](https://learn.microsoft.com/en-us/dotnet/core/tools/global-json#paths), not a roll-forward to .NET 11.

Prepare a **separate copied profile** containing `data/medcompare.db`. The launcher does not discover or copy your active database, create a complete dataset from nothing, or change script execution policy.

Use `-Mode Check -DataRoot C:\MedCompareCopy -AppDirectory C:\MedCompareBuild` for a read-only prerequisite report before starting anything. Inspect its `Ready` property and `Checks`; missing cache is a warning, while missing configuration/SQL or an invalid database header is an error. It does not create files, query Ollama, prove SQLite integrity or validate clinical data. See [quick start](DrugCompare/QUICKSTART.md).

One-time developer preparation requires the .NET 10 SDK and may need network access for NuGet:

```powershell
pwsh -File .\DrugCompare\Start-ClinicDaddy.ps1 -Mode Desktop -DataRoot C:\MedCompareCopy -Prepare
```

Subsequent startup uses the existing build without restore, build or downloads:

```powershell
pwsh -File .\DrugCompare\Start-ClinicDaddy.ps1 -Mode Desktop -DataRoot C:\MedCompareCopy
```

Offline RAG additionally requires a running local Ollama, previously downloaded `qwen3:8b` and `embeddinggemma` models, and an index for the selected corpus/model/endpoint. Local lookup and interaction checking do not require Ollama. Initial model/image downloads, new document downloads and external links require network access.

For the read-only Docker API, use an already prepared local image and a standalone **copied snapshot**, without WAL/SHM sidecars:

```powershell
pwsh -File .\DrugCompare\Start-ClinicDaddy.ps1 -Mode Backend -SnapshotPath C:\Copies\snapshot.db
pwsh -File .\DrugCompare\Start-ClinicDaddy.ps1 -Mode Status
```

The backend binds to localhost:18080. Normal startup uses `--no-build --pull never`; first-time preparation is an explicit `-Prepare` action. The script checks readiness, makes a registry query and compares the snapshot hash. See [quick start](DrugCompare/QUICKSTART.md) and [Docker setup](DrugCompare/DOCKER_SETUP.md).

### Data provenance & limitations

Datasets and models are local prerequisites, not a versioned database bundled into this repository. Historical record counts are not guarantees about a fresh checkout.

| Table / corpus | Current provenance evidence | Upstream release / dump date |
| --- | --- | --- |
| `active_substances` | Prepared local exports and linked medication data; the exact upstream contribution needs a per-import manifest. | Not verified. |
| `substance_interactions` | Tested results contain records labelled DDInter 2.0. This does not identify an exact upstream dump. | Not verified. |
| `icd_codes` | A local export labelled ICD-11 PL; edition, translation provenance and redistribution terms need verification. | Not verified. |
| `polish_drug_registry_items` | Local RPL export, with registry identifiers and document URLs. | Not verified. |
| ChPL chunks | Imported product documents, with source URLs and review statuses. Import time is not document revision time. | Varies by document; verify individually. |

The last completed **isolated-copy** acceptance run indexed 195,816 unique texts covering 282,678 imported fragments. This establishes index coverage for that copy, not complete registry coverage, current source content or clinical correctness.

The earlier snapshot audit found **627,553 unique canonical local-ID pairs** without exact duplicate/reversed/self/orphan rows. This did not rule out duplicated substance identities: a later audit found 1,689 groups of two local IDs sharing DDInter identity/name. Grouping by upstream pair/source produced 160,235 groups with no severity conflicts. The current resolver handles equivalent IDs without merging rows; severity ordering is deterministic. All 65 hyphenated names passed the documented checks. See [interaction verification](DrugCompare/documentation/INTERACTION_LOOKUP.md) and the [historical snapshot manifest](DrugCompare/documentation/datasets/README.md). No clinical rows were changed.

The P0.3 review identifies [four local CSVs by SHA-256 and parsed rows](DrugCompare/documentation/datasets/local-artifacts.review.json): DDInter 160,235; medications labelled EMA 112,942; ICD 34,222; RPL 22,785. These identify local derivatives, not verified original downloads or the import chain. The ICD label is `2023-01 PRERELEASE PL`; the RPL source filename claims `20260613_6.0.0`. Neither label establishes a verified publication/download date.

Source terms differ: [DDInter 2.0](https://ddinter2.scbdd.com/terms/) publishes CC BY-NC-SA 4.0; [WHO ICD-11](https://icd.who.int/docs/icd-api/license/) specifies CC BY-ND 3.0 IGO, with separate Polish-translation evidence reviewed in the [rights register](DrugCompare/documentation/DATA_PROVENANCE.md). [EMA permissions](https://www.ema.europa.eu/en/about-us/about-website/legal-notice) require attribution and exclude third-party content; a filename labelled EMA is insufficient. RPL resource-specific terms remain unresolved. **Do not redistribute the combined database pending artifact lineage and rights clearance.** The author has not selected a code licence; neither this README nor the disclaimer grants one. Model weights and dependencies have separate terms.

The application does not implement patient-specific dosing, age/pediatric/geriatric risk assessment, renal/hepatic dose adjustment or complete food/supplement interaction coverage. Strength/route information in a registry record is not equivalent to patient-specific interaction assessment. DDInter severity is not automatically a contraindication. Text extraction has no built-in OCR; scanned PDFs may not be usable.

See [data provenance and limitations](DrugCompare/documentation/DATA_PROVENANCE.md), [DISCLAIMER.md](DISCLAIMER.md) and [SECURITY.md](SECURITY.md). Do not infer publication dates from CSV timestamps or treat an imported record as reviewed. Private vulnerability reporting was disabled when checked; the security policy explains the contact-channel limitation. Do not post patient data, secrets or vulnerability details publicly. The read-only API is not an authenticated public clinical service.

### Tests and project status

```powershell
dotnet build .\MedCompare.sln -c Release -p:IncludeBundledDatabase=false -p:IncludeLocalConfiguration=false
pwsh -File .\DrugCompare\scripts\Test-Offline.ps1
```

The routine runner clears operational flags and uses fixtures/temp databases, without production App startup or real model/import/index operations. Fresh local clone and the [first hosted Windows/.NET 10 CI run](https://github.com/Faldekk/MedCompare/actions/runs/52165098144) for commit `39bd1a1`: **172 passed, 12 operational tests skipped; build: 0 warnings/errors**. Five migrations initialize an empty schema, not a clinical dataset. The [workflow](.github/workflows/windows-offline.yml) verifies SQL tracking/output and uploads only TRX. [CI details](DrugCompare/documentation/OFFLINE_CI.md). This P0.3 documentation review did not rerun live diagnostics or open a database.

Five explicitly enabled Ollama scenarios on an isolated copy previously passed their technical expectations: three cited answers and two unresolved-name requests correctly stopped before model invocation. This is a historical result, not a model rerun during the layout migration, clinical validation or a guarantee about all questions. See [test documentation](tests/MedCompare.Tests/README.md).

Remaining work includes upstream artifact/import-chain evidence and rights clearance, selecting a code licence and private reporting channel, screenshots, broader negative cases, consistent branding and clean-Windows portable acceptance. The [portable script](DrugCompare/scripts/Publish-Portable.ps1) already exists; packaging requires an explicitly approved snapshot. Portable releases are not automatically produced by the launcher. No packaging was performed during this review.

---

## Polski

MedCompare to edukacyjny prototyp aplikacji Windows WPF na .NET 10. Umożliwia lokalne przeglądanie leków, RPL, kodów ICD, znanych interakcji i dokumentów ChPL. SQLite jest aktualną bazą aplikacji; PostgreSQL nie jest obecnie obsługiwanym trybem uruchomienia.

Do kompilacji wymagane jest stabilne **SDK .NET 10**; samo SDK 8 lub 11 nie wystarcza. `global.json` obsługuje lokalne SDK w `.dotnet/`, SDK hosta i dotychczasowe ignorowane `DrugCompare/reports/dotnet10/`. Z hostem .NET 10+ zwykłe `dotnet --version` oraz `dotnet restore MedCompare.sln` nie wymagają ręcznej zmiany PATH. Świeży klon wymaga własnej instalacji SDK 10 lub lokalnego SDK w `.dotnet/`; repo nie zawiera binariów SDK. Po wcześniejszym błędzie przywracania przeładuj workspace IDE, gdy kontrola wersji i restore już przejdą.

Evidence Assistant łączy FTS5 z lokalnymi embeddingami. Model wybiera maksymalnie dwa kompletne fragmenty do krótkiego podsumowania z odnośnikami [1], [2]. Niżej znajdują się cytowane źródła z sekcją, statusem i linkiem. To podsumowanie ekstrakcyjne, nie swobodna interpretacja medyczna. DDInter pozostaje w osobnym panelu. Źródła `needs_review` wymagają jawnego trybu roboczego i zachowują ostrzeżenie.

**Nazwy:** MedCompare to nazwa repozytorium; ClinicDaddy to obecny branding UI i katalog danych; DrugCompare to nazwy techniczne projektu, EXE i namespace'ów. Jedno główne [MedCompare.sln](MedCompare.sln) zawiera wszystkie 6 projektów.

Po wcześniejszym przygotowaniu zależności, modeli i indeksu aplikacja może działać offline. WPF pozostaje aplikacją Windows, a Docker uruchamia tylko osobne API odczytowe na kopii bazy. Launcher bez `-Prepare` niczego nie buduje ani nie pobiera. [Instrukcja uruchomienia](DrugCompare/QUICKSTART.md).

Nowy `-Mode Check` sprawdza wymagane pliki, konfigurację, runtime i nagłówek jawnej kopii bazy, nie uruchamiając aplikacji ani usług. Wynik zawiera `Ready` oraz listę błędów/ostrzeżeń; nie jest pełnym audytem SQLite ani testem modelu. Niczego nie tworzy i nie naprawia automatycznie.

### Pochodzenie danych i ograniczenia

Sprawdzono cztery lokalne CSV i zapisano ich [SHA-256 oraz liczniki](DrugCompare/documentation/datasets/local-artifacts.review.json): DDInter 160 235, leki oznaczone EMA 112 942, ICD 34 222, RPL 22 785 wierszy. Nie potwierdzono oryginalnych URL-i, dat pobrania ani wersji transformacji/importerów. `2023-01 PRERELEASE PL` oraz data `2026-06-13` w nazwie XML są etykietami artefaktów, nie samodzielnymi dowodami aktualności/pochodzenia. Import nie jest zatwierdzeniem danych.

[DDInter](https://ddinter2.scbdd.com/terms/) wskazuje CC BY-NC-SA 4.0; [WHO ICD-11](https://icd.who.int/docs/icd-api/license/) — CC BY-ND 3.0 IGO. Dla polskiego tłumaczenia znaleziono osobne urzędowe materiały wskazujące CC BY-ND 4.0, lecz nie powiązano ich z konkretnym lokalnym CSV. [EMA](https://www.ema.europa.eu/en/about-us/about-website/legal-notice) wymaga atrybucji i wyłącza materiały osób trzecich; nazwa pliku `ema_*` nie dowodzi objęcia wszystkich wierszy tymi warunkami. Szczegółowych warunków eksportu RPL nie potwierdzono. **Połączona baza nie jest zatwierdzona do redystrybucji.** Autor nadal musi wybrać licencję kodu; dokumentacja nie nadaje jej automatycznie. [Rejestr dowodów i braków](DrugCompare/documentation/DATA_PROVENANCE.md).

Program nie wykonuje indywidualnej oceny dawki, wieku, niewydolności nerek/wątroby ani pełnej analizy żywności i suplementów. Nie ma OCR. Brak wyniku nie oznacza bezpieczeństwa, severity nie jest automatycznie przeciwwskazaniem, a cytat nie jest walidacją kliniczną. Nie wpisuj danych pacjentów. [DISCLAIMER.md](DISCLAIMER.md) opisuje ograniczenia; [SECURITY.md](SECURITY.md) — granice systemu i zgłaszanie. Prywatne raportowanie GitHub było wyłączone podczas sprawdzenia; nie publikuj szczegółów podatności ani baz w issues. Nie zmieniano ustawień repozytorium.

[Stan bazy](DrugCompare/documentation/DATABASE_STATUS.md) pokazuje rozstrzygniętą ścieżkę, 12 liczników tabel, etykiety pochodzenia i diagnostykę lokalnego indeksu bez Ollama. Brak tabeli nie jest zerem, data importu nie jest datą publikacji, a cache innej kopii nie jest pokryciem tej bazy. Nowa lokalna regresja: 198 zaliczonych, 12 operacyjnych pominiętych; hashe sprawdzonej kopii bazy i indeksu bez zmian.

[Pierwszy hosted CI Windows/.NET 10](https://github.com/Faldekk/MedCompare/actions/runs/52165098144) dla `39bd1a1` przeszedł: **172 zaliczone, 12 operacyjnych pominiętych, build 0 błędów/ostrzeżeń**. Wcześniejszy audyt kopii: 627 553 unikalne pary lokalnych ID; równoważne ID DDInter są rozpoznawane bez scalania bazy, a 65 nazw z myślnikami przeszło próby. To historyczne wyniki konkretnej kopii, nie nowy audyt aktywnych danych ani walidacja kliniczna. W P0.3 nie otwierano baz, nie uruchamiano Ollama i nie pakowano aplikacji. [Schemat](DrugCompare/database/README.md) · [architektura](DrugCompare/Readme.md) · [plan](DrugCompare/FINISHING_PLAN.md).

---

This educational prototype is not a substitute for professional judgement, current product documentation or a validated clinical system. Do not submit identifiable patient information to an unapproved local or remote model endpoint.
