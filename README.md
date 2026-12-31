# MedCompare

An offline-first Windows desktop prototype for exploring medication data, known substance interactions and source-backed passages from medicinal-product documents.

Built as an educational C#/.NET project, not a clinically validated decision-support system or certified medical device. A missing interaction record does **not** mean a combination is safe.

[Disclaimer / Ograniczenia](DISCLAIMER.md) · [Security / Bezpieczeństwo](SECURITY.md) · [Data rights review / Prawa do danych](docs/data/DATA_PROVENANCE.md)

Optional offline scanned-PDF fallback / Opcjonalny lokalny OCR skanów PDF: [setup and limitations / konfiguracja i ograniczenia](docs/guides/OFFLINE_OCR.md). Requires local Poppler and Tesseract with PL/EN models; no automatic corpus reimport or approval.

**Language / Język:** [English](#english) · [Polski](#polski)

---

## English

### What is implemented

- **Interaction Checker:** active-substance lookup, known interaction severity, case history and audit. DDInter results remain separate from model output.
- **Polish Drug Registry:** autocomplete, registry details and document links. Full-composition preview and explicit confirmation can transfer a resolved product into Interaction Checker. Ambiguous/unmapped components block transfer; confirmation rechecks catalog identity. Interaction checks still require a separate click.
- **Salt/hydrate preview:** [separate chemical-form relationships](docs/guides/RPL_CHEMICAL_FORMS.md), not ordinary aliases. On an isolated enriched copy, 22 names / 1,339 complete product previews require a dedicated acknowledgement and fresh fingerprint check before Checker handoff. Form, parent and source remain visible; no clinical equivalence or dosage claim.
- **ICD Looker:** lookup against an imported local code dataset.
- **PL/EN desktop UI:** language selection in Settings covers screens, dialogs and dynamic diagnostics. Existing status messages and application-owned RAG headings update without repeating database/model operations. ICD data language is independent; documents, quotations, source identifiers and model prose are not automatically translated. [Localization architecture](docs/architecture/LOCALIZATION.md).
- **ChPL Navigator:** document text extraction, section/chunk ingestion and product context.
- **Evidence Assistant:** FTS5 plus local embeddings, medication-name suggestions and optional Ollama generation.
- **Cited summaries:** at most two complete source passages selected by the model, with local references such as [1], [2]. The source list below includes product, section, review status, verbatim quote and a document URL when available.
- **Local operations:** settings, SQLite backup/restore and [Database Status](docs/development/DATABASE_STATUS.md): resolved path, twelve table counts, observed provenance labels and strictly offline vector-cache diagnostics. Import dates are not upstream release dates; cache coverage does not verify the currently installed model digest.

Summaries are **extractive**, not unchecked medical paraphrases. They preserve complete source passages rather than trimming conditions to fit a short answer. Technical chunk IDs remain in a separate retrieved-fragment table. Unknown or unsupported medication pairs ask for clarification instead of implying safety. `needs_review` evidence is included by default without manual chunk approval and remains visibly labelled; rejected evidence is excluded and citations are validated. An explicit `Rag:AllowNeedsReview=false` configuration opts into the stricter review-only mode.

### Architecture and names

**Latest separate-copy mapping:** after [URPL + FDA UNII](docs/guides/RPL_URPL_UNII_MAPPING.md), [PubChem/FDA full-structure verification](docs/guides/RPL_PUBCHEM_MAPPING.md) adds **183 names / 353 aliases**. Fully resolved products increase from 6,983 to **8,695** (+1,712); 1,707 remain partial and **3,747 ingredient names remain unmapped**. Backup hash, integrity, foreign keys and preservation of previous matches are checked. Qualified forms and prior ambiguity stay blocked. No active-profile replacement, OCR, model call or vector rebuild; no clinical completeness claim.

The stack is **.NET 10, WPF, MVVM, SQLite/FTS5 and local Ollama**. SQLite is the current application database; PostgreSQL belongs to the project's history and is not a supported runtime provider in the present code.

```text
MedCompare.sln                         One solution, seven projects
src/
  MedCompare.App/                       Windows WPF client
  MedCompare.Core/                      Models, contracts and RAG services
  MedCompare.Sqlite/                    SQLite adapters and database/*.sql
  MedCompare.Host/                      Read-only HTTP API for a separate snapshot
tools/MedCompare.Snapshot/              Consistent standalone snapshot exporter
tools/MedCompare.Launcher/              VS Code / Explorer copy launcher (.NET, no PowerShell policy changes)
tests/MedCompare.Tests/                 Deterministic and opt-in operational tests
scripts/                               Launcher, build and verification scripts
deploy/docker/                         Dockerfile and Compose files
docs/architecture/, guides/, data/      Product and technical documentation
docs/development/                      Test and diagnostic instructions
docs/plans/, checkpoints/              Roadmaps and historical agent notes
.local/                                Ignored local data/config/reports/archive
```

**MedCompare** is the solution, project, assembly and UI name: open `MedCompare.sln`, and the desktop executable is `MedCompare.App.exe`. Code namespaces use `MedCompare.*`. The legacy `DrugCompare/` directory has been removed. Operational files now live in `scripts/` and `deploy/docker/`; documentation is grouped by purpose in `docs/`. Local material is ignored under `.local/`. The existing `%LocalAppData%\ClinicDaddy` profile and `CLINICDADDY_*` variables remain supported without active-profile migration; Docker image/Compose names remain compatible.

WPF remains a Windows process. Docker exposes a **separate read-only snapshot API**, not the WPF window or the full desktop RAG workflow. The desktop retains ownership of its own database writes. Do not mount its active database into an independent writer.

Five offline [API contract tests](docs/architecture/BACKEND.md) exercise production routes through an in-memory transport and synthetic SQLite copies. The latest local Release regression has **384 passed / 0 failed**, with operational/live tests explicitly excluded, an earlier **48-test localization/retrieval subset repeated twice** and **5 Python vocabulary tests passed**. Build: no warnings/errors. [Verification scope and separate-copy RAG checks](docs/development/REGRESSION_AND_RAG.md). These checks do not replace a current Docker build, Scout scan, clinical review or visual desktop smoke test.

**Ingredient mapping is incomplete:** a full audit found 83 of 22,785 RPL products fully resolvable in the baseline snapshot. The [ChEBI 258 exact-identity import](docs/guides/RPL_CHEBI_MAPPING.md) added 355 names / 691 alias rows on a **new copy**, increasing fully resolved products to 4,709, with 1,594 partial. The original source remains an unchanged backup; the active desktop profile was not replaced. Unreviewed, ambiguous and unsupported names remain explicit. Ingredient-identity coverage is separate from document/vector coverage. ChEBI attribution: EMBL-EBI, release 258, CC BY 4.0; [source metadata](docs/data/datasets/chebi-258.manifest.json).

See the [implementation guide](docs/architecture/IMPLEMENTATION.md), [project layout](docs/architecture/PROJECT_LAYOUT.md) and [supporting documentation](docs/README.md).

### Running locally and offline

Open the single root [MedCompare.sln](MedCompare.sln). The following commands run from repository root.

The single canonical configuration template is [appsettings.example.json](appsettings.example.json). Optional developer overrides live in ignored `.local/appsettings.json`; an optional local seed lives in `.local/data/medcompare.db`. Neither belongs in Git. The launcher still requires an explicitly selected copied profile.

**SDK resolution:** `global.json` requires a stable .NET 10 SDK. Search uses ignored `.dotnet/` and the host installation; no SDK binaries are committed. A fresh clone requires an installed .NET 10 SDK or a local installation in `.dotnet/`. Run `dotnet --version` and `dotnet restore MedCompare.sln` from repository root. See the [global.json SDK paths mechanism](https://learn.microsoft.com/en-us/dotnet/core/tools/global-json#paths).

Prepare a **separate copied profile** containing `data/medcompare.db`. The launcher does not discover or copy your active database, create a complete dataset from nothing, or change script execution policy.

Use `-Mode Check -DataRoot C:\MedCompareCopy -AppDirectory C:\MedCompareBuild` for a read-only prerequisite report before starting anything. Inspect its `Ready` property and `Checks`; missing cache is a warning, while missing configuration/SQL or an invalid database header is an error. It does not create files, query Ollama, prove SQLite integrity or validate clinical data. See [quick start](docs/guides/QUICKSTART.md).

One-time developer preparation requires the .NET 10 SDK and may need network access for NuGet:

```powershell
pwsh -File .\scripts\Start-ClinicDaddy.ps1 -Mode Desktop -DataRoot C:\MedCompareCopy -Prepare
```

Subsequent startup uses the existing build without restore, build or downloads:

```powershell
pwsh -File .\scripts\Start-ClinicDaddy.ps1 -Mode Desktop -DataRoot C:\MedCompareCopy
```

Offline RAG additionally requires a running local Ollama, previously downloaded `qwen3:8b` and `embeddinggemma` models, and an index for the selected corpus/model/endpoint. Local lookup and interaction checking do not require Ollama. Initial model/image downloads, new document downloads and external links require network access.

For the read-only Docker API, use an already prepared local image and a standalone **copied snapshot**, without WAL/SHM sidecars:

```powershell
pwsh -File .\scripts\Start-ClinicDaddy.ps1 -Mode Backend -SnapshotPath C:\Copies\snapshot.db
pwsh -File .\scripts\Start-ClinicDaddy.ps1 -Mode Status
```

The backend binds to localhost:18080. Normal startup uses `--no-build --pull never`; first-time preparation is an explicit `-Prepare` action. The script checks readiness, makes a registry query and compares the snapshot hash. See [quick start](docs/guides/QUICKSTART.md) and [Docker setup](docs/guides/DOCKER_SETUP.md).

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

The earlier snapshot audit found **627,553 unique canonical local-ID pairs** without exact duplicate/reversed/self/orphan rows. This did not rule out duplicated substance identities: a later audit found 1,689 groups of two local IDs sharing DDInter identity/name. Grouping by upstream pair/source produced 160,235 groups with no severity conflicts. The current resolver handles equivalent IDs without merging rows; severity ordering is deterministic. All 65 hyphenated names passed the documented checks. See [interaction verification](docs/development/INTERACTION_LOOKUP.md) and the [historical snapshot manifest](docs/data/datasets/README.md). No clinical rows were changed.

The P0.3 review identifies [four local CSVs by SHA-256 and parsed rows](docs/data/datasets/local-artifacts.review.json): DDInter 160,235; medications labelled EMA 112,942; ICD 34,222; RPL 22,785. These identify local derivatives, not verified original downloads or the import chain. The ICD label is `2023-01 PRERELEASE PL`; the RPL source filename claims `20260613_6.0.0`. Neither label establishes a verified publication/download date.

Source terms differ: [DDInter 2.0](https://ddinter2.scbdd.com/terms/) publishes CC BY-NC-SA 4.0; [WHO ICD-11](https://icd.who.int/docs/icd-api/license/) specifies CC BY-ND 3.0 IGO, with separate Polish-translation evidence reviewed in the [rights register](docs/data/DATA_PROVENANCE.md). [EMA permissions](https://www.ema.europa.eu/en/about-us/about-website/legal-notice) require attribution and exclude third-party content; a filename labelled EMA is insufficient. RPL resource-specific terms remain unresolved. **Do not redistribute the combined database pending artifact lineage and rights clearance.** The author has not selected a code licence; neither this README nor the disclaimer grants one. Model weights and dependencies have separate terms.

The application does not implement patient-specific dosing, age/pediatric/geriatric risk assessment, renal/hepatic dose adjustment or complete food/supplement interaction coverage. Strength/route information in a registry record is not equivalent to patient-specific interaction assessment. DDInter severity is not automatically a contraindication. Text extraction has no built-in OCR; scanned PDFs may not be usable.

See [data provenance and limitations](docs/data/DATA_PROVENANCE.md), [DISCLAIMER.md](DISCLAIMER.md) and [SECURITY.md](SECURITY.md). Do not infer publication dates from CSV timestamps or treat an imported record as reviewed. Private vulnerability reporting was disabled when checked; the security policy explains the contact-channel limitation. Do not post patient data, secrets or vulnerability details publicly. The read-only API is not an authenticated public clinical service.

### Tests and project status

```powershell
dotnet build .\MedCompare.sln -c Release -p:IncludeBundledDatabase=false -p:IncludeLocalConfiguration=false
pwsh -File .\scripts\Test-Offline.ps1
```

The routine runner clears operational flags and uses fixtures/temp databases, without production App startup or real model/import/index operations. Fresh local clone and the [first hosted Windows/.NET 10 CI run](https://github.com/Faldekk/MedCompare/actions/runs/52165098144) for commit `39bd1a1`: **172 passed, 12 operational tests skipped; build: 0 warnings/errors**. Five migrations initialize an empty schema, not a clinical dataset. The [workflow](.github/workflows/windows-offline.yml) verifies SQL tracking/output and uploads only TRX. [CI details](docs/development/OFFLINE_CI.md). This P0.3 documentation review did not rerun live diagnostics or open a database.

Five explicitly enabled Ollama scenarios on an isolated copy previously passed their technical expectations: three cited answers and two unresolved-name requests correctly stopped before model invocation. This is a historical result, not a model rerun during the layout migration, clinical validation or a guarantee about all questions. See [test documentation](tests/MedCompare.Tests/README.md).

Remaining work includes upstream artifact/import-chain evidence and rights clearance, selecting a code licence and private reporting channel, screenshots, broader negative cases, consistent branding and clean-Windows portable acceptance. The [portable script](scripts/Publish-Portable.ps1) already exists; packaging requires an explicitly approved snapshot. Portable releases are not automatically produced by the launcher. No packaging was performed during this review.

---

## Polski

**Sole i hydraty:** [osobny podgląd postaci i powiązania z DDInter](docs/guides/RPL_CHEMICAL_FORMS.md), bez zwykłych aliasów. Na wzbogaconej kopii 22 nazwy / 1339 kompletnych produktów wymagają zaznaczenia potwierdzenia i ponownej kontroli fingerprintu przed przekazaniem do Checkera. Postać, rodzic i źródło pozostają widoczne. Nie oznacza to równoważności klinicznej ani dawki; aktywna baza nie jest automatycznie zmieniana.

MedCompare to edukacyjny prototyp aplikacji Windows WPF na .NET 10. Umożliwia lokalne przeglądanie leków, RPL, kodów ICD, znanych interakcji i dokumentów ChPL. SQLite jest aktualną bazą aplikacji; PostgreSQL nie jest obecnie obsługiwanym trybem uruchomienia.

**Interfejs PL/EN:** przełącznik w Ustawieniach obejmuje ekrany, dialogi i dynamiczne komunikaty diagnostyczne. Statusy oraz nagłówki odpowiedzi RAG odświeżają się bez ponawiania operacji bazy/modelu. Język danych ICD wybiera się osobno. Dokumenty, cytaty, identyfikatory źródeł i tekst modelu pozostają w języku oryginału. [Architektura lokalizacji](docs/architecture/LOCALIZATION.md).

Do kompilacji wymagane jest stabilne **SDK .NET 10**. `global.json` obsługuje ignorowane `.dotnet/` i SDK hosta. Stary katalog `DrugCompare/` usunięto: kod jest w `src/`, skrypty w `scripts/`, Docker w `deploy/docker/`, a dokumentacja w `docs/`. Plany i notatki agentów są osobno w `docs/plans/` i `docs/checkpoints/`; lokalne dane, konfiguracja i archiwum pozostałości są w ignorowanym `.local/`. Nie zmieniono aktywnego profilu aplikacji.

Evidence Assistant łączy FTS5 z lokalnymi embeddingami. Model wybiera maksymalnie dwa kompletne fragmenty do krótkiego podsumowania z odnośnikami [1], [2]. Niżej znajdują się cytowane źródła z sekcją, statusem i linkiem. To podsumowanie ekstrakcyjne, nie swobodna interpretacja medyczna. DDInter pozostaje w osobnym panelu. Źródła `needs_review` są domyślnie używane bez ręcznego zatwierdzania chunków; status i ostrzeżenie pozostają widoczne. `rejected` nadal są wykluczone, cytowania weryfikowane.

**Nazwy:** MedCompare to repozytorium, solution, projekty, namespace i UI; klient to `MedCompare.App.exe`. ClinicDaddy pozostało w ścieżce profilu i zmiennych zgodności. Jedno [MedCompare.sln](MedCompare.sln) zawiera siedem projektów.

**Mapowanie składu jest niekompletne:** cały katalog obejmuje 22 785 produktów. Po ChEBI i URPL/FDA kolejna **nowa kopia** z [PubChem/FDA](docs/guides/RPL_PUBCHEM_MAPPING.md) zyskała **183 nazwy / 353 aliasy**. Pełne rozpoznanie wzrosło z 6983 do **8695 produktów** (+1712); częściowe wynosi 1707. Zostało **3747 nazw składników**. Dokładne synonimy, globalne wyszukanie pełnej nazwy i pełny InChIKey muszą być zgodne; kwalifikowane postacie i wcześniejsze konflikty pozostają zablokowane. Bez OCR, modelu ani przebudowy wektorów. Integralność, FK i niezmienność backupu sprawdzone; aktywny profil bez zmian. Pokrycie substancji nie jest pokryciem dokumentów/wektorów ani walidacją kliniczną. Licencje poszczególnych źródeł nie uprawniają automatycznie do dystrybucji całej bazy.

Po wcześniejszym przygotowaniu zależności, modeli i indeksu aplikacja może działać offline. WPF pozostaje aplikacją Windows, a Docker uruchamia tylko osobne API odczytowe na kopii bazy. Launcher bez `-Prepare` niczego nie buduje ani nie pobiera. [Instrukcja uruchomienia](docs/guides/QUICKSTART.md).

Nowy `-Mode Check` sprawdza wymagane pliki, konfigurację, runtime i nagłówek jawnej kopii bazy, nie uruchamiając aplikacji ani usług. Wynik zawiera `Ready` oraz listę błędów/ostrzeżeń; nie jest pełnym audytem SQLite ani testem modelu. Niczego nie tworzy i nie naprawia automatycznie.

### Pochodzenie danych i ograniczenia

Sprawdzono cztery lokalne CSV i zapisano ich [SHA-256 oraz liczniki](docs/data/datasets/local-artifacts.review.json): DDInter 160 235, leki oznaczone EMA 112 942, ICD 34 222, RPL 22 785 wierszy. Nie potwierdzono oryginalnych URL-i, dat pobrania ani wersji transformacji/importerów. `2023-01 PRERELEASE PL` oraz data `2026-06-13` w nazwie XML są etykietami artefaktów, nie samodzielnymi dowodami aktualności/pochodzenia. Import nie jest zatwierdzeniem danych.

[DDInter](https://ddinter2.scbdd.com/terms/) wskazuje CC BY-NC-SA 4.0; [WHO ICD-11](https://icd.who.int/docs/icd-api/license/) — CC BY-ND 3.0 IGO. Dla polskiego tłumaczenia znaleziono osobne urzędowe materiały wskazujące CC BY-ND 4.0, lecz nie powiązano ich z konkretnym lokalnym CSV. [EMA](https://www.ema.europa.eu/en/about-us/about-website/legal-notice) wymaga atrybucji i wyłącza materiały osób trzecich; nazwa pliku `ema_*` nie dowodzi objęcia wszystkich wierszy tymi warunkami. Szczegółowych warunków eksportu RPL nie potwierdzono. **Połączona baza nie jest zatwierdzona do redystrybucji.** Autor nadal musi wybrać licencję kodu; dokumentacja nie nadaje jej automatycznie. [Rejestr dowodów i braków](docs/data/DATA_PROVENANCE.md).

Program nie wykonuje indywidualnej oceny dawki, wieku, niewydolności nerek/wątroby ani pełnej analizy żywności i suplementów. Nie ma OCR. Brak wyniku nie oznacza bezpieczeństwa, severity nie jest automatycznie przeciwwskazaniem, a cytat nie jest walidacją kliniczną. Nie wpisuj danych pacjentów. [DISCLAIMER.md](DISCLAIMER.md) opisuje ograniczenia; [SECURITY.md](SECURITY.md) — granice systemu i zgłaszanie. Prywatne raportowanie GitHub było wyłączone podczas sprawdzenia; nie publikuj szczegółów podatności ani baz w issues. Nie zmieniano ustawień repozytorium.

[Stan bazy](docs/development/DATABASE_STATUS.md) pokazuje rozstrzygniętą ścieżkę, 12 liczników tabel, etykiety pochodzenia i diagnostykę lokalnego indeksu bez Ollama. Brak tabeli nie jest zerem, data importu nie jest datą publikacji, a cache innej kopii nie jest pokryciem tej bazy. Historyczny odbiór tego modułu: 198 zaliczonych, 12 operacyjnych pominiętych; hashe sprawdzonej kopii bazy i indeksu bez zmian. Najnowsza [regresja offline](docs/development/REGRESSION_AND_RAG.md): **384/384**, wcześniejsze dwie powtórki zestawu **48/48** i Python **5/5**, build bez ostrzeżeń/błędów. Rzeczywiste próby Ollama są oddzielne od testów offline i odbywają się wyłącznie na kopiach.

[Pierwszy hosted CI Windows/.NET 10](https://github.com/Faldekk/MedCompare/actions/runs/52165098144) dla `39bd1a1` przeszedł: **172 zaliczone, 12 operacyjnych pominiętych, build 0 błędów/ostrzeżeń**. Wcześniejszy audyt kopii: 627 553 unikalne pary lokalnych ID; równoważne ID DDInter są rozpoznawane bez scalania bazy, a 65 nazw z myślnikami przeszło próby. To historyczne wyniki konkretnej kopii, nie nowy audyt aktywnych danych ani walidacja kliniczna. W P0.3 nie otwierano baz, nie uruchamiano Ollama i nie pakowano aplikacji. [Schemat](docs/data/SCHEMA.md) · [architektura](docs/architecture/IMPLEMENTATION.md) · [plan](docs/plans/FINISHING_PLAN.md).

---

This educational prototype is not a substitute for professional judgement, current product documentation or a validated clinical system. Do not submit identifiable patient information to an unapproved local or remote model endpoint.
