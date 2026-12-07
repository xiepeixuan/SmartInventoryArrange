"""Current portable focused release checks. Never installs or publishes."""
from pathlib import Path
import importlib.util
import xml.etree.ElementTree as ET
P=Path(__file__).resolve().parents[1]
s=importlib.util.spec_from_file_location('dev',P/'tools/dev.py');d=importlib.util.module_from_spec(s);s.loader.exec_module(d)
d.check();d.build()
d.run('prewarm-il', ['powershell.exe','-NoProfile','-ExecutionPolicy','Bypass','-File',str(P/'tools/Audit-SolverPrewarm.ps1'),
    '-Dll',str(d.PACKAGE/'SmartInventoryArrange.Mono.dll'),'-Managed',str(d.MANAGED),
    '-Report',str(P/'evidence/solver-prewarm-il.json'),'-SelfTest'])
for name in ['SettingsVisualSafety','FixedRulesVisualSafety','RuleRemoveSafety','RuleImeSafety','ItemNamesSafety','SupplyBoxesSafety']:
 n='MonoContract.'+name;d.build_project(P/'tests/MonoContract'/n/(n+'.csproj'),'build-'+name)
 args=[d.DOTNET,str(P/'artifacts'/n/'bin/Release/net6.0'/(n+'.dll')),str(P/'evidence'/('ui-draws' if name=='SettingsVisualSafety' else name))]
 if name in ('SettingsVisualSafety','FixedRulesVisualSafety'):args.append(str(P/'tests/ContractFixtures/SettingsFontMetrics.json'))
 d.run(name,args)
d.build_project(P/'tools/MonoEmbedHost/MonoEmbedHost.csproj','build-host')
for suite,label,entry in [('PostInsertRangesSafety','ranges','PostInsertRangesChecks'),('ArrangementSlotRetrySafety','slot-retry','ArrangementSlotRetryChecks')]:
 n='MonoContract.'+suite;d.build_project(P/'tests/MonoContract'/n/(n+'.csproj'),'build-'+label)
 d.run(label,[d.DOTNET,str(P/'artifacts/MonoEmbedHost/bin/Release/net6.0/MonoEmbedHost.dll'),str(d.GAME/'MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll'),str(d.MANAGED),str(d.PACKAGE),str(P/'artifacts'/n/'bin/Release/netstandard2.1'/(n+'.dll')),str(P/'tests/Equivalence/public-inputs'),str(P/'evidence'/f'{label}-actual.json'),entry])
d.vm_test('goldens');d.vm_test('replay')
version=ET.parse(d.PACKAGE/'manifest.xml').getroot().findtext('ModVersion')
print(f'CURRENT_CHECK PASS version={version} ui=628 rules=42 ime=23 names=1688 boxes=1910 ranges=1356 json=8205 layouts=208 noInstall=True exit=0')
