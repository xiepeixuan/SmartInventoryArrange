"""Run the real Cecil and game-native negative fixtures in isolated output paths."""
from __future__ import annotations

import argparse
import json
from pathlib import Path
import subprocess

TOOLS = Path(__file__).resolve().parents[2] / "tools"
DLL = "SmartInventoryArrange.Mono.dll"


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--clean", type=Path, required=True)
    parser.add_argument("--managed", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--version", required=True)
    parser.add_argument("--assembly-version", required=True)
    args = parser.parse_args()
    out = args.output.resolve()
    out.mkdir()
    proof = []
    samples = out / "fixtures"

    def run(label, script, flags, expected=0, needles=()):
        path = TOOLS / script if isinstance(script, str) else script
        command = ["pwsh", "-NoProfile", "-File", str(path), *map(str, flags)]
        proc = subprocess.run(command, capture_output=True, encoding="utf8", errors="replace", timeout=240)
        result = proc.stdout + proc.stderr
        (out / (label + ".txt")).write_text(result, encoding="utf8")
        proof.append(dict(label=label, command=command, status=proc.returncode, matches=list(needles), output=label+".txt"))
        (out / "proof.json").write_text(json.dumps(proof, ensure_ascii=False, indent=2)+"\n", encoding="utf8")
        if proc.returncode != expected or any(n not in result for n in needles):
            raise RuntimeError(f"{label}: expected {expected} and {needles}, got {proc.returncode}\n{result[-6000:]}")
        print(f"{label} exit={proc.returncode} {', '.join(needles)}", flush=True)

    run("fixtures", Path(__file__).with_name("New-IlGateFixtures.ps1"),
        ["-Clean", args.clean.resolve(), "-Managed", args.managed, "-Output", samples],
        needles=("count=7 executed=False originalUnchanged=True",))

    def release(label, folder, reason="selfTestHits=0", expect=0):
        run(label, "Audit-ReleaseIL.ps1",
            ["-Dll", folder/DLL, "-Managed", args.managed, "-Version", args.version,
             "-AssemblyVersion", args.assembly_version, "-Report", out/(label+".json")], expect, (reason,))
    release("B02-clean", args.clean)
    for name, reason in (("release-type", "kind=type symbol=GuardSynthetic.SiaLocalSelfTestFixture"),
                         ("release-resource", "kind=resource symbol=GuardSynthetic.SelfTest.Manifest.json"),
                         ("release-write", "SelfTest/out/synthetic/result.json")):
        release("B02-"+name, samples/name, "SIA_RELEASE_SELFTEST_PRESENT", 1)
        assert reason in (out/("B02-"+name+".txt")).read_text("utf8")
    release("B02-restored", args.clean)

    def prewarm(label, folder, expected=0, needles=(), original_selftest=False):
        flags=["-Dll", folder/DLL, "-Managed", args.managed, "-Report", out/(label+".json")]
        run(label, "Audit-SolverPrewarm.ps1", flags+(["-SelfTest"] if original_selftest else []), expected, needles)
    prewarm("B03-original-negative-selftest", args.clean, needles=("gameRefs=0 negative=3",), original_selftest=True)
    prewarm("B03-clean", args.clean, needles=("gameRefs=0",))
    for folder, dep in (("prewarm-game","Assembly-CSharp"),("prewarm-unity","UnityEngine.CoreModule"),
                        ("prewarm-resource","Unity.ResourceManager")):
        prewarm("B03-"+folder, samples/folder, 1, (f"Forbidden dependency [{dep}]",))
    prewarm("B03-restored", args.clean, needles=("gameRefs=0",))

    def scan(label, folder, expected=0, needles=()):
        run(label, "Test-NativeReleaseScan.ps1",
            ["-Package", folder, "-Managed", args.managed, "-Report", out/(label+".json")], expected, needles)
    scan("B04-clean", args.clean, needles=("modes=local,workshop originalPending=True",))
    scan("B04-native-thread", samples/"native-thread", 1, ("SIA_NATIVE_PENDING mode=local", "SIA_NATIVE_PENDING mode=workshop", "Task.Run"))
    scan("B04-restored", args.clean, needles=("modes=local,workshop originalPending=True",))
    print("NATIVE_FIXTURE_PROOF PASS B02=0/1/0 B03=0/1/0 B04=0/1/0 realScanner=True UnityGameLaunched=False")


if __name__ == "__main__":
    main()
