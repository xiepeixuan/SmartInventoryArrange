"""SIA handoff checks: frozen source, portable development, or an approved candidate."""
from __future__ import annotations

import argparse
import hashlib
import json
import re
import subprocess
import sys
from pathlib import Path, PurePosixPath
from urllib.parse import unquote, urlsplit
from xml.etree import ElementTree
from zipfile import BadZipFile

from release_guard import (DLL, LEDGER, GuardError, check_append_only, check_version,
                           compare_approved, file_sha, inspect_package, read_json, require,
                           validate_history, version_text)
from repo_guard import check_paths, entries, git, resolve, verify_commit, verify_range

LINK = re.compile(r"(?<!!)\[[^\]\n]+\]\(\s*(?:<([^>\n]+)>|([^\s)\n]+))(?:\s+\"[^\"]*\")?\s*\)")
PRIMARY_DOCS = ("AGENTS.md", "README.md")


def metadata(read) -> dict:
    info = json.loads(read("VERSION.json"))
    version = version_text(info.get("version"))
    require(info.get("activeRoot") == "mono", "SIA_METADATA_MISMATCH", "field=activeRoot expected=mono")
    manifest = ElementTree.fromstring(read("mono/packaging/manifest.xml"))
    project = ElementTree.fromstring(read("mono/src/SmartInventoryArrange.Mono/SmartInventoryArrange.Mono.csproj"))
    for name, actual in (("manifest", manifest.findtext("ModVersion")), ("csproj", project.findtext("PropertyGroup/Version"))):
        require(actual == version, "SIA_METADATA_MISMATCH", f"field={name} expected={version} actual={actual}")
    return info


def check_links(paths: set[str], read) -> int:
    count = 0
    docs = sorted(p for p in paths if p in PRIMARY_DOCS or p.startswith("docs/") and p.endswith(".md"))
    for name in docs:
        code = False
        for line, text in enumerate(read(name).decode("utf-8-sig").splitlines(), 1):
            if text.lstrip().startswith(("\x60\x60\x60", "~~~")):
                code = not code
            if code:
                continue
            for match in LINK.finditer(text):
                target = match[1] or match[2]
                parts = urlsplit(target)
                if parts.scheme or parts.netloc or not parts.path:
                    continue
                link_path = unquote(parts.path)
                parent = list(PurePosixPath(name).parent.parts)
                valid = not link_path.startswith(("/", "\\")) and "\\" not in link_path
                for segment in PurePosixPath(link_path).parts:
                    if segment == "..":
                        if not parent:
                            valid = False
                        else:
                            parent.pop()
                    elif segment != ".":
                        parent.append(segment)
                path = "/".join(parent)
                require(valid and (not path or path in paths or any(p.startswith(path + "/") for p in paths)),
                        "SIA_DOC_LINK_BROKEN", f"{name}:{line} target={target!r}")
                count += 1
    return count


def scope_checks(paths: set[str], read) -> int:
    for file in paths:
        if file.startswith("mono/tests/") and file.endswith(".csproj"):
            require(b"D:/software/" not in read(file), "SIA_BUILD_BOUNDARY", f"file={file} use game path configuration")
    return check_links(paths, read)


def worktree_reader(repo: Path):
    def read(name: str) -> bytes:
        path = repo.joinpath(name).resolve()
        require(path.is_relative_to(repo.resolve()), "SIA_BUILD_BOUNDARY", f"file={name}")
        return path.read_bytes()
    return read


def frozen_checks(repo: Path, ref: str, locked_eol: str) -> None:
    source = resolve(repo, ref)
    blobs = {path: oid for _, oid, path in entries(repo, source)}

    def read(name: str) -> bytes:
        require(name in blobs, "SIA_FROZEN_SOURCE_MISSING", f"file={name}")
        return git(repo, "cat-file", "blob", blobs[name])

    info = metadata(read)
    require(info["version"] == info.get("publishedVersion", info["version"]),
            "SIA_FROZEN_VERSION_MISMATCH", "use the verified frozen source, not a live candidate")
    locked = json.loads(read("mono/published-source-sha256.json"))
    require(isinstance(locked, dict) and locked, "SIA_FROZEN_SOURCE_MISSING", "empty frozen source list")
    for name, expected in locked.items():
        raw = read("mono/" + name)
        actual = hashlib.sha256(raw if locked_eol == "exact" else raw.replace(b"\r\n", b"\n")).hexdigest()
        require(actual == expected.lower(), "SIA_FROZEN_SOURCE_HASH", f"file={name}")
    reference_checks(info, read, baseline=True)
    links = scope_checks(set(blobs), read)
    print(f"HANDOFF_CHECK PASS mode=frozen version={info['version']} ref={source} publishedSourceExact={len(locked)} "
          f"lockedEol={locked_eol} versionedReferenceVerified=True docLinks={links} nativeChecksRun=False")


def reference_checks(info: dict, read, baseline: bool = False) -> None:
    ref = "mono/" + info["referenceBaseline"]
    provenance = json.loads(read(ref + "/provenance.json"))
    require(provenance["dllSha256"] == info.get("referenceBaselineDllSha256", info.get("publishedDllSha256")),
            "SIA_FROZEN_REFERENCE", "reference DLL SHA differs from provenance")
    for name, expected in provenance["files"].items():
        require(hashlib.sha256(read(ref + "/" + name)).hexdigest() == expected,
                "SIA_FROZEN_REFERENCE", f"file={name}")
    counts = [("golden-json.json", 8205), ("replay.json", 210)]
    for name, expected in counts:
        for prefix in ([ref, "mono/frozen"] if baseline else [ref]):
            require(len(json.loads(read(prefix + "/" + name))) == expected,
                    "SIA_FROZEN_REFERENCE", f"file={prefix}/{name} row count mismatch")


def check_history(repo: Path, base: str, commits: list[str], head: str, working: list[dict]) -> None:
    def from_git(ref: str):
        blob = git(repo, "show", f"{ref}:{LEDGER}", absent=True)
        return None if blob is None else validate_history(json.loads(blob))

    for commit in commits:
        current = from_git(commit)
        parents = git(repo, "rev-list", "--parents", "-n", "1", commit).decode("ascii").split()[1:]
        for parent in parents:
            prior = from_git(parent)
            if prior is not None:
                require(current is not None, "SIA_VERSION_LEDGER_NOT_APPEND_ONLY", f"commit={commit} removed the ledger")
                check_append_only(prior, current)
    for ref in {base, head}:
        prior = from_git(ref)
        if prior is not None:
            check_append_only(prior, working)


def portable(args):
    repo = args.repo.resolve()
    head = resolve(repo, "HEAD")
    tracked = set(git(repo, "ls-files", "-z").decode("utf8").split("\0")) - {""}
    read = worktree_reader(repo)
    info = metadata(read)
    records = validate_history(read_json(repo / LEDGER))
    require(bool(records), "SIA_VERSION_LEDGER_INVALID", "empty ledger")
    files = check_paths(repo, head, args.stage)
    identities: int | str = "not-requested"
    if args.base:
        base = resolve(repo, args.base)
        commits = verify_range(repo, base, head)
        for commit in reversed(commits):
            verify_commit(repo, commit)
            check_paths(repo, commit)
        check_history(repo, base, commits, head, records)
        identities = len(commits)
    else:
        # Even without an identity range, the committed ledger prefix may not be edited.
        check_history(repo, head, [], head, records)
    reference_checks(info, read)
    links = scope_checks(tracked, read)
    print(f"HANDOFF_CHECK PASS mode=dev version={info['version']} files={files} docLinks={links} "
          f"identityCommits={identities} ledgerRecords={len(records)} referenceHashes=True nativeChecksRun=False", flush=True)
    return records


def run_offline(command: list[str], directory: Path, name: str) -> None:
    proc = subprocess.run(command, capture_output=True, text=True, encoding="utf8", errors="replace", timeout=300)
    text = proc.stdout + proc.stderr
    (directory / (name + ".txt")).write_text(text, encoding="utf8")
    if text:
        print(text, end="" if text.endswith("\n") else "\n", flush=True)
    require(proc.returncode == 0, "SIA_CANDIDATE_GATE_FAILED", f"step={name} exit={proc.returncode}")


def check_native_receipt(receipt: dict, dll_sha: str, manifest_sha: str, game_sha: str) -> None:
    require(receipt.get("schema") == 1 and receipt.get("dllSha256") == dll_sha and
            receipt.get("manifestSha256") == manifest_sha and receipt.get("gameSha256") == game_sha and
            isinstance(receipt.get("results"), list) and len(receipt["results"]) == 2,
            "SIA_NATIVE_SCAN_INCOMPLETE", "receipt is not bound to the candidate or is missing a mode")
    modes = {"local": True, "workshop": False}
    for row in receipt["results"]:
        mode = row.get("mode")
        require(mode in modes and row.get("localFolder") is modes.pop(mode) and
                isinstance(row.get("pending"), list), "SIA_NATIVE_SCAN_INCOMPLETE", "wrong/missing mode or Pending")
        require(row["pending"] == [], "SIA_NATIVE_PENDING", f"mode={mode}")
        require(row.get("refused") is False and type(row.get("methods")) is int and row["methods"] > 0 and
                row.get("error") == "" and all(row.get(f) == [] for f in
                    ("capabilities", "declared", "deprecated", "findings", "hardFlags")),
                "SIA_NATIVE_SCAN_REJECTED", f"mode={mode}")


def candidate(args, records: list[dict]) -> None:
    repo = args.repo.resolve()
    src = resolve(repo, args.source)
    require(git(repo, "merge-base", "--is-ancestor", src, resolve(repo, "HEAD"), absent=True) is not None,
            "SIA_APPROVAL_BINDING", "the approved source is not in the checked branch")
    approval = read_json(args.approval)
    info = metadata(lambda p: git(repo, "show", f"{src}:{p}"))
    package = inspect_package(args.package, info["version"])
    check_version(records, package.version, package.hashes[DLL], package.zip_sha256, src, args.readback)
    compare_approved(package, approval, src)
    heading = package.members["README.txt"].decode("utf-8-sig").splitlines()[0]
    require(heading.endswith(" — " + package.version), "SIA_METADATA_MISMATCH", "field=packaged-readme-version")
    managed = args.managed.resolve()
    wanted = json.loads(git(repo, "show", f"{src}:mono/game-fingerprints.json"))
    for name, sha in wanted.items():
        require(Path(name).name == name and file_sha(managed / name) == sha.upper(), "SIA_GAME_FINGERPRINT",
                f"assembly={name} game API must be verified before refreshing reference")
    tools = Path(__file__).resolve().parent
    out = args.output.resolve()
    out.mkdir(exist_ok=False, parents=False)
    stage = out / "SmartInventoryArrange.Mono"
    stage.mkdir()
    for name, data in package.members.items():
        (stage / name).write_bytes(data)
    dll = stage / DLL
    dll_sha = package.hashes[DLL]

    def powershell(script: str, *argv: str) -> list[str]:
        return ["pwsh", "-NoProfile", "-File", str(tools / script), *argv]

    run_offline(powershell("Audit-ReleaseIL.ps1", "-Dll", str(dll), "-Managed", str(managed),
                           "-Version", package.version, "-AssemblyVersion", info["assemblyVersion"],
                           "-Report", str(out / "release-il.json")), out, "release-il")
    run_offline(powershell("Audit-SolverPrewarm.ps1", "-Dll", str(dll), "-Managed", str(managed),
                           "-Report", str(out / "prewarm.json"), "-SelfTest"), out, "prewarm")
    run_offline(powershell("Test-NativeReleaseScan.ps1", "-Package", str(stage), "-Managed", str(managed),
                           "-Report", str(out / "native.json")), out, "native")
    il = read_json(out / "release-il.json")
    prewarm = read_json(out / "prewarm.json")
    require(il.get("dllSha256") == prewarm.get("dllSha256") == dll_sha and
            il.get("selfTestHits") == 0 and il.get("version") == package.version and
            set(prewarm.get("rejectedSyntheticDependencies", [])) ==
                {"Assembly-CSharp", "UnityEngine.CoreModule", "Unity.ResourceManager"},
            "SIA_CANDIDATE_GATE_FAILED", "IL result or prewarm negative proof not bound to candidate")
    check_native_receipt(read_json(out / "native.json"), dll_sha, package.hashes["manifest.xml"], wanted["Assembly-CSharp.dll"])
    require({p.name: file_sha(p) for p in stage.iterdir()} == package.hashes and file_sha(args.package) == package.zip_sha256,
            "SIA_PACKAGE_HASH_MISMATCH", "package changed during scan")
    print(f"HANDOFF_CHECK PASS mode=candidate version={package.version} source={src} dllSha256={dll_sha} "
          f"zipSha256={package.zip_sha256} files=4/4 nativeModes=2 selfTestHits=0 prewarmGameRefs=0 "
          f"runtimeRegressionRun=False installed=False published=False")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=("frozen", "dev", "candidate"), nargs="?", default="dev")
    parser.add_argument("--repo", type=Path, default=Path(__file__).resolve().parents[2])
    parser.add_argument("--frozen-ref")
    parser.add_argument("--frozen-eol", choices=("exact", "lf"), help="match the recorded file hashing mode of the archived release")
    parser.add_argument("--base")
    parser.add_argument("--stage", action="store_true")
    parser.add_argument("--package", type=Path)
    parser.add_argument("--approval", type=Path)
    parser.add_argument("--source")
    parser.add_argument("--managed", type=Path)
    parser.add_argument("--output", type=Path)
    parser.add_argument("--readback", action="store_true", help="allow exact verification of a published ledger entry only")
    args = parser.parse_args()
    candidate_inputs = (args.package, args.approval, args.source, args.managed, args.output)
    if args.mode == "frozen":
        require(bool(args.frozen_ref) and not (args.base or args.stage or any(candidate_inputs) or args.readback),
                "SIA_HANDOFF_USAGE", "frozen requires --frozen-ref only")
        frozen_checks(args.repo.resolve(), args.frozen_ref, args.frozen_eol or "exact")
        return
    require(not (args.frozen_ref or args.frozen_eol), "SIA_HANDOFF_USAGE", "frozen inputs are only for frozen mode")
    if args.mode == "dev":
        require(not (any(candidate_inputs) or args.readback), "SIA_HANDOFF_USAGE", "candidate inputs are not accepted in dev")
    else:
        require(bool(args.base and all(candidate_inputs)), "SIA_HANDOFF_USAGE",
                "candidate requires --base --package --approval --source --managed --output")
    records = portable(args)
    if args.mode == "candidate":
        candidate(args, records)


if __name__ == "__main__":
    try:
        main()
    except (GuardError, OSError, ValueError, KeyError, ElementTree.ParseError, BadZipFile, subprocess.TimeoutExpired) as ex:
        print(ex, file=sys.stderr)
        sys.exit(1)
