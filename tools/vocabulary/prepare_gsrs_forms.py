"""Download explicit GSRS salt/hydrate evidence for highest-impact unresolved names. No DB writes."""
import argparse
import json
import os
from pathlib import Path
import re
import time
import urllib.request
from prepare_pubchem import digest


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("snapshot", type=Path)
    p.add_argument("audit", type=Path)
    p.add_argument("urpl_report", type=Path)
    p.add_argument("output", type=Path)
    p.add_argument("--limit", type=int, default=40)
    p.add_argument("--exclude-report", type=Path)
    args = p.parse_args()
    active = (Path(os.environ["LOCALAPPDATA"]) / "ClinicDaddy").resolve()
    for path in (args.snapshot, args.audit, args.urpl_report, args.output):
        resolved = path.resolve()
        if resolved == active or active in resolved.parents:
            raise ValueError("Active desktop profile forbidden")
    if not 1 <= args.limit <= 100:
        raise ValueError("Bounded batch: 1..100 forms")
    audit = json.loads(args.audit.read_bytes())
    before = digest(args.snapshot)
    if audit["SnapshotSha256"] != before:
        raise ValueError("Stale snapshot audit")
    outstanding = {row["NormalizedRegistryName"] for row in audit["Components"] if row["ProductsBlockedByThisComponent"] > 0}
    prior = json.loads(args.urpl_report.read_bytes())
    candidates = [row for row in prior["Decisions"] if row["NormalizedName"] in outstanding and row.get("UnII")
                  and "SaltHydrateOrComplexNameCandidate" in row["NamePatternTags"]
                  and row["Reason"] not in ("CrossSourceAmbiguityRequiresReview", "ExistingLocalConflict")
                  and row["BilingualEvidence"] and all(item["Status"] == "ExactBilingualRow" for item in row["BilingualEvidence"])]
    if args.exclude_report:
        excluded = {row["NormalizedName"] for row in json.loads(args.exclude_report.read_bytes())["Decisions"]}
        candidates = [row for row in candidates if row["NormalizedName"] not in excluded]
    candidates.sort(key=lambda row: (-row["ProductsAffected"], row["NormalizedName"]))
    args.output.mkdir(exist_ok=False)
    manifest = {"Schema": "gsrs-form-artifacts-v1", "SourceSnapshotSha256": before,
                "AuditSha256": digest(args.audit), "UrplReportSha256": digest(args.urpl_report),
                "RetrievedUtc": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()), "Files": [], "Errors": []}
    if args.exclude_report:
        manifest["ExcludedReportSha256"] = digest(args.exclude_report)
    for row in candidates[:args.limit]:
        unii = row["UnII"]
        if not re.fullmatch(r"[A-Z0-9]{10}", unii):
            raise ValueError("Malformed UNII")
        filename = unii + ".json"
        url = f"https://gsrs.ncats.nih.gov/api/v1/substances({unii})?view=full"
        try:
            if not (args.output/filename).exists():
                with urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "MedCompare-vocabulary-audit/1.0"}), timeout=45) as response:
                    payload = response.read(5_000_001)
                if len(payload) > 5_000_000:
                    raise ValueError("Response exceeds limit")
                record = json.loads(payload)
                if record.get("approvalID") != unii:
                    raise ValueError("Wrong GSRS identity")
                (args.output/filename).write_bytes(payload)
            manifest["Files"].append({"Name": row["Name"], "NormalizedName": row["NormalizedName"], "UnII": unii,
                                      "File": filename, "Sha256": digest(args.output/filename), "Url": url})
        except Exception as error:
            manifest["Errors"].append({"Name": row["Name"], "UnII": unii, "Error": str(error)})
        (args.output/"manifest.json").write_text(json.dumps(manifest, indent=2), encoding="utf-8")
        print(f"{row['Name']}: downloaded={len(manifest['Files'])}, errors={len(manifest['Errors'])}", flush=True)
        time.sleep(0.3)
    if digest(args.snapshot) != before:
        raise ValueError("Snapshot changed")


if __name__ == "__main__":
    main()
