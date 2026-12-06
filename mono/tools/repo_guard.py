"""Portable staged/final Git path and new-commit identity checks."""
from __future__ import annotations

import argparse
import re
import subprocess
import sys
import unicodedata
from pathlib import Path, PurePosixPath

from release_guard import COMMIT, GuardError, digest, has, require

IDENTITY = "SIA Experiment <sia-experiment@localhost>"
HISTORICAL_ZIPS = {
    "release-assets/3.17.33-mono.1/SmartInventoryArrange.Mono-3.17.33-mono.1.zip":
        "0D333C01113EE03FAA31287F3A26118CD21D85A51B61DBA0322702AF65254A84",
    "release-assets/3.17.41-mono.1/SmartInventoryArrange.Mono-3.17.41-mono.1.zip":
        "3B67E7B2EE0D8185A6B95A7B4377A6502AA74660DF5585268E4B121A9D706726",
}
AUTHOR_ID = re.compile(rb"(?P<label>author|committer) (?P<value>.+) \d+ [+-]\d{4}")
IDENTIFY_LINE = re.compile(r"^\s*(?P<key>[^:：=]{1,72})[:：=](?P<value>.*)$")
ATTRIBUTION = frozenset(("author", "authors", "author-name", "author-email", "co-author",
                         "co-authors", "co-authored", "authored", "coauthor", "coauthoredby", "from",
                         "sign-off", "signed-off", "committer", "committer-name",
                         "committer-email", "signature", "signedoffby", "reviewedby", "testedby",
                         "ackedby", "reportedby", "suggestedby", "contributedby", "modifiedby",
                         "committedby", "作者", "共同作者", "协作者", "提交者", "提交人", "贡献者",
                         "审阅者", "测试者", "签署者", "署名"))
DIRS = frozenset(("moddata", "saves", "savegames", "real-inputs", "playerdata", "playerlogs", "game-logs",
                  "game-assemblies", "secrets", "savedinventories", "selftest", "evidence", "bin", "obj"))
BINARIES = frozenset((".dll", ".exe", ".pdb", ".so", ".dylib", ".o", ".a", ".lib", ".nupkg", ".msi"))
PLAYER_DATA = frozenset((".sav", ".save", ".savegame", ".es3", ".log", ".dmp", ".mdmp", ".crash", ".etl"))
ARCHIVES = frozenset((".zip", ".7z", ".rar", ".tar", ".tgz", ".gz", ".xz", ".bz2", ".cab", ".zst", ".pak"))
PRIVATE_NAMES = re.compile(r"^(?:gamelog(?:[_ .-]|$)|player(?:-prev)?\.(?:log|txt)$|(?:savegame|saveslot|slot_?save)(?:[\d_.-]|$)|local\.settings\.json$|steam_appid\.txt$|\.env(?:\.|$))")


def git(repo: Path, *args: str, absent: bool = False) -> bytes | None:
    p = subprocess.run(["git", "--no-optional-locks", "--no-replace-objects", "-C", str(repo), *args], capture_output=True)
    if p.returncode:
        if absent:
            return None
        # Do not print uncontrolled Git diagnostics (they can contain user configuration).
        raise GuardError(f"SIA_GIT_CHECK_FAILED command={args[0]} status={p.returncode}")
    return p.stdout


def resolve(repo: Path, ref: str) -> str:
    raw = git(repo, "rev-parse", "--verify", "--end-of-options", ref + "^{commit}")
    value = raw.decode("ascii").strip()
    require(has(COMMIT, value), "SIA_GIT_CHECK_FAILED", "expected a full commit id")
    return value


def verify_commit(repo: Path, commit: str) -> None:
    raw = git(repo, "cat-file", "commit", commit)
    headers, sep, message = raw.partition(b"\n\n")
    require(bool(sep), "SIA_GIT_COMMIT_INVALID", f"commit={commit}")
    expected = IDENTITY.encode("ascii")
    for label in (b"author", b"committer"):
        entry = [line for line in headers.splitlines() if line.startswith(label + b" ")]
        match = AUTHOR_ID.fullmatch(entry[0]) if len(entry) == 1 else None
        require(bool(match and match["value"] == expected), "SIA_GIT_IDENTITY",
                f"commit={commit} field={label.decode('ascii')} expected={IDENTITY}")
    # Inspect the full raw message: a misplaced/non-terminal trailer is still an attribution.
    for line in message.decode("utf8", errors="replace").splitlines():
        found = IDENTIFY_LINE.match(unicodedata.normalize("NFKC", line))
        if not found:
            continue
        key = re.sub(r"[\W_]+", "-", found["key"].casefold()).strip("-")
        if key.endswith("-by") or key in ATTRIBUTION:
            require(found["value"].strip() == IDENTITY, "SIA_GIT_IDENTITY",
                    f"commit={commit} field=attribution expected={IDENTITY}")


def check_identities(repo: Path, base: str, head: str) -> int:
    commits = verify_range(repo, base, head)
    for commit in commits:
        verify_commit(repo, commit)
    return len(commits)


def verify_range(repo: Path, base: str, head: str) -> list[str]:
    base_id, head_id = resolve(repo, base), resolve(repo, head)
    require(git(repo, "merge-base", "--is-ancestor", base_id, head_id, absent=True) is not None,
            "SIA_GIT_RANGE_INVALID", "base must be a verified ancestor of head; choose the correct comparison range")
    return git(repo, "rev-list", f"{base_id}..{head_id}").decode("ascii").splitlines()


def entries(repo: Path, head: str, staged: bool = False):
    raw = git(repo, "ls-files", "-s", "-z") if staged else git(repo, "ls-tree", "-r", "-z", resolve(repo, head))
    for entry in raw.split(b"\0"):
        if entry:
            meta, path = entry.split(b"\t", 1)
            m = meta.decode("ascii").split()
            require(len(m) == 3 and (not staged or m[2] == "0"), "SIA_REPO_INDEX_INVALID", "resolve conflicts before checking")
            yield m[0], m[1 if staged else 2], path.decode("utf8", errors="surrogateescape")


def path_kind(path: str) -> str | None:
    # Case-insensitive because a release worktree also needs to be safe on Windows.
    normalized = unicodedata.normalize("NFKC", path).casefold()
    p = PurePosixPath(normalized)
    if "\\" in normalized or ":" in normalized or any(
            part[-1:] in (".", " ") or part in DIRS for part in p.parts[:-1]):
        return "private-or-unsafe-directory"
    if p.name[-1:] in (".", " ") or PRIVATE_NAMES.match(p.name) or any(s in PLAYER_DATA for s in p.suffixes):
        return "save-log-or-private-file"
    if p.suffix in BINARIES or any(s in BINARIES for s in p.suffixes):
        return "binary"
    if p.suffix in ARCHIVES or any(s in ARCHIVES for s in p.suffixes):
        return "archive"
    return None


def check_paths(repo: Path, head: str = "HEAD", staged: bool = False) -> int:
    total = 0
    for mode, oid, path in entries(repo, head, staged):
        total += 1
        require(mode in ("100644", "100755"), "SIA_FORBIDDEN_REPO_PATH", f"kind=indirection path={path!r}")
        kind = path_kind(path)
        if kind is None:
            continue
        approved = HISTORICAL_ZIPS.get(path) if kind == "archive" else None
        require(bool(approved and digest(git(repo, "cat-file", "blob", oid)) == approved),
                "SIA_FORBIDDEN_REPO_PATH", f"kind={kind} path={path!r}")
    return total


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repo", type=Path, default=Path(__file__).resolve().parents[2])
    parser.add_argument("--base")
    parser.add_argument("--head", default="HEAD")
    parser.add_argument("--stage", action="store_true")
    args = parser.parse_args()
    count = check_paths(args.repo, args.head, args.stage)
    identity = check_identities(args.repo, args.base, args.head) if args.base else "not-requested"
    mode = "index" if args.stage else "tree"
    print(f"SIA_REPO PASS files={count} mode={mode} identityCommits={identity}")


if __name__ == "__main__":
    try:
        main()
    except (GuardError, OSError, ValueError) as ex:
        print(ex, file=sys.stderr)
        sys.exit(1)
