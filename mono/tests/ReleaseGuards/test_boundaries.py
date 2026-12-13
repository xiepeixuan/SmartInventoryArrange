"""Synthetic repositories only. No Steam client, real credentials or live dispatcher."""
import json
import multiprocessing
import os
from pathlib import Path
import shutil
import unittest

import test_portable
from release_guard import DLL, LEDGER, ITEM_ID, GuardError, digest, inspect_package
from release_history import blob, canonical, check_build, head
from workshop_upload import (authorize, dispatch_once, payload, store_digest, state_paths,
                             validate_payload, verify_readback, verify_published)
from workshop_versions import append_event

NOTE = "「整理」\nDon't use escapes.\n«Шкаф»\n".encode("utf8")


def counted(args, path, crash=False):
    def collect(body):
        with path.open("ab") as output:
            output.write(digest(body).encode() + b"\n")
        if crash:
            os._exit(27)
        return {"accepted": True, "manifest": "111"}
    try:
        dispatch_once(**args, prepare=lambda: None, submit=collect)
    except GuardError as exc:
        if "ALREADY_DISPATCHED" not in str(exc):
            raise


class Boundaries(unittest.TestCase):
    setUpBase = test_portable.ReleaseGuards.setUp
    local_git = test_portable.ReleaseGuards.local_git
    zip = test_portable.ReleaseGuards.zip

    def commit(self):
        self.local_git("add", "-A")
        self.local_git("-c", "commit.gpgsign=false", "commit", "-qm", "test: synthetic release proof")
        return self.local_git("rev-parse", "HEAD")

    def setUp(self):
        self.setUpBase()
        self.local_git("init", "-q")
        self.local_git("config", "core.autocrlf", "false")
        self.d = self.path / ".git"
        folder = self.d / "shared"
        folder.mkdir()
        (folder / "store.id").write_bytes(b"synthetic isolated id")
        self.local_git("config", "sia.dispatchRoot", folder.as_posix())
        self.ledger = self.path / LEDGER
        self.ledger.parent.mkdir(parents=True)
        self.ledger.write_bytes(canonical(dict(schema=1, records=[])))
        self.version = self.path / "VERSION.json"
        self.version.write_bytes(b'{"ok":true,"details":{"userRuntimeFeedback":"fixed"},"userRuntimeFeedback":"a"}')
        self.start = self.commit()
        self.file = self.d / "rc.zip"
        self.zip(self.file)
        self.pack = inspect_package(self.file)
        self.content = self.d / "content"
        self.content.mkdir()
        for name, data in self.pack.members.items():
            (self.content / name).write_bytes(data)
        self.approval = self.d / "review.json"
        self.u = self.d / "dispatch-authorization.json"
        self.note = self.d / "announcement"
        self.note.write_bytes(NOTE)
        self.a = dict(approved=True, receiptVersion=2, channel="steam-workshop", reviewEvidence="synthetic",
                      workshopItemId=ITEM_ID, announcementSha256=digest(NOTE), sourceCommit=self.start,
                      reviewHead=self.start, buildCommit=self.start, reviewLedgerBlob=blob(self.path, self.start),
                      dispatchStoreSha256=store_digest(folder), approvedTests=[], version=self.pack.version,
                      files=self.pack.hashes, archiveSha256=self.pack.zip_sha256)
        self.approval.write_bytes(canonical(self.a))
        self.args = dict(repo=self.path, approval=self.approval, source=self.start, package=self.file,
                         notice=self.note, directory=self.content, target=ITEM_ID)
        self.submit = []
        self.marker, self.claim, self.result, self.proof = state_paths(self.path, self.a)

    def register(self):
        append_event(self.ledger, self.approval, self.file, None)
        self.candidate = self.commit()
        authorize(**self.args)

    def deny(self, label, code, prepare=lambda: None, **changes):
        before = [p.exists() for p in (self.marker, self.claim, self.result, self.proof)]
        with self.assertRaisesRegex(GuardError, code, msg=label):
            dispatch_once(**{**self.args, **changes}, prepare=prepare, submit=self.submit.append)
        self.assertFalse(self.submit)
        self.assertEqual(before, [p.exists() for p in (self.marker, self.claim, self.result, self.proof)])
        print(label, code, "submit=0")

    def test_linear_history(self):
        def fork():
            self.local_git("switch", "--detach", "-q", self.start)

        def bad(label, end, code="MISMATCH", tests=None):
            with self.assertRaisesRegex(GuardError, code, msg=label):
                check_build(self.path, self.start, end, tests or [])
            print(label, code, "preflight history only submit=0")

        for name in ("mono/src/f.cs", "mono/packaging/content", "mono/tools/copy.py", "mono/tests/golden"):
            fork()
            path = self.path / name
            path.parent.mkdir(exist_ok=True, parents=True)
            path.write_bytes(b"fixture")
            tip = self.commit()
            bad(name, tip)
            if name.startswith("mono/src"):
                path.unlink()
                bad("transient", self.commit())
            if name.startswith("mono/tests"):
                test = dict(status="A", commit=tip, path=name, before="0" * 40, after=blob(self.path, tip, name))
                check_build(self.path, self.start, tip, [test])
                for attr in ({"after": "0" * 40}, {"path": "../invalid"}, {"status": "M"}):
                    bad(str(attr), tip, tests=[{**test, **attr}])
                path.rename(path.with_name("moved"))
                bad("rename", self.commit(), tests=[test])
        fork()
        version = self.version.read_bytes()
        for old, new, code in [(b"true", b"1", "MISMATCH"), (b"true", b"false", "MISMATCH"),
                               (b"fixed", b"modified", "MISMATCH"), (b'"a"', b'0', "MISMATCH"),
                               (b'"a"', b'"a","ok":true', "DUPLICATE")]:
            fork()
            self.version.write_bytes(version.replace(old, new))
            bad("version-" + str(new), self.commit(), code)
        fork()
        self.version.write_bytes(version.replace(b'"a"', b'"b"'))
        valid = self.commit()
        check_build(self.path, self.start, valid, [])
        merge = self.local_git("commit-tree", self.local_git("rev-parse", "HEAD^{tree}"),
                               "-p", valid, "-p", self.start, "-m", "test: merge")
        bad("merge", merge)
        oid = self.local_git("hash-object", "-w", "--stdin", message="elsewhere")
        self.local_git("update-index", "--add", "--cacheinfo", "120000," + oid + ",mono/tests/link")
        self.local_git("-c", "commit.gpgsign=false", "commit", "-qm", "test: link")
        bad("symlink", head(self.path))

    def test_notices(self):
        self.register()
        for i, note in enumerate([b'"', b"\\", b"\r", b"\0", b"\xef\xbb\xbf", b"\xff",
                                  b'\n"visibility" "0"', b"\t", b"\x7f"]):
            self.note.write_bytes(NOTE + note)
            self.approval.write_bytes(canonical({**self.a, "announcementSha256": digest(NOTE + note)}))
            self.deny("unsafe-%d" % i, "UNSAFE_TEXT")
        self.note.write_bytes(NOTE)
        self.approval.write_bytes(canonical(self.a))
        body = payload(self.content, NOTE)
        validate_payload(body, self.content, NOTE)
        for wrong in (body.replace(b"escapes.", b""), body.replace(b"}", b'"title" "unexpected"\n}')):
            with self.assertRaisesRegex(GuardError, "PAYLOAD_MISMATCH"):
                validate_payload(wrong, self.content, NOTE)
        self.deny("replaced notice", "NOT_APPROVED", prepare=lambda: self.note.write_bytes(b"replacement"))

    def test_proofs_and_content(self):
        self.register()
        good = json.loads(self.u.read_bytes())
        for key in ("buildCommit", "sourceCommit", "reviewHead", "reviewLedgerBlob"):
            self.approval.write_bytes(canonical({**self.a, key: "bad"}))
            self.deny(key, "MISMATCH")
        self.approval.write_bytes(canonical(self.a))
        for key in ("candidateCommit", "approvalSha256", "ledgerBlob", "eventSha256", "candidateIndex",
                    "workshopItemId", "archiveSha256", "announcementSha256", "payloadSha256"):
            self.u.write_bytes(canonical({**good, key: "wrong"}))
            self.deny("authorization-" + key, "AUTHORIZATION_MISMATCH")
        self.u.write_bytes(canonical(good))
        for name in (DLL, "README.txt"):
            file = self.content / name
            if name == DLL:
                file.write_bytes(b"changed")
            else:
                file.unlink()
            self.deny(name, "four file")
            file.write_bytes(self.pack.members[name])
        extra = self.content / "extra"
        extra.touch()
        self.deny("extra", "four file")
        extra.unlink()
        self.marker.touch()
        self.deny("legacy-lock", "ALREADY_DISPATCHED")
        self.marker.unlink()
        self.local_git("config", "--unset", "sia.dispatchRoot")
        self.deny("missing-shared-store", "STORE_UNAVAILABLE")
        self.local_git("config", "sia.dispatchRoot", self.claim.parent.as_posix())
        (self.path / "README").write_bytes(b"other")
        self.deny("local-edit", "DIRTY")
        self.commit()
        self.deny("post-review", "post-approval")

    def test_other_event(self):
        self.register()
        rows = json.loads(self.ledger.read_bytes())
        original = rows["records"][0]
        for version in [original["version"], "3.9.0"]:
            self.local_git("switch", "--detach", "-q", self.candidate)
            rows["records"] = [original, {**original, "version": version}]
            self.ledger.write_bytes(canonical(rows))
            self.commit()
            self.deny("ledger-" + version, "duplicate event|expected one candidate")

    def test_dispatch_once(self):
        self.register()
        hits = self.d / "calls"
        jobs = [multiprocessing.Process(target=counted, args=(self.args, hits)) for _ in range(2)]
        for job in jobs:
            job.start()
        for job in jobs:
            job.join(60)
            self.assertEqual(job.exitcode, 0)
        self.assertEqual(len(hits.read_bytes().splitlines()), 1)
        self.deny("restart", "ALREADY_DISPATCHED")

    def test_crash(self):
        self.register()
        process = multiprocessing.Process(target=counted, args=(self.args, self.d / "hits", True))
        process.start()
        process.join(60)
        self.assertEqual(process.exitcode, 27)
        self.assertTrue(self.claim.exists() and not self.result.exists())
        self.deny("crashed", "ALREADY_DISPATCHED")

    def test_exception(self):
        self.register()

        def timeout(_):
            raise TimeoutError

        with self.assertRaises(TimeoutError):
            dispatch_once(**self.args, prepare=lambda: None, submit=timeout)
        self.assertEqual(json.loads(self.result.read_bytes())["status"], "unknown")
        self.deny("unknown", "ALREADY_DISPATCHED")

    def test_readback(self):
        self.register()
        dispatch_once(**self.args, prepare=lambda: None, submit=lambda body: {"accepted": True, "manifest": "111"})
        public = self.d / "public.txt"
        fresh = self.d / "fresh"
        readback = self.d / "readback.json"
        args = dict(repo=self.path, approval=self.approval, package=self.file,
                    readback=readback, download=fresh, public_note=public)
        good = dict(version=self.pack.version, sourceCommit=self.start, freshDownload=True,
                    remoteDownloadVerified=True, published=True, workshopItemId=ITEM_ID,
                    remoteContentManifest="111", actualDownloadedManifest="111",
                    actualDownloadedHashes=self.pack.hashes, packageSha256=self.pack.zip_sha256,
                    candidateSha256=self.pack.hashes[DLL])
        readback.write_bytes(canonical(good))
        public.write_bytes(NOTE)
        initial = self.ledger.read_bytes()

        def deny(label, expected):
            with self.assertRaisesRegex(GuardError, expected):
                verify_readback(**args)
            self.assertTrue(self.claim.exists() and not self.proof.exists())
            self.assertEqual(self.ledger.read_bytes(), initial)
            print("readback", label, "not promoted; no submit")

        deny("no-download", "content directory")
        shutil.copytree(self.content, fresh)
        readback.write_bytes(canonical({**good, "actualDownloadedManifest": "110"}))
        deny("old-manifest", "READBACK_MISMATCH")
        readback.write_bytes(canonical(good))
        (fresh / DLL).write_bytes(b"mismatch")
        deny("wrong-byte", "four file")
        (fresh / DLL).unlink()
        deny("missing-file", "four file")
        (fresh / DLL).write_bytes(self.pack.members[DLL])
        public.write_bytes(NOTE[:-1])
        deny("truncation", "READBACK_ANNOUNCEMENT")
        with self.assertRaisesRegex(GuardError, "READBACK_UNVERIFIED"):
            append_event(self.ledger, self.approval, self.file, readback)
        self.deny("readback-pending", "ALREADY_DISPATCHED")
        public.write_bytes(NOTE)
        self.assertEqual(verify_readback(**args), "111")
        self.assertEqual(verify_readback(**args), "111")
        for _ in range(2):
            self.assertEqual(len(append_event(self.ledger, self.approval, self.file, readback)), 2)
        p = self.commit()
        self.assertEqual(verify_published(self.path, self.approval, self.file), p)
        self.deny("already published", "MISMATCH")
        (self.path / "extra").touch()
        self.commit()
        with self.assertRaisesRegex(GuardError, "published commit"):
            verify_published(self.path, self.approval, self.file)
