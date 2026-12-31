"""Read-only explanation of GSRS forms; proposals never become aliases or approved links."""
import argparse
import json
import os
from pathlib import Path
import sqlite3
from prepare_pubchem import digest, key, rows


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for name in ("snapshot", "staging_report", "fda", "gsrs", "output"):
        p.add_argument(name, type=Path)
    args = p.parse_args()
    active = (Path(os.environ["LOCALAPPDATA"]) / "ClinicDaddy").resolve()
    for path in (args.snapshot, args.staging_report, args.fda, args.gsrs, args.output):
        resolved = path.resolve()
        if resolved == active or active in resolved.parents:
            raise ValueError("Active desktop profile forbidden")
    if args.output.exists():
        raise ValueError("New report required")
    before = digest(args.snapshot)
    manifest = json.loads((args.fda/"source.manifest.json").read_bytes())
    for name in ("UNIIs.zip", "UNII_Data.zip"):
        if digest(args.fda/name) != manifest["FilesSha256"][name]:
            raise ValueError("Changed FDA source")
    staged = json.loads(args.staging_report.read_bytes())
    with sqlite3.connect(args.snapshot.resolve().as_uri()+"?mode=ro",uri=True) as db:
        local = [{"Id": row[0], "Name": row[1], "DDInterId": row[2]} for row in db.execute("select id,name,ddinter_id from active_substances")]
    wanted = {key(row["Name"]) for row in local}
    by_name = {}
    for row in rows(args.fda/"UNIIs.zip",manifest["NamesEntry"]):
        for value in (row["NAME"],row["DISPLAY_NAME"]):
            if key(value) in wanted:
                by_name.setdefault(key(value),set()).add(row["UNII"])
    records = {row["UNII"]: row for row in rows(args.fda/"UNII_Data.zip",manifest["RecordsEntry"])}
    results = []
    for decision in staged["Decisions"]:
        if decision["Status"] == "ExplicitSaltSolvateAndMoiety_ReviewRequired":
            continue
        record = json.loads((args.gsrs/(decision["FormUnII"]+".json")).read_bytes())
        parent = decision["ParentUnII"]
        names = {key(value) for relation in record.get("relationships",[]) for value in
                 (relation.get("relatedSubstance",{}).get("name",""),relation.get("relatedSubstance",{}).get("refPname",""))
                 if relation.get("relatedSubstance",{}).get("approvalID")==parent and value}
        candidates = [row for row in local if parent and (parent in by_name.get(key(row["Name"]),set()) or key(row["Name"]) in names)]
        fda = records.get(parent,{})
        if decision["Status"].startswith("Skipped"):
            reason = "SourceClassNotChemical" if record.get("substanceClass")!="chemical" else "SourceDeprecated"
        elif not parent:
            reason = "MultipleMoieties_NoSingleParent"
        elif not candidates:
            reason = "NoExactLocalParentIdentity"
        elif any(len(by_name.get(key(row["Name"]),set()))>1 for row in candidates):
            reason = "LocalNameHasMultipleFdaIdentities"
        elif fda.get("DISPLAY_NAME") and any(key(row["Name"]) != key(fda["DISPLAY_NAME"]) for row in candidates):
            reason = "PreferredFdaLabelDiffers"
        else:
            reason = "RelationshipOrLocalIdentityRequiresReview"
        results.append({"Name": decision["Name"],"FormUnII":decision["FormUnII"],"SourceClass":record.get("substanceClass"),
                        "Deprecated":record.get("deprecated",False),"ParentUnII":parent,"ParentFdaName":fda.get("DISPLAY_NAME"),
                        "Reason":reason,"LocalCandidates":candidates,"Approved":False})
    if before!=digest(args.snapshot):
        raise ValueError("Source copy changed")
    with args.output.open("x",encoding="utf-8") as output:
        json.dump({"Schema":"gsrs-unlinked-audit-v1","SnapshotSha256":before,"SnapshotUnchanged":True,"Decisions":results},output,ensure_ascii=False,indent=2)
    for row in results:
        print(f"{row['Name']}: {row['Reason']} ({len(row['LocalCandidates'])} candidates)")


if __name__ == "__main__":
    main()
