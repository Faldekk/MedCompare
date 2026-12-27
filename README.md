# MedCompare

An offline-first Windows desktop prototype for exploring medication data, known substance interactions and source-backed passages from medicinal-product documents.

Built as an educational C#/.NET project, not a clinically validated decision-support system or certified medical device. A missing interaction record does **not** mean a combination is safe.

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
- **Local operations:** settings, SQLite backup/restore and source/vector-index diagnostics.

Summaries are **extractive**, not unchecked medical paraphrases. They preserve complete source passages rather than trimming conditions to fit a short answer. Technical chunk IDs remain in a separate retrieved-fragment table. Unknown or unsupported medication pairs ask for clarification instead of implying safety. Working `needs_review` evidence requires explicit opt-in and remains visibly labelled.

### Architecture and names

The stack is **.NET 10, WPF, MVVM, SQLite/FTS5 and local Ollama**. SQLite is the current application database; PostgreSQL belongs to the project's history and is not a supported runtime provider in the present code.

```text
DrugCompare.sln                         One solution, six projects
DrugCompare/
  DrugCompare.csproj                    Windows WPF client
  Backend/Core/                         Shared models, contracts and RAG services
  Backend/Sqlite/                       Shared SQLite adapters
  Backend/Host/                         Read-only HTTP API for a separate snapshot
  Backend/Snapshot/                     Consistent standalone snapshot exporter
  DrugCompare.Tests/                    Deterministic and opt-in operational tests
  Features/, Application/, Infrastructure/
  Start-ClinicDaddy.ps1                  Offline-first launcher
```

**MedCompare** is the repository/portfolio name. **ClinicDaddy** remains the desktop branding and local-data directory; **DrugCompare** remains the solution, project, executable and namespace name. These identify the same project, not three separate applications. A technical rename is planned separately; no namespace migration is implied by this README.

WPF remains a Windows process. Docker exposes a **separate read-only snapshot API**, not the WPF window or the full desktop RAG workflow. The desktop retains ownership of its own database writes. Do not mount its active database into an independent writer.

See the [implementation guide](DrugCompare/Readme.md), [project layout](DrugCompare/PROJECT_LAYOUT.md) and [supporting documentation](DrugCompare/documentation/README.md).

### Running locally and offline

Open the single root [DrugCompare.sln](DrugCompare.sln). The following commands run from repository root.

Prepare a **separate copied profile** containing `data/medcompare.db`. The launcher does not discover or copy your active database, create a complete dataset from nothing, or change script execution policy.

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

The read-only audit of the identified snapshot found **627,553 records and 627,553 unique canonical pairs**, with no duplicate/reversed/self/orphan rows or conflicting severities. A 100-pair repository sample agreed between A–B and B–A. The same audit found **65 of 3,628 stored substance keys** inconsistent with the current hyphen-to-space name fallback. The ID query also lacks deterministic conflict ordering; a clean snapshot does not remove that code-level weakness. See the [versioned external manifest](DrugCompare/documentation/datasets/README.md) and [prioritized repair plan](DrugCompare/FINISHING_PLAN.md). No clinical rows were changed.

Published [DDInter 2.0 terms](https://ddinter2.scbdd.com/terms/) specify CC BY-NC-SA 4.0. This does not identify the exact local source files or grant unrestricted redistribution rights for the combined database; other source terms and the code licence remain separate decisions.

The application does not implement patient-specific dosing, age/pediatric/geriatric risk assessment, renal/hepatic dose adjustment or complete food/supplement interaction coverage. Strength/route information in a registry record is not equivalent to patient-specific interaction assessment. DDInter severity is not automatically a contraindication. Text extraction has no built-in OCR; scanned PDFs may not be usable.

See [data provenance and limitations](DrugCompare/documentation/DATA_PROVENANCE.md) for missing evidence and the planned manifest. Do not infer publication dates from CSV timestamps or treat an imported record as reviewed.

### Tests and project status

```powershell
dotnet build .\DrugCompare.sln -c Release -p:IncludeBundledDatabase=false -p:IncludeLocalConfiguration=false
pwsh -File .\DrugCompare\scripts\Test-Offline.ps1
```

The routine runner clears operational flags and does not request real model calls, imports or indexing. It uses fixtures and temporary databases. The WPF resource/layout test loads the shared theme without running production database startup. Fresh local candidate clone on SDK 10.0.405: **172 passed, 12 operational tests skipped**, all six projects built. Five schema migrations initialize an empty database without clinical seed data. [Schema and repeatable clean-clone verification](DrugCompare/database/README.md). The new [Windows offline CI workflow](.github/workflows/windows-offline.yml) uses SDK 10, verifies tracked/distributed SQL, and uploads only TRX reports. [CI details](DrugCompare/documentation/OFFLINE_CI.md). The local script passed; a hosted GitHub Actions run remains unverified until these changes are pushed.

Five explicitly enabled Ollama scenarios on an isolated copy passed their technical expectations: three cited answers and two unresolved-name requests correctly stopped before model invocation. This is not a clinical validation or a guarantee about all questions. See [test documentation](DrugCompare/DrugCompare.Tests/README.md).

Remaining work includes verified dataset manifests/licences, the first hosted CI run, screenshots, broader negative cases, consistent branding and clean-Windows portable acceptance. The [portable script](DrugCompare/scripts/Publish-Portable.ps1) already exists; packaging requires an explicit verified snapshot. Portable releases are not automatically produced by the launcher.

---

## Polski

MedCompare to edukacyjny prototyp aplikacji Windows WPF na .NET 10. Umożliwia lokalne przeglądanie leków, RPL, kodów ICD, znanych interakcji i dokumentów ChPL. SQLite jest aktualną bazą aplikacji; PostgreSQL nie jest obecnie obsługiwanym trybem uruchomienia.

Evidence Assistant łączy FTS5 z lokalnymi embeddingami. Model wybiera maksymalnie dwa kompletne fragmenty do krótkiego podsumowania z odnośnikami [1], [2]. Niżej znajdują się cytowane źródła z sekcją, statusem i linkiem. To podsumowanie ekstrakcyjne, nie swobodna interpretacja medyczna. DDInter pozostaje w osobnym panelu. Źródła `needs_review` wymagają jawnego trybu roboczego i zachowują ostrzeżenie.

**Nazwy:** MedCompare to nazwa repozytorium; ClinicDaddy to obecny branding UI i katalog danych; DrugCompare to nazwy techniczne projektu, EXE i namespace'ów. Jedno główne [DrugCompare.sln](DrugCompare.sln) zawiera wszystkie 6 projektów.

Po wcześniejszym przygotowaniu zależności, modeli i indeksu aplikacja może działać offline. WPF pozostaje aplikacją Windows, a Docker uruchamia tylko osobne API odczytowe na kopii bazy. Launcher bez `-Prepare` niczego nie buduje ani nie pobiera. [Instrukcja uruchomienia](DrugCompare/QUICKSTART.md).

### Pochodzenie danych i ograniczenia

Dokładne daty dumpów, wydania i warunki redystrybucji lokalnych datasetów **nie są jeszcze potwierdzone manifestem**. Import nie potwierdza aktualności ani poprawności danych. Kod obsługuje zapytania A–B/B–A, ale nie jest to dowód, że baza nie zawiera duplikatów. Nie powtarzamy historycznej liczby rekordów jako bieżącego wyniku audytu.

Program nie wykonuje indywidualnej oceny dawki, wieku, niewydolności nerek/wątroby ani pełnej analizy żywności i suplementów. Nie ma wbudowanego OCR. Brak wyniku nie oznacza bezpieczeństwa, a poziom severity nie jest automatycznie przeciwwskazaniem. [Szczegóły pochodzenia i braków](DrugCompare/documentation/DATA_PROVENANCE.md).

Świeży lokalny klon kandydata na SDK 10.0.405: **172 testy zaliczone, 12 operacyjnych pominiętych**, build wszystkich 6 projektów i 5 migracji pustej bazy przeszły. Dodano Windows GitHub Actions i wspólny [skrypt CI offline](DrugCompare/documentation/OFFLINE_CI.md); run hostowany czeka na publikację zmian. Audyt kopii potwierdził 627 553 unikalne pary lokalnych ID; po rozpoznaniu równoważnych ID DDInter wszystkie 65 nazw z myślnikami przeszło próby dopasowania, bez scalania bazy. Rzeczywista Ollama przeszła wcześniej 5 scenariuszy technicznych na izolowanej kopii — nie była uruchamiana podczas CI. Nie jest to walidacja kliniczna. [Schemat i test świeżego klona](DrugCompare/database/README.md) · [architektura](DrugCompare/Readme.md) · [plan dalszych prac](DrugCompare/FINISHING_PLAN.md).

---

This educational prototype is not a substitute for professional judgement, current product documentation or a validated clinical system. Do not submit identifiable patient information to an unapproved local or remote model endpoint.
