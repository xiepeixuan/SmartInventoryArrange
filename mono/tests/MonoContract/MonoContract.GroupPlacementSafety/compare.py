"""Independent receipt, grid and policy checks on the three linked Mono runs."""
from pathlib import Path
from collections import Counter
import csv
import json
import math
import sys


def rows(root, arm):
    lines = (root / f"group-{arm}.tsv").read_text("utf-8-sig").splitlines()
    assert lines[-1].startswith("EMBEDDED_MONO exit=0"), arm
    data = [x for x in csv.DictReader(lines, delimiter="\t") if x["TYPE"] == "ROW"]
    assert len(data) == 3412 and len({row["no"] for row in data}) == len(data)
    return data


def write(path, data):
    with path.open("w", newline="", encoding="utf-8-sig") as out:
        table = csv.DictWriter(out, fieldnames=list(data[0]), delimiter="\t")
        table.writeheader()
        table.writerows(data)


def percentiles(frames):
    times = sorted(float(x["ms"]) for x in frames)
    return [len(times)] + [times[math.ceil(q * len(times)) - 1] for q in (.5, .95, 1)]


def verify(root):
    native, released, trial = (rows(root, arm) for arm in ("native", "81", "83"))
    metrics = ("complete", "units", "positive")
    index = "no suite profile target source n mixed key room route turns branch".split()
    fields = "complete units positive final layout diverted post undo screen claim intercepted pending observe diag".split()
    table, exceptions, repairs, rotation = [], [], [], []
    for base, old, new in zip(native, released, trial):
        no = base["no"]
        assert all(base[f] == old[f] == new[f] for f in index), no
        assert all(int(new[k]) >= int(base[k]) for k in metrics), no
        assert int(new["units"]) <= int(new["want"]), no
        slot = new["source"].startswith("slot")
        if slot:
            assert new["claim"] == new["observe"] == new["intercepted"] == "0", no
            assert new["layout"] == base["layout"], no
        if new["branch"] == "precise-ok":
            assert new["post"] == "0" and new["layout"] == base["layout"], no
        row = {k: new[k] for k in index}
        for label, value in zip(("native", "81", "83"), (base, old, new)):
            row.update({label + "." + k: value[k] for k in fields})
        delta = {k for k in fields if old[k] != new[k]}
        reason = []
        if any(int(old[k]) < int(base[k]) for k in metrics):
            assert new["profile"] == "corner" and new["complete"] == new["n"], no
            assert new["undo"] == "one", no
            reason.append("为大件保留落点；同种小件换空格")
            repairs.append(row)
        else:
            assert not delta.intersection(("final", *metrics, "layout", "undo", "post", "diverted")), no
        if slot and delta:
            assert not delta.difference(("observe", "diag")), no
            reason.append("格位来源：不再截取子集")
        if new["suite"] == "timing" and new["diverted"] != "0" and delta:
            assert "放不下" not in new["screen"] and new["units"] == new["want"], no
            reason.append("收货后转运：不再误报")
        if new["branch"] == "precise-no" and new["turns"] != "0":
            assert base["units"] == "0", no
            if new["room"] == "1":
                assert new["complete"] == new["n"] and new["units"] == new["want"] and new["undo"] == "one", no
                rotation.append(row)
            else:
                assert new["units"] == "0" and new["layout"] == base["layout"], no
        if delta == {"screen"} and new["branch"] == "precise-no" and new["room"] == "1":
            # SmartInsertFeedback.Finish suppresses successful, unpainted jobs below 150 ms.
            for run in (old, new):
                expected = "" if float(run["ms"]) < 150 else "腾位 · 已放入 " + run["units"] + " 个单位。"
                assert run["screen"] == expected, no
            reason.append("相同的成功提示门槛；实测耗时分居 150ms 两侧")
        row["change"] = ",".join(sorted(delta))
        row["reason"] = "；".join(reason)
        if delta:
            assert reason, (no, delta)
            exceptions.append(row)
        table.append(row)
    assert len(repairs) == 24 and len(rotation) == 20
    assert sum(r["suite"] == "main" for r in repairs) == 12
    write(root / "three-arms.tsv", table)
    write(root / "intentional.tsv", exceptions)
    write(root / "loss24.tsv", repairs)
    write(root / "rotation.tsv", rotation)
    hot = [x for x in trial if x["suite"] == "main" and int(x["claim"]) > 0 and x["room"] == "0"]
    report = {
        "metrics": metrics, "totals": [
            [sum(int(v[k]) for v in sequence) for k in metrics] for sequence in (native, released, trial)
        ],
        "branches": Counter(x["branch"] for x in trial),
        "reason": Counter(row["reason"] for row in exceptions),
        "changes": Counter(k for k in fields for x, y in zip(released, trial) if x[k] != y[k]),
        "slots": sum(x["source"].startswith("slot") for x in trial),
        "full81": sum(x["complete"] == x["n"] for x in released),
        "undo": Counter(x["undo"] for x in trial),
        "nativeLoss": 0, "oldLoss": len(repairs), "refusedThenPlaced": len(rotation),
        "routeColdMs": hot[0]["ms"], "routeHot": percentiles(hot[1:]), "all": percentiles(trial),
    }
    (root / "group-result.json").write_text(json.dumps(report, ensure_ascii=False, indent=2), "utf8")
    print(report)


if __name__ == "__main__":
    verify(Path(sys.argv[1]))
