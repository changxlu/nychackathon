#!/usr/bin/env python3
"""Offline, read-only validation of the published ZIP; never executes archived files."""
import argparse,collections,hashlib,json,pathlib,re,struct,sys,zipfile
from build_release import ROOT,MAIN,PHYS,MODEL,MODEL_SELECTION,BENCH,STOCK,H,require,verify,guid,meta
P=pathlib.Path;HERE=P(__file__).resolve().parent

def run(zpath):
 require(zpath.stat().st_size<=2*1024*1024,'overflow ZIP');d={}
 with zipfile.ZipFile(zpath)as z:
  for i in z.infolist():
   p=i.filename;require(p.startswith(ROOT)and len(p)<=180 and '\\' not in p and ':' not in p and 0<i.file_size<=2**21 and (i.external_attr>>16)==0o100644 and i.flag_bits&1==0,p)
   k=p[len(ROOT):];require(k and '..' not in P(k).parts and k==P(k).as_posix() and not k.startswith(('.','/')) and k.casefold() not in {q.casefold()for q in d},p);require(len(d)<220 and sum(map(len,d.values()))+i.file_size<=4*1024*1024,'expanded budget');d[k]=z.read(i)
 pins=json.loads((HERE/'model-pins.json').read_text());src=json.loads((HERE/'source-lock.json').read_text());mp=json.loads(d['SOURCE-MAP.json']);checks=d['SHA256SUMS'].decode().splitlines();require(checks==[H(b)+'  '+p for p,b in sorted(d.items()) if p!='SHA256SUMS'],'inventory mismatch');require((mp['stock_main'],mp['bench'],mp['model_head'],mp['model_selection'])==(MAIN,PHYS,MODEL,MODEL_SELECTION),'source IDs');require(mp['model_sha256']==pins,'model identity');
 D='Assets/Dextra/';R=D+'Runtime/';s=D+'Scenes/Practice.unity';test=D+'Tests/PlayMode/HydratedPracticeTests.cs';menu=D+'Editor/PracticeMenu.cs';
 exact={R+'Stock/'+P(a).name for a in STOCK}|{R+a for a in BENCH}|{'ProjectSettings/'+a for a in ['ProjectVersion.txt','GraphicsSettings.asset','TimeManager.asset','TagManager.asset','InputManager.asset']}|{'Notices/PositionBasedDynamics-MIT.txt'}
 require(set(mp['exact_unmodified_imports'])==exact,'source selection');
 for p,row in mp['exact_unmodified_imports'].items():require(H(d[p])==row['sha256']==src[row['commit']+':'+row['source']],'non-stock '+p)
 expected=exact|{s,test,menu,'ProjectSettings/EditorBuildSettings.asset','ProjectSettings/ProjectSettings.asset','Packages/manifest.json','Packages/packages-lock.json','OptionalVisuals/README.txt','SHA256SUMS','START-HERE.md','SOURCE-MAP.json'}|{R+p for p in ['Dextra.Practice.asmdef','PortablePractice.cs','PracticeRig.cs','RackApi.cs','DataGate.cs','ModelPins.cs']}|{D+'Editor/Dextra.Practice.Editor.asmdef',D+'Tests/PlayMode/Dextra.Practice.PlayTests.asmdef'}
 for p,thefile in [(R+f,f)for f in ('PortablePractice.cs','PracticeRig.cs','RackApi.cs','DataGate.cs')]+[(menu,'PracticeMenu.cs'),(test,'HydratedPracticeTests.cs')]:require(d[p]==(HERE/'template'/thefile).read_bytes(),'different template: '+p)
 for g,base in [('full','PracticeData/instruments/'),('optional_lods','OptionalVisuals/')]:
  for k,h in pins[g].items():
   p=base+k;expected.add(p);b=d[p];verify(b,k,h)
   if k.endswith('.glb'):
    size,kind=struct.unpack_from('<I4s',b,12);require(kind==b'JSON' and size%4==0 and 20+size+8<=len(b),p);doc=json.loads(b[20:20+size]);require(doc['asset']['version']=='2.0' and len(doc['buffers'])==1 and 'uri' not in doc['buffers'][0] and all('uri' not in x for x in doc.get('images',[])),'external GLB resource');require(all('extras' not in x for x in doc.get('scenes',[])),'unexpected scene metadata')
   elif k.endswith('tool.json'):
    spec=json.loads(b);basefile=str(P(p).parent)+'/';require(basefile+spec['visual'] in d and basefile+spec['proxies'] in d,'unresolved descriptor');require(spec['distal_axis']==[0,0,1] and spec['tip_node'],'mount')
 assets={p for p in expected if p.startswith('Assets/')};dirs={str(par)for f in assets for par in P(f).parents if str(par).startswith('Assets/')};guids={}
 for p in sorted(assets|dirs):
  m=p+'.meta';expected.add(m);require(d[m]==meta(p,p in dirs),'bad meta '+p);g=guid(p);require(g not in guids,'collision '+p);guids[g]=p
 require(set(d)==expected,str(('unexpected',set(d)-expected,'missing',expected-set(d))));require(d[s].count(b'm_Script:')==1 and guids[re.search(rb'm_Script:.*guid: (\w+)',d[s])[1].decode()]==R+'PortablePractice.cs','serialized entry');require(guids[re.search(rb'm_Script:.*guid: (\w+)',d[R+'Resources/WilliamBalanced.asset'])[1].decode()]==R+'Bench/TissueFeel.cs','preset GUID');
 for f in [s,'ProjectSettings/EditorBuildSettings.asset',R+'Resources/WilliamBalanced.asset']:
  for g in re.findall(rb'guid: ([0-9a-f]{32})',d[f]):require(g.decode() in guids,'unresolved GUID '+f)
 require(b'm_IsActive: 1' in d[s] and b'm_Enabled: 1' in d[s] and ('guid: '+guid(s)).encode() in d['ProjectSettings/EditorBuildSettings.asset'] and ('path: '+s).encode()in d['ProjectSettings/EditorBuildSettings.asset'],'scene disabled/unlinked');require(b'    - enabled: 0' not in d['ProjectSettings/EditorBuildSettings.asset'] and b'- enabled: 1' in d['ProjectSettings/EditorBuildSettings.asset'],'no scene enabled');require(b'RuntimeInitializeOnLoadMethod'not in b'\n'.join(b for p,b in d.items() if p.endswith('.cs')),'unexpected bootstrap');require(b'AddComponent<PortablePractice>'not in d[test] and b'GetBuildIndexByScenePath'in d[test]and b'Assert.Ignore'not in d[test]and s.encode() in d[menu],'test fabricates entry, skips or menu stale');require(b'LocatorExercise.At(' not in d[R+'PracticeRig.cs']+d[R+'PortablePractice.cs'] and b'Contact.Sample(i,frames[i])' in d[R+'PortablePractice.cs'] and b'RackApi.Pose(parent,left[i])' in d[R+'PracticeRig.cs'],'non-live frame route');
 require(d['ProjectSettings/ProjectVersion.txt'].splitlines()==[b'm_EditorVersion: 6000.3.30f1',b'm_EditorVersionWithRevision: 6000.3.30f1 (2fdaaa454674)'],'wrong Editor');direct=json.loads(d['Packages/manifest.json'])['dependencies'];lock=json.loads(d['Packages/packages-lock.json'])['dependencies'];require(direct['com.unity.cloud.gltfast']=='6.21.0' and direct['com.unity.test-framework']=='1.6.0','release UPM pins');q=collections.deque((n,0)for n in direct);reached=set()
 while q:
  n,depth=q.popleft()
  if n in reached:continue
  reached.add(n);r=lock[n];require(r['depth']==depth and re.fullmatch(r'\d+\.\d+\.\d+',r['version']) and (n not in direct or r['version']==direct[n]),'bad UPM lock '+n);require(r['source']=='builtin' or (r['source']=='registry'and r['url']=='https://packages.unity.com'),'non-registry dependency');q.extend((v,depth+1)for v in r['dependencies'])
 require(reached==set(lock),'unreachable packages');defs={json.loads(b)['name']:json.loads(b)for p,b in d.items()if p.endswith('.asmdef')};require(len(defs)==5,'wrong assembly count');require(all(set(a.get('references',[]))<=(set(defs)|{'glTFast','Unity.Collections','UnityEngine.TestRunner'}) for a in defs.values()),'unresolved asmdef');require(defs['Dextra.Practice.Editor']['includePlatforms']==['Editor'] and defs['Dextra.Practice.PlayTests']['optionalUnityReferences']==['TestAssemblies'],'test/editor scope');print(f'PASS {len(d)} strictly allowlisted files; {len(guids)} unique complete GUIDs; five asmdefs; {len(lock)} reachable UPM packages; four canonical GLBs / five mounted identities; four isolated optional LODs. SHA256 {H(zpath.read_bytes())}')
if __name__=='__main__':
 ar=argparse.ArgumentParser(description=__doc__);ar.add_argument('zip',type=P);a=ar.parse_args()
 try:run(a.zip)
 except Exception as e:sys.exit('FAIL: '+str(e))
