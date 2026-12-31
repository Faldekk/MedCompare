# ChPL section revisions / Rewizje sekcji

## Scope and backup

Work was performed only on `.local/reports/rag-copy-regression-v1/ocr-revisions/medcompare.db`, created from the previous test copy. `before-backup.db` is a standalone SQLite backup; its SHA-256 remained `b2492620901c2c5b31893fbd0bc811dcf9f635fa67f10b6087dce85cca78ab27`. No active user DB, packaging, commit or push.

Detailed before/after texts and hashes: `section-comparison.json`; import results: `revision-results.json`; integrity/counts: `verification.json` in the same local directory. These reports contain dataset text and are not intended for publishing without a data-license review.

## Compared changes

- Sachol: existing sections matched re-extraction after whitespace normalization; no replacement was needed. The earlier addition of missing sections remains.
- Coldrex MaxGrip 4.2: old section 19339 (514 characters) contained the administrative document tail, not the section's content. Comparison against the original PDF confirmed a misassignment rather than simple truncation. New section 78701 contains 2,123 characters, split into 2 chunks. The old section and chunk 42529 remain intact with status `rejected` and a supersession note; they are excluded from normal RAG source selection. Nothing was physically deleted.
- Warfin: correction to the earlier checkpoint — no previous ChPL document for Warfin existed in this copy; the product was present only in RPL. An absent hash alone was insufficient to conclude that an older PDF version existed. The official RPL endpoint was fetched again, with hash `ab294c0fe8dc6fe1a933212521dadc28cabe71913fd07f987a7f395337f88f4d`, identical to the previously downloaded file. Product identity was checked against the RPL record and PDF. New document 6257 has 13 sections and 40 chunks, all `needs_review`; all 40 chunks were found via FTS.

Parser correction: a genuine heading on a new line must not be discarded because the previous sentence contains a cross-reference to the same section. This restored Warfin 4.3 as a separate section instead of leaking it into 4.2.

`ReplaceSectionRevisionAsync` requires the same source PDF hash and expected current text hash, uses one transaction, preserves old evidence for audit, resets new content to `needs_review`, and refuses stale/repeated plans. Tests cover successful archiving, stale-plan rejection and rollback on archive failure. This is an explicit maintenance operation, not an automatic corpus rewrite.

## Verification

- Build: 0 errors/warnings; offline tests: **393/393**.
- Full SQLite integrity check: `ok`; foreign-key check: zero errors.
- Documents: 6,255 → **6,256**.
- Section rows (including archived): 78,687 → **78,701** (+14).
- Chunk rows (including archived): 282,716 → **282,758** (+42).
- Exported RAG snapshot hash before/after model calls: `BBC8E62B5E70443E045E715389DD25A1EA6E758FC538470DCFBDC994667E0A8A`, unchanged.
- Real Ollama: `warfaryna i ibuprofenum` (21.5 s, 2 findings) and reverse order (9.8 s, 2 findings); both participants explicit in answer, zero literal-citation issues. Seven retrieved / four sent sources; these answers cited other existing product documents, not the newly imported Warfin. This does not demonstrate that a new document is automatically selected for every related question.
- Additional trade-name probe `Warfin + Ibuprofen`: unresolved composition, zero model calls. This is a separate missing brand-to-checker mapping, not a missing PDF or a `needs_review` block. No unverified salt→base alias was added as a shortcut. Keep this failure visible for the next resolver task.

Technical checks are not clinical validation. No full vector reindex was performed; RAG probes used FTS. Table-layout fidelity, corpus-wide incomplete documents and the Warfin trade-name mapping remain separate follow-up work.
