"""Read the installed game's localization bundles in place. No game process or exported assets."""
import argparse
import csv
from pathlib import Path
import hashlib
import re


LANGS = ("zh", "en", "ru")
# UI selectors and bare generic captions are labels, not routing preferences.
NEUTRAL = {"ALL_TYPE", "ALL_TYPE_EXCEPT_CONTRABAND", "STORAGE", "NODE",
           "MODDABLE", "RESTRICTED_1", "RESTRICTED_2", "RESTRICTED_3"}


def table(path):
    import UnityPy
    archive = UnityPy.load(str(path))
    return {value["m_Name"]: value for obj in archive.objects if obj.type.name == "MonoBehaviour"
            and (value := obj.read_typetree()).get("m_Name")}


def extract(game):
    folder = game / "Probably Stolen_Data/StreamingAssets/aa/StandaloneWindows64"
    keys = table(folder / "localization-assets-shared_assets_all.bundle")
    result = {}
    for lang in LANGS:
        bundle, = folder.glob(f"localization-string-tables-*({lang})_assets_all.bundle")
        values = table(bundle)
        for section in ("Mechanic", "Item", "UI"):
            lookup = {r["m_Id"]: r["m_Localized"] for r in values[section + "_" + lang]["m_TableData"]}
            for entry in keys[section + " Shared Data"]["m_Entries"]:
                key = entry["m_Key"]
                if (section in ("Mechanic", "Item") or key.startswith("item_")
                        or key in {"ui_aug_guide_name", "book_hand_name", "intel_rev_codeword_title"}):
                    result.setdefault(key, {})[lang] = lookup.get(entry["m_Id"], "")
    return result


def formatted(raw, arg, lang, strings):
    if arg == "-":
        return raw
    if not arg.isdigit():
        return raw.replace("{0}", strings[arg][lang])
    text = raw.replace("{0}", arg)
    if lang == "ru":
        n = int(arg)
        form = 2 if 11 <= n % 100 <= 14 else 0 if n % 10 == 1 else 1 if n % 10 in (2, 3, 4) else 2
        text = re.sub(r"\{0:plural:([^{}]+)\}", lambda m: m[1].split("|")[form], text)
    return text


def words(strings):
    for key in sorted(strings):
        if key.startswith("type_"):
            for lang in LANGS:
                yield "category", key[5:].upper(), lang, strings[key][lang]
    file = Path(__file__).with_name("item_keys.tsv")
    with file.open(encoding="utf8") as stream:
        for item, key, arg in csv.reader(stream, delimiter="\t"):
            for lang in LANGS:
                yield "item", item, lang, formatted(strings[key][lang], arg, lang, strings)


def verify(rows):
    categories = [r for r in rows if r[0] == "category"]
    items = [r for r in rows if r[0] == "item"]
    if len(categories) != 64*3 or len(items) != 108*3:
        raise ValueError("game label set changed or new-item matrix incomplete")
    if len(set(r[:3] for r in rows)) != len(rows) or any(not r[3] or set(r[3]) & set("\t\n{}") for r in rows):
        raise ValueError("missing, repeated or unformatted game label")
    directory = Path(__file__).resolve().parents[3] / "src/SmartInventoryArrange.Mono/Adapters"
    vocabulary = directory / "NamedTabVocabulary.tsv"
    entries = [line.split("\t") for line in vocabulary.read_text("utf-8-sig").splitlines()
               if line and not line.startswith("#")]
    actual = [(kind, key, lang, text) for kind, key, origin, lang, text in entries if origin == "game-category"]
    if sorted(actual) != sorted(categories):
        raise ValueError(f"official labels drifted: {sorted(set(categories)^set(actual))}")
    missing = set(items) - {(kind, key, lang, text) for kind, key, origin, lang, text in entries if origin == "game-item"}
    if missing:
        raise ValueError(f"game item missing: {sorted(missing)}")
    return "".join("\t".join(r) + "\n" for r in rows).encode("utf8")


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("game", type=Path)
    cli.add_argument("output", type=Path)
    args = cli.parse_args()
    payload = verify(list(words(extract(args.game))))
    args.output.write_bytes(payload)
    print("OFFICIAL_SOURCES PASS categories=192 items=324 sha256=" + hashlib.sha256(payload).hexdigest())
