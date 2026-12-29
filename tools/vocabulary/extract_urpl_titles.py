"""Extract exact, uncomplicated bilingual cells from the pinned URPL title list. No OCR."""
import argparse
import hashlib
import json
import re
import unicodedata
from pathlib import Path

PDF_SHA256 = "333862E081C55809D9CD7CD7E577219330970CFA33788F0D541064551189E809"
SOURCE_URL = "https://www.gov.pl/attachment/02a54d5e-1a74-4c4a-88ba-52d17ad84d64"


def clean(value):
    return " ".join((value or "").split())


def header_key(value):
    return "".join(c for c in unicodedata.normalize("NFKD", clean(value).lower().replace("ł", "l"))
                   if not unicodedata.combining(c))


def parse_table(table, page):
    if not table or len(table[0]) != 3:
        return []
    if header_key(table[0][0]) != "nazwa lacinska" or "nazwa angielska" not in header_key(table[0][1]):
        return []
    result = []
    for row_number, row in enumerate(table[1:], 2):
        if len(row) != 3:
            continue
        latin, other = clean(row[0]), clean(row[1])
        if not latin or not other:
            continue
        reason = None
        if ";" in other:
            english = other.split(";", 1)[0].strip()
        elif other.endswith("*"):
            english = other[:-1].strip()
        else:
            english, reason = "", "NoExplicitLanguageBoundary"
        # Do not strip parentheses (which can carry identity qualifiers), infer synonyms,
        # join page fragments, or select an alternative from a list.
        if any(c in latin + english for c in "()[]*\uFFFD"):
            reason = "ComplexOrDamagedCell"
        if not re.fullmatch(r"[A-Za-z][A-Za-z0-9 ,.'+/\-]*", latin):
            reason = reason or "UnsupportedLatinCell"
        result.append({"LatinName": latin, "EnglishName": english, "Page": page, "Row": row_number,
                       "RawLatinCell": row[0], "RawEnglishCell": row[1],
                       "Status": "ExactBilingualRow" if reason is None else "ReviewRequired",
                       "Reason": reason})
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("pdf", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    if args.output.exists():
        raise ValueError("Never overwrite an existing vocabulary artifact")
    digest = hashlib.sha256(args.pdf.read_bytes()).hexdigest().upper()
    if digest != PDF_SHA256:
        raise ValueError("Unsupported source PDF checksum; verify a new source version explicitly")
    import pdfplumber  # Optional preparation dependency only; no runtime app dependency.
    entries = []
    with pdfplumber.open(args.pdf) as pdf:
        if len(pdf.pages) != 138 or "12.1" not in (pdf.pages[0].extract_text() or ""):
            raise ValueError("Unexpected nomenclature document")
        for page_number, page in enumerate(pdf.pages, 1):
            for table in page.extract_tables():
                entries.extend(parse_table(table, page_number))
    artifact = {"Schema": "urpl-native-titles-v1", "SourceUrl": SOURCE_URL,
                "SourcePdfSha256": digest, "SourceVersion": "Ph.Eur.12.1/FP-title-list",
                "Method": "Native PDF tables; no OCR; explicit Latin/English cell boundary; complex cells withheld",
                "Entries": entries}
    with args.output.open("x", encoding="utf-8") as output:
        json.dump(artifact, output, ensure_ascii=False, indent=2)
    print(f"Rows extracted: {len(entries)}; uncomplicated: {sum(e['Status']=='ExactBilingualRow' for e in entries)}")


if __name__ == "__main__":
    main()
