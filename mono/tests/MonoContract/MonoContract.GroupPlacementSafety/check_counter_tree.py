"""Counter drag receipts are supplemental; never waive a frozen page loss."""
from itertools import product
from check_coverage import require, write


def check(root, candidate):
    versions = ("81", "86", "87", candidate)
    entries = {}
    for version in versions:
        lines = (root / f"tree-{version}.txt").read_text("utf-8-sig").splitlines()
        require(lines[-2] == "COUNTER_TREE PASS" and lines[-1].startswith("EMBEDDED_MONO exit=0"),
                f"tree runner incomplete: {version}")
        rows = {}
        for line in lines:
            if not line.startswith("TREE\t"):
                continue
            _, key, count, native, landed, page = line.split("\t")
            require(key not in rows, f"duplicate tree case {key}")
            rows[key] = (int(count), int(native), int(landed), page)
        require(len(rows) == (448 if version == candidate else 432), f"tree case count {version}")
        entries[version] = rows

    results = []
    for src, dst, kind, trade, action, batch in product(
            ("backInv", "nested", "frontInv", "counter", "trashcan"), ("storage_bay", "trashcan"),
            ("empty", "loaded", "machine", "deep"), ("idle", "customer", "selling"),
            ("direct", "room"), ("single", "group")):
        if src == dst:
            continue
        key = "/".join((src, dst, kind, trade, action, batch, ""))
        size = 1 if batch == "single" else 2
        room = action == "room"
        tree = src in ("backInv", "nested") and kind != "empty"
        blocked = room and ((tree and trade != "idle") or (src == "backInv" and trade == "selling"))
        fixed = room and tree and trade == "idle"
        row = dict(case=key, reason="restore-81" if blocked else "idle-exit" if fixed else "same")
        for version in versions:
            expected = not (blocked or fixed and version in ("86", "87")) or version in ("81", candidate)
            count, native, landed, page = entries[version][key]
            require((count, native) == (size, 0 if room else size), f"native result {version}: {key}")
            require(landed == (size if expected else 0) and page == (dst if expected else "source"),
                    f"counter receipt {version}: {key}")
            row["handled"+version] = int(landed > native)
            row["page"+version] = page
        if trade == "idle":
            require(row["handled"+candidate] == row["handled81"] and row["page"+candidate] == row["page81"],
                    f"idle placement loss: {key}")
        results.append(row)
    write(root / "counter-destinations.tsv", results)
    print("COUNTER_DESTINATION PASS", len(results), "idleHandled", {
        v: sum(row["handled"+v] for row in results if "/idle/" in row["case"]) for v in versions})
