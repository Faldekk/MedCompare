# ChPL extraction repair checkpoint

Historical checkpoint: see [subsequent section revisions](CHPL_SECTION_REVISIONS.md) for replacement of the misassigned existing section and the corrected finding that Warfin was absent, not an older PDF version.

Scope: official RPL PDFs for Sachol (5927), Coldrex MaxGrip (10979), Warfin (16431), downloaded to `.local/reports/ocr-real-chpl`. No active user database, packaging, commit or push.

The documents have digital text. Real Tesseract PL/EN was additionally exercised on page 1 of each document; this is not a claim that every page required OCR. Source pages were rendered and visually inspected. The scan fallback was previously tested separately on an image-only PDF.

Two defects were identified: `Page.Text` flattened lines, and the parser rejected official heading punctuation such as `4.5. Interakcje`. Extraction now reconstructs baseline-ordered lines and parser normalization accepts the extra dot only before recognised heading titles. Two punctuation regression cases were added. Multi-column layouts and OCR table accuracy still require inspection.

Additive repair on `.local/reports/rag-copy-regression-v1/ocr-repaired/medcompare.db`:

- Sachol: 2 → 13 sections; 11 missing sections and 12 chunks added.
- Coldrex: 1 → 12 sections; 11 missing sections and 26 chunks added.
- Warfin: inspected but not replaced, because the downloaded PDF hash was not already present.

The explicit repository supplement operation requires an existing PDF hash and performs missing-section inserts in one transaction per document. Existing section/chunk IDs, text, reviews and vectors are preserved. New material remains `needs_review`; no approval is implied. A second run added zero rows. Existing truncated sections are **not replaced** by this additive operation (for example Coldrex 4.2); this checkpoint does not complete corpus-wide repair.

Build: no errors/warnings. Offline tests: 389/389. Raw extraction, hashes, per-section lengths, idempotency results and database checks are under `.local/reports/ocr-real-chpl`. RAG outputs use a separate exported read-only snapshot, not the repair database or running WPF profile. No vector rebuild is performed; RAG verification uses FTS.

Database: 6,255 documents (unchanged), 78,687 sections (+22), 282,716 chunks (+38). Full integrity check: `ok`; foreign-key check: zero findings. Exported snapshot SHA-256 stayed `B2492620901C2C5B31893FBD0BC811DCF9F635FA67F10B6087DCE85CCA78AB27` before/after RAG.

Actual Ollama results on that export: Warfarin + Ibuprofen (10.4 s, 2 findings, 7 retrieved/4 sent, both substances explicitly shown); amlodipine + clarithromycin (20.0 s, 2 findings); Xanax + Ibuprofen (23.8 s, insufficient evidence, no clinical findings); APAP control (6.4 s, 1 finding). All four called the model, with zero literal-citation issues. This is a technical check, not clinical validation. DDInter remains separate. These probes do not demonstrate vector retrieval or that the newly supplemented Sachol/Coldrex passages were used for those other drugs.

Final audit-note enhancement was built separately in `.local/builds/ocr-real-final` (0 warnings/errors, extraction tests 5/5). The actual copy supplementation occurred before that note enhancement; lineage for this run is in the external extraction/database reports. No automatic replacement of existing partial text was performed.
