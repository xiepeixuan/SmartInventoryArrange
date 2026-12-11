"""Current Mono development only. Never installs, publishes or changes player data."""
from pathlib import Path
import argparse, hashlib, json, os, shutil, subprocess, time

P = Path(__file__).resolve().parents[1]
H = P
CFG = json.loads((P / 'local.settings.json').read_text('utf-8-sig')) if (P / 'local.settings.json').exists() else {}
E = P / 'evidence'
E.mkdir(exist_ok=True)
DOTNET = os.environ.get('DOTNET_EXE') or CFG.get('dotnetExe', 'dotnet')
GAME = Path(os.environ.get('PROBABLY_STOLEN_MONO_DIR') or CFG.get('gameDir', ''))
MANAGED = GAME / 'Probably Stolen_Data/Managed'
PROJECT = P / 'src/SmartInventoryArrange.Mono/SmartInventoryArrange.Mono.csproj'
PACKAGE = P / 'package/SmartInventoryArrange.Mono'
RECORDS = []

def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest().upper()

def run(label, args, timeout=600):
    env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_NOLOGO='1')
    start = time.monotonic()
    proc = subprocess.run(args, cwd=P, env=env, capture_output=True, text=True,
                          encoding='utf-8', errors='replace', timeout=timeout)
    (E / (label + '.log')).write_text(proc.stdout + proc.stderr, 'utf-8')
    record = dict(label=label, command=[str(x) for x in args], cwd=str(P),
                  stdout=proc.stdout, stderr=proc.stderr, exitStatus=proc.returncode,
                  seconds=time.monotonic() - start)
    RECORDS.append(record)
    (E / (label + '.json')).write_text(json.dumps(record, ensure_ascii=False, indent=2), 'utf-8')
    print(label, 'exit=' + str(proc.returncode), (proc.stdout + proc.stderr)[-900:].strip(), flush=True)
    if proc.returncode:
        raise RuntimeError('See ' + str(E / (label + '.log')))
    return record

def check():
    if not (os.environ.get('PROBABLY_STOLEN_MONO_DIR') or CFG.get('gameDir')):
        raise RuntimeError('Set PROBABLY_STOLEN_MONO_DIR; see docs/mono/BUILD_TEST.md')
    if not Path(DOTNET).is_file() and not shutil.which(DOTNET):
        raise RuntimeError('Set DOTNET_EXE to an SDK satisfying mono/global.json')
    expected = json.loads((P / 'game-fingerprints.json').read_text('utf-8'))
    for name, value in expected.items():
        if sha(MANAGED / name) != value:
            raise RuntimeError('Game assembly changed; inspect its API before rebuilding: ' + name)
    runtime = GAME / 'MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll'
    if not runtime.is_file():
        raise RuntimeError('Game-provided Mono VM missing: ' + str(runtime))
    print(f'ENVIRONMENT PASS gameAssemblies={len(expected)}/{len(expected)} nativeMonoPresent=True noInstall=True exit=0', flush=True)

def build_project(project, label):
    # Source-linked net6.0 fixtures compile the production C# sources with the pinned modern compiler.
    compiler = ['-p:LangVersion=latest'] if project.is_relative_to(P / 'tests') else []
    return run(label, [DOTNET, 'build', str(project), '-c', 'Release', '--nologo', '-warnaserror',
                       '-p:MonoGameDir=' + str(GAME), '-p:PROBABLY_STOLEN_MONO_DIR=' + str(GAME), *compiler])

def build():
    build_project(PROJECT, 'build-main')
    out = P / 'artifacts/SmartInventoryArrange.Mono/bin/Release/netstandard2.1'
    dlls = list(out.glob('*.dll'))
    assert [f.name for f in dlls] == ['SmartInventoryArrange.Mono.dll']
    PACKAGE.mkdir(parents=True, exist_ok=True)
    shutil.copy2(out / 'SmartInventoryArrange.Mono.dll', PACKAGE / 'SmartInventoryArrange.Mono.dll')
    # Copy versioned candidate metadata; never write the installed or Workshop package.
    for name in ['manifest.xml', 'LICENSE', 'README.txt']:
        shutil.copy2(P / 'packaging' / name, PACKAGE / name)
    assert len(list(PACKAGE.rglob('*.dll'))) == 1
    print('BUILD PASS dlls=1 dependencyDlls=0 installed=False sha256=' + sha(PACKAGE / 'SmartInventoryArrange.Mono.dll'), flush=True)

def suites(group):
    for project in sorted((P / 'tests' / group).glob('*/*.csproj')):
        name = project.stem
        build_project(project, 'build-' + name)
        if name in ('MonoContract.DisabledSortMenu','MonoContract.UndoSafety','MonoContract.FirearmOrientationSafety','MonoContract.SmartInsertSafety','MonoContract.SmartInsertCancellation','MonoContract.SmartInsertFeedback','MonoContract.PostInsertArrangeSafety','MonoContract.FixedPlacementSafety','MonoContract.ArrangementSlotRetrySafety','MonoContract.CounterTransferSafety'):
            # Game-shipped Harmony targets Mono's emitter, not the .NET 6 VM.
            build_project(P / 'tools/MonoEmbedHost/MonoEmbedHost.csproj', 'build-embed-host')
            host = P / 'artifacts/MonoEmbedHost/bin/Release/net6.0/MonoEmbedHost.dll'
            asm = P / 'artifacts' / name / 'bin/Release/netstandard2.1' / (name + '.dll')
            run('run-' + name, [DOTNET, str(host), str(GAME / 'MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll'),
                str(MANAGED), str(PACKAGE), str(asm), str(P / 'tests/Equivalence/public-inputs'),
                str(E / (name+'-actual.json')), 'CounterTransferChecks' if name.endswith('CounterTransferSafety') else 'ArrangementSlotRetryChecks' if name.endswith('ArrangementSlotRetrySafety') else 'FixedPlacementChecks' if name.endswith('FixedPlacementSafety') else 'PostInsertArrangeChecks' if name.endswith('PostInsertArrangeSafety') else 'InsertFeedbackChecks' if name.endswith('SmartInsertFeedback') else 'InsertCancellationProbe' if name.endswith('SmartInsertCancellation') else 'SmartInsertChecks' if name.endswith('SmartInsertSafety') else 'FirearmOrientationChecks' if name.endswith('FirearmOrientationSafety') else 'UndoSafetyChecks' if name.endswith('UndoSafety') else 'DisabledSortMenuChecks'])
            continue
        exe = P / 'artifacts' / name / 'bin/Release/net6.0' / (name + '.dll')
        output = E / name
        output.mkdir(exist_ok=True)
        extra = PACKAGE / 'SmartInventoryArrange.Mono.dll' if name.endswith('UiText') else output
        run('run-' + name, [DOTNET, str(exe), str(extra)])
    print(group + ' PASS', flush=True)

def vm_test(kind, approved_reference=None):
    build_project(P / 'tools/MonoEmbedHost/MonoEmbedHost.csproj', 'build-embed-host')
    if kind == 'goldens':
        project = P / 'tests/JsonGolden/Candidate/JsonGolden.Candidate.csproj'
        asm = P / 'artifacts/JsonGolden.Candidate/bin/Release/netstandard2.1/JsonGolden.Candidate.dll'
        entry, expected = 'JsonGolden', (H / json.loads((P.parent / 'VERSION.json').read_text('utf-8'))['referenceBaseline']) / 'golden-json.json'
    else:
        project = P / 'tests/Equivalence/MonoRuntime/Equivalence.MonoRuntime.csproj'
        asm = P / 'artifacts/Equivalence.MonoRuntime/bin/Release/netstandard2.1/Equivalence.MonoRuntime.dll'
        entry, expected = 'MonoRuntimeTests', (H / json.loads((P.parent / 'VERSION.json').read_text('utf-8'))['referenceBaseline']) / 'replay.json'
    build_project(project, 'build-' + kind)
    host = P / 'artifacts/MonoEmbedHost/bin/Release/net6.0/MonoEmbedHost.dll'
    output = E / (kind + '-actual.json')
    run('run-' + kind, [DOTNET, str(host), str(GAME / 'MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll'),
                       str(MANAGED), str(PACKAGE), str(asm), str(P / 'tests/Equivalence/public-inputs'),
                       str(output), entry])
    if approved_reference is not None:
        expected = E / ('published-' + kind + '-actual.json')
        run('run-published-' + kind, [DOTNET, str(host), str(GAME / 'MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll'),
            str(MANAGED), str(approved_reference), str(asm), str(P / 'tests/Equivalence/public-inputs'), str(expected), entry])
    actual, reference = json.loads(output.read_text('utf-8')), json.loads(expected.read_text('utf-8'))
    if actual != reference:
        raise RuntimeError(kind + ' output differs from the selected reference; diagnose, do not overwrite the oracle')
    if kind == 'goldens':
        assert len(actual) == 8205
        print('JSON_GOLDENS PASS rows=8205/8205 actualMono=True UnityGameLaunched=False exit=0', flush=True)
    else:
        assert len(actual) - 2 == 208
        scan = json.loads(output.with_suffix('.scanner.json').read_text('utf-8'))
        assert not scan['refused'] and not scan['hardFlags'] and scan['capabilities'] == [] and scan['declaredCapabilities'] == [] and scan['findings'] == []
        print('REPLAY PASS layouts=208/208 nativeManifest=True nativeScanner=True UnityGameLaunched=False exit=0', flush=True)

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=['check', 'build', 'core', 'contracts', 'goldens', 'replay', 'menu-native', 'all'])
    action = parser.parse_args().action
    check()
    if action == 'check':
        return
    build()
    if action in ('core', 'all'):
        suites('MonoCore')
    if action in ('contracts', 'all'):
        suites('MonoContract')
    if action in ('goldens', 'all'):
        vm_test('goldens')
    if action in ('replay', 'all'):
        vm_test('replay')
    if action in ('menu-native', 'all'):
        build_project(P / 'tools/MonoEmbedHost/MonoEmbedHost.csproj', 'build-embed-host')
        build_project(P / 'tests/MenuNative/MenuNative.csproj', 'build-menu-native')
        run('run-menu-native', [DOTNET, str(P / 'artifacts/MonoEmbedHost/bin/Release/net6.0/MonoEmbedHost.dll'),
            str(GAME / 'MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll'), str(MANAGED), str(PACKAGE),
            str(P / 'artifacts/MenuNative/bin/Release/netstandard2.1/MenuNative.dll'),
            str(P / 'tests/Equivalence/public-inputs'), str(E / 'menu-native-actual.json'), 'NativeMenuPatchChecks'])
    if action == 'all':
        build_project(P / 'tests/FirearmNative/FirearmNative.csproj', 'build-firearm-native')
        run('run-firearm-native', [DOTNET, str(P / 'artifacts/MonoEmbedHost/bin/Release/net6.0/MonoEmbedHost.dll'),
            str(GAME / 'MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll'), str(MANAGED), str(PACKAGE),
            str(P / 'artifacts/FirearmNative/bin/Release/netstandard2.1/FirearmNative.dll'),
            str(P / 'tests/Equivalence/public-inputs'), str(E / 'firearm-native-actual.json'), 'NativeFirearmChecks'])
    (E / ('summary-' + action + '.json')).write_text(json.dumps(RECORDS, ensure_ascii=False, indent=2), 'utf-8')
    print('HANDOFF_DEV PASS action=' + action + ' gameInstalled=False workshopPublished=False exit=0', flush=True)

if __name__ == '__main__':
    main()
