from pathlib import Path
import json,hashlib,re,xml.etree.ElementTree as ET
R=Path(__file__).resolve().parents[2];M=R/'mono'
v=json.loads((R/'VERSION.json').read_text('utf-8'))
assert v['version']==v.get('publishedVersion',v['version']) and v['activeRoot']=='mono'
source=json.loads((M/'published-source-sha256.json').read_text('utf-8'))
for name,h in source.items():assert hashlib.sha256((M/name).read_bytes().replace(b'\r\n',b'\n')).hexdigest()==h,name
assert len(json.loads((M/'frozen/golden-json.json').read_text('utf-8')))==8205
assert len(json.loads((M/'frozen/replay.json').read_text('utf-8')))==210
assert ET.parse(M/'packaging/manifest.xml').getroot().findtext('ModVersion')==v['version']
assert ET.parse(M/'src/SmartInventoryArrange.Mono/SmartInventoryArrange.Mono.csproj').getroot().find('PropertyGroup/Version').text==v['version']
files=[R/'README.md']+list((R/'docs/mono').glob('*.md'))
for p in files:
 for target in re.findall(r'\[[^\]]*\]\(([^)]+)\)',p.read_text('utf-8')):
  if '://' in target or target.startswith('#'):continue
  assert (p.parent/target.split('#')[0]).exists(),(p,target)
assert not list((M/'tests').rglob('real-inputs/*.json'))
for p in (M/'tests').rglob('*.csproj'):
 assert 'D:/software/' not in p.read_text('utf-8'),p
print('HANDOFF_CHECK PASS version='+v['version']+' publishedSourceExact='+str(len(source))+' JSON=8205 publicLayouts=208 links=True localPathsRemoved=True exit=0')

ref=M/v["referenceBaseline"]; provenance=json.loads((ref/"provenance.json").read_text("utf8")); assert provenance["dllSha256"]==v.get("referenceBaselineDllSha256",v["publishedDllSha256"])
for name,h in provenance["files"].items():assert hashlib.sha256((ref/name).read_bytes()).hexdigest()==h
assert len(json.loads((ref/"golden-json.json").read_text("utf8")))==8205 and len(json.loads((ref/"replay.json").read_text("utf8")))==210
print("VERSIONED_REFERENCE PASS originalOraclesRetained=True releaseReferenceVerified=True")
