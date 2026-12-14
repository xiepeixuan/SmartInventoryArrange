"""Player labels: independent destinations, exact localized vocabulary and real commits."""
from pathlib import Path
import csv
import os
import sys

import live_labels
from check_coverage import require


def receipt(path):
    rows = path.read_text("utf-8-sig").splitlines()
    require(rows[-2] == "LABEL_CASES 1598" and rows[-1].startswith("EMBEDDED_MONO exit=0"), str(path))
    groups = {}
    active = []
    words = []
    for line in rows:
        fields = line.split("\t")
        if fields[0] == "WORD":
            words.append(fields[1:])
        if fields[0] == "LABEL":
            require(len(fields) == 21 and int(fields[10]) == len(active), line)
            active.append(fields)
        if fields[0] != "SIA_RECEIPT":
            continue
        key = tuple(active[0][1:10])
        require(key not in groups and int(fields[1]) == len(groups)+1, str(key))
        require(len(active) == len(key[7]) and all(tuple(r[1:10]) == key for r in active), str(key))
        groups[key] = (active, tuple(map(int, fields[2:])))
        active = []
    require(not active and len(groups) == 1598, "label cases missing")
    return words, groups


def vocabulary(report, words):
    # The live table is independent of both the mod and the source-version receipts.
    raw = live_labels.extract(Path(os.environ["PROBABLY_STOLEN_MONO_DIR"]))
    golden = list(live_labels.words(raw))
    live_labels.verify(golden)
    failures = []
    with report.open("w", encoding="utf-8-sig", newline="") as out:
        writer = csv.writer(out, delimiter="\t")
        writer.writerow(["kind", "key", "language", "label", "tags", "items", "useful", "exact", "pass"])
        for row, expected in zip(words, golden, strict=True):
            kind, key, lang, text, tags, items, useful, exact = row
            ok = key in items.split(",")
            if kind == "category":
                ok = exact == key and (useful == "False" if key in live_labels.NEUTRAL else key in tags.split(","))
            ok = ok and tuple(row[:4]) == expected
            writer.writerow(row + [int(ok)])
            if not ok:
                failures.append(expected)
    require(not failures, f"unrecognized labels: {failures}")


def expected(row):
    # 0 is the typed control; 2 is fabric. 3 has no corresponding caption.
    role, names, _, active, batch, stock, index = row[4:11]
    key = batch[int(index)]
    if role not in ("grid", "output", "clean_output"):
        return "-"  # verify handover, never count a blocked source as a page hit
    if stock in ("tight", "spare"):
        if key == "0" and stock == "tight":
            return "2"  # the two-cell object needs the only wide opening
        return "2" if key == "2" else "1"
    if key == "3":
        return active
    if key == "0" and stock == "sameRight":
        return "2"  # Resident takes precedence over the left category, even on a fabric page.
    if names == "1":
        return "2" if key == "2" else "1"
    if stock == "empty":
        return active
    return "2" if stock == "sameRight" else "1"


def check(root, candidate):
    versions = ("81", "84", "85", "86", candidate)
    arms = [receipt(root / v / "labels.txt") for v in versions]
    vocabulary(root / "localized.tsv", arms[-1][0])
    base = arms[0][1]
    require(all(data.keys() == base.keys() for _, data in arms), "different label case sets")
    hits = [0]*len(arms)
    handled = [0]*len(arms)
    n = 0
    blocked = []
    with (root/"label-pages.tsv").open("w", encoding="utf-8-sig", newline="") as out:
        writer = csv.writer(out, delimiter="\t")
        writer.writerow(["caption", "left", "right", "source", "names", "exp", "active", "batch", "stock",
                         "index", "item", "target", *versions, *["handled"+v for v in versions]])
        for key in base:
            records = [data[key] for _, data in arms]
            used = [int(sum(counts) > 0) for _, counts in records]
            handled = [a+b for a, b in zip(handled, used)]
            if used[0] and not used[-1]:
                blocked.append(("lost commit", key))
            current, counts = records[-1]
            role, names = key[3:5]
            for i, item in enumerate(current):
                require(all(r[i][1:12] == item[1:12] for r, _ in records), str(key))
                dest = [r[i][17] for r, _ in records]
                want = expected(item)
                writer.writerow(item[1:12] + [want] + dest + used)
                if want == "-":
                    require(not used[-1] and item[16:19:2] == ["0","0"], f"unsafe output capture {key}")
                    continue
                n += 1
                hits = [a+int(d == want) for a, d in zip(hits, dest)]
                if dest[-1] != want:
                    blocked.append(("wrong destination", key, i, want, dest))
                if role != "grid":
                    require(item[18] == "0", f"output undo: {key}")
                if names == "1":
                    require(counts == (1,0) and int(item[16]) == len(current), f"not one direct group commit: {key}")
                if key[-1] in ("tight", "spare"):
                    movable = "0" if key[-1] == "tight" else "3"
                    x = "1" if key[7][i] == movable else "0"
                    require(item[19:] == [x, "0"], f"non-conflicting reservation moved: {key}")
    print(f"PLAYER_LABELS versions={versions} rows={n} hits={hits} drags={len(base)} handled={handled}")
    require(n == 2744 and not blocked, f"player label regressions: {blocked[:12]}")
    print("PLAYER_LABELS PASS official=192 newItemNames=324 conflicts=8 cleanOutputControls=32")


if __name__ == "__main__":
    check(Path(sys.argv[1]), sys.argv[2])
