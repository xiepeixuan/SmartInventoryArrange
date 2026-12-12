"""Offline release metadata, ZIP and append-only version checks. No install/upload."""
from __future__ import annotations

import argparse
import hashlib
import json
import re
import stat
import sys
from pathlib import Path
from typing import NamedTuple
from xml.etree import ElementTree
from zipfile import BadZipFile, ZipFile

DLL = "SmartInventoryArrange.Mono.dll"
FILES = frozenset((DLL, "manifest.xml", "README.txt", "LICENSE"))
PREFIX = "SmartInventoryArrange.Mono/"
LEDGER = "mono/packaging/versions.json"
MOD_ID = "smart_inventory_arrange"
ITEM_ID = "3829206666"
SHA = re.compile(r"[0-9A-F]{64}")
COMMIT = re.compile(r"[0-9a-f]{40}")
VERSION = re.compile(r"(?:0|[1-9]\d*)(?:\.(?:0|[1-9]\d*)){2,3}(?:-[a-z0-9]+(?:[.-][a-z0-9]+)*)?", re.ASCII)
RECORD_FIELDS = frozenset(("version", "state", "dllSha256", "zipSha256", "commit", "workshopManifest", "proof"))
MAX_MEMBER = 16 * 1024 * 1024


class GuardError(Exception):
    """Expected refusal; the message may be printed in public CI."""


def require(ok: bool, code: str, detail: str = "") -> None:
    if not ok:
        raise GuardError(f"{code}{' ' + detail if detail else ''}")


def digest(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest().upper()


def file_sha(path: Path) -> str:
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest().upper() if hasattr(hashlib, "file_digest") else digest(f.read())


def read_json(path: Path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def has(pattern: re.Pattern, value: object) -> bool:
    return isinstance(value, str) and pattern.fullmatch(value) is not None


def version_text(value: str | None) -> str:
    require(has(VERSION, value), "SIA_VERSION_INVALID", "expected the exact manifest version")
    return value


class Package(NamedTuple):
    version: str
    hashes: dict[str, str]
    zip_sha256: str
    members: dict[str, bytes]


def inspect_package(path: Path, expected_version: str | None = None) -> Package:
    # Hash and inspect the same bytes. No archive extraction; never trusts a member path.
    require(path.stat().st_size <= 4 * MAX_MEMBER, "SIA_PACKAGE_MEMBERS", "archive exceeds inspection limit")
    raw = path.read_bytes()
    from io import BytesIO
    with ZipFile(BytesIO(raw)) as z:
        entries = z.infolist()
        allowed = {PREFIX + name for name in FILES}
        names = [x.filename for x in entries]
        # The root directory entry is optional. All other entries are exactly the four files.
        wrong = set(names) - allowed - {PREFIX}
        missing = allowed - set(names)
        require(not wrong and not missing and len(names) == len(set(names)),
                "SIA_PACKAGE_MEMBERS", f"missing={sorted(missing)} extra={sorted(wrong)} duplicate={len(names) != len(set(names))}")
        for info in entries:
            mode = stat.S_IFMT(info.external_attr >> 16)
            valid_type = (0, stat.S_IFDIR) if info.filename == PREFIX else (0, stat.S_IFREG)
            require(info.orig_filename == info.filename and mode in valid_type and not info.flag_bits & 1
                    and info.file_size <= MAX_MEMBER and (info.filename != PREFIX or info.file_size == 0),
                    "SIA_PACKAGE_MEMBERS", f"invalid member={info.filename!r}")
        members = {name: z.read(PREFIX + name) for name in sorted(FILES)}
    root = ElementTree.fromstring(members["manifest.xml"])
    version = version_text(root.findtext("ModVersion"))
    require(root.tag == "ModManifest" and root.findtext("ID") == MOD_ID and
            [x.text for x in root.findall("Assemblies/Assembly")] == [DLL],
            "SIA_PACKAGE_MANIFEST", "expected Smart Inventory Arrange native Mono manifest")
    require(expected_version is None or expected_version == version, "SIA_PACKAGE_VERSION",
            f"expected={expected_version} actual={version}")
    return Package(version, {n: digest(b) for n, b in members.items()}, digest(raw), members)


def validate_history(doc: dict) -> list[dict]:
    require(isinstance(doc, dict) and set(doc) == {"schema", "records"}
            and type(doc["schema"]) is int and doc["schema"] == 1 and isinstance(doc["records"], list),
            "SIA_VERSION_LEDGER_INVALID", "expected schema 1 and a records list")
    seen = set()
    for r in doc["records"]:
        require(isinstance(r, dict) and set(r) == RECORD_FIELDS, "SIA_VERSION_LEDGER_INVALID", "invalid record fields")
        version = version_text(r["version"])
        state = r["state"]
        require(state in ("published", "candidate", "reserved"), "SIA_VERSION_LEDGER_INVALID", f"version={version} invalid state")
        for key, pattern in (("dllSha256", SHA), ("zipSha256", SHA), ("commit", COMMIT)):
            require((r[key] is None and state == "reserved") or has(pattern, r[key]),
                    "SIA_VERSION_LEDGER_INVALID", f"version={version} invalid {key}")
        manifest = r["workshopManifest"]
        require(manifest is None and state != "published" or isinstance(manifest, str) and
                re.fullmatch(r"[1-9][0-9]*", manifest) and state != "candidate",
                "SIA_VERSION_LEDGER_INVALID", f"version={version} invalid workshopManifest")
        proof = r["proof"]
        require(isinstance(proof, list) and proof and all(isinstance(s, str) and s and
                "\\" not in s and ":" not in s and not s.startswith("/") and
                all(part not in ("", ".", "..") for part in s.split("/")) for s in proof)
                and len(proof) == len(set(proof)), "SIA_VERSION_LEDGER_INVALID", f"version={version} invalid proof paths")
        identity = tuple(r[k] for k in ("version", "state", "workshopManifest", "dllSha256", "zipSha256", "commit"))
        require(identity not in seen, "SIA_VERSION_LEDGER_INVALID", f"version={version} duplicate event")
        seen.add(identity)
    return doc["records"]


def matching_payload(record: dict, dll: str, zip_sha: str, commit: str) -> bool:
    return (record["dllSha256"], record["zipSha256"], record["commit"]) == (dll, zip_sha, commit)


def check_version(records: list[dict], version: str, dll: str, zip_sha: str, commit: str,
                  readback: bool = False) -> str:
    version_text(version)
    require(has(SHA, dll) and has(SHA, zip_sha) and has(COMMIT, commit),
            "SIA_VERSION_INPUT_INVALID", "require DLL SHA-256, ZIP SHA-256 and full source commit")
    prior = [r for r in records if r["version"] == version]
    exact = [r for r in prior if matching_payload(r, dll, zip_sha, commit) and r["state"] in ("candidate", "published")]
    if readback:
        require(any(r["state"] == "published" for r in exact), "SIA_VERSION_READBACK_UNPROVEN", f"version={version}")
        return "historical-readback"
    # Any known differing bytes (even a partial historical record) bar a new use.
    for r in prior:
        if any(r[k] is not None and r[k] != expected for k, expected in (("dllSha256", dll), ("zipSha256", zip_sha), ("commit", commit))):
            raise GuardError(f"SIA_VERSION_REUSED version={version} priorState={r['state']}")
    if prior:
        require(bool(exact), "SIA_VERSION_HISTORY_INCOMPLETE", f"version={version} already reserved; exact approved package not proven")
        return "same-approved-payload"
    return "new-version"


def check_append_only(previous: list[dict], current: list[dict]) -> None:
    require(current[:len(previous)] == previous, "SIA_VERSION_LEDGER_NOT_APPEND_ONLY",
            "the previously committed prefix changed or was removed")
    for index, record in enumerate(current[len(previous):], len(previous)):
        version = record["version"]
        require(record["state"] in ("candidate", "published"), "SIA_VERSION_LEDGER_INVALID",
                f"new entry version={version} must bind the complete package")
        earlier = current[:index]
        dll, zip_sha, commit = record["dllSha256"], record["zipSha256"], record["commit"]
        disposition = check_version(earlier, version, dll, zip_sha, commit)
        if record["state"] == "published":
            require(disposition == "same-approved-payload" and
                    any(r["state"] == "candidate" and r["version"] == version and
                        matching_payload(r, dll, zip_sha, commit) for r in earlier),
                    "SIA_VERSION_PROMOTION_UNRESERVED", f"version={version} add the exact candidate first")


def compare_approved(package: Package, receipt: dict, commit: str) -> None:
    require(isinstance(receipt, dict), "SIA_APPROVAL_BINDING", "approval must be a JSON object")
    expected = receipt.get("files", receipt.get("actualDownloadedHashes"))
    zip_sha = receipt.get("archiveSha256", receipt.get("packageSha256"))
    source = receipt.get("sourceCommit", receipt.get("commit"))
    require(receipt.get("version") == package.version and source == commit, "SIA_APPROVAL_BINDING",
            "candidate version or full source commit differs from the approval record")
    require(isinstance(expected, dict) and expected.keys() == FILES and all(has(SHA, h) for h in expected.values())
            and has(SHA, zip_sha), "SIA_APPROVAL_BINDING", "require four approved file hashes and the approved ZIP hash")
    for name, sha in package.hashes.items():
        require(sha == expected[name], "SIA_PACKAGE_HASH_MISMATCH", f"file={name}")
    require(package.zip_sha256 == zip_sha, "SIA_PACKAGE_HASH_MISMATCH", "file=ZIP")


def require_candidate(records: list[dict], package: Package, approval: dict, source: str) -> None:
    require(has(COMMIT, source), "SIA_UPLOAD_CANDIDATE_MISMATCH", "use the full approval source")
    compare_approved(package, approval, source)
    events = [r for r in records if r["version"] == package.version]
    require(any(r["state"] == "candidate" for r in events), "SIA_UPLOAD_CANDIDATE_MISSING")
    require(len(events) == 1 and matching_payload(events[0], package.hashes[DLL], package.zip_sha256, source),
            "SIA_UPLOAD_CANDIDATE_MISMATCH", "already published or a different payload")


def run_cli() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="cmd", required=True)
    package = commands.add_parser("package")
    package.add_argument("--zip", type=Path, required=True)
    package.add_argument("--version")
    package.add_argument("--approval", type=Path)
    package.add_argument("--source")
    versions = commands.add_parser("versions")
    versions.add_argument("--ledger", type=Path, required=True)
    versions.add_argument("--version", required=True)
    versions.add_argument("--dll-sha", required=True)
    versions.add_argument("--zip-sha", required=True)
    versions.add_argument("--source", required=True)
    versions.add_argument("--readback", action="store_true")
    args = parser.parse_args()
    if args.cmd == "package":
        inspected = inspect_package(args.zip, args.version)
        require(bool(args.approval) == bool(args.source), "SIA_APPROVAL_BINDING", "use --approval and --source together")
        if args.approval:
            compare_approved(inspected, read_json(args.approval), args.source)
        print(f"SIA_PACKAGE PASS version={inspected.version} files=4/4 zipSha256={inspected.zip_sha256}")
    else:
        records = validate_history(read_json(args.ledger))
        state = check_version(records, args.version, args.dll_sha, args.zip_sha, args.source, args.readback)
        print(f"SIA_VERSION PASS version={args.version} disposition={state}")


if __name__ == "__main__":
    try:
        run_cli()
    except (GuardError, OSError, ValueError, ElementTree.ParseError, BadZipFile) as ex:
        print(ex, file=sys.stderr)
        sys.exit(1)
