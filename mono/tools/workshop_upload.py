"""Offline release checks. Only dispatch_once can call an authorized submitter."""
from pathlib import Path
import datetime
import os
import re
import uuid

from release_guard import (FILES, ITEM_ID, LEDGER, SHA, GuardError, digest, file_sha, has,
                           inspect_package, require)
from release_history import DRIFT, authorization, canonical, head, review, strict
from repo_guard import git


def now():
    return datetime.datetime.now(datetime.timezone.utc).isoformat()


def save_once(path, data):
    try:
        with path.open("xb") as stream:
            stream.write(canonical(data))
            stream.flush()
            os.fsync(stream.fileno())
    except FileExistsError:
        raise GuardError("SIA_UPLOAD_ALREADY_DISPATCHED_OR_LOCKED") from None


def checked_text(raw):
    try:
        text = raw.decode("utf-8")
    except UnicodeError:
        raise GuardError("SIA_UPLOAD_UNSAFE_TEXT utf8") from None
    require(text.strip() and text.encode() == raw, "SIA_UPLOAD_UNSAFE_TEXT", "empty or lossy")
    line = column = 1
    for c in text:
        if c == "\n":
            line += 1
            column = 1
            continue
        if c in '"\\' or not c.isprintable():
            raise GuardError(f"SIA_UPLOAD_UNSAFE_TEXT {line}:{column} U+{ord(c):04X}")
        column += 1
    return text


def validate_payload(data, directory, raw):
    # Restricted grammar, not a general KeyValues parser: no escapes, comments,
    # optional keys, metadata fields or transformations of the note.
    parts = re.fullmatch(rb'"workshopitem"\n\{\n"appid" "4348910"\n"publishedfileid" "3829206666"\n'
                         rb'"contentfolder" "([^"\\\r\n]+)"\n"changenote" "([^"\\\r]+)"\n\}\n', data)
    require(parts and parts[1] == directory.resolve().as_posix().encode() and parts[2] == raw,
            "SIA_UPLOAD_PAYLOAD_MISMATCH")
    checked_text(parts[2])


def payload(directory, raw):
    folder = directory.resolve().as_posix()
    require("\n" not in checked_text(folder.encode()), "SIA_UPLOAD_CONTENT_PATH")
    note = checked_text(raw)
    return ('"workshopitem"\n{\n"appid" "4348910"\n'
            f'"publishedfileid" "{ITEM_ID}"\n"contentfolder" "{folder}"\n'
            f'"changenote" "{note}"\n}}\n').encode()


def verify_four(directory, package):
    def actual(p):
        return not p.is_symlink() and not (getattr(p.stat(), "st_file_attributes", 0) & 1024)
    require(directory.is_dir() and actual(directory), DRIFT, "content directory")
    paths = list(directory.iterdir())
    require({x.name for x in paths} == FILES and all(actual(p) and p.is_file()
            and p.read_bytes() == package.members[p.name] for p in paths), DRIFT, "four file bytes")


def store_digest(path):
    token = path / "store.id"
    require(path.is_absolute() and token.is_file() and not token.is_symlink() and
            token.stat().st_size >= 16, "SIA_UPLOAD_STORE_UNAVAILABLE")
    return digest(os.fsencode(str(path.resolve())) + b"\0" + token.read_bytes())


def store(repo, a):
    data = git(repo, "config", "--local", "--get", "sia.dispatchRoot", absent=True)
    require(data, "SIA_UPLOAD_STORE_UNAVAILABLE")
    path = Path(os.fsdecode(data.strip()))
    require(a.get("dispatchStoreSha256") == store_digest(path), "SIA_UPLOAD_STORE_UNAVAILABLE")
    return path.resolve()


def state_paths(repo, a):
    root = store(repo, a)
    name = ITEM_ID + "-" + a["version"]
    gitdir = Path(os.fsdecode(git(repo, "rev-parse", "--path-format=absolute", "--git-common-dir").strip()))
    return (gitdir / ("sia-dispatch-" + a["archiveSha256"]), root / (name + ".claim"),
            root / (name + ".result"), root / (name + ".verified"))


def load_a(repo, approval, source):
    data = approval.read_bytes()
    a = strict(data)
    review(repo, a, source)
    store(repo, a)
    return a, digest(data)


def build_u(repo, package, approval, source, directory, notice, target):
    archive = inspect_package(package)
    a, sha = load_a(repo, approval, source)
    raw = notice.read_bytes()
    require(target == ITEM_ID and digest(raw) == a["announcementSha256"], "SIA_UPLOAD_NOT_APPROVED")
    require(not git(repo, "status", "--porcelain", "--untracked-files=normal"), "SIA_UPLOAD_DIRTY")
    u = authorization(repo, a, sha, archive, target)
    verify_four(directory, archive)
    body = payload(directory, raw)
    validate_payload(body, directory, raw)
    u["payloadSha256"] = digest(body)
    return a, u, body


def authorize(repo, package, approval, source, directory, notice, target):
    """Separate post-candidate action. Never create U as part of preflight."""
    a, u, _ = build_u(repo, package, approval, source, directory, notice, target)
    require(not any(p.exists() for p in state_paths(repo, a)), "SIA_UPLOAD_ALREADY_DISPATCHED")
    save_once(approval.with_name("dispatch-authorization.json"), u)
    return u


def checked(repo, package, approval, source, directory, notice, target):
    a, u, body = build_u(repo, package, approval, source, directory, notice, target)
    proof = approval.with_name("dispatch-authorization.json")
    require(proof.is_file() and proof.read_bytes() == canonical(u), "SIA_UPLOAD_AUTHORIZATION_MISMATCH")
    paths = state_paths(repo, a)
    require(not any(p.exists() for p in paths), "SIA_UPLOAD_ALREADY_DISPATCHED")
    return u, body, paths


def preflight(repo: Path, package: Path, approval: Path, source: str, directory: Path, notice: Path, target: str):
    u, _, _ = checked(repo, package, approval, source, directory, notice, target)
    return (u["candidateCommit"], source, u["buildCommit"], u["archiveSha256"], u["approvalSha256"],
            u["announcementSha256"], target, digest(canonical(u)))


def dispatch_once(*, repo, package, approval, source, directory, notice, target, prepare, submit):
    """The adapter receives only the immutable, checked VDF bytes, never raw CLI arguments."""
    args = repo, package, approval, source, directory, notice, target
    before = checked(*args)
    prepare()
    u, body, paths = checked(*args)
    require((u, body, paths) == before, DRIFT, "changed after preparation")
    local, claim, result, _ = paths
    action = uuid.uuid4().hex
    ticket = dict(action=action, utc=now(), authorization=digest(canonical(u)),
                  payload=u["payloadSha256"], target=target, version=u["version"],
                  content=str(directory.resolve()), archive=u["archiveSha256"])
    save_once(claim, ticket)
    save_once(local, ticket)
    outcome = dict(action=action, status="unknown")
    try:
        response = submit(body)
        if isinstance(response, dict):
            if response.get("accepted") is True and valid_manifest(response.get("manifest")):
                outcome.update(status="accepted", manifest=response["manifest"])
            elif response.get("accepted") is False:
                outcome.update(status="failed")
        return response
    finally:
        save_once(result, dict(outcome, utc=now()))


def valid_manifest(value):
    return isinstance(value, str) and re.fullmatch("[1-9][0-9]*", value)


def dispatch_proof(repo, a, sha, archive, approval):
    u = authorization(repo, a, sha, archive, ITEM_ID)
    local, claim, result, verified = state_paths(repo, a)
    require(all(p.is_file() for p in (claim, local, result)) and local.read_bytes() == claim.read_bytes(),
            "SIA_UPLOAD_CLAIM_MISSING")
    ticket = strict(claim.read_bytes())
    u["payloadSha256"] = ticket["payload"]
    require(ticket["authorization"] == digest(canonical(u)) and
            approval.with_name("dispatch-authorization.json").read_bytes() == canonical(u),
            "SIA_UPLOAD_AUTHORIZATION_MISMATCH")
    data = strict(result.read_bytes())
    require(data.get("action") == ticket["action"] and data.get("status") == "accepted" and
            valid_manifest(data.get("manifest")), "SIA_UPLOAD_RESULT_UNCONFIRMED")
    return ticket, data["manifest"], verified


def verify_readback(*, repo, approval, package, readback, download, public_note):
    """No submit callback. Failed observations do not release the claim."""
    archive = inspect_package(package)
    raw = approval.read_bytes()
    a = strict(raw)
    review(repo, a, a.get("sourceCommit"))
    ticket, manifest, verified = dispatch_proof(repo, a, digest(raw), archive, approval)
    folder = download.resolve()
    staged = Path(ticket["content"])
    try:
        require(folder != staged and not folder.is_relative_to(staged) and
                all(not (staged / p).exists() or not (folder / p).exists() or
                    not (folder / p).samefile(staged / p) for p in FILES), "SIA_READBACK_NOT_FRESH")
        record = strict(readback.read_bytes())
        require(record.get("remoteDownloadVerified") is True and record.get("freshDownload") is True and
                record.get("published") is True and record.get("workshopItemId") == ITEM_ID and
                record.get("version") == archive.version and record.get("sourceCommit") == a["sourceCommit"] and
                record.get("actualDownloadedManifest") == record.get("remoteContentManifest") == manifest and
                record.get("actualDownloadedHashes") == archive.hashes and record.get("packageSha256") == archive.zip_sha256,
                "SIA_READBACK_MISMATCH")
        verify_four(download, archive)
        require(file_sha(public_note) == a["announcementSha256"], "SIA_READBACK_ANNOUNCEMENT")
    except (GuardError, OSError):
        save_once(verified.with_suffix("." + uuid.uuid4().hex + ".observation"),
                  dict(action=ticket["action"], utc=now(), verified=False,
                       receipt=file_sha(readback) if readback.is_file() else None,
                       notice=file_sha(public_note) if public_note.is_file() else None))
        raise
    evidence = dict(action=ticket["action"], remoteManifest=manifest, notice=a["announcementSha256"],
                    files=archive.hashes, readback=file_sha(readback), version=archive.version)
    if not verified.exists():
        save_once(verified, evidence)
    require(verified.read_bytes() == canonical(evidence), "SIA_READBACK_CHANGED")
    return manifest


def guard_append(repo, approval, archive, readback=None):
    """Called only for a new authoritative event; old rows remain readable."""
    raw = approval.read_bytes()
    a = strict(raw)
    review(repo, a, a.get("sourceCommit"))
    store(repo, a)
    require(not git(repo, "status", "--porcelain", "--untracked-files=normal"), "SIA_UPLOAD_DIRTY")
    if not readback:
        require(head(repo) == a["reviewHead"], DRIFT, "candidate must follow review")
        return
    ticket, manifest, proof = dispatch_proof(repo, a, digest(raw), archive, approval)
    require(proof.is_file() and proof.read_bytes() == canonical(dict(
        action=ticket["action"], remoteManifest=manifest, notice=a["announcementSha256"],
        files=archive.hashes, readback=file_sha(readback), version=archive.version)), "SIA_READBACK_UNVERIFIED")

def verify_published(repo, approval, package):
    """After committing P, prove its sole delta against the already verified action."""
    from release_history import changes, linear, records, registration, blob
    from release_guard import check_append_only

    archive = inspect_package(package)
    a, sha = load_a(repo, approval, strict(approval.read_bytes()).get("sourceCommit"))
    raw = approval.with_name("dispatch-authorization.json").read_bytes()
    u = strict(raw)
    c, p = u.get("candidateCommit"), head(repo)
    require(list(linear(repo, c, p)) == [(c, p)] and
            [x["path"] for x in changes(repo, c, p)] == [LEDGER], DRIFT, "published commit")
    before = registration(repo, a["sourceCommit"], c, archive, a)
    after = records(repo, p)
    check_append_only(before, after)
    local, claim, result, verified = state_paths(repo, a)
    require(all(x.is_file() for x in (local, claim, result, verified)), "SIA_READBACK_UNVERIFIED")
    ticket = strict(claim.read_bytes())
    evidence = strict(verified.read_bytes())
    response = strict(result.read_bytes())
    require(local.read_bytes() == claim.read_bytes() and digest(raw) == ticket["authorization"] and
            sha == u["approvalSha256"] and u["ledgerBlob"] == blob(repo, c) and
            evidence["action"] == response["action"] == ticket["action"] and
            evidence["files"] == archive.hashes and evidence["notice"] == a["announcementSha256"] and
            len(after) == len(before)+1 and after[-1]["state"] == "published" and
            after[-1]["workshopManifest"] == evidence["remoteManifest"] == response["manifest"] and
            response["status"] == "accepted" and all(after[-1][k] == before[-1][k] for k in
            ("version", "commit", "dllSha256", "zipSha256")), "SIA_READBACK_UNVERIFIED")
    return p
