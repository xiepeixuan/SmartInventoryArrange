"""Independent page expectations for the fixed warehouse replay (no binary, no observed answers)."""

from collections import Counter
from hashlib import sha256
from json import loads

from check_coverage import require

FROZEN = "75b2e523e6515cd93b2a0ce3f54eb11a679ed46b6a42d943252e5f7e3d2833ad"
# Captions are part of the contract. Do not resolve these with the dictionary under test.
CAPTIONS = [
    ("吃喝", "FOOD ALCOHOL BREVAGE WATER WATER_RATION"),
    ("枪库", "FIREARM"), ("药柜2", "MEDICAL MEDICAL_TOOL"), ("配件", "GUN_MOD"),
    ("弹匣", "AMMUNITION MUNITION"), ("武器库1", "WEAPON MELEE_WEAPON FIREARM"),
    ("Potable water", "WATER WATER_RATION"), ("medkits", "MEDICAL MEDICAL_TOOL"),
    ("обоймы", "AMMUNITION MUNITION"), ("Оружейка2", "WEAPON MELEE_WEAPON FIREARM"),
    ("Misc7", ""), ("食物2", "FOOD"), ("Raw stock", "BASIC_MATERIAL"),
    ("軍火", "WEAPON MELEE_WEAPON FIREARM AMMUNITION MUNITION"),
    ("饮用水", "WATER WATER_RATION"), ("工具柜", "TOOL"),
]
POINTS = dict.fromkeys("""
SUPPLY_CRATE MEDICAL_TOOL ART WATER WATER_RATION FARMING_SUPPLIES CHEMICAL_SUPPLIES FRESH_FOOD
PROCESSED_FOOD TREAT BREVAGE DOCUMENT ACCESS_CARD SEED MODIFIED_SEED BASIC_MATERIAL REFINED_MATERIAL
ENERGY_CELL NARCOTIC POISON STORAGE WATER_PURIFICATION_SUPPLY OXYGEN_SUPPLY ALCOHOL MELEE_WEAPON
FIREARM AMMUNITION MUNITION GUN_MOD NODE HYDROPONIC_MODULE ALARM_MODULE PRINTER_MODULE
EVAPORATOR_MODULE MACHINE ORGAN ARMOR FILTER LOTTERY JUNK
""".split(), 100)
POINTS.update(dict.fromkeys("FOOD MEDICAL MATERIAL SUBSTANCE WEAPON TOOL MODULE".split(), 55))
POINTS["HOUSEHOLD_GOOD"] = 30
NEAR = [set(s.split()) for s in ("AMMUNITION FIREARM", "AMMUNITION GUN_MOD",
                                  "AMMUNITION MUNITION", "WATER WATER_RATION")]


def board(page):
    owners = Counter()
    area = Counter()
    occupied = set(map(tuple, page["off"]))
    total = 0
    for resident in page["items"]:
        owners[resident["id"]] += 1
        occupied.update((resident["x"] + x, resident["y"] + y) for x, y in resident["cells"])
        size = len(resident["cells"]) * 1_000_000
        total += size
        fields = sorted(POINTS.keys() & set(resident["categories"]))
        weight = sum(POINTS[f] for f in fields)
        left = size
        for f in fields:
            share = size * POINTS[f] // weight if f != fields[-1] else left
            area[f] += share
            left -= share
    return owners, area, total, occupied


def preference(item, profile, caption, order):
    owners, area, total, _ = profile
    title, meaning = caption
    same = owners[item["id"]]
    tags = set(item["categories"])
    if same and (not title or tags.intersection(meaning.split())):
        return 0, -same, order, "S+"
    near = set().union(*(pair for pair in NEAR if pair & tags))
    score = (sum(n * (1 if f in tags else 0.5 if f in near else 0)
                 for f, n in area.items()) / total) if total else 0
    # None of the cohort titles are specific product names (T1).
    if tags.intersection(meaning.split()):
        return 1, -score, order, "T2"
    if same:
        return 2, -same, order, "S-"
    if score >= 0.25:
        return 3, -score, order, "C"
    if title == "Misc7":
        return 4, 0, order, "F"
    return 5, 0, order, "N"


def reserve(page, occupied, cells):
    w = max(c[0] for c in cells) + 1
    h = max(c[1] for c in cells) + 1
    for y in range(page["h"] - h + 1):
        for x in range(page["w"] - w + 1):
            if all((x + dx, y + dy) not in occupied for dx, dy in cells):
                occupied.update((x + dx, y + dy) for dx, dy in cells)
                return True
    return False


def target(row, names):
    pages = row["pages"]
    profiles = list(map(board, pages))
    items = row["incoming"]
    seed = int(row["key"].split(":")[1])
    titles = [CAPTIONS[(seed + i * 3) % len(CAPTIONS)] if names else ("", "")
              for i in range(len(pages))]
    # Snapshot content, fixed input orientation, no moves of residents, one unit per ticket.
    # Zero means no target even in the relaxed model; not a game refusal prediction.
    mass = Counter()
    for it in items:
        require(it["units"] == 1, "frozen stack contract changed")
        mass[it["id"]] += len(it["cells"])
    planned = [(0, "no-direct")] * len(items)
    tiers = {}
    for idx in sorted(range(len(items)), key=lambda i: (-mass[items[i]["id"]], items[i]["id"])):
        it = items[idx]
        ranked = [preference(it, profiles[k], titles[k], 0 if k == row["active"] else len(pages)-k)
                  for k in range(len(pages))]
        tiers[idx] = sorted(range(len(pages)), key=ranked.__getitem__)
        for k in tiers[idx]:
            if reserve(pages[k], profiles[k][3], it["cells"]):
                planned[idx] = (k+1, ranked[k][3])
                break
    # A separate, lower-confidence target for tickets without a direct slot.
    # Keep reservations, residents' total area, pins and disabled cells. Relax ONLY movable
    # residents' geometry, not capacity. This is a review goal, not a successful reflow proof.
    if any(not tab for tab, _ in planned):
        free, fixed = [], []
        for page, (_, _, _, board_cells) in zip(pages, profiles):
            free.append(page["w"] * page["h"] - len(board_cells))
            fixed.append(board_cells - {(r["x"] + x, r["y"] + y) for r in page["items"]
                                        if not r["pinned"] for x, y in r["cells"]})
        for idx, ranking in tiers.items():
            if planned[idx][0]:
                continue
            cells = items[idx]["cells"]
            for k in ranking:
                if free[k] >= len(cells) and reserve(pages[k], fixed[k], cells):
                    planned[idx] = (k+1, "room-goal")
                    free[k] -= len(cells)
                    break
    return planned, "/".join(title for title, _ in titles)


def read_frozen(path):
    blob = path.read_bytes()
    require(sha256(blob).hexdigest() == FROZEN, "unreviewed fixture bytes")
    rows = [loads(line) for line in blob.decode("utf-8-sig").splitlines()]
    require(len({row["key"] for row in rows}) == len(rows) == 1383, "frozen inputs")
    return rows
