"""Portable positive -> refusal -> restored tests. All violations are independent synthetic fixtures."""
from __future__ import annotations

import copy
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
import warnings
from zipfile import ZipFile

TOOLS = Path(__file__).resolve().parents[2] / "tools"
sys.path.insert(0, str(TOOLS))

from check_handoff import check_links, check_native_receipt, metadata
from release_guard import (DLL, FILES, PREFIX, GuardError, check_append_only, inspect_package)
from repo_guard import IDENTITY, IDENTITY_EMAIL, IDENTITY_NAME


class ReleaseGuards(unittest.TestCase):
    def setUp(self):
        temp_at = Path(os.environ.get("SIA_GUARD_SCRATCH", tempfile.gettempdir())).resolve()
        self._temp = tempfile.TemporaryDirectory(prefix="sia-release-fixture-", dir=temp_at)
        self.path = Path(self._temp.name).resolve()
        self.assertTrue(self.path.is_relative_to(temp_at) and self.path != temp_at)
        self.addCleanup(self._temp.cleanup)

    def run_cli(self, tool, *args, expected=0, reason=None):
        p = subprocess.run([sys.executable, "-X", "utf8", "-B", str(TOOLS / tool), *map(str, args)],
                           capture_output=True, text=True, encoding="utf8", errors="replace")
        output = p.stdout + p.stderr
        self.assertEqual(p.returncode, expected, output)
        if reason:
            self.assertIn(reason, output)
        return output

    def json(self, name, obj):
        f = self.path / name
        f.write_text(json.dumps(obj), encoding="utf8")
        return f

    def zip(self, name, extra=None, missing=None, suffix=b""):
        archive = self.path / name
        items = {x: b"fixture-" + x.encode("ascii") for x in FILES}
        items[DLL] += suffix
        items["manifest.xml"] = (b"<ModManifest><ID>smart_inventory_arrange</ID><ModVersion>3.17.79</ModVersion>"
                                 b"<Assemblies><Assembly>SmartInventoryArrange.Mono.dll</Assembly></Assemblies></ModManifest>")
        items["README.txt"] = "Smart Inventory Arrange — 3.17.79\n".encode("utf8")
        with ZipFile(archive, "w") as w:
            for n, data in sorted(items.items()):
                if n != missing:
                    w.writestr(PREFIX + n, data)
            if extra:
                with warnings.catch_warnings():
                    warnings.simplefilter("ignore", UserWarning)
                    w.writestr(extra, b"bad-member")
        return archive

    def test_version_reuse_and_exact_promotion(self):
        original = self.zip("original.zip")
        pack = inspect_package(original)
        source = "a" * 40
        row = dict(version=pack.version, state="published", dllSha256=pack.hashes[DLL],
                   zipSha256=pack.zip_sha256, commit=source, workshopManifest="100", proof=["record.json"])
        ledger = self.json("ledger.json", dict(schema=1, records=[row]))
        def cmd(dll, zip_sha, *flags, expected=0, reason=None):
            return self.run_cli("release_guard.py", "versions", "--ledger", ledger, "--version", pack.version,
                                "--dll-sha", dll, "--zip-sha", zip_sha, "--source", source, *flags,
                                expected=expected, reason=reason)
        ok = cmd(pack.hashes[DLL], pack.zip_sha256, reason="disposition=same-approved-payload")
        bad = cmd("B" * 64, pack.zip_sha256, expected=1, reason="SIA_VERSION_REUSED")
        cmd(pack.hashes[DLL], "C" * 64, expected=1, reason="SIA_VERSION_REUSED")
        after = cmd(pack.hashes[DLL], pack.zip_sha256, reason="disposition=same-approved-payload")
        cmd(pack.hashes[DLL], pack.zip_sha256, "--readback", reason="disposition=historical-readback")
        candidate = {**row, "state": "candidate", "workshopManifest": None}
        check_append_only([], [candidate, row])
        with self.assertRaisesRegex(GuardError, "SIA_VERSION_LEDGER_NOT_APPEND_ONLY"):
            check_append_only([row], [])
        with self.assertRaisesRegex(GuardError, "SIA_VERSION_LEDGER_NOT_APPEND_ONLY"):
            check_append_only([row], [{**row, "zipSha256": "D" * 64}])
        check_append_only([row], [row])
        # The supported writer also proves promotion with an exact, synthetic, four-file readback.
        approval = self.json("approval.json", dict(version=pack.version, sourceCommit=source,
                             archiveSha256=pack.zip_sha256, files=pack.hashes))
        virgin = self.json("empty.json", dict(schema=1, records=[]))
        readback = self.json("readback.json", dict(version=pack.version, published=True, workshopItemId="3829206666",
                             remoteDownloadVerified=True, remoteContentManifest="100", actualDownloadedManifest="100",
                             actualDownloadedHashes=pack.hashes, packageSha256=pack.zip_sha256,
                             candidateSha256=pack.hashes[DLL], sourceCommit=source))
        opts = ("--ledger", virgin, "append", "--approval", approval, "--zip", original)
        self.run_cli("workshop_versions.py", *opts, "--published-readback", readback, expected=1,
                     reason="SIA_VERSION_PROMOTION_UNRESERVED")
        self.run_cli("workshop_versions.py", *opts, reason="candidate=1")
        self.run_cli("workshop_versions.py", *opts, "--published-readback", readback, reason="published=1")
        snapshot = virgin.read_bytes()
        self.run_cli("workshop_versions.py", *opts, "--published-readback", readback, reason="records=2")
        self.assertEqual(virgin.read_bytes(), snapshot)
        print("PROOF B01 clean=0 violation=1 restore=0 dllAndZipRebindRejected=True oldPrefixLocked=True "
              "promotionSamePayload=True", ok.strip(), bad.strip(), after.strip())

    def test_exact_four_member_zip(self):
        accepted = self.zip("ok.zip")
        self.run_cli("release_guard.py", "package", "--zip", accepted, reason="files=4/4")
        for i, member in enumerate((PREFIX + "debug.txt", PREFIX + DLL, PREFIX + "../stolen.dll", PREFIX + "license")):
            bad = self.zip(f"bad-{i}.zip", extra=member)
            self.run_cli("release_guard.py", "package", "--zip", bad, expected=1, reason="SIA_PACKAGE_MEMBERS")
        missing = self.zip("missing.zip", missing="LICENSE")
        self.run_cli("release_guard.py", "package", "--zip", missing, expected=1, reason="SIA_PACKAGE_MEMBERS")
        pack = inspect_package(accepted)
        approv = self.json("pack.json", dict(version=pack.version, sourceCommit="a"*40,
                          archiveSha256=pack.zip_sha256, files=pack.hashes))
        changed = self.zip("hash.zip", suffix=b"changed")
        self.run_cli("release_guard.py", "package", "--zip", changed, "--approval", approv, "--source", "a"*40,
                     expected=1, reason=f"SIA_PACKAGE_HASH_MISMATCH file={DLL}")
        self.run_cli("release_guard.py", "package", "--zip", accepted, "--approval", approv, "--source", "a"*40,
                     reason="files=4/4")
        print("PROOF B07 clean=0 violation=1 restore=0 extra duplicate escape case missing digest")

    def local_git(self, *argv, overrides=None, message=None):
        env = os.environ.copy()
        for key in tuple(env):
            if key in ("GIT_DIR", "GIT_INDEX_FILE", "GIT_WORK_TREE", "GIT_COMMON_DIR", "GIT_CONFIG_COUNT"):
                del env[key]
        env.update(dict(GIT_AUTHOR_NAME=IDENTITY_NAME, GIT_AUTHOR_EMAIL=IDENTITY_EMAIL,
                        GIT_COMMITTER_NAME=IDENTITY_NAME, GIT_COMMITTER_EMAIL=IDENTITY_EMAIL))
        env.update(overrides or {})
        p = subprocess.run(["git", "-C", str(self.path), *map(str, argv)], input=message, env=env,
                           encoding="utf8", capture_output=True)
        self.assertEqual(p.returncode, 0, p.stderr)
        return p.stdout.strip()

    def make_repo(self):
        self.local_git("init", "-q")
        (self.path / "synthetic.txt").write_text("only a synthetic text", encoding="utf8")
        self.local_git("add", "synthetic.txt")
        self.local_git("-c", "commit.gpgsign=false", "commit", "-qm", "frozen mock base", overrides={
            "GIT_AUTHOR_NAME": "Fixture Legacy", "GIT_AUTHOR_EMAIL": "old@example.invalid"})
        return self.local_git("rev-parse", "HEAD")

    def new_object(self, base, text, **overrides):
        return self.local_git("-c", "commit.gpgsign=false", "commit-tree", self.local_git("write-tree"), "-p", base,
                              overrides=overrides, message=text+"\n")

    def test_identities_raw_author_committer_and_attribution(self):
        base = self.make_repo()
        def check(head, expected=0, reason=None):
            return self.run_cli("repo_guard.py", "--repo", self.path, "--head", head, "--base", base,
                                expected=expected, reason=reason)
        ok = self.new_object(base, "test: good")
        check(ok, reason="identityCommits=1")
        legacy_email = "sia-experiment@localhost"
        foreign_noreply = "99+fixture@users." + "noreply.github.com"
        cases = (
            ("author", "test: former author email", {"GIT_AUTHOR_EMAIL": legacy_email}),
            ("committer", "test: former committer email", {"GIT_COMMITTER_EMAIL": legacy_email}),
            ("author", "test: foreign privacy email", {"GIT_AUTHOR_EMAIL": foreign_noreply}),
            ("author", "test: author", {"GIT_AUTHOR_NAME": "Fixture Foreign", "GIT_AUTHOR_EMAIL": "hidden@example.invalid"}),
            ("committer", "test: committer", {"GIT_COMMITTER_NAME": "Fixture Foreign", "GIT_COMMITTER_EMAIL": "hidden@example.invalid"}),
            ("attribution", "test: fake author\n\nCo-authored-by: Fixture Foreign <hidden@example.invalid>\n\nnot a terminal trailer", {}),
            ("attribution", f"test: same identity co-author\n\nCo-authored-by: {IDENTITY}", {}),
            ("attribution", "test: fake reviewer\n\nReviewed-by: Fixture Foreign <hidden@example.invalid>", {}),
            ("attribution", "test: historical attribution\n\nCo-authored: Fixture Foreign <hidden@example.invalid>", {}),
            ("attribution", "test: fake signer\n\nSigned-off-by：Fixture Foreign <hidden@example.invalid>", {}),
        )
        for kind,text,env in cases:
            bad = check(self.new_object(base,text,**env), 1, f"field={kind}")
            self.assertIn("SIA_GIT_IDENTITY", bad)
            self.assertNotIn("Fixture Foreign", bad)
            self.assertNotIn("hidden@example.invalid", bad)
            self.assertNotIn(legacy_email, bad)
            self.assertNotIn(foreign_noreply, bad)
        check(ok, reason="identityCommits=1")
        print("PROOF B05 clean=0 violation=1 restore=0 author committer co-author reviewer signer "
              "legacyAndForeignPrivacyRejected=True redacted=True oldBaseExempt=True")

    def test_forbidden_staged_and_final_paths(self):
        base = self.make_repo()
        self.run_cli("repo_guard.py", "--repo", self.path, "--head", base, "--stage", reason="mode=index")
        for n,k in (("Assembly-CSharp.DLL","binary"),("test.sav","save-log-or-private-file"),
                    ("GameLog_synthetic.txt","save-log-or-private-file"),("bundle.zip","archive"),
                    ("Mods/ModData/unknown.json","private-or-unsafe-directory")):
            f = self.path / n
            self.assertTrue(f.resolve().is_relative_to(self.path))
            f.parent.mkdir(parents=True, exist_ok=True)
            f.write_text("synthetic, not a game artifact", encoding="utf8")
            self.local_git("add","-f","--",n)
            bad = self.new_object(base, "test: file policy fixture")
            for args in (["--stage"], ["--head",bad]):
                self.run_cli("repo_guard.py","--repo",self.path,*args,expected=1,reason=f"SIA_FORBIDDEN_REPO_PATH kind={k}")
            self.local_git("rm","--cached","--",n)
            self.run_cli("repo_guard.py","--repo",self.path,"--head",base,"--stage",reason="mode=index")
        print("PROOF B06 clean=0 violation=1 restore=0 forceAdded=True indexAndTree=True examples=5")


    def test_review_privacy_paths_and_bytes(self):
        base = self.make_repo()
        c = chr(92)
        samples = (
            ("out/Timing/frame.csv", b"synthetic", "evidence-release-or-sealed-content"),
            ("out/fake.woff2", b"synthetic", "font"),
            ("out/old.il.txt", b"synthetic", "decompiled-il"),
            ("blind-answers.json", b"synthetic", "sealed-evaluation"),
            ("release/raw.txt", b"synthetic", "evidence-release-or-sealed-content"),
            ("evidence/raw.txt", b"synthetic", "private-or-unsafe-directory"),
            ("source/synthetic.txt", b"M" + b"Z" + bytes([0]), "binary-or-non-text"),
            ("notes/local.md", f"Copied from Q:{c}Synthetic{c}Private".encode(), "local-absolute-path"),
            ("notes/excerpt.md", ("IL" + "_0000: nop\n").encode(), "decompiled-il"),
            ("notes/key.md", ("gh" + "p_" + "x" * 36).encode(), "credential"),
            ("notes/who.md", ("synthetic@" + "private.invalid").encode(), "email"),
        )
        for n, data, kind in samples:
            with self.subTest(kind=kind, path=n):
                self.run_cli("repo_guard.py", "--repo", self.path, "--stage", reason="mode=index")
                path = self.path / n
                path.parent.mkdir(exist_ok=True, parents=True)
                path.write_bytes(data)
                self.local_git("add", "-f", "--", n)
                bad = self.new_object(base, "test: privacy guard fixture")
                for args in (["--stage"], ["--head", bad]):
                    output = self.run_cli("repo_guard.py", "--repo", self.path, *args,
                                          expected=1, reason=f"kind={kind}")
                    if kind in {"credential", "email", "local-absolute-path"}:
                        self.assertNotIn(data.decode(), output)
                self.local_git("rm", "--cached", "--", n)
                self.run_cli("repo_guard.py", "--repo", self.path, "--stage", reason="mode=index")
        print("PROOF REVIEW clean=0 violation=1 restore=0 indexAndTree=True syntheticCases=" + str(len(samples)))

    def test_only_project_privacy_email_is_allowlisted_in_tree(self):
        base = self.make_repo()
        path = self.path / "synthetic.txt"
        for email, expected in ((IDENTITY_EMAIL, 0),
                                ("99+fixture@users." + "noreply.github.com", 1),
                                (IDENTITY_EMAIL, 0)):
            path.write_text(f"Approved identity: {email}", encoding="utf8")
            self.local_git("add", "--", "synthetic.txt")
            head = self.new_object(base, "test: privacy address in tree")
            outputs = (self.run_cli("repo_guard.py", "--repo", self.path, "--stage", expected=expected),
                       self.run_cli("repo_guard.py", "--repo", self.path, "--head", head, expected=expected))
            for output in outputs:
                if expected:
                    self.assertIn("kind=email", output)
                    self.assertNotIn(email, output)
                else:
                    self.assertIn("SIA_REPO PASS", output)
        print("PROOF privacy email clean=0 violation=1 restore=0 indexAndTree=True exactAccountOnly=True")

    def test_source_version_and_published_version_are_independent(self):
        docs = {
            "VERSION.json": b'{"version":"3.17.82-rc.1","publishedVersion":"3.17.81","activeRoot":"mono"}',
            "mono/packaging/manifest.xml": b'<ModManifest><ModVersion>3.17.82-rc.1</ModVersion></ModManifest>',
            "mono/src/SmartInventoryArrange.Mono/SmartInventoryArrange.Mono.csproj":
                b'<Project><PropertyGroup><Version>3.17.82-rc.1</Version></PropertyGroup></Project>',
        }
        self.assertEqual(metadata(docs.__getitem__)["publishedVersion"], "3.17.81")
        bad = {**docs, "mono/packaging/manifest.xml": b'<ModManifest><ModVersion>3.17.81</ModVersion></ModManifest>'}
        with self.assertRaisesRegex(GuardError, "SIA_METADATA_MISMATCH field=manifest"):
            metadata(bad.__getitem__)
        self.assertEqual(metadata(docs.__getitem__)["version"], "3.17.82-rc.1")

    def test_relative_anchors_html_and_images(self):
        docs = {"README.md": b"[detail](docs/ref.html#target)\n[about](#about)\n# About\n![example][example]\n[example]: file.txt\n",
                "docs/ref.html": b'<h1 id="target"><img src="../file.txt"></h1>',
                "file.txt": b"synthetic"}
        self.assertEqual(check_links(set(docs), docs.__getitem__), 4)
        for value in (b'<h1 id="elsewhere">Target</h1>', b'<h1 id="target"><img src="../missing.txt"></h1>'):
            bad = {**docs, "docs/ref.html": value}
            with self.assertRaisesRegex(GuardError, "SIA_DOC_LINK_BROKEN"):
                check_links(set(bad), bad.__getitem__)
        self.assertEqual(check_links(set(docs), docs.__getitem__), 4)

    def test_receipt_and_document_missing_conditions(self):
        row = dict(mode="local", localFolder=True, refused=False, pending=[], capabilities=[], declared=[],
                   deprecated=[], findings=[], hardFlags=[], methods=1, error="")
        obj = dict(schema=1, dllSha256="a", manifestSha256="b", gameSha256="c",
                   results=[row, {**row, "mode":"workshop", "localFolder":False}])
        check_native_receipt(obj, "a", "b", "c")
        bad = copy.deepcopy(obj)
        bad["results"][1].pop("pending")
        with self.assertRaisesRegex(GuardError, "SIA_NATIVE_SCAN_INCOMPLETE"):
            check_native_receipt(bad, "a", "b", "c")
        bad["results"][1]["pending"] = ["synthetic"]
        with self.assertRaisesRegex(GuardError, "SIA_NATIVE_PENDING mode=workshop"):
            check_native_receipt(bad, "a", "b", "c")
        check_native_receipt(obj, "a", "b", "c")
        docs = {"AGENTS.md": b"[go](docs/mono/ENTRY.md)", "docs/mono/ENTRY.md": b"# Registry"}
        self.assertEqual(check_links(set(docs), docs.__getitem__), 1)
        bad_link = {**docs, "AGENTS.md": b"[go](../resources/not-allowed.md)"}
        with self.assertRaisesRegex(GuardError, "SIA_DOC_LINK_BROKEN AGENTS.md:1"):
            check_links(set(bad_link), bad_link.__getitem__)
        self.assertEqual(check_links(set(docs), docs.__getitem__), 1)


if __name__ == "__main__":
    unittest.main()
