"""Mandatory boundary for new Steam content dispatches. Does not start Steam."""
from pathlib import Path
import json

from release_guard import (COMMIT, FILES, ITEM_ID, LEDGER, check_append_only, digest, file_sha, has,
                           inspect_package, read_json, require, require_candidate, validate_history)
from repo_guard import git


def preflight(repo: Path, package: Path, approval: Path, source: str, directory: Path, notice: Path, target: str):
    receipt = read_json(approval)
    build = receipt.get("buildCommit")
    require(receipt.get("approved") is True and not receipt.get("readback") and
            str(receipt.get("workshopItemId")) == target == ITEM_ID and
            receipt.get("announcementSha256") == file_sha(notice), "SIA_UPLOAD_NOT_APPROVED")
    require(has(COMMIT, build) and has(COMMIT, source), "SIA_UPLOAD_CANDIDATE_MISMATCH", "full hashes required")
    head = git(repo, "rev-parse", "HEAD").decode().strip()
    for base, tip in ((build, source), (source, head)):
        require(git(repo, "merge-base", "--is-ancestor", base, tip, absent=True) is not None,
                "SIA_UPLOAD_CANDIDATE_MISMATCH", "source history")
    require(not git(repo, "status", "--porcelain", "--untracked-files=normal"), "SIA_UPLOAD_DIRTY")
    require(not git(repo, "diff", "--name-only", build, source, "--", "mono/src", "mono/packaging", "VERSION.json"),
            "SIA_UPLOAD_CANDIDATE_MISMATCH", "build / approval runtime drift")
    old = validate_history(json.loads(git(repo, "show", source + ":" + LEDGER)))
    for commit in git(repo, "rev-list", "--reverse", source + ".." + head).decode().splitlines():
        changes = git(repo, "diff", "--name-only", commit + "^", commit).decode().splitlines()
        require(changes == [LEDGER], "SIA_UPLOAD_CANDIDATE_MISMATCH", "post-approval change other than ledger")
        rows = validate_history(json.loads(git(repo, "show", commit + ":" + LEDGER)))
        check_append_only(old, rows)
        old = rows
    require(old == validate_history(read_json(repo / LEDGER)), "SIA_UPLOAD_DIRTY")
    archive = inspect_package(package)
    require_candidate(old, archive, receipt, source)
    entries = list(directory.iterdir())
    require(not directory.is_symlink() and {x.name for x in entries} == FILES and
            all(x.is_file() and not x.is_symlink() and file_sha(x) == archive.hashes[x.name] for x in entries),
            "SIA_UPLOAD_CANDIDATE_MISMATCH", "staged files")
    return (head, source, build, archive.zip_sha256, file_sha(approval), file_sha(notice), target)


def dispatch_once(*, repo, package, approval, source, directory, notice, target, prepare, submit):
    """Call the authorized publisher once. No retries after an ambiguous response."""
    def check():
        return preflight(repo, package, approval, source, directory, notice, target)
    before = check()
    gitdir = Path(git(repo, "rev-parse", "--path-format=absolute", "--git-common-dir").decode().strip())
    marker = gitdir / ("sia-dispatch-" + before[3])
    require(not marker.exists(), "SIA_UPLOAD_ALREADY_DISPATCHED")
    prepare()
    require(check() == before, "SIA_UPLOAD_CANDIDATE_MISMATCH", "changed after preparation")
    with marker.open("x", encoding="ascii") as stream:
        stream.write(digest(repr(before).encode()))
    return submit(target, directory, notice)
