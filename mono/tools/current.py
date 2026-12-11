"""Active Mono development checks paired with a trusted published ZIP; never installs or publishes."""
from pathlib import Path
import argparse

import dev
from release_guard import DLL, LEDGER, check_version, inspect_package, read_json, require, validate_history

P = Path(__file__).resolve().parents[1]
VISUAL_FIXTURES = P / 'tests/ContractFixtures'


def approved_reference(path):
    info = read_json(P.parent / 'VERSION.json')
    package = inspect_package(path, info['publishedVersion'])
    dll = package.hashes[DLL]
    require(dll == info['publishedDllSha256'], 'SIA_PACKAGE_HASH_MISMATCH', 'reference DLL')
    records = validate_history(read_json(P.parent / LEDGER))
    sources = {row['commit'] for row in records
               if row['version'] == package.version and row['state'] == 'published'
               and row['dllSha256'] == dll and row['zipSha256'] == package.zip_sha256}
    require(len(sources) == 1, 'SIA_VERSION_READBACK_UNPROVEN', f'version={package.version}')
    check_version(records, package.version, dll, package.zip_sha256, sources.pop(), readback=True)
    stage = dev.E / 'current-published-reference' / package.zip_sha256
    stage.mkdir(parents=True, exist_ok=True)
    for name, data in package.members.items():
        (stage / name).write_bytes(data)
    print(f'CURRENT_REFERENCE PASS version={package.version} zipSha256={package.zip_sha256}', flush=True)
    return stage


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--approved-zip', type=Path, required=True,
                        help='exact published ZIP from VERSION.json and the append-only ledger')
    args = parser.parse_args()
    dev.check()
    reference = approved_reference(args.approved_zip)
    dev.build()
    dev.run('prewarm-il', ['powershell.exe', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File',
        str(P / 'tools/Audit-SolverPrewarm.ps1'), '-Dll', str(dev.PACKAGE / DLL),
        '-Managed', str(dev.MANAGED), '-Report', str(dev.E / 'solver-prewarm-il.json'), '-SelfTest'])
    for name in ('SettingsVisualSafety', 'FixedRulesVisualSafety', 'RuleRemoveSafety', 'RuleImeSafety',
                 'ItemNamesSafety', 'SupplyBoxesSafety'):
        n = 'MonoContract.' + name
        dev.build_project(P / 'tests/MonoContract' / n / (n + '.csproj'), 'build-' + name)
        run = [dev.DOTNET, str(P / 'artifacts' / n / 'bin/Release/net6.0' / (n + '.dll')),
               str(dev.E / ('ui-draws' if name == 'SettingsVisualSafety' else name))]
        if name in ('SettingsVisualSafety', 'FixedRulesVisualSafety'):
            run.append(str(VISUAL_FIXTURES / 'SettingsFontMetrics.json'))
        dev.run(name, run)
    dev.build_project(P / 'tools/MonoEmbedHost/MonoEmbedHost.csproj', 'build-host')
    for suite, label, entry in (('PostInsertRangesSafety', 'ranges', 'PostInsertRangesChecks'),
                               ('ArrangementSlotRetrySafety', 'slot-retry', 'ArrangementSlotRetryChecks'),
                               ('UndoSafety', 'undo', 'UndoSafetyChecks'),
                               ('CounterTransferSafety', 'counter-transfer', 'CounterTransferChecks')):
        n = 'MonoContract.' + suite
        dev.build_project(P / 'tests/MonoContract' / n / (n + '.csproj'), 'build-' + label)
        dev.run(label, [dev.DOTNET, str(P / 'artifacts/MonoEmbedHost/bin/Release/net6.0/MonoEmbedHost.dll'),
            str(dev.GAME / 'MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll'), str(dev.MANAGED), str(dev.PACKAGE),
            str(P / 'artifacts' / n / 'bin/Release/netstandard2.1' / (n + '.dll')),
            str(P / 'tests/Equivalence/public-inputs'), str(dev.E / f'{label}-actual.json'), entry])
    dev.vm_test('goldens', approved_reference=reference)
    dev.vm_test('replay', approved_reference=reference)
    print('CURRENT_CHECK PASS reference=approved-workshop json=8205 layouts=208 noInstall=True exit=0', flush=True)


if __name__ == '__main__':
    main()
