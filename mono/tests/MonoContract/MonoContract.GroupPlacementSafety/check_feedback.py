"""Permanent 1.0 player gate. Arguments: external receipts dir, frozen input, approved peer keys, candidate suffix."""

import hashlib
from pathlib import Path
import shutil
import sys
import tempfile

import check_coverage as coverage
from check_coverage import require
import check_destinations as pages
import compare
import compare_outputs
import compare_peers

# Digest of the sorted, LF-terminated 50 reviewed interception keys; no raw evidence in git.
EXTERNAL_KEYS = "28950f359c0041e7d9008914b4807797f2d370576c1ca3edefc15a7bf05954b9"
TRANSFER = """counter retail hover both machine machineNested machinePart machineParent raw
counterRealPrice box boxNested boxRealPrice boxNestedGroup boxGroupControl table plainNested""".split()


def completed(root, name, marker):
    lines = (root / name).read_text("utf-8-sig").splitlines()
    require(lines[-1].startswith("EMBEDDED_MONO exit=0") and
            sum(s.startswith(marker) for s in lines) == 1, f"missing or failed: {name}")
    return lines


def contracts(root):
    require(__debug__, "the existing contracts require Python without -O")
    completed(root, "counter.txt", "COUNTER_TRANSFER PASS 81/81 ")
    completed(root, "states.txt", "TRANSFER_GUARDS PASS 38")
    completed(root, "protection.txt", "PROTECTION PASS 29")
    lines = completed(root, "recalc.txt", "TRANSFER_RECALC 17/17")
    require(all(lines.count(k + " PASS") == 1 for k in TRANSFER), "transfer scenarios missing")
    compare.verify(root)
    compare_peers.check(root)
    # compare_outputs uses the historical column name 86 for its fourth arm.
    with tempfile.TemporaryDirectory(dir=root) as work:
        for label, v in zip(compare_outputs.versions, coverage.VERSIONS, strict=True):
            out = Path(work) / ("output-" + label)
            out.mkdir()
            shutil.copyfile(root / v / "output.tsv", out/"output.tsv")
        compare_outputs.check(Path(work))
        shutil.copyfile(Path(work)/"outputs-paired.tsv", root/"outputs-paired.tsv")
    print("FEEDBACK_CONTRACTS PASS counter=81 recalc=17 guard=38 protection=29 groups=3412 peers=264 output=137")


def extra_receipts(path):
    for order, count in pages.PEERS.items():
        for key, _, hit in pages.peer_rows(path/(order+".tsv"), count):
            yield "external", "/".join([order]+key), hit
    lines = (path/"output-observed.txt").read_text("utf-8-sig").splitlines()
    plain = (path/"output.tsv").read_text("utf-8-sig").splitlines()
    require([s for s in lines if not s.startswith("SIA_RECEIPT\t")] == plain, "output observer divergence")
    keys = [s.split("\t") for s in plain[1:] if s.count("\t") == 12]
    obs = [s.split("\t") for s in lines if s.startswith("SIA_RECEIPT\t")]
    require(len(obs) == 137, "machine receipts")
    for i, (row, receipt) in enumerate(zip(keys, obs, strict=True), 1):
        require(int(receipt[1]) == i, "machine case id")
        yield "output", "/".join(row[:6]), sum(map(int, receipt[2:])) > 0
    ids = []
    completed(root=path, name="pages.txt", marker=f"FEEDBACK_PAGES {pages.WEAPON_DRAGS}")
    tickets = []
    for line in (path/"pages.txt").read_text("utf-8-sig").splitlines():
        fields = line.split("\t")
        if fields[0] == "PAGES":
            tickets.append(fields)
        if fields[0] == "SIA_RECEIPT":
            key = tickets[0][1:8]
            require(all(row[1:8] == key for row in tickets) and len(tickets) == len(key[-1]), "weapon batch")
            ids.append(int(fields[1]))
            require(ids[-1] == len(ids), "weapon receipt order")
            yield "weapon", "/".join(key), sum(map(int, fields[2:])) > 0 and any(x[-1] != "0" for x in tickets)
            tickets.clear()
    require(len(ids) == pages.WEAPON_DRAGS and not tickets, "weapon receipt count")


def extra_gate(root, approved_path):
    keys = approved_path.read_text("utf-8-sig").splitlines()
    fingerprint = hashlib.sha256(("\n".join(sorted(keys))+"\n").encode()).hexdigest()
    require(fingerprint == EXTERNAL_KEYS, "unreviewed external exceptions")
    entries, seen, blocked = [], set(), []
    for batch in zip(*(extra_receipts(root/v) for v in coverage.VERSIONS), strict=True):
        arm, key, baseline = batch[0]
        require((arm, key) not in seen and all(x[:2] == (arm, key) for x in batch), key)
        seen.add((arm, key))
        reason = ""
        if baseline and not batch[-1][-1]:
            reason = "observed-peer" if arm == "external" and key in keys else "UNLISTED"
            if reason == "UNLISTED":
                blocked.append(key)
        entries.append(dict(arm=arm, case=key, reason=reason,
                            **{"v"+v: int(row[2]) for v, row in zip(coverage.VERSIONS, batch)}))
    coverage.write(root/"additional-coverage.tsv", entries)
    require(len(seen) == sum(pages.PEERS.values()) + 137 + pages.WEAPON_DRAGS and not blocked, f"extra handling losses: {blocked}")
    for arm in ("external", "output", "weapon"):
        print(arm, {v: sum(r["v"+v] for r in entries if r["arm"] == arm) for v in coverage.VERSIONS})


def main(root, fixtures, exceptions, candidate="86"):
    require(candidate.isdigit() and int(candidate) >= 86, "candidate suffix")
    require(not root.resolve().is_relative_to(Path(__file__).resolve().parents[4]), "use external evidence")
    coverage.VERSIONS = ("81", "84", "85", candidate)
    contracts(root)
    extra_gate(root, exceptions)
    if int(candidate) >= 87:
        mixed = [(key, expected, values) for arm, key, _, expected, values, _ in pages.weapons(root)
                 if arm == "weapon-name1" and key.split("/")[-1] in ("03", "30")]
        previous = {key for key, expected, values in mixed if values[0] != expected}
        resident = {key for key, _, _ in mixed if key.split("/")[1] == "stray"}
        require(len(previous) == 48 and len(resident) == 48 and not (previous & resident)
                and all(values[-1] == expected for _, expected, values in mixed),
                "name-on mixed reservations: check both items, including the native suffix")
        print(f"MIXED_NAMES PASS repaired={len(previous)} allTickets={len(mixed)}")
        import check_labels
        check_labels.check(root, candidate)
        import os
        completed(root, "scope.txt", "SCOPE_PROFILES PASS 3")
        import check_same_id
        import live_labels
        live = live_labels.extract(Path(os.environ["PROBABLY_STOLEN_MONO_DIR"]))
        check_same_id.check(root, list(live_labels.words(live)), candidate)
    if int(candidate) >= 88:
        import check_counter_tree
        check_counter_tree.check(root, candidate)
    pages.main(root, fixtures, candidate)


if __name__ == "__main__":
    main(*(Path(p) for p in sys.argv[1:4]), *sys.argv[4:])
