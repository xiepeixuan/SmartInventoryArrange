"""Bootstrap or append the Workshop version ledger from release readback records only."""
from __future__ import annotations

import argparse
import json
import os
import re
import sys
from pathlib import Path
from tempfile import NamedTemporaryFile
from xml.etree import ElementTree
from zipfile import BadZipFile

from release_guard import (COMMIT, DLL, FILES, ITEM_ID, LEDGER, SHA, VERSION, GuardError,
                           check_append_only, compare_approved, file_sha, has, inspect_package,
                           read_json, require, validate_history)

VERIFICATION_FILES = ("VERIFICATION.txt", "VERIFICATION-CONTENT.txt")
RECEIPT_FILES = ("published-workshop-state.json", "published-state.json", "before-CURRENT_WORKSHOP.json")
OK_READBACK = re.compile(r"(?:^|\s)(?:READBACK PASS|REMOTE_VERIFY PASS|REMOTE_PAYLOAD PASS)\b|downloaded four exact files", re.M)
SOURCE_LINE = re.compile(r"(?:^\s*(?:Candidate source|Release source|Source commit)\s*:[^\r\n]*?|\bExact game-tested candidate\s+)([0-9a-f]{40})\b", re.M)


def value_sha(obj: dict, *keys: str) -> str | None:
    return next((obj[k].upper() for k in keys if isinstance(obj.get(k), str) and has(SHA, obj[k].upper())), None)


def file_map(value: object) -> dict[str, str] | None:
    if isinstance(value, dict) and value.keys() == FILES and all(isinstance(v, str) and has(SHA, v.upper()) for v in value.values()):
        return {name: value[name].upper() for name in sorted(FILES)}
    return None


def item(obj: dict) -> str:
    return str(obj.get("workshopItemId", obj.get("publishedFileId", obj.get("itemId", obj.get("publishedfileid", "")))))


def manifest_id(value: object) -> str | None:
    value = str(value) if value is not None else ""
    return value if re.fullmatch("[1-9][0-9]*", value) else None


def get_record(obj: dict, trusted_path: str) -> dict | None:
    version = obj.get("version")
    if not has(VERSION, version) or item(obj) != ITEM_ID or not (obj.get("published") is True or obj.get("uploaded") is True):
        return None
    manifest = manifest_id(obj.get("remoteContentManifest", obj.get("contentHandle")))
    files = file_map(obj.get("actualDownloadedHashes")) or file_map(obj.get("remoteFiles"))
    dll = value_sha(obj, "candidateSha256", "dllSha256")
    readback = (obj.get("remoteDownloadVerified") is True and manifest_id(obj.get("actualDownloadedManifest")) == manifest or
                obj.get("downloadVerified") is True and obj.get("downloadedFiles") == 4)
    if readback and files:
        require(dll is None or dll == files[DLL], "SIA_VERSION_HISTORY_COLLISION", f"version={version} receipt download does not match candidate")
        dll = files[DLL]
    if obj.get("remoteDownloadVerified") is False:
        # An upload with stale download is historical evidence of occupation, not proof of bytes downloaded.
        readback = False
        files = None
    source = obj.get("sourceCommit")
    return {
        "version": version, "workshopManifest": manifest, "dllSha256": dll,
        "zipSha256": value_sha(obj, "packageSha256", "archiveSha256"),
        "commit": source if has(COMMIT, source) else None,
        "proof": [trusted_path], "_readback": bool(readback and files and manifest), "_files": files,
    }


def json_file(path: Path, root: Path) -> dict:
    if not path.is_file():
        return {}
    require(path.resolve().is_relative_to(root.resolve()), "SIA_VERSION_HISTORY_PATH", f"unexpected receipt path {path.name}")
    data = read_json(path)
    return data if isinstance(data, dict) else {}


def workshop_details(obj: dict) -> dict:
    response = obj.get("response")
    if isinstance(response, dict):
        rows = response.get("publishedfiledetails", [])
        matches = [row for row in rows if isinstance(row, dict) and item(row) == ITEM_ID]
        return matches[0] if len(matches) == 1 else {}
    return obj


def stage_bytes(folder: Path, root: Path) -> tuple[str | None, dict[str, str] | None]:
    if not folder.is_dir() or not folder.resolve().is_relative_to(root.resolve()):
        return None, None
    members = [folder / name for name in FILES]
    if not all(p.is_file() and not p.is_symlink() and p.resolve().parent == folder.resolve() for p in members):
        return None, None
    m = ElementTree.parse(folder / "manifest.xml").getroot()
    v = m.findtext("ModVersion")
    if m.findtext("ID") != "smart_inventory_arrange" or not has(VERSION, v):
        return None, None
    return v, {x.name: file_sha(x) for x in members}


def bootstrap(workshop_root: Path) -> list[dict]:
    release = workshop_root / "release"
    records: dict[tuple[str, str | None], dict] = {}
    current_path = workshop_root / "CURRENT_WORKSHOP.json"
    current = get_record(json_file(current_path, workshop_root), current_path.name)
    require(bool(current and current["_readback"]), "SIA_VERSION_HISTORY_CURRENT_UNVERIFIED",
            "CURRENT_WORKSHOP.json needs the verified four-file readback")

    def add(record: dict) -> None:
        key = (record["version"], record["workshopManifest"] or "unbound:" + (record["dllSha256"] or "-"))
        if key not in records:
            records[key] = record
            return
        prior = records[key]
        for field in ("dllSha256", "zipSha256", "commit", "_files"):
            if prior[field] is not None and record[field] is not None and prior[field] != record[field]:
                raise GuardError(f"SIA_VERSION_HISTORY_COLLISION version={key[0]} manifest={key[1]} field={field}")
            if prior[field] is None:
                prior[field] = record[field]
        prior["_readback"] |= record["_readback"]
        prior["proof"] = sorted(set(prior["proof"] + record["proof"]))

    add(current)
    for directory in sorted(release.glob("workshop-publish-*")):
        if not directory.is_dir() or directory.is_symlink() or directory.resolve().parent != release.resolve():
            continue
        roots = directory.relative_to(workshop_root).as_posix()
        receipts = {}
        for name in RECEIPT_FILES:
            data = get_record(json_file(directory / name, directory), f"{roots}/{name}")
            if data:
                receipts[name] = data
                add(data)
        summaries = []
        for name in VERIFICATION_FILES:
            f = directory / name
            if f.is_file() and not f.is_symlink() and f.resolve().parent == directory.resolve():
                summaries.append((name, f.read_text(encoding="utf-8-sig", errors="replace")))
        package = json_file(directory / "package.json", directory)
        after_name = "remote-after.json"
        after = workshop_details(json_file(directory / after_name, directory))
        newer = workshop_details(json_file(directory / "remote-final.json", directory))
        if item(newer) == ITEM_ID and manifest_id(newer.get("hcontent_file")):
            after_name, after = "remote-final.json", newer
        observed_manifest = manifest_id(after.get("hcontent_file")) if item(after) == ITEM_ID else None
        v, staged = stage_bytes(directory / "content", directory)
        # Publication attempt without a verified download still reserves its named version.
        if v is None and has(VERSION, directory.name.removeprefix("workshop-publish-")):
            v = directory.name.removeprefix("workshop-publish-")
        if v is None or not (staged or observed_manifest or any(n != "before-CURRENT_WORKSHOP.json" for n in receipts)):
            continue
        same_release = [s for n, s in receipts.items() if n != "before-CURRENT_WORKSHOP.json" and s["version"] == v]
        if not observed_manifest:
            observed_manifest = next((s["workshopManifest"] for s in same_release if s["workshopManifest"] is not None), None)

        proof = []
        if observed_manifest and item(after) == ITEM_ID:
            proof.append(f"{roots}/{after_name}")
        if staged:
            proof.append(f"{roots}/content/manifest.xml")
        check: dict = json_file(directory / "remote-content-hashes.json", directory)
        remote_read = file_map(check.get("files", check))
        proved = bool(staged and remote_read == staged and check.get("version") == v and
                      check.get("startedWithEmptyCache") is True and
                      observed_manifest and manifest_id(check.get("installedManifest")) == observed_manifest)
        if proved:
            proof.append(f"{roots}/remote-content-hashes.json")
        if not proved and observed_manifest and staged:
            # Legacy verification only counts with an affirmative four-file readback and published manifest.
            for name, summary in summaries:
                if OK_READBACK.search(summary):
                    proof.append(f"{roots}/{name}")
                    proved = bool(re.search(r"(?:files|downloadedFiles)=4/4|downloaded four exact files", summary))
                    if proved:
                        remote_read = staged
                        break
        verified = get_record(json_file(directory / "published-workshop-state.json", directory),
                              f"{roots}/published-workshop-state.json")
        if verified and verified["_readback"] and verified["workshopManifest"] == observed_manifest:
            require(not staged or verified["_files"] == staged, "SIA_VERSION_HISTORY_COLLISION",
                    f"version={v} staged files differ from verified state")
            proved, remote_read = True, verified["_files"]

        source = package.get("sourceCommit", package.get("commit"))
        zip_sha = value_sha(package, "archiveSha256", "zipSha256", "zip")
        if package and has(COMMIT, source) and staged and file_map(package.get("files")) == staged:
            proof.append(f"{roots}/package.json")
        else:
            source = next((m[1] for name, summary in summaries if (m := SOURCE_LINE.search(summary))), None)
            if source:
                proof.extend(f"{roots}/{n}" for n, s in summaries if SOURCE_LINE.search(s))
        approved_archive = release / f"SmartInventoryArrange.Mono-{v}.zip"
        candidate = None
        if staged and approved_archive.is_file() and not approved_archive.is_symlink():
            try:
                candidate = inspect_package(approved_archive, v)
            except (GuardError, ValueError, ElementTree.ParseError, BadZipFile):
                # Old packages may be flat or unavailable. Never claim an unproven packaged hash.
                candidate = None
        if not (candidate and candidate.hashes == staged and (zip_sha is None or zip_sha == candidate.zip_sha256)):
            zip_sha = None
        else:
            zip_sha = candidate.zip_sha256
            proof.append(approved_archive.relative_to(workshop_root).as_posix())
        add({
            "version": v, "workshopManifest": observed_manifest,
            "dllSha256": staged[DLL] if staged else value_sha(package, "dllSha", "dllSha256", "dll"),
            "zipSha256": zip_sha, "commit": source if has(COMMIT, source) else None,
            "proof": proof or [roots],
            "_readback": proved, "_files": remote_read if proved else None,
        })

    def order(r: dict):
        return (tuple(int(x) for x in r["version"].split("-")[0].split(".")),
                r["version"], int(r["workshopManifest"] or "0"))
    out = []
    for r in sorted(records.values(), key=order):
        proved = r.pop("_readback")
        r.pop("_files")
        r["state"] = ("published" if proved and all(r[k] is not None for k in
                    ("dllSha256", "zipSha256", "commit", "workshopManifest")) else "reserved")
        out.append(r)
    require(any(r["state"] == "published" and r["version"] == current["version"] and
                r["workshopManifest"] == current["workshopManifest"] for r in out),
            "SIA_VERSION_HISTORY_CURRENT_UNVERIFIED", "latest published tuple missing")
    return out


def append_event(ledger: Path, approval_path: Path, archive: Path, readback_path: Path | None) -> list[dict]:
    approval = read_json(approval_path)
    package = inspect_package(archive)
    source = approval.get("sourceCommit", approval.get("commit"))
    require(has(COMMIT, source), "SIA_APPROVAL_BINDING", "full source commit required")
    compare_approved(package, approval, source)
    proof = [approval_path.name, archive.name]
    manifest = None
    if readback_path:
        readback = get_record(read_json(readback_path), readback_path.name)
        require(bool(readback and readback["_readback"] and readback["version"] == package.version and
                    readback["dllSha256"] == package.hashes[DLL] and readback["_files"] == package.hashes and
                    readback["zipSha256"] == package.zip_sha256 and readback["commit"] == source),
                "SIA_VERSION_READBACK_UNPROVEN", f"version={package.version}")
        proof.append(readback_path.name)
        manifest = readback["workshopManifest"]
    # Standalone import ledgers are not dispatch credentials. Only a signed
    # event may enter the project ledger; exact retries are read-only.
    actual = ledger.resolve()
    if actual.as_posix().casefold().endswith("/" + LEDGER.casefold()):
        from workshop_upload import guard_append
        previous = validate_history(read_json(actual))
        if not any(x["version"] == package.version and x["workshopManifest"] == manifest and
                   x["commit"] == source and x["zipSha256"] == package.zip_sha256 and
                   x["dllSha256"] == package.hashes[DLL] for x in previous):
            guard_append(actual.parents[2], approval_path, package, readback_path)
    lock = ledger.with_suffix(ledger.suffix + ".lock")
    with lock.open("x"):
        pass
    tmp = None
    try:
        old = validate_history(read_json(ledger))
        record = dict(version=package.version, state="published" if readback_path else "candidate",
                      dllSha256=package.hashes[DLL], zipSha256=package.zip_sha256, commit=source,
                      workshopManifest=manifest, proof=list(dict.fromkeys(proof)))
        if any(all(r[k] == record[k] for k in record if k != "proof") for r in old):
            return old
        current = old + [record]
        validate_history(dict(schema=1, records=current))
        check_append_only(old, current)
        with NamedTemporaryFile(mode="w", encoding="utf8", newline="\n", dir=ledger.parent,
                                prefix=ledger.name+".", suffix=".tmp", delete=False) as out:
            tmp = Path(out.name)
            json.dump(dict(schema=1, records=current), out, ensure_ascii=False, indent=2)
            out.write("\n")
        os.replace(tmp, ledger)
        return current
    finally:
        if tmp:
            tmp.unlink(missing_ok=True)
        lock.unlink()


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--ledger", type=Path, required=True)
    sub = parser.add_subparsers(dest="cmd", required=True)
    init = sub.add_parser("bootstrap")
    init.add_argument("--workshop-root", type=Path, required=True)
    append = sub.add_parser("append")
    append.add_argument("--approval", type=Path, required=True)
    append.add_argument("--zip", type=Path, required=True)
    append.add_argument("--published-readback", type=Path)
    args = parser.parse_args()
    if args.cmd == "bootstrap":
        require(not args.ledger.exists(), "SIA_VERSION_LEDGER_EXISTS", "bootstrap cannot rewrite an existing ledger")
        records = bootstrap(args.workshop_root)
        validate_history(dict(schema=1, records=records))
        with args.ledger.open("x", encoding="utf8", newline="\n") as f:
            json.dump(dict(schema=1, records=records), f, ensure_ascii=False, indent=2)
            f.write("\n")
    else:
        records = append_event(args.ledger, args.approval, args.zip, args.published_readback)
    counts = {s: sum(r["state"] == s for r in records) for s in ("published", "reserved", "candidate")}
    print(f"SIA_VERSION_LEDGER PASS records={len(records)} versions={len({r['version'] for r in records})} "
          f"published={counts['published']} reserved={counts['reserved']} candidate={counts['candidate']}")


if __name__ == "__main__":
    try:
        main()
    except (GuardError, OSError, ValueError, ElementTree.ParseError, BadZipFile) as ex:
        print(ex, file=sys.stderr)
        sys.exit(1)
