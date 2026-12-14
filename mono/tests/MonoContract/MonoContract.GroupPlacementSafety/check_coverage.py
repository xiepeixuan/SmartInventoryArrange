"""Fail on any unreviewed loss of a successful SIA placement, even if total coverage rises.

Usage: python check_coverage.py <directory with 81/84/85/86 receipt runs>
The independent host uses measure_coverage.instrument on scratch copies before compiling.
Each drag counts once, even if it reached both the routing and the make-room commit.
"""
import csv
import json
import sys
from pathlib import Path

VERSIONS = ("81", "84", "85", "86")
ON = ("name0-exp0", "name0-exp1", "name1-exp0", "name1-exp1")
SIZES = {"groups": 3412, "complex": 125, "routing-off": 1383, **dict.fromkeys(ON, 1383)}
# Prior incomplete groups have to be offered in original order, not split across two writers.
# The exemption requires a real loss already in 84 and 85, the same route and a partial
# receipt of exactly this size in every arm. It does not apply to new failures or singles.
PARTIAL = {"hidden:219:2": (5, 2), "hidden:223:2": (9, 5), "hidden:264:2": (5, 4),
           "hidden:296:2": (10, 6), "hidden:297:2": (2, 1)}


def require(ok, message):
    if not ok:
        raise ValueError(message)


def load(root, version, arm):
    prefix = root / version / arm
    lines = prefix.with_suffix(".txt").read_text(encoding="utf-8-sig").splitlines()
    require(lines[-1].startswith("EMBEDDED_MONO exit=0"), f"incomplete: {prefix}")
    receipts = {}
    for line in lines:
        if line.startswith("SIA_RECEIPT\t"):
            _, key, direct, room = line.split("\t")
            require(key not in receipts and direct.isdigit() and room.isdigit(), line)
            receipts[key] = (int(direct), int(room))
    require(len(receipts) == SIZES[arm], f"receipt count: {prefix} {len(receipts)}")
    if arm == "groups":
        rows = [line.split("\t") for line in lines if line.startswith("ROW\t")]
        data = {row[1]: (tuple(row[2:13]), int(row[17]), int(row[19]), int(row[22])) for row in rows}
    else:
        rows = [json.loads(s) for s in prefix.with_suffix(".jsonl").read_text(encoding="utf-8-sig").splitlines()]
        if arm == "complex":
            data = {str(x["caseId"]): ((x["pages"], x["facility"], x["expected"]), x["items"],
                                      x["accepted"], x["accepted"]) for x in rows}
        else:
            data = {x["key"]: ((x["seed"], x["gesture"], x["wantedUnits"]), x["wanted"],
                               x["items"], x["units"]) for x in rows}
    require(len(rows) == len(data) and receipts.keys() == data.keys(), f"unpaired: {prefix}")
    return receipts, data


def write(path, rows):
    with path.open("w", encoding="utf-8", newline="") as stream:
        writer = csv.DictWriter(stream, rows[0].keys(), delimiter="\t")
        writer.writeheader()
        writer.writerows(rows)


def approved_222(arm, before, after):
    # Only the two approved captions-on runs, in the hash-locked frozen dataset.
    if arm not in ("name1-exp0", "name1-exp1"):
        return False
    ids = ("flux_agent", "permit_gun_2", "smg", "ring", "mag_10mm", "heavy_handmade_pistol",
           "heavy_pistol_ammo", "current_converter")
    for row, mask in ((before, (1, 1, 0, 1, 1, 1, 1, 1)), (after, (1,) * 8)):
        if (row["key"], row["seed"], row["gesture"], row["focus"], row["wanted"], row["wantedUnits"],
            row["items"], row["units"]) != ("hidden:222:2", "R19", "B", True, 8, 8, sum(mask), sum(mask)):
            return False
        if [(x["id"], x["units"]) for x in row["applied"]] != list(zip(ids, mask)):
            return False
        if any(bool(x["tab"]) != bool(u) for x, u in zip(row["applied"], mask)):
            return False
    return True


def receipt_222(root, arm, key):
    if key != "hidden:222:2" or arm not in ("name1-exp0", "name1-exp1"):
        return False
    def read(ver):
        with (root / ver / (arm+".jsonl")).open(encoding="utf-8-sig") as file:
            return next(row for row in map(json.loads, file) if row["key"] == key)
    return approved_222(arm, read(VERSIONS[2]), read(VERSIONS[3]))


def check(root):
    details, totals, blocked = [], [], []
    for arm in SIZES:
        inputs = [load(root, v, arm) for v in VERSIONS]
        hits = [set() for _ in inputs]
        for key in inputs[0][0]:
            counts = [d[key] for _, d in inputs]
            require(all(x[:2] == counts[0][:2] for x in counts), f"changed input {arm}:{key}")
            row = {"arm": arm, "case": key}
            for n, (records, data) in enumerate(inputs):
                route, room = records[key]
                # Ignore attempts with no retained receipt. Count complete returns, not a preview
                # or queue. A vanilla-only transfer has no successful adapter commit.
                if (route or room) and data[key][2] > 0:
                    hits[n].add(key)
                row["v"+VERSIONS[n]] = f"{route}/{room}"
                row["units"+VERSIONS[n]] = data[key][3]
            require(counts[2][2:] == counts[3][2:] or receipt_222(root, arm, key),
                    f"unexpected delivery delta {arm}:{key}")
            row["reason"] = ""
            if key in hits[0] and key not in hits[3]:
                reviewed = (arm in ON and key in PARTIAL and key not in hits[1] and key not in hits[2]
                            and all(x[1:3] == PARTIAL[key] and x[3] == PARTIAL[key][1] for x in counts)
                            and all(x[0][key] == (0, 0) for x in inputs[1:]))
                row["reason"] = "atomic-group-native-remainder" if reviewed else "UNLISTED"
                if not reviewed:
                    blocked.append((arm, key))
            details.append(row)
        total = {"arm": arm, "cases": len(inputs[0][0])}
        for n, version in enumerate(VERSIONS):
            total["handled"+version] = len(hits[n])
            total["loss"+version] = len(hits[0]-hits[n])
            total["gain"+version] = len(hits[n]-hits[0])
        totals.append(total)
        print(total)
    write(root/"coverage.tsv", details)
    write(root/"summary.tsv", totals)
    review = [r for r in details if r["reason"]]
    if review:
        write(root/"review.tsv", review)
    else:
        (root/"review.tsv").write_text("\t".join(details[0])+"\n",encoding="utf-8")
    require(not blocked, f"UNLISTED handling losses: {blocked}")
    print("SIA_COVERAGE PASS cases=%d reviewed=%d unlisted=0" %
          (len(details), sum(bool(r["reason"]) for r in details)))


if __name__ == "__main__":
    check(Path(sys.argv[1]))
