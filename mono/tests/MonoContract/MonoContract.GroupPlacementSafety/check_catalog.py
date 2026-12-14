"""Run from GroupPlacementSafety with an external evidence directory.

Prepare input from the installed tables, then run the normal run_feedback.py with
SIA_ITEM_CASES=<directory>/item-cases.tsv. Check reads the resulting pages.txt.
A missing source fails except for the reviewed raw-key fallback below.
"""
from collections import Counter
from itertools import product
from pathlib import Path
import csv
import os
import sys

from check_coverage import require
import live_labels

HERE = Path(__file__).resolve().parent
LANGS = live_labels.LANGS
PAIRS = (
    ("bottle", "small_bottled_water", "large_bottled_water", "WATER", "WATER"),
    ("tools", "precision_tool", "precision_tool_adv", "TOOL", "TOOL"),
    ("dressings", "hemostatic_bandage_item", "topical_bandage_item", "MEDICAL", "MEDICAL"),
    ("roe", "graft_tilapia_roe", "gutter_tilapia_roe", "FOOD,MEDICAL", "FOOD"),
)


def resolve(strings):
    names = {(key, lang): text for kind, key, lang, text in live_labels.words(strings) if kind == "item"}
    missing = []
    selectors = (HERE / "legacy_item_keys.tsv").read_text("utf8").splitlines()
    for row in selectors:
        item, key, arg = row.split("\t")
        for lang in LANGS:
            require((item, lang) not in names, item)
            parts = []
            for part in key.split("+"):
                if part.startswith("="):
                    parts.append(part[1:])
                    continue
                value = strings.get(part, {}).get(lang)
                if not value:
                    missing.append((item, lang, part))
                    break
                parts.append(live_labels.formatted(value, arg, lang, strings))
            else:
                names[item, lang] = "".join(parts)
    require(len(names) + len(missing) == 675 * 3, "registered ID matrix")
    require(len({i for i, _ in names} | {i for i, _, _ in missing}) == 675, "ID set")
    return names, missing


def catalog_inputs(names, missing):
    items = [("item", i, lang, text) for (i, lang), text in sorted(names.items())]
    for item, lang, key in missing:
        # D09: LocHelper returns this literal key when the translation is absent.
        # A newly supplied translation always goes through the normal item check.
        require((item, key) == ("sign_berry", "item_sign_berry_name") and lang in LANGS,
                f"missing official localization: {(item, lang, key)}")
        items.append(("raw-key", item, lang, key))
    require(len({(item, lang) for _, item, lang, _ in items}) == 675 * 3, "incomplete catalog")
    return items


def cases(names, strings):
    medical = (HERE / "medical.tsv").read_text("utf8").splitlines()
    require(len(medical) == 23, "medical controls")
    for line in medical:
        item, tags = line.split("\t")
        require("MEDICAL" in tags.split(","), item)
        for lang, on, exp, batch, stock in product(LANGS, "01", "01", ("0","00"), ("empty","sameRight")):
            yield ("medical|"+lang+"|"+item, item, tags, strings["type_medical"][lang],
                   "QXZV", on, exp, batch, stock, "", "", "", "")
    for lang in LANGS:
        for suite, one, two, tags1, tags2 in PAIRS:
            for exp, batch in product("01", ("0","1","01","10")):
                yield (suite+"|"+lang, one, tags1, names[one, lang], names[two, lang], "1", exp,
                       batch, "empty", two, tags2, "", "")
        fruit = names["nutrifruit", lang]
        def sized(label):
            return strings["item_size_"+label+"_of"][lang].replace("{0}", fruit)
        pairs = [("fruit", sized("small"), sized("large"), "l"),
                 ("huge", sized("small"), sized("huge"), "xl")]
        if lang == "zh":
            pairs.append(("alias", "小营养果", "大营养果", "l"))
        for (suite, left, right, size), on, exp, batch, stock in product(
                pairs, "01", "01", ("0","1","01","10"), ("leftHeavy","rightHeavy","empty")):
            yield (suite+"|"+lang, "nutrifruit", "FOOD", left, right, on, exp, batch, stock,
                   "nutrifruit", "FOOD", "nutrifruit_s", "nutrifruit_"+size)


def tsv(path, rows):
    with path.open("w", encoding="utf8", newline="") as file:
        csv.writer(file, delimiter="\t", lineterminator="\n", quoting=csv.QUOTE_NONE,
                   quotechar=None).writerows(rows)


def expected(row, key):
    if row[0].startswith("medical|"):
        return (1, 0), 1 if row[5] == "1" and row[8] == "empty" else 2
    if row[5] == "1":
        return ((2, 0), 1) if key == "0" else ((0, 2), 2)
    return ((2, 0) if key == "0" else (0, 2)), (1 if row[8] == "leftHeavy" else 2)


def check(folder, items, inputs, missing, receipt):
    lines = receipt.read_text("utf-8-sig").splitlines()
    require(lines[-2] == f"ITEM_CASES {len(inputs)}" and lines[-1].startswith("EMBEDDED_MONO exit=0"), "incomplete run")
    words = [line.split("\t") for line in lines if line.startswith("WORD\t")]
    failures = []
    fallback = []
    for word, source in zip(words, items, strict=True):
        require(tuple(word[1:5]) == source, "name source mismatch")
        if source[0] == "raw-key":
            require(word[5:9] == ["", "", "False", ""], f"raw key routed as a name: {word}")
            fallback.append(source[1:])
        elif source[1] not in word[6].split(","):
            failures.append(source)
    tsv(folder/"unrecognized.tsv", failures)
    require(fallback == missing, f"unexpected raw-key receipts: {fallback}")
    available = len(items) - len(fallback)
    print(f"NAMES resolved={available-len(failures)} available={available} fallback={len(fallback)} expected=2025")
    receipts = [line.split("\t") for line in lines if line.startswith("LABEL\t")]
    postings = [line.split("\t") for line in lines if line.startswith("SIA_RECEIPT\t")]
    checks = Counter()
    result = []
    for number, (row, transaction) in enumerate(zip(inputs, postings, strict=True), 1):
        require(int(transaction[1]) == number, "unpaired commit")
        for i, key in enumerate(row[7]):
            actual = receipts[len(result)]
            require(tuple(actual[1:11]) == (row[0], row[3], row[4], "grid", row[5], row[6],
                                           "2", row[7], row[8], str(i)), str(row))
            require(actual[11] == (row[1] if key == "0" else row[9]), "input ID")
            match, dest = expected(row, key)
            # N on an empty inventory can go directly to the game; experimental
            # placement can use the batch transaction rather than the direct path.
            writes = sum(map(int, transaction[2:]))
            native = row[5] == "0" and row[8] == "empty"
            ok = (tuple(map(int, actual[12:14])) == match and int(actual[17]) == dest
                  and int(actual[16]) == len(row[7]) and (writes == 1 or (native and writes == 0)))
            checks[row[0].split("|")[0], ok] += 1
            result.append([row[0], actual[11], row[2] if key=="0" else row[10], *actual[2:11],
                           *actual[12:18], dest, *match, *transaction[2:], int(ok)])
    require(len(receipts) == len(result), "extra deliveries")
    tsv(folder/"item-pages.tsv", [["case","item","tags","left","right","role","on","exp","selected",
                                  "batch","stock","index","Tleft","Tright","Cleft","Cright","captured",
                                  "landed","target","expectedLeft","expectedRight","direct","room","ok"], *result])
    print("ITEM_PAGES", len(result), dict(checks))
    require(all(x[-1] for x in result), "routing differences: see item-pages.tsv")
    require(not failures, "official names: see unrecognized.tsv")
    print("CATALOG PASS")


if __name__ == "__main__":
    mode, directory, *paths = sys.argv[1:]
    folder = Path(directory).resolve()
    require(not folder.is_relative_to(HERE.parents[3]), "external evidence only")
    raw = live_labels.extract(Path(os.environ["PROBABLY_STOLEN_MONO_DIR"]))
    names, missing = resolve(raw)
    items = catalog_inputs(names, missing)
    inputs = list(cases(names, raw))
    if mode == "prepare":
        folder.mkdir(parents=True, exist_ok=True)
        tsv(folder/"items.tsv", items)
        tsv(folder/"missing-sources.tsv", missing)
        tsv(folder/"item-cases.tsv", inputs)
        print("INPUT", len(items), len(inputs), "MISSING", missing)
    elif mode == "check":
        check(folder, items, inputs, missing, Path(paths[0]))
    else:
        raise ValueError(mode)
