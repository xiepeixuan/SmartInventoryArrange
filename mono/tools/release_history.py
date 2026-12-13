"""Offline proof of the exact linear path from build to approval to registration."""
import json
from pathlib import PurePosixPath

from release_guard import (COMMIT, ITEM_ID, LEDGER, SHA, GuardError, check_append_only, digest,
                           has, require, require_candidate, validate_history)
from repo_guard import git

DRIFT = "SIA_UPLOAD_CANDIDATE_MISMATCH"


def canonical(value):
    return json.dumps(value, sort_keys=True, separators=(",", ":"), ensure_ascii=False, allow_nan=False).encode()


def strict(data):
    def pairs(fields):
        result = dict(fields)
        require(len(result) == len(fields), "SIA_UPLOAD_DUPLICATE_KEY")
        return result
    try:
        value = json.loads(data.decode("utf-8-sig"), object_pairs_hook=pairs)
        canonical(value)  # Reject non-finite numbers and unpaired surrogates.
    except (ValueError, UnicodeError):
        raise GuardError("SIA_UPLOAD_INVALID_JSON") from None
    require(isinstance(value, dict), "SIA_UPLOAD_INVALID_JSON")
    return value


def head(repo):
    return git(repo, "rev-parse", "HEAD").decode().strip()


def blob(repo, revision, name=LEDGER):
    return git(repo, "rev-parse", "--verify", revision + ":" + name).decode().strip()


def records(repo, revision):
    return validate_history(strict(git(repo, "show", revision + ":" + LEDGER)))


def linear(repo, start, end):
    require(has(COMMIT, start) and has(COMMIT, end), DRIFT, "full hashes required")
    previous = start
    for line in git(repo, "rev-list", "--reverse", "--parents", start + ".." + end).decode().splitlines():
        commit, *parents = line.split()
        require(parents == [previous], DRIFT, "nonlinear history")
        yield previous, commit
        previous = commit
    require(previous == end, DRIFT, "different history")


def changes(repo, parent, commit):
    raw = git(repo, "diff-tree", "-r", "-z", "--no-commit-id", "--raw", "--no-abbrev",
              "--no-renames", parent, commit).split(b"\0")
    require(len(raw) > 1 and len(raw) % 2 == 1, DRIFT, "empty commit")
    for meta, path in zip(raw[::2], raw[1::2]):
        before, after, old, new, status = meta[1:].decode().split()
        require(before in ("100644", "000000") and after == "100644" and status in ("A", "M"),
                DRIFT, "file mode, rename or deletion")
        yield dict(commit=commit, path=path.decode("utf8"), status=status, before=old, after=new)


def version_without_feedback(repo, oid):
    data = strict(git(repo, "cat-file", "blob", oid))
    require(isinstance(data.pop("userRuntimeFeedback", ""), str), DRIFT, "feedback type")
    return canonical(data)


def check_build(repo, build, source, approved):
    require(isinstance(approved, list), DRIFT, "missing test approvals")
    observed = []
    for parent, commit in linear(repo, build, source):
        for change in changes(repo, parent, commit):
            name = change["path"]
            if name == "VERSION.json":
                require(change["status"] == "M" and
                        version_without_feedback(repo, change["before"]) ==
                        version_without_feedback(repo, change["after"]), DRIFT, "VERSION fields")
                continue
            require(name.startswith("mono/tests/") and PurePosixPath(name).as_posix() == name and
                    ".." not in PurePosixPath(name).parts and not any(c in name for c in "\\:*?[]"),
                    DRIFT, "unapproved source or tooling change")
            observed.append(change)
    require(canonical(observed) == canonical(approved), DRIFT, "test approvals")


def review(repo, a, source):
    require(a.get("approved") is True and a.get("receiptVersion") == 2 and not a.get("readback") and
            a.get("workshopItemId") == ITEM_ID and a.get("channel") == "steam-workshop" and
            isinstance(a.get("reviewEvidence"), str) and a["reviewEvidence"].strip() and
            has(SHA, a.get("announcementSha256")), "SIA_UPLOAD_NOT_APPROVED")
    require(has(COMMIT, source) and a.get("sourceCommit") == a.get("reviewHead") == source and
            has(COMMIT, a.get("buildCommit")) and a.get("reviewLedgerBlob") == blob(repo, source),
            DRIFT, "approval head or ledger")
    check_build(repo, a["buildCommit"], source, a.get("approvedTests"))


def registration(repo, start, end, archive, a):
    # Historical audits may supply a separately proven pre-signing head.
    # Live callers always use review() and start == source.
    old = records(repo, start)
    initial = len(old)
    steps = 0
    for parent, commit in linear(repo, start, end):
        files = list(changes(repo, parent, commit))
        require([c["path"] for c in files] == [LEDGER], DRIFT, "post-approval change")
        rows = records(repo, commit)
        check_append_only(old, rows)
        old = rows
        steps += 1
    require_candidate(old, archive, a, a["sourceCommit"])
    require(steps == 1 and len(old) == initial + 1 and old[-1]["state"] == "candidate" and
            old[-1]["version"] == archive.version, DRIFT, "expected one candidate")
    return old


def authorization(repo, receipt, sha, archive, target):
    source = receipt["sourceCommit"]
    current = head(repo)
    rows = registration(repo, source, current, archive, receipt)
    require(rows == validate_history(strict((repo / LEDGER).read_bytes())), "SIA_UPLOAD_DIRTY")
    return dict(schema=2, approvalSha256=sha, candidateCommit=current,
                ledgerBlob=blob(repo, current), candidateIndex=len(rows)-1,
                eventSha256=digest(canonical(rows[-1])), archiveSha256=archive.zip_sha256,
                version=archive.version, workshopItemId=target, sourceCommit=source,
                buildCommit=receipt["buildCommit"], reviewHead=receipt["reviewHead"],
                announcementSha256=receipt["announcementSha256"])
