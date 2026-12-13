"""Validate output-<version>/output.tsv produced by OutputRoutingChecks in four linked hosts."""
import csv
from pathlib import Path
import sys

versions = ("81", "84", "85", "86")


def read(root, version):
    lines = (root/f"output-{version}"/"output.tsv").read_text("utf-8-sig").splitlines()
    rows = [line.split("\t") for line in lines if line.count("\t") == 12][1:]
    failed = sum(row[-1] == "False" for row in rows)
    if len(rows) != 137 or f"OUTPUT cases=137 failures={failed}" not in lines:
        raise ValueError(f"truncated output {version}")
    if not lines[-1].startswith(f"EMBEDDED_MONO exit={int(failed > 0)} "):
        raise ValueError(f"incomplete host {version}")
    print(version, "cases", len(rows), "accepted route (excluding faults)",
          sum(int(r[6]) > 0 and r[0] != "rollback" for r in rows), "failed", failed)
    return rows


def check(root):
    cases = [read(root, v) for v in versions]
    with (root/"outputs-paired.tsv").open("w", encoding="utf-8", newline="") as output:
        writer = csv.writer(output, delimiter="\t")
        writer.writerow(["case","machine","group","names","experiment","facility"]+
                        [f"{v}-{key}" for v in versions for key in ("claimed","room","pending","pages","units","undo","pass")])
        for n, rows in enumerate(zip(*cases), 1):
            original, prior, published, current = rows
            writer.writerow(current[:6]+[x for row in rows for x in row[6:]])
            if prior != published or original[:11] != current[:11] or current[-1] != "True":
                raise ValueError(f"unexpected output result: {n} {rows}")
            if current[:4] == ["base","auto_butcher","True","True"]:
                if published[6:10] != ["0","0","0","0,0"] or current[9] != "2,1":
                    raise ValueError(f"missing paired regression: {n}")
    print("OUTPUT_PAIRS PASS 137/137 page and amount parity with 81")


if __name__ == "__main__":
    check(Path(sys.argv[1]))
