# Dokumentacja uzupełniająca / Supporting documentation

Dokumentacja produktu jest oddzielona od planów i historycznych notatek agentów:

- `architecture/` — budowa i odpowiedzialności projektów.
- `guides/` — instrukcje uruchamiania.
- `data/` — schemat, pochodzenie, ograniczenia i manifesty danych.
- `development/` — testy oraz diagnostyka.
- `plans/` — lista dalszych prac; nie kod ani instrukcja startu.
- `checkpoints/` — historyczne raporty i punkty wznowienia; nie bieżące gwarancje.

Current product documentation is separate from agent roadmaps/checkpoints. Start with the root README and guides; execution reports and machine-specific notes belong in ignored `.local/reports/`.

- [Start WPF i Dockera / Quick start](guides/QUICKSTART.md)
- [Architektura / Architecture](architecture/IMPLEMENTATION.md)
- [Lokalizacja interfejsu PL/EN / UI localization](architecture/LOCALIZATION.md)
- [Docker](guides/DOCKER_SETUP.md)
- [Plan dalszych prac / Remaining work](plans/FINISHING_PLAN.md)
- [Drug Explorer / RPL → Checker, wspólne API i historia Git](plans/DRUG_EXPLORER_API_ROADMAP.md)
- [Globalne mapowanie RPL i jakość PDF / OCR](plans/GLOBAL_MAPPING_AND_PDF_QUALITY.md)
- [Import słownika ChEBI na nowej kopii / ChEBI mapping workflow](guides/RPL_CHEBI_MAPPING.md)
- [Klasyfikacja braków i URPL/FDA UNII / Additional exact ingredient mappings](guides/RPL_URPL_UNII_MAPPING.md)
- [PubChem/FDA: pełna zgodność struktur / Exact structure mapping](guides/RPL_PUBCHEM_MAPPING.md)
- [Sole i hydraty: oddzielne dowody / Distinct chemical-form evidence](guides/RPL_CHEMICAL_FORMS.md)
- [ICD-11: PL prerelease i EN / Language-separated import](data/ICD11_PL_EN.md)
- [Układ projektu / Project layout](architecture/PROJECT_LAYOUT.md)
- [Pochodzenie danych i ograniczenia / Data provenance & limitations](data/DATA_PROVENANCE.md)
- [Manifest audytowanej kopii i narzędzie audytu](data/datasets/README.md)
- [Windows / .NET 10 — offline CI i świeży klon](development/OFFLINE_CI.md)
- [Regresja offline i oddzielne próby RAG / Regression and copy-only RAG checks](development/REGRESSION_AND_RAG.md)
- [Database Status — ścieżki, pochodzenie i wektory offline](development/DATABASE_STATUS.md)
- [Polityka bezpieczeństwa / Security policy](../SECURITY.md)
- [Ograniczenia produktu / Disclaimer](../DISCLAIMER.md)
- [Lokalne artefakty danych — hashe i liczniki](data/datasets/local-artifacts.review.json)

Raporty techniczne i punkty wznowienia / Technical checks and checkpoints:

- [Pełny indeks kopii — zakończony](checkpoints/PREVIEW_INDEX_CHECKPOINT.md)
- [Diagnostyka źródeł i wektorów](checkpoints/RAG_INDEX_DIAGNOSTIC.md)
- [Kontrola bazy i RAG](checkpoints/DATABASE_RAG_CHECK.md)
- [Docker Scout — historyczne wyniki i lista poprawek](checkpoints/DOCKER_SCOUT_FIXES.md)
- [Odbiór portable .NET 10](checkpoints/PORTABLE_ACCEPTANCE.md)
- [Odświeżenie UI](checkpoints/UI_REFRESH.md)

Pliki checkpointów zawierają historyczne ścieżki poleceń i raportów. Nie są aktualną instrukcją startu; do uruchamiania używaj QUICKSTART. Lokalne dane, modele, backupy, ZIP-y i raporty wykonania nie są wersjonowane.
