"""Same-ID inventory return check. The current mod does not define its reference answers."""
from collections import Counter
import csv
from itertools import product
from pathlib import Path
import sys

from check_coverage import require
from live_labels import LANGS


def inputs(live):
    labels = {(kind, key, lang): text for kind, key, lang, text in live}
    for lang in LANGS:
        right = labels["category", "HOUSEHOLD_GOOD", lang]
        for group, title in (
            ("neutral", "QXZV"), ("compatible", right),
            ("specific", {"zh": "营养果", "en": "Nutrifruit", "ru": "Нутрифрукты"}[lang]),
        ):
            yield f"{group}|{lang}|control", "shampoo", "HOUSEHOLD_GOOD", title, right
        for tag, item in (("FOOD", "nutrifruit"), ("MEDICAL", "salve"),
                          ("ART", "cassette10d"), ("TOOL", "current_converter")):
            caption = labels["category", tag, lang]
            yield f"regular|{lang}|{tag}", item, tag, caption, caption
        for kind, key, language, text in live:
            if kind == "item" and language == lang:
                yield f"new|{lang}|{key}", "shampoo", "HOUSEHOLD_GOOD", text, right
    for key, text in enumerate(("棉花织物", "韧棉织物", "食物2", "药柜", "工具箱", "日用品",
                                "电子零件", "废品", "杂物", "衣服", "清洁用品", "原材料")):
        yield f"common|zh|{key}", "shampoo", "HOUSEHOLD_GOOD", text, "日用品"


def load(path, count):
    lines = path.read_text("utf-8-sig").splitlines()
    require(lines[-2:] and lines[-2] == f"SAME_CASES {count}" and lines[-1].startswith("EMBEDDED_MONO exit=0"),
            f"incomplete same-ID run: {path}")
    result = {}
    for line in lines:
        if not line.startswith("SAME\t"):
            continue
        row = line.split("\t")
        key = tuple(row[1:11])
        require(len(row) == 17 and key not in result and row[-1] in ("1", "2"), str(key))
        result[key] = row[11:]
    return result


def check(root, live, candidate):
    cases = list(inputs(live))
    require(len(cases) == 357 and len({row[0] for row in cases}) == len(cases), "same-ID caption set")
    count = len(cases) * 64
    folder = root / "same-id"
    versions = ("81", "86", "87rc1", candidate)
    results = [load(folder / (ver + ".txt"), count) for ver in versions]
    totals = Counter()
    exceptions = 0
    misses = 0
    columns = ["case", "sameTitle", "alternate", "source", "names", "exp", "batch", "space", "index", "item"]
    with (folder / "tickets.tsv").open("w", encoding="utf-8-sig", newline="") as all_file, (
        folder / "changes.tsv"
    ).open("w", encoding="utf-8-sig", newline="") as changes:
        outputs = [csv.writer(stream, delimiter="\t") for stream in (all_file, changes)]
        for writer in outputs:
            writer.writerow(columns + list(versions) + ["titleItems", "tags", "assessment"])
        for family, item, _, title, alternate in cases:
            for params in product(("grid", "output"), "01", "01", ("openSame", "closeSame"), ("0", "00", "03", "30")):
                source, names, exp, space, batch = params
                for index, char in enumerate(batch):
                    key = (family, title, alternate, source, names, exp, batch, space,
                           str(index), item if char == "0" else "probe_unclassified")
                    records = [arm.pop(key) for arm in results]
                    if char != "0":
                        continue
                    pages = [record[-1] for record in records]
                    for version, page in zip(versions, pages):
                        totals[version] += int(page == "1")
                    totals["samples"] += 1
                    left, right, products, tags, _, _ = records[-1]
                    assessment = ""
                    if pages[0] == "1" and pages[-1] != "1":
                        # The author accepted S- only for an actual foreign item title,
                        # never for an inferred substring or a foreign category alone.
                        exact = family.startswith(("specific|", "new|")) or title in ("棉花织物", "韧棉织物", "工具箱")
                        if (names == "1" and exact and products and item not in products.split(",")
                                and left == "0" and right == "1"):
                            assessment = "S- exact other item"
                            exceptions += 1
                        else:
                            assessment = "UNLISTED"
                            misses += 1
                    record = [*key, *pages, products, tags, assessment]
                    outputs[0].writerow(record)
                    if len(set(pages)) > 1:
                        outputs[1].writerow(record)
    require(not any(results) and totals["samples"] == count * 5 // 4, "missing or excess tickets")
    print("SAME_ID", count, dict(totals), "S- exceptions", exceptions, "unlisted", misses)
    require(not misses and totals[candidate] + exceptions >= totals["81"], "same-ID losses")


if __name__ == "__main__":
    mode, table, folder, *args = sys.argv[1:]
    live = [line.split("\t") for line in Path(table).read_text("utf-8-sig").splitlines()]
    if mode == "prepare":
        dest = Path(folder)
        dest.mkdir(parents=True, exist_ok=True)
        (dest / "cases.tsv").write_text("".join("\t".join(row) + "\n" for row in inputs(live)), encoding="utf8")
    else:
        check(Path(folder), live, args[0])
