# Warfin: RPL → chemical form → Checker

## Mapping, not an alias

The test copy now holds a separate GSRS chemical-form record for warfarin sodium (`6153CWM0CL`) and explicit parent links to warfarin (`5Q7ZVV76EI`, local equivalent IDs 592/2296, DDInter1951). Source: [official GSRS record](https://gsrs.ncats.nih.gov/api/v1/substances(6153CWM0CL)?view=full); [FDA UNII identity](https://precision.fda.gov/uniisearch/srs/unii/6153CWM0CL). The downloaded record contains the WHO-IP Latin name `WARFARINUM NATRICUM` and explicit ACTIVE MOIETY plus SALT/SOLVATE relationships. SHA-256 of stored source text: `9F337F27D5F7804C0B68AC2F1E7491A98F61AC43BFFD5E5E4B1B5C592D7A0F93`.

No row was added to `active_substance_synonyms` (1244 before/after). The relation remains `needs_review` and evidence-only until an explicit transfer confirmation. This does not imply dose or clinical equivalence.

Evidence Assistant now reuses the RPL composition resolver for exact missing brands rather than inserting brands or salts into the old drugs/alias tables. Same-name products with differing compositions remain unresolved. Longer recognised product variants take precedence over a shorter overlapping brand. Existing RPL→Checker preview/confirmation can use the same staged evidence.

## UI flow

1. Enter `Czy można łączyć Warfin z Ibuprofen?`.
2. Click the local pair check or Ask Ollama. A preview shows `Warfin: Warfarinum natricum → Warfarin`, UNII and source URL; no model is called yet.
3. Tick the displayed salt/hydrate confirmation and run the check again.
4. The Checker receives canonical Warfarin + Ibuprofen; DDInter is shown separately from the source-backed model answer.

Confirmation is tied to question, medication fields, selected product and resolver dataset fingerprint. Question/medication edits clear the checkbox; changed source evidence invalidates the previous token on recheck. Tokens are workflow state, not an authentication mechanism.

## Technical verification and copies

- Real ViewModel/Ollama probe on `.local/reports/rag-copy-regression-v1/warfin-mapping/medcompare.db`: 0 model calls before explicit test confirmation, then 1 call, 26.7 s, 2 findings, 7 retrieved / 4 sent sources, 0 literal-citation issues. Answer explicitly lists Warfarin + Ibuprofen. DDInter separately reports Major; this is not an automatic contraindication decision or clinical validation. Cited passages came from existing documents, not necessarily Warfin.
- Source snapshot hash before/after the model probe: `FC85F7A19F591050D690243748A1FFB86D3EF9B8429B45DBE0701251BB9BE02B`, unchanged.
- Full SQLite integrity check: ok; foreign-key check: zero findings. No vector rebuild.
- Offline tests: 395 passed. Includes generic Alpha/Beta form fixtures, stale question/source-evidence rejection, and consent reset in the production ViewModel. The tests do not depend on Warfin IDs/names.
- WPF profile: `.local/profiles/warfin-mapping`, a separate SQLite backup of the test snapshot. New build configuration: `.local/builds/warfin-mapping-final`. No active user DB, packaging, commit or push.
- Visible UI automation remains blocked: computer-use helper initialization fails with `os error 267`. WPF launch/main-window creation was logged, but screen interaction and screenshot verification were not completed. Do not equate the ViewModel test with a manual screen test.

Local raw reports: `.local/reports/warfin-mapping` and the snapshot directory above. Source file hash from the previous checkpoint belonged to a separately exported file, so it was not used as a byte-for-byte baseline comparison for the original source database.
