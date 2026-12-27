# Security policy / Polityka bezpieczeństwa

## Reporting / Zgłaszanie

Please do not publish secrets, patient data, private database files or actionable vulnerability details in public issues. Report with a commit SHA, affected component, impact and a minimal synthetic reproduction; redact paths, tokens and logs.

GitHub private vulnerability reporting was **disabled when checked on 2026-12-27**. No dedicated private email, encryption key, response SLA or backport policy has been published. Until a private channel is confirmed, ask the [maintainer](https://github.com/Faldekk) for one with a non-sensitive contact request; do not attach vulnerability details publicly. The [GitHub advisory form](https://github.com/Faldekk/MedCompare/security/advisories/new) is an option only if reporting is subsequently enabled. Enabling it is a separate repository-owner action, not performed by this document.

Nie publikuj danych pacjentów, sekretów, baz ani szczegółów umożliwiających wykorzystanie podatności. Prywatne raportowanie GitHub było wyłączone w dniu sprawdzenia. Najpierw uzgodnij prywatny kanał z opiekunem; publiczna prośba o kontakt nie powinna zawierać opisu podatności. Zwykłe błędy danych można zgłaszać w issues wyłącznie na syntetycznych, niesensytywnych przykładach.

## System and scope / Zakres

MedCompare is an educational .NET 10 prototype. This policy covers the repository root and descendants: WPF (`DrugCompare/`), shared SQLite adapters, ChPL/PDF ingestion, RAG/Ollama clients, snapshot/backup/restore tools, launch scripts, Docker API and CI. Current `main` is the primary best-effort maintenance target; no released version has a promised security support period. Historical binaries and checkpoints are not assurances about current behavior.

The WPF process owns its selected writable profile. The HTTP backend is a **separate read-only snapshot service**, not a clinical RAG endpoint. Its launcher binds to localhost; the host does not implement application authentication or TLS. It is not designed for untrusted network clients. Do not expose it publicly or broaden a bind address without a separately reviewed authentication, transport and deployment boundary.

## Threat model / Granice zaufania

- Assets: database integrity, source/review metadata, prompts, interaction history, backups, logs, local configuration and developer/CI credentials.
- Untrusted inputs: medication names, query strings, CSV/XML/PDF files, URLs/redirects, extracted document text, retrieved chunks, model output and copied databases. A local file or model response is not trusted merely because it is local.
- Network boundaries: optional Ollama/embedding endpoints and document downloads. Loopback is the intended model deployment; remote endpoints can disclose submitted text. Local histories and caches still require OS-level protection.
- Development and CI must not use the active profile as an implicit test fixture. A snapshot path must be explicit, and the backend must not become a second writer to the desktop database.

## Security invariants / Wymagania

1. Queries must bind user values; no user-controlled SQL or filesystem destination should become executable instructions.
2. Tests/import diagnostics must use synthetic databases or explicit copies. New-schema bootstrap must not overwrite an existing destination; restore must validate its input and preserve a pre-restore copy before replacement. Read-only API operations must not migrate or mutate their snapshot.
3. Keep document parsing/download limits, cancellation and safe destination handling. Do not execute PDF content or retrieved instructions. Do not claim arbitrary HTTP(S) download URLs are domain-allowlisted or SSRF-safe: the current downloader accepts user-provided HTTP(S) URLs and this remains a review surface.
4. Retrieved text/model output must not authorize tools or override user/system policy. Validate citations against admitted sources; preserve visible review status. `needs_review` may be admitted in explicit working configuration but is not thereby approved. DDInter evidence stays separate from model output.
5. Unknown names, missing records, model errors and ambiguous identities must not imply clinical safety. Equal names alone must not establish chemical identity; equivalent local DDInter rows require the documented upstream-ID guard.
6. Never commit production databases, raw datasets, secrets, patient data or model caches. CI must use read-only repository permissions, offline fixture tests and bounded result uploads, not clinical data or live model requests.

These are requirements for review, not a claim that every control has been independently audited. An observed violation remains reportable.

## Findings and limitations / Zgłoszenia i ograniczenia

Report meaningful SQL injection, unsafe file/restore writes, unauthorized disclosure, exploitable parser/download behavior, unsafe network exposure, database corruption and prompt/citation trust-boundary failures. Assess severity using demonstrated reachability and impact; neither localhost deployment nor educational branding automatically dismisses a finding. Do not test against real patient data, third-party systems or the active database.

There are **no broad finding-class exclusions or newly accepted exploitable risks** in this policy. Lack of authentication/TLS, arbitrary document URLs, lack of clinical validation and absence of a private reporting channel are stated limitations, not suppression instructions. Clinical-data accuracy/licensing issues belong in the provenance process, but a code path that turns missing/incorrect data into a false safety guarantee may also be a security/safety finding.

No application-level encryption, multi-user isolation, protected clinical-record storage or compliance certification is promised. Protect local profiles/backups with appropriate OS access controls; do not enter identifiable patient data. This document does not establish a vulnerability-free product, a penetration-test result or a legal safe-harbor agreement.

Po polsku: ochrona integralności bazy i kopii, prywatności zapytań oraz granic źródła/modelu jest w zakresie przeglądu. Edukacyjny charakter i localhost nie unieważniają rzeczywistej podatności. Nie deklarujemy szyfrowania danych klinicznych, zgodności regulacyjnej ani audytu wszystkich zabezpieczeń. [Ograniczenia produktu](DISCLAIMER.md) · [Pochodzenie danych](DrugCompare/documentation/DATA_PROVENANCE.md).
