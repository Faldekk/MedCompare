"""Fetch bounded PubChem batches for exact local FDA chemical identities. No database writes."""
import argparse
import csv
import hashlib
import io
import json
from pathlib import Path
import re
import sqlite3
import time
import urllib.request
import zipfile
import os


def key(value):
    return " ".join(value.lower().split())


def rows(path, entry):
    with zipfile.ZipFile(path) as archive:
        with archive.open(entry) as stream:
            yield from csv.DictReader(io.TextIOWrapper(stream, encoding="utf-8-sig"), delimiter="\t")


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest().upper()


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("snapshot", type=Path)
    p.add_argument("fda", type=Path)
    p.add_argument("output", type=Path)
    args = p.parse_args()
    source = args.snapshot.resolve(strict=True)
    active = (Path(os.environ["LOCALAPPDATA"]) / "ClinicDaddy").resolve()
    for path in (source, args.fda.resolve(), args.output.resolve()):
        if path == active or active in path.parents:
            raise ValueError("Active profile forbidden")
    args.output.mkdir(exist_ok=False)
    before = digest(source)
    with sqlite3.connect(source.as_uri() + "?mode=ro", uri=True) as db:
        local = {key(row[0]) for row in db.execute("select name from active_substances")}
    manifest = json.loads((args.fda / "source.manifest.json").read_text())
    for name in ("UNIIs.zip", "UNII_Data.zip"):
        if digest(args.fda / name) != manifest["FilesSha256"][name]:
            raise ValueError("FDA checksum mismatch")
    names = {}
    for row in rows(args.fda / "UNIIs.zip", manifest["NamesEntry"]):
        for value in (row["NAME"], row["DISPLAY_NAME"]):
            if key(value) in local:
                names.setdefault(key(value), set()).add(row["UNII"])
    ids = {next(iter(value)) for value in names.values() if len(value) == 1}
    cids = set()
    for row in rows(args.fda / "UNII_Data.zip", manifest["RecordsEntry"]):
        if (row["UNII"] in ids and key(row["DISPLAY_NAME"]) in local
                and row["INGREDIENT_TYPE"] == "INGREDIENT SUBSTANCE" and row["SUBSTANCE_TYPE"] == "chemical"
                and re.fullmatch(r"[1-9][0-9]*", row["PUBCHEM"]) and row["INCHIKEY"]):
            cids.add(int(row["PUBCHEM"]))
    files = []
    errors = []
    ordered = sorted(cids)
    print(f"Eligible FDA-linked CIDs: {len(ordered)}", flush=True)
    for offset in range(0, len(ordered), 40):
        batch = ordered[offset:offset+40]
        for operation, kind in (("synonyms", "synonyms"), ("property/InChIKey", "properties")):
            url = f"https://pubchem.ncbi.nlm.nih.gov/rest/pug/compound/cid/{','.join(map(str,batch))}/{operation}/JSON"
            name = f"{offset:05d}-{kind}.json"
            try:
                request = urllib.request.Request(url, headers={"User-Agent": "MedCompare-vocabulary-audit/1.0"})
                with urllib.request.urlopen(request, timeout=60) as response:
                    payload = response.read(30_000_001)
                if len(payload) > 30_000_000:
                    raise ValueError("Response limit exceeded")
                json.loads(payload)
                (args.output / name).write_bytes(payload)
                files.append({"File": name, "Sha256": digest(args.output/name), "Url": url, "Kind": kind})
            except Exception as error:
                errors.append({"Batch": offset, "Kind": kind, "Error": str(error)})
            time.sleep(0.3)  # Sequential requests, below NCBI's 5 requests/second ceiling.
        print(f"Batch {offset+len(batch)}/{len(ordered)}; errors={len(errors)}", flush=True)
    if digest(source) != before:
        raise ValueError("Source snapshot changed")
    result = {"Schema": "pubchem-fda-artifacts-v1", "SourceSnapshotSha256": before,
              "FdaManifestSha256": digest(args.fda/"source.manifest.json"), "EligibleCids": len(ordered),
              "RetrievedUtc": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()), "Files": files, "Errors": errors}
    (args.output / "manifest.json").write_text(json.dumps(result, indent=2), encoding="utf-8")


if __name__ == "__main__":
    main()
