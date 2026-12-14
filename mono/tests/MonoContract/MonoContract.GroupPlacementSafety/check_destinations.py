"""Run together with check_coverage.py; no historical arm defines an expected page."""

from collections import Counter
import csv
import itertools
import json
from pathlib import Path
import sys

import check_coverage as coverage
from check_coverage import require
from destination_oracle import CAPTIONS, read_frozen, target

# Only reviewed ticket transitions, never the rest of a drag or a coverage exception.
APPROVED = {
    # 3.17.87 rc.3: D09 — exact ticket and page transitions, not entire groups.
    ("name0-exp0", "hidden:219:2", "1:mag_10mm_smg", "3", "5"): "安全交还：整组 5 件不能证明全收，原序交还，实收两件；这票没有走第 3 页的 C 优先。86 也在第 5 页。",
    ("name0-exp0", "hidden:222:2", "6:heavy_pistol_ammo", "4", "3"): "安全交还：页名关；8 件未全收。原序放入加余件腾位，7 件保持不变；不是获批多收的两个页名开配置。",
    ("name0-exp0", "hidden:223:2", "1:laser", "2", "4"): "安全交还：9 件中仅 5 件收下。未先提交局部 C 方案，原序交还；与 86 相同。",
    ("name0-exp1", "hidden:219:2", "1:mag_10mm_smg", "3", "5"): "安全交还：整组 5 件不能证明全收，原序交还，实收两件；这票没有走第 3 页的 C 优先。86 也在第 5 页。",
    ("name0-exp1", "hidden:222:2", "6:heavy_pistol_ammo", "4", "3"): "安全交还：页名关；8 件未全收。原序放入加余件腾位，7 件保持不变；不是获批多收的两个页名开配置。",
    ("name0-exp1", "hidden:223:2", "1:laser", "2", "4"): "安全交还：9 件中仅 5 件收下。未先提交局部 C 方案，原序交还；与 86 相同。",
    ("name1-exp0", "hidden:96:2", "1:common_ore", "1", "2"): "数量不变、只是落页不同：吃喝页保留 processed_meat；mag_10mm 仍回第 1 页，common_ore 的 N 补位改用第 2 页。已批准的是另一票 processed_meat。",
    ("name1-exp0", "hidden:106:2", "8:gl", "1", "4"): "数量不变、只是落页不同：配件名命中后 mag_10mm、laser2 由 3 到 4，gl 也到 4，不再取独立预期的 Misc7 兜底。",
    ("name1-exp0", "hidden:160:2", "3:heavy_pistol_ammo", "1", "2"): "数量不变、只是落页不同：优先给食品等保留位置，processed_cheese 从 2 回 1。余格改变，这票 N 补位到 2。",
    ("name1-exp0", "hidden:196:2", "3:silencer2", "1", "2"): "数量不变、只是落页不同：页 1 留给 small_pistol_ammo 等，nudka 原尺寸缺直放位置，腾位后的 silencer2 在第 2 页。",
    ("name1-exp0", "hidden:219:2", "1:mag_10mm_smg", "3", "5"): "安全交还：整组 5 件不能证明全收，原序交还，实收两件；这票没有走第 3 页的 C 优先。86 也在第 5 页。",
    ("name1-exp0", "hidden:223:2", "1:laser", "2", "4"): "安全交还：9 件中仅 5 件收下。未先提交局部 C 方案，原序交还；与 86 相同。",
    ("name1-exp1", "hidden:96:2", "1:common_ore", "1", "2"): "数量不变、只是落页不同：吃喝页保留 processed_meat；mag_10mm 仍回第 1 页，common_ore 的 N 补位改用第 2 页。已批准的是另一票 processed_meat。",
    ("name1-exp1", "hidden:106:2", "8:gl", "1", "4"): "数量不变、只是落页不同：配件名命中后 mag_10mm、laser2 由 3 到 4，gl 也到 4，不再取独立预期的 Misc7 兜底。",
    ("name1-exp1", "hidden:160:2", "3:heavy_pistol_ammo", "1", "2"): "数量不变、只是落页不同：优先给食品等保留位置，processed_cheese 从 2 回 1。余格改变，这票 N 补位到 2。",
    ("name1-exp1", "hidden:196:2", "3:silencer2", "1", "2"): "数量不变、只是落页不同：页 1 留给 small_pistol_ammo 等，nudka 原尺寸缺直放位置，腾位后的 silencer2 在第 2 页。",
    ("name1-exp1", "hidden:219:2", "1:mag_10mm_smg", "3", "5"): "安全交还：整组 5 件不能证明全收，原序交还，实收两件；这票没有走第 3 页的 C 优先。86 也在第 5 页。",
    ("name1-exp1", "hidden:223:2", "1:laser", "2", "4"): "安全交还：9 件中仅 5 件收下。未先提交局部 C 方案，原序交还；与 86 相同。",
    ("name1-exp1", "hidden:430:2", "0:scrap_metal", "3", "2"): "数量不变、只是落页不同：仅实验开。plate 回同种页 3，原同类页位竞争改变，scrap_metal 用第 2 页。",
    ("name1-exp0", "hidden:264:2", "2:cat_bar", "1", "0"): "原序交还，4 件 4 单位不变；实收 salve 替代 cat_bar（页名开、实验关）",
    ("name1-exp1", "hidden:264:2", "2:cat_bar", "1", "0"): "原序交还，4 件 4 单位不变；实收 salve 替代 cat_bar（页名开、实验开）",
    ("name0-exp0", "hidden:80:2", "3:rod", "-", "0"): "原序交还，实收 8/10；rod 未收，不能全收时以安全为先（3:rod）",
    ("name0-exp1", "hidden:80:2", "3:rod", "-", "0"): "原序交还，实收 8/10；rod 未收，不能全收时以安全为先（3:rod）",
    ("name1-exp0", "hidden:80:2", "3:rod", "-", "0"): "原序交还，实收 8/10；rod 未收，不能全收时以安全为先（3:rod）",
    ("name1-exp1", "hidden:80:2", "3:rod", "-", "0"): "原序交还，实收 8/10；rod 未收，不能全收时以安全为先（3:rod）",
    ("name0-exp0", "hidden:187:2", "4:energy_credit", "4", "3"): "容量不足，实收 7/9，energy_credit 交还后在第 3 页（4:energy_credit）",
    ("name0-exp1", "hidden:187:2", "4:energy_credit", "4", "3"): "容量不足，实收 7/9，energy_credit 交还后在第 3 页（4:energy_credit）",
    ("name1-exp0", "hidden:187:2", "4:energy_credit", "4", "3"): "容量不足，实收 7/9，energy_credit 交还后在第 3 页（4:energy_credit）",
    ("name1-exp1", "hidden:187:2", "4:energy_credit", "4", "3"): "容量不足，实收 7/9，energy_credit 交还后在第 3 页（4:energy_credit）",
    ("name0-exp0", "hidden:260:2", "3:mag_10mm_smg", "2", "1"): "容量不足，实收 8/10，原序交还，保留游戏真实落点（3:mag_10mm_smg）",
    ("name0-exp0", "hidden:260:2", "4:cat_bar", "1", "2"): "容量不足，实收 8/10，原序交还，保留游戏真实落点（4:cat_bar）",
    ("name0-exp1", "hidden:260:2", "3:mag_10mm_smg", "2", "1"): "容量不足，实收 8/10，原序交还，保留游戏真实落点（3:mag_10mm_smg）",
    ("name0-exp1", "hidden:260:2", "4:cat_bar", "1", "2"): "容量不足，实收 8/10，原序交还，保留游戏真实落点（4:cat_bar）",
    ("name1-exp0", "hidden:260:2", "3:mag_10mm_smg", "2", "1"): "容量不足，实收 8/10，原序交还，保留游戏真实落点（3:mag_10mm_smg）",
    ("name1-exp0", "hidden:260:2", "4:cat_bar", "1", "2"): "容量不足，实收 8/10，原序交还，保留游戏真实落点（4:cat_bar）",
    ("name1-exp1", "hidden:260:2", "3:mag_10mm_smg", "2", "1"): "容量不足，实收 8/10，原序交还，保留游戏真实落点（3:mag_10mm_smg）",
    ("name1-exp1", "hidden:260:2", "4:cat_bar", "1", "2"): "容量不足，实收 8/10，原序交还，保留游戏真实落点（4:cat_bar）",
    ("name0-exp0", "hidden:264:2", "2:cat_bar", "1", "0"): "原序交还，实收 4/5；cat_bar 未收，不拆批（2:cat_bar）",
    ("name0-exp1", "hidden:264:2", "2:cat_bar", "1", "0"): "原序交还，实收 4/5；cat_bar 未收，不拆批（2:cat_bar）",
    ("name1-exp0", "hidden:71:2", "1:galaxy_blend", "4", "2"): "与 printer_plastic 交换预留，实收从 9 件增至 10 件（实验关）",
    ("name1-exp0", "hidden:71:2", "4:printer_plastic", "2", "4"): "与 galaxy_blend 交换预留，拼出第十件的空位（实验关）",
    ("name1-exp0", "hidden:2:2", "2:glock_receiver", "3", "2"): "保留武器库1的明确命中，不为 N 清空 T（实验关）",
    ("name1-exp0", "hidden:21:2", "4:smg", "2", "1"): "武器库1 明确匹配，保持 T 而非 N（实验关）",
    ("name1-exp0", "hidden:96:2", "7:processed_meat", "2", "1"): "吃喝明确匹配食物，保持 T 而非 N（实验关）",
    ("name1-exp1", "hidden:71:2", "1:galaxy_blend", "4", "2"): "与 printer_plastic 交换预留，实收从 9 件增至 10 件（实验开）",
    ("name1-exp1", "hidden:71:2", "4:printer_plastic", "2", "4"): "与 galaxy_blend 交换预留，拼出第十件的空位（实验开）",
    ("name1-exp1", "hidden:2:2", "2:glock_receiver", "3", "2"): "保留武器库1的明确命中，不为 N 清空 T（实验开）",
    ("name1-exp1", "hidden:21:2", "4:smg", "2", "1"): "武器库1 明确匹配，保持 T 而非 N（实验开）",
    ("name1-exp1", "hidden:96:2", "7:processed_meat", "2", "1"): "吃喝明确匹配食物，保持 T 而非 N（实验开）",
}
TYPES = ("combat_knife", "handmade_pistol", "heavy_pistol_ammo", "salve")
STOCK = ("empty", "both", "left", "right", "rightGun", "stray", "same")
BATCH = ("0", "1", "2", "012", "210", "03", "30")
WEAPON_DRAGS = 3 * len(STOCK) * 2 ** 4 * len(BATCH)
WEAPON_TICKETS = 3 * len(STOCK) * 2 ** 4 * sum(map(len, BATCH))


def records(root, name):
    for ver in coverage.VERSIONS:
        lines = (root / ver / name).read_text("utf-8-sig").splitlines()
        if name.endswith(".jsonl"):
            yield list(map(json.loads, lines))
        else:
            yield lines


def weapons(root):
    arms = []
    for lines in records(root, "pages.txt"):
        require(f"FEEDBACK_PAGES {WEAPON_DRAGS}" in lines and lines[-1].startswith("EMBEDDED_MONO exit=0"), "weapon host")
        values = [s.split("\t") for s in lines if s.startswith("PAGES\t")]
        arm = {tuple(x[1:9]): x[9:] for x in values}
        require(len(arm) == len(values) == WEAPON_TICKETS, "weapon fixture count or duplicate")
        arms.append(arm)
    both = ("0", "1")
    for fields in itertools.product(("zh", "en", "ru"), STOCK, ("grid", "output"), both, both, "12", BATCH):
        lang, stock, source, names, exp, active, batch = fields
        # Off: content/active page, not the user's unobserved intention.
        unseen = {"empty": active * 3, "both": "122", "same": "122", "left": "11"+active,
                  "right": active+"22", "rightGun": "222", "stray": "22"+active}
        for idx in map(int, batch):
            key = fields + (TYPES[idx],)
            data = [arm[key] for arm in arms]
            require(all(len(d) == 8 and d[-1] in ("0", "1", "2") for d in data), str(key))
            matches = (["1", "0"], ["0", "1"], ["0", "1"], ["0", "0"])
            require(all(d[2:4] == matches[idx] for d in data),
                    "weapon name categories: " + str(key))
            # Salve has no matching page: fall back for that ticket, not its named sibling.
            named = "222" if stock == "stray" else "122"
            wanted = ((named if names == "1" else unseen[stock]) + active)[idx]
            note = " | ".join(",".join(d[:7]) for d in data)
            yield "weapon-name"+names, "/".join(fields), TYPES[idx], wanted, [d[-1] for d in data], note


def frozen(root, fixtures):
    for names in (0, 1):
        plans = [target(row, names) for row in fixtures]
        for exp in (0, 1):
            arm = f"name{names}-exp{exp}"
            data = list(records(root, arm+".jsonl"))
            for case, (plan, titles), *results in zip(fixtures, plans, *data, strict=True):
                key = case["key"]
                ids = [it["id"] for it in case["incoming"]]
                require(all(result["key"] == key and ids == [it["id"] for it in result["applied"]]
                            for result in results), "ticket order: " + key)
                if key in ("hidden:80:2", "hidden:264:2"):
                    # Approvals bind ordered instances, not every transfer with equal counts.
                    before, after = (("1111011101", "1110111101") if key == "hidden:80:2"
                                     else ("01111", "11011"))
                    def units(result):
                        return "".join(str(ticket["units"]) for ticket in result["applied"])
                    if units(results[0]) != units(results[-1]):
                        require((units(results[0]), units(results[-1])) == (before, after)
                                and all(x["items"] == x["units"] == after.count("1")
                                        for x in (results[0], results[-1])), "unapproved receipts: " + key)
                for i, (tab, reason) in enumerate(plan):
                    actual = [res["applied"][i]["tab"] for res in results]
                    require(all(0 <= n <= len(case["pages"]) for n in actual), key)
                    # A reflow can still succeed; keep it visible but never score a lack of page as a hit.
                    yield arm, key, f"{i}:{ids[i]}", str(tab) if tab else "-", list(map(str, actual)), reason+" "+titles


def complex_cases(root):
    for n, batch in enumerate(zip(*records(root, "complex.jsonl"), strict=True)):
        x = batch[0]
        require(n+1 == x["caseId"] and all(len(r["actual"]) == r["items"] == x["items"] for r in batch),
                f"complex:{n}")
        for i in range(x["items"]):
            g = i % x["kinds"]
            expected = 0 if n % 17 == 0 else 1 if g % 5 == 0 else 2 + g % (x["pages"]-1)
            require(all(r["expected"][i]["Item2"] == expected for r in batch), "changed complex fixture")
            yield "complex", str(n+1), str(i), str(expected), [str(r["actual"][i]) for r in batch], x["expected"][i]["Item3"]


def outputs(root):
    arms = []
    for lines in records(root, "output.tsv"):
        rows = [line.split("\t") for line in lines if line.count("\t") == 12][1:]
        failures = sum(row[-1] == "False" for row in rows)
        require(len(rows) == 137 and f"OUTPUT cases=137 failures={failures}" in lines
                and lines[-1].startswith(f"EMBEDDED_MONO exit={int(failures > 0)} "), "machine host")
        arms.append(rows)
    for batch in zip(*arms, strict=True):
        first = batch[0][:6]
        require(all(x[:6] == first for x in batch), "changed machine fixture")
        case, machine, group, names, exp, facility = first
        # Injection and scope controls remain in the machine contract, not this quality denominator.
        if case not in {"base", "growth", "no-room", "mixed"}:
            continue
        want = [1, 1] if names == "False" else [3, 2] if machine == "auto_butcher" else [2, 2]
        for i in range(2 if group == "True" else 1):
            yield "output", "/".join(first), str(i), str(want[i]), [
                str(1 + int(r[9].split(",")[i])) for r in batch], "active/food/luxury"


def balances(row):
    # For merged units the trace exposes page × ID deltas, not individual identities.
    stock = int(row[2][5:]) if row[2].startswith("stock") else 0
    values = Counter()
    for page, board in enumerate(row[24].split("/"), 1):
        for cell in filter(None, board.split(";")):
            kind, count = cell.split("@")[0].split(":")
            if kind != "stone":
                require(kind in ("medical", "supply"), cell)
                values[page, kind] += int(count)
    if row[3] == "merge":
        values[2, "medical"] -= 5
    if row[3] == "corner":
        values[2, "medical"] -= max(1, stock)
    require(values.total() == int(row[19]), row[1])
    # Timing deliberately diverts the first stack; count its verified receipt separately.
    return values[1,"medical"], values[1,"supply"], values[2,"medical"], values[2,"supply"], int(row[23])


def groups(root):
    native = (root / "group-native.tsv").read_text("utf-8-sig").splitlines()
    require(native[-1].startswith("EMBEDDED_MONO exit=0"), "native arm")
    traces = [[s.split("\t") for s in lines if s.startswith("ROW\t")]
              for lines in [native, *records(root, "groups.txt")]]
    for vanilla, *batch in zip(*traces, strict=True):
        require(all(row[1:13] == vanilla[1:13] for row in batch), "group pairing")
        no, suite, profile, kind, source, n, mixed, key, room, route = vanilla[1:11]
        if kind == "grid" or route == "0":
            continue
        supply = int(n)//2 if mixed == "1" else 0
        med = int(vanilla[17]) - supply
        control = source.startswith("slot") or key == "shift" or suite == "timing"
        if control:
            expected = balances(vanilla)
        elif profile == "empty":
            expected = (med, supply, 0, 0, 0)
        elif profile == "merge":
            expected = (0, supply, med, 0, 0)
        else:
            require(profile == "corner", profile)
            # Medical residents on 2; the two-by-two supply cannot fit over the obstacle on 1.
            expected = (0, 0, med, supply, 0)
        yield ("native-control" if control else "group"), no, "M1,S1,M2,S2,diverted", str(expected), [
            str(balances(x)) for x in batch], "/".join(vanilla[2:11])


def named(root):
    # The original named scenarios author their logical page before Drop(). Use the fixture
    # expectation, never the observed page of the first arm. All arms must supply that same input.
    for name, marker in (("rank", "NAME_RANK_MATRIX PASS"), ("named", "NAMED_ROUTE PASS")):
        for output in records(root, name + ".txt"):
            require(output[-1].startswith("EMBEDDED_MONO exit=0")
                    and any(line.startswith(marker) for line in output), name + " incomplete")
    for data in records(root, "rank-captions.jsonl"):
        for (label, tags), entry in zip(CAPTIONS, data, strict=True):
            require(entry["caption"] == label and set(tags.split()) == set(entry["Tags"])
                    and entry["Fallback"] == (label == "Misc7") and not entry["Items"], label)
    for batch in zip(*records(root, "named-route-results.jsonl"), strict=True):
        key = batch[0]["id"]
        target = batch[0]["expected"]
        tier = batch[0]["expectedLayer"]
        if key.startswith("magazine-russian-name-before-same-"):
            # This fixture stocks logical page 1. Historical files still describe
            # the old category target (logical page 2); never rewrite their receipts.
            variant, facility = map(int, key.split("-")[-2:])
            offset = variant + facility
            require(target == [(2+offset) % 3+1], key)
            target, tier = [(1+offset) % 3+1], "S"
        for x in batch:
            require(x["id"] == key and x["expected"] in (batch[0]["expected"], target)
                    and len(x["actual"]) == len(target), key)
        for i, page in enumerate(target):
            yield "named", key, str(i), str(page), [str(r["actual"][i]) for r in batch], tier
    first = {"neutral-default", "neutral-unknown", "category-existing", "compatible-vs-native",
             "fallback-existing", "conflicting-existing", "foreign-specific"}
    second = {"specific-over-neutral", "specific-over-compatible"}
    for batch in zip(*records(root, "rank.jsonl"), strict=True):
        row = batch[0]
        fields = ("key", "stockTitle", "blankTitle", "exp", "names", "facility", "id")
        key = "/".join(str(row[f]) for f in fields)
        require(all(all(x[f] == row[f] for f in fields) for x in batch) and row["key"] in first | second, key)
        expected = "2" if row["names"] and row["key"] in second else "1"
        yield "rank", key, row["id"], expected, [str(x["landed"]) for x in batch], row["tier"]


PEERS = {"peer-first": 124, "sia-first": 124, "two-providers": 8, "late": 8}


def peer_rows(path, count):
    lines = path.read_text("utf-8-sig").splitlines()
    rows = [s.split("\t") for s in lines if s.startswith("ROW\t")]
    obs = [s.split("\t") for s in lines if s.startswith("OBS\t")]
    receipts = [s.split("\t") for s in lines if s.startswith("SIA_RECEIPT\t")]
    require(len(rows) == len(obs) == len(receipts) == count
            and lines[-1].startswith("EMBEDDED_MONO exit=0"), str(path))
    for case, observation, receipt in zip(rows, obs, receipts):
        require(case[1] == receipt[1], "unpaired peer observer")
        yield observation[2:9], case, int(case[22]) > 0 and sum(map(int, receipt[2:])) > 0


def peer_pages(root):
    for order, count in PEERS.items():
        for batch in zip(*(peer_rows(root / v / (order+".tsv"), count) for v in coverage.VERSIONS), strict=True):
            key = batch[0][0]
            require(all(x[0] == key for x in batch), "peer pairing")
            size, _, profile, mode, _, route, _ = key
            if route != "True":
                continue
            supply = int(size == "group")
            if mode in ("null", "late"):
                want = (0, 0, 0, 0, 0)
            elif mode == "mixed":
                want = (0, 1, 0, 0, 0)
            elif mode == "pass" and profile == "merge":
                want = (0, supply, 2, 0, 0)
            else:
                require(mode in ("pass", "slot"), str(key))
                want = (2, supply, 0, 0, 0)
            yield ("peer-pass" if mode == "pass" else "peer-control"), "/".join([order]+key), \
                "M1,S1,M2,S2,diverted", str(want), [str(balances(r)) for _, r, _ in batch], mode


def quality(root, rows, versions):
    """One vote per drop; merged stacks are compared as page balances, never fake IDs."""
    summary = []
    for label in ("all-addressable", "direct-only", "frozen", "frozen-direct", "weapon"):
        cases = {}
        for arm, key, _, target_page, *rest in rows:
            if arm.endswith("-control") or target_page in ("0", "-"):
                continue
            if label.startswith("frozen") and arm not in coverage.ON:
                continue
            if label == "weapon" and not arm.startswith("weapon-"):
                continue
            if "direct" in label and rest[-1].startswith("room-goal "):
                continue
            cases.setdefault((arm, key), []).append([x == target_page for x in rest[:-1]])
        for i, ver in enumerate(versions):
            totals = [all(slot[i] for slot in batch) for batch in cases.values()]
            slots = [slot[i] for batch in cases.values() for slot in batch]
            if not slots:
                continue
            summary.append(dict(scope=label, version=ver, dragHit=sum(totals), dragN=len(totals),
                                dragRate=f"{sum(totals)/len(totals):.5%}", ticketHit=sum(slots),
                                ticketN=len(slots), ticketRate=f"{sum(slots)/len(slots):.5%}"))
    if summary:
        coverage.write(root/"quality.tsv", summary)


def compare(root, inputs, expected_sizes):
    versions = coverage.VERSIONS
    all_rows, wrong, losses, unlisted = [], [], [], []
    unresolved = []
    totals, drags, seen = {}, {}, set()
    for arm, key, ticket, expected, actual, evidence in inputs:
        uid = (arm, key, ticket)
        require(uid not in seen and len(actual) == len(versions), str(uid))
        seen.add(uid)
        entry = [*uid, expected, *actual, evidence]
        all_rows.append(entry)
        stat = totals.setdefault(arm, Counter())
        stat["rows"] += 1
        if evidence.startswith("room-goal "):
            stat["room"] += 1
        if expected == "-":
            stat["noDirect"] += 1
            # Absence of a feasible target under our packing model is not permission to lose
            # a delivered item. A receipt is not evidence of its ideal destination, either.
            if actual[0] != "0" and actual[-1] == "0" and not (
                    actual[0] == "2" and (*uid, expected, "0") in APPROVED):
                unresolved.append(entry)
            continue
        for ver, page in zip(versions, actual):
            k = (arm, key, ver)
            drags[k] = drags.get(k, True) and page == expected
            if page == expected:
                stat[ver] += 1
            else:
                wrong.append([ver, *entry])
                if actual[0] == expected:
                    reason = APPROVED.get((*uid, expected, page), "")
                    losses.append([ver, reason or "UNLISTED", *entry])
                    if not reason and ver == versions[-1]:
                        unlisted.append(uid)
    columns = ["arm", "case", "ticket", "expected", *versions, "basis"]
    for name, header, rows in [
        ("pages", columns, all_rows), ("wrong", ["version", *columns], wrong),
        ("losses", ["version", "reason", *columns], losses),
        ("unresolved-receipts", columns, unresolved)
    ]:
        with (root / (name+".tsv")).open("w", encoding="utf-8-sig", newline="") as f:
            writer = csv.writer(f, delimiter="\t")
            writer.writerow(header)
            writer.writerows(rows)
    summary = []
    for arm, stat in totals.items():
        den = stat["rows"] - stat["noDirect"]
        summary.append(dict(arm=arm, rows=stat["rows"], noTarget=stat["noDirect"], roomGoal=stat["room"], scored=den,
                            **{"ok"+v: stat[v] for v in versions},
                            drags=sum(a == arm and v == versions[0] for a, _, v in drags),
                            **{"all"+v: sum(ok for (a, _, ver), ok in drags.items()
                                            if a == arm and v == ver) for v in versions}))
    coverage.write(root/"accuracy.tsv", summary)
    require({k: t["rows"] for k,t in totals.items()} == expected_sizes, f"fixture sizes: {summary}")
    quality(root, all_rows, versions)
    require(not unlisted and not unresolved,
            f"UNLISTED destination losses: {len(unlisted)}, no-target receipt losses: {len(unresolved)}; "
            "see losses.tsv and unresolved-receipts.tsv")
    print(f"SIA_DESTINATION PASS rows={len(all_rows)} newLosses=0; see accuracy.tsv and wrong.tsv")


def main(root, path, candidate="86"):
    require(candidate.isdigit() and int(candidate) >= 86, "candidate suffix")
    coverage.VERSIONS = ("81", "84", "85", candidate)
    coverage.check(root)
    fixtures = read_frozen(path)
    inputs = itertools.chain(weapons(root), outputs(root), complex_cases(root), groups(root),
                             named(root), peer_pages(root), frozen(root, fixtures))
    compare(root, inputs, {
        "weapon-name0": WEAPON_TICKETS // 2, "weapon-name1": WEAPON_TICKETS // 2,
        "output": 146, "complex": 1942,
        "named": 324, "rank": 72, "peer-pass": 40, "peer-control": 112,
        "group": 440, "native-control": 708, **dict.fromkeys(coverage.ON, 3681)
    })


if __name__ == "__main__":
    main(Path(sys.argv[1]), Path(sys.argv[2]), *sys.argv[3:])
