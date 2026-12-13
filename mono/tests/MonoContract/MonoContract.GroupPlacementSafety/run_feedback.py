"""Build just the new test against one source tree, using the existing offline Mono host."""

import argparse
import os
from pathlib import Path
import shutil
import subprocess


def run(source, package, host, scratch):
    here = Path(__file__).resolve().parent
    mono = here.parents[2]
    if scratch.is_relative_to(mono.parent):
        raise ValueError("The scratch output must be outside the repository")
    scratch.mkdir(parents=True, exist_ok=False)
    game = Path(os.environ["PROBABLY_STOLEN_MONO_DIR"])
    exe = os.environ.get("DOTNET_EXE", "dotnet")
    # Only copy fixture sources. Both game references in the contract project are Private=false.
    for name in ("FeedbackPages.cs", "FeedbackLabels.cs", "GroupMatrix.cs"):
        shutil.copyfile(here / name, scratch / name)
    shutil.copyfile(here / "CoverageObserver.cs.fixture", scratch / "CoverageObserver.cs")
    project = here.name + ".csproj"
    csproj = (here / project).read_text("utf-8-sig")
    csproj = csproj.replace("../../ContractFixtures/", (mono/"tests/ContractFixtures").as_posix()+"/")
    csproj = csproj.replace("../../../src", source.as_posix()).replace(
        ";GROUP_FIXTURE</DefineConstants>", ";GROUP_FIXTURE;FEEDBACK_RECEIPTS</DefineConstants>")
    (scratch / project).write_text(csproj, encoding="utf-8")
    targets = "Directory.Build.targets"
    data = (mono / targets).read_text("utf-8-sig")
    (scratch / targets).write_text(data.replace("$(MSBuildThisFileDirectory)src", source.as_posix()), encoding="utf-8")
    with (scratch / "build.txt").open("wb") as log:
        subprocess.run([exe, "build", project, "-c", "Release", "-p:NuGetAudit=false",
                        "-p:UseSharedCompilation=false", "-o", "bin"], cwd=scratch,
                       stdout=log, stderr=subprocess.STDOUT, check=True)
    with (scratch / "pages.txt").open("wb") as log:
        subprocess.run([exe, host, game/"MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll",
                        game/"Probably Stolen_Data/Managed", package, scratch/"bin"/(here.name+".dll"),
                        mono/"tests/Equivalence/public-inputs", scratch/"results.json", "FeedbackPages"],
                       cwd=scratch, stdout=log, stderr=subprocess.STDOUT, check=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("source", "package", "host", "scratch"):
        parser.add_argument(name, type=lambda s: Path(s).resolve())
    run(**vars(parser.parse_args()))
