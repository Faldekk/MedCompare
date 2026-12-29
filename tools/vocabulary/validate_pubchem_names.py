"""Append global complete-name lookups to an existing PubChem artifact set; never edits a database."""
import argparse
import json
import re
import time
import urllib.parse
import urllib.request
from prepare_pubchem import digest, key


def simple(name):
    return bool(re.fullmatch(r"[A-Za-z]+", name)) and not re.search(
        r"hydrat|hydric|chlorid|bromid|natric|kalic|calci|fumar|succina|sulfa|phospha|citras|tartras|arginin|besila|mesila", name.lower())


def main():
    from pathlib import Path
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("artifacts", type=Path)
    p.add_argument("prior", type=Path)
    args = p.parse_args()
    path = args.artifacts / "manifest.json"
    manifest = json.loads(path.read_text(encoding="utf-8"))
    labels = set()
    for file in manifest["Files"]:
        if digest(args.artifacts / file["File"]) != file["Sha256"]:
            raise ValueError("Changed artifact")
        if file["Kind"] == "synonyms":
            data = json.loads((args.artifacts/file["File"]).read_bytes())
            labels.update(key(name) for row in data["InformationList"]["Information"] for name in row.get("Synonym", []))
    prior = json.loads(args.prior.read_bytes())
    done = {key(file["Query"]) for file in manifest["Files"] if file["Kind"] == "lookup"}
    candidates = sorted({row["Name"] for row in prior["Decisions"] if simple(row["Name"])
                         and key(row["Name"]) in labels and row["Reason"] != "CrossSourceAmbiguityRequiresReview"})
    for n, name in enumerate(candidates):
        if key(name) in done:
            continue
        url = f"https://pubchem.ncbi.nlm.nih.gov/rest/pug/compound/name/{urllib.parse.quote(name, safe='')}/cids/JSON?name_type=complete"
        filename = f"lookup-{key(name)}.json"
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "MedCompare-vocabulary-audit/1.0"}), timeout=45) as response:
                payload = response.read(2_000_001)
            if len(payload) > 2_000_000:
                raise ValueError("Response limit exceeded")
            json.loads(payload)
            with (args.artifacts/filename).open("xb") as output:
                output.write(payload)
            manifest["Files"].append({"File": filename, "Sha256": digest(args.artifacts/filename), "Url": url, "Kind": "lookup", "Query": name})
        except Exception as error:
            manifest["Errors"].append({"Query": name, "Kind": "lookup", "Error": str(error)})
        # Checkpoint metadata after each bounded request; existing raw responses are never overwritten.
        path.write_text(json.dumps(manifest, indent=2), encoding="utf-8")
        print(f"Lookup {n+1}/{len(candidates)} {name}; errors={len(manifest['Errors'])}", flush=True)
        time.sleep(0.3)


if __name__ == "__main__":
    main()
