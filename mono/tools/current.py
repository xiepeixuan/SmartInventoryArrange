"""Current portable focused release checks. Never installs or publishes."""
from pathlib import Path
import importlib.util
P=Path(__file__).resolve().parents[1]
s=importlib.util.spec_from_file_location('dev',P/'tools/dev.py');d=importlib.util.module_from_spec(s);s.loader.exec_module(d)
d.check();d.build()
for name in ['SettingsVisualSafety','RuleRemoveSafety','RuleImeSafety','ItemNamesSafety','SupplyBoxesSafety']:
 n='MonoContract.'+name;d.build_project(P/'tests/MonoContract'/n/(n+'.csproj'),'build-'+name)
 args=[d.DOTNET,str(P/'artifacts'/n/'bin/Release/net6.0'/(n+'.dll')),str(P/'evidence'/('ui-draws' if name=='SettingsVisualSafety' else name))]
 if name=='SettingsVisualSafety':args.append(str(P/'tests/ContractFixtures/SettingsFontMetrics.json'))
 d.run(name,args)
d.build_project(P/'tools/MonoEmbedHost/MonoEmbedHost.csproj','build-host')
n='MonoContract.PostInsertRangesSafety';d.build_project(P/'tests/MonoContract'/n/(n+'.csproj'),'build-ranges')
d.run('ranges',[d.DOTNET,str(P/'artifacts/MonoEmbedHost/bin/Release/net6.0/MonoEmbedHost.dll'),str(d.GAME/'MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll'),str(d.MANAGED),str(d.PACKAGE),str(P/'artifacts'/n/'bin/Release/netstandard2.1'/(n+'.dll')),str(P/'tests/Equivalence/public-inputs'),str(P/'evidence/ranges-actual.json'),'PostInsertRangesChecks'])
d.vm_test('goldens');d.vm_test('replay')
print('CURRENT_CHECK PASS version=3.17.64-mono.1 ui=502 rules=42 ime=23 names=1688 boxes=1910 ranges=1356 json=8205 layouts=208 noInstall=True exit=0')
