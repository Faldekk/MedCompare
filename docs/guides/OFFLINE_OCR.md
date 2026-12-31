# Lokalny OCR / Offline OCR

PL: Import ChPL używa tekstu PDF, a dla stron bez tekstu (lub z krótkim nagłówkiem i obrazem) uruchamia lokalny Poppler + Tesseract. OCR nie zastępuje embeddingów ani rozpoznawania par leków. Nie pobiera nic podczas importu i nie zatwierdza automatycznie danych.

EN: SmPC import preserves digital PDF text and falls back to local Poppler + Tesseract for textless pages or image pages with a short header. OCR does not replace embeddings or drug-pair resolution. Import never downloads models or automatically approves data.

Configure the environment of the desktop process:

- `MEDCOMPARE_TESSERACT`: absolute path to `tesseract.exe` (otherwise PATH).
- `MEDCOMPARE_PDFTOPPM`: absolute path to `pdftoppm.exe` (otherwise PATH).
- `MEDCOMPARE_OCR_TESSDATA`: directory containing both `pol.traineddata` and `eng.traineddata` (otherwise engine default).

Models: [official tessdata_fast](https://github.com/tesseract-ocr/tessdata_fast), Apache-2.0. Command syntax: [Tesseract documentation](https://tesseract-ocr.github.io/tessdoc/Command-Line-Usage.html). Poppler and Tesseract are optional external dependencies, not bundled by this change. Review their licenses before distributing binaries.

Limits: maximum OCR page number 500, rendered long edge 3500 px, 90 seconds per native stage, output <=4 MiB/page. Cancellation kills the child process tree. Temporary files are cleaned up. Missing tools/models, empty OCR output and native failures stop extraction before ingestion; partially extracted documents are not silently accepted. Blank pages may therefore require manual inspection. OCR can misread decimals, tables and medicine names: inspect the original PDF; successful extraction is not clinical validation. No corpus repair or reindexing is performed automatically.

Verification: mixed-page routing, empty OCR rejection, cancellation; separate real scan smoke test with PL/EN text. The local preview uses models in `.local/ocr/tessdata`, not the system model directory.
