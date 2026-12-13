"""No network. Each blocked dispatch must leave no marker and zero submit calls."""
import json
import unittest
import test_portable
from release_guard import GuardError, DLL, ITEM_ID, LEDGER, file_sha, inspect_package
from workshop_upload import authorize, dispatch_once, store_digest


class UploadTests(test_portable.ReleaseGuards):
    def test_dispatch(self):
        self.local_git("init", "-q")
        ledger = self.path / LEDGER
        ledger.parent.mkdir(parents=True)

        def commit(rows):
            ledger.write_text(json.dumps(dict(schema=1, records=rows)), encoding="utf8")
            self.local_git("add", LEDGER)
            self.local_git("-c", "commit.gpgsign=false", "commit", "-qm", "test: synthetic version ledger")
            return self.local_git("rev-parse", "HEAD")

        source = commit([])
        scratch = self.path / ".git"
        package = self.zip(".git/artifact.zip")
        archive = inspect_package(package)
        directory = scratch / "content"
        directory.mkdir()
        for name, data in archive.members.items():
            (directory / name).write_bytes(data)
        notice = scratch / "notes"
        notice.write_text("approved test", encoding="utf8")
        receipt = dict(approved=True, sourceCommit=source, buildCommit=source,
                       announcementSha256=file_sha(notice), workshopItemId=ITEM_ID, version=archive.version,
                       files=archive.hashes, archiveSha256=archive.zip_sha256)
        shared = scratch / "dispatch"
        shared.mkdir()
        (shared / "store.id").write_bytes(b"synthetic release store")
        self.local_git("config", "--local", "sia.dispatchRoot", shared.as_posix())
        receipt.update(receiptVersion=2, channel="steam-workshop", reviewEvidence="offline",
                       reviewHead=source, reviewLedgerBlob=self.local_git("rev-parse", source + ":" + LEDGER),
                       approvedTests=[], dispatchStoreSha256=store_digest(shared))
        approval = self.json(".git/approval.json", receipt)
        record = dict(version=archive.version, state="candidate", dllSha256=archive.hashes[DLL],
                      zipSha256=archive.zip_sha256, commit=source, workshopManifest=None, proof=["mock"])
        called = []
        inputs = dict(repo=self.path, package=package, approval=approval, source=source, directory=directory,
                      notice=notice, target=ITEM_ID, prepare=lambda: None, submit=lambda *a: called.append(a))
        marker = scratch / ("sia-dispatch-" + archive.zip_sha256)

        def blocked(name, reason, **change):
            with self.assertRaisesRegex(GuardError, reason):
                dispatch_once(**{**inputs, **change})
            self.assertEqual(called, [])
            self.assertFalse(marker.exists())
            print(name, reason, "submit=0 marker=0")

        blocked("absent", "CANDIDATE_MISSING")
        # Detached histories exist only in this temporary synthetic repository.
        for label, reason, entries in (
            ("reserved", "LEDGER_INVALID", [dict(record, state="reserved")]),
            ("different-build", "MISMATCH", [dict(record, commit="1" * 40)]),
            ("wrong-hash", "MISMATCH", [dict(record, dllSha256="2" * 64)]),
            ("published", "MISMATCH", [record, dict(record, state="published", workshopManifest="123")]),
        ):
            self.local_git("switch", "--detach", "-q", source)
            commit(entries)
            blocked(label, reason)
        self.local_git("switch", "--detach", "-q", source)
        commit([record])
        commit([dict(record, proof=["rewritten"])])
        blocked("altered-prefix", "NOT_APPEND_ONLY")
        self.local_git("switch", "--detach", "-q", source)
        ledger.write_text(json.dumps(dict(schema=1, records=[record])), encoding="utf8")
        blocked("unstaged", "DIRTY")
        self.local_git("add", LEDGER)
        blocked("staged", "DIRTY")
        self.local_git("-c", "commit.gpgsign=false", "commit", "-qm", "test: synthetic registration")
        blocked("wrong-target", "NOT_APPROVED", target="9999")
        blocked("abbreviated", "MISMATCH", source=source[:7])
        for key, value in (("approved", False), ("readback", True), ("announcementSha256", "0" * 64)):
            self.json(".git/approval.json", dict(receipt, **{key: value}))
            blocked(key, "NOT_APPROVED")
        self.json(".git/approval.json", receipt)
        blocked("substituted", "PACKAGE_HASH_MISMATCH", package=self.zip(".git/wrong.zip", suffix=b"x"))
        authorize(self.path, package, approval, source, directory, notice, ITEM_ID)
        blocked("changed-before-dispatch", "MISMATCH", prepare=lambda: (directory / DLL).write_bytes(b"changed"))
        (directory / DLL).write_bytes(archive.members[DLL])
        dispatch_once(**inputs)
        self.assertTrue(marker.exists())
        self.assertEqual(len(called), 1)
        with self.assertRaisesRegex(GuardError, "ALREADY_DISPATCHED"):
            dispatch_once(**inputs)
        self.assertEqual(len(called), 1)
        print("approved=1 duplicate=0 simulated=True")


if __name__ == "__main__":
    unittest.main()
