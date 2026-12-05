#!/usr/bin/env python3
"""Reproduce the Hub project. Maintainer only: stdlib Python 3.8+, Git, repository clone.
Never copies a repository tree, runs input code, or follows data paths from a model descriptor.
"""
import argparse, collections, hashlib, io, json, os, pathlib, re, subprocess, sys, tempfile, zipfile
P=pathlib.Path; HERE=P(__file__).resolve().parent; ROOT='DextraPractice/'; URL='https://github.com/changxlu/nychackathon.git'
MAIN='938376e5f09964e55c729de5fef5f02a759c207d'; PHYS='613e2848e49869b3b0a366beca01a5d6dd74fdc4'; MODEL='45492e3028fa0ebf521ce94ba20833dd250c7af7'; MODEL_SELECTION='759708f4aec2a2b7e97b97acbeb28f33fddf5df2'
S='Assets/Dextra/'; R=S+'Runtime/'; B='assets/simulation/tissue-cutting/'; LIMIT=2*1024*1024
STOCK=('Core/Ids.cs','Core/TelemetryLines.cs','Runtime/Playback/SessionRecording.cs','Runtime/ITelemetryTool.cs','Runtime/Instruments/ToolSpec.cs','Runtime/Instruments/ToolModel.cs','Runtime/Instruments/ToolModelHull.cs','Runtime/Instruments/ToolModelProxySet.cs','Runtime/Instruments/ToolModelProxies.cs')
BENCH=('Core/DistanceProjection.cs','Core/TissueFixtures.cs','Core/TissueSettings.cs','Core/TissueSurface.cs','Core/TissueTopology.cs','Core/Nych.Tissue.Core.asmdef','Kernel/WorkingInteraction.cs','Kernel/Lands.cs','Kernel/LocatorExercise.cs','Kernel/Nych.Tissue.Working.asmdef','Bench/BenchInput.cs','Bench/BenchView.cs','Bench/TissueFeel.cs','Resources/TissueBenchSurface.shader','Resources/WilliamBalanced.asset')
H=lambda b:hashlib.sha256(b).hexdigest()
def j(x):return (json.dumps(x,indent=2,sort_keys=True)+'\n').encode()
def require(ok,msg):
 if not ok:raise ValueError(msg)
def git(repo,*args):return subprocess.check_output(['git','-C',str(repo),*args],stderr=subprocess.PIPE)
def guid(f):return 'a892f06e39db5b809bf5fd7ba037121e' if f.endswith('/Bench/TissueFeel.cs') else H(('nych.scratch.practice.v1/'+f).encode())[:32]
def meta(f,d):
 ext=P(f).suffix;kind='DefaultImporter' if d else {'.cs':'MonoImporter','.shader':'ShaderImporter','.asset':'NativeFormatImporter','.asmdef':'AssemblyDefinitionImporter'}.get(ext,'DefaultImporter');s='fileFormatVersion: 2\nguid: '+guid(f)+'\n'+('folderAsset: yes\n' if d else '')+kind+':\n  externalObjects: {}\n';s+= {'MonoImporter':'  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n','NativeFormatImporter':'  mainObjectFileID: 11400000\n','ShaderImporter':'  defaultTextures: []\n  nonModifiableTextures: []\n'}.get(kind,'');return (s+'  userData: \n  assetBundleName: \n  assetBundleVariant: \n').encode()
def checked_file(root,key,h):
 root=root.resolve(strict=True);path=root/key
 require(not any(x.is_symlink() for x in [path,*path.parents] if root==x or root in x.parents),'symlink in input: '+key);require(path.is_file() and path.stat().st_size<=LIMIT,'missing/oversized '+key);b=path.read_bytes();verify(b,key,h);return b
def verify(b,key,h):
 require(H(b)==h,'Digest mismatch; no fallback: '+key)
 if key.endswith('.glb'): require(b[:8]==b'glTF\x02\0\0\0' and int.from_bytes(b[8:12],'little')==len(b),'Invalid GLB: '+key)
def make(repo,seed,model_root,lod_root,fetch):
 files={}; provenance={};source_manifest=json.loads((HERE/'source-lock.json').read_text()); pins=json.loads((HERE/'model-pins.json').read_text());require(len(pins['full'])==16 and len(pins['optional_lods'])==4,'bad data allowlist');
 if fetch:
  for sha in (MAIN,PHYS):
   if subprocess.run(['git','-C',str(repo),'cat-file','-e',sha+'^{commit}'],capture_output=True).returncode:git(repo,'fetch','--depth=1','--filter=blob:none',URL,sha)
 def put(name,b):
  require(name not in files and len(b)<=LIMIT and not name.startswith('/') and '..' not in P(name).parts,'unsafe output '+name);files[name]=b
 def source(ref,src):
  b=git(repo,'show',ref+':'+src);require(source_manifest[ref+':'+src]==H(b),'Source hash drift: '+src);return b
 def pull(out,ref,src):
  b=source(ref,src);put(out,b);provenance[out]={'source':src,'commit':ref,'sha256':H(b)}
 for src in STOCK:pull(R+'Stock/'+P(src).name,MAIN,'unity/Assets/Scripts/'+src)
 for src in BENCH:pull(R+src,PHYS,B+'Runtime/'+src)
 pull('Notices/PositionBasedDynamics-MIT.txt',PHYS,B+'Documentation~/Core-XPBD-LICENSE.txt')
 for f in ('ProjectVersion.txt','GraphicsSettings.asset','InputManager.asset','TimeManager.asset','TagManager.asset'):
  pull('ProjectSettings/'+f,MAIN,'unity/ProjectSettings/'+f)
 # New scratch PlayerSettings asset (no scored project's identity or per-platform signing configuration).
 put('ProjectSettings/ProjectSettings.asset',b'%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!129 &1\nPlayerSettings:\n  m_ObjectHideFlags: 0\n  serializedVersion: 28\n  productGUID: efda624da1ce4a80bf16e983ba08071d\n  companyName: Dextra Practice\n  productName: Dextra Synthetic Practice\n  activeInputHandler: 0\n  runInBackground: 1\n')
 for f,d in [('DataGate.cs',R),('RackApi.cs',R),('PracticeRig.cs',R),('PortablePractice.cs',R),('PracticeMenu.cs',S+'Editor/'),('HydratedPracticeTests.cs',S+'Tests/PlayMode/')]:put(d+f,(HERE/'template'/f).read_bytes())
 pins_cs='using System.Collections.Generic;\nnamespace Nych.Tissue.Unity {internal static class ModelPins {internal static readonly Dictionary<string,string> Files = new Dictionary<string,string> {\n'+''.join('    {"'+k+'","'+v+'"},\n' for k,v in sorted(pins['full'].items()))+'};}}\n';put(R+'ModelPins.cs',pins_cs.encode());put(R+'Dextra.Practice.asmdef',j({'name':'Dextra.Practice','references':['Nych.Tissue.Core','Nych.Tissue.Working','glTFast','Unity.Collections']}));put(S+'Editor/Dextra.Practice.Editor.asmdef',j({'name':'Dextra.Practice.Editor','includePlatforms':['Editor'],'references':[]}));put(S+'Tests/PlayMode/Dextra.Practice.PlayTests.asmdef',j({'name':'Dextra.Practice.PlayTests','references':['Dextra.Practice','Nych.Tissue.Core','UnityEngine.TestRunner'],'optionalUnityReferences':['TestAssemblies'],'defineConstraints':['UNITY_INCLUDE_TESTS'],'autoReferenced':False}));
 scene=S+'Scenes/Practice.unity';put(scene,(HERE/'template/Practice.unity').read_bytes().replace(b'SCRIPT_GUID',guid(R+'PortablePractice.cs').encode()));put('ProjectSettings/EditorBuildSettings.asset',('%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!1045 &1\nEditorBuildSettings:\n  m_ObjectHideFlags: 0\n  serializedVersion: 2\n  m_Scenes:\n  - enabled: 1\n    path: '+scene+'\n    guid: '+guid(scene)+'\n  m_configObjects: {}\n  m_UseUCBPForAssetBundles: 0\n').encode())
 # Reuse the reachable resolved versions from main, recomputing depth for this smaller direct manifest.
 lock=json.loads(source(MAIN,'unity/Packages/packages-lock.json'))['dependencies'];direct={'com.unity.cloud.gltfast':'6.21.0','com.unity.test-framework':'1.6.0',**{'com.unity.modules.'+k:'1.0.0' for k in ('physics','imgui','animation','imageconversion','jsonserialize')}};q=collections.deque((x,0) for x in sorted(direct));subset={}
 while q:
  n,depth=q.popleft()
  if n in subset:continue
  row=dict(lock[n]);row['depth']=depth;subset[n]=row;q.extend((child,depth+1)for child in row['dependencies'])
 put('Packages/manifest.json',j({'dependencies':direct}));put('Packages/packages-lock.json',j({'dependencies':subset}));
 z=None
 if seed:require(seed.stat().st_size<=3*1024*1024,'Seed too large');z=zipfile.ZipFile(seed);require(len(z.namelist())<=300 and len(z.namelist())==len(set(z.namelist())),'Bad seed')
 try:
  for group,root,base in [('full',model_root,'PracticeData/instruments/'),('optional_lods',lod_root,'OptionalVisuals/')]:
   for key,sha in sorted(pins[group].items()):
    require(not key.startswith('/') and '..' not in P(key).parts and re.fullmatch(r'[a-z0-9_./-]+',key) and re.fullmatch('[0-9a-f]{64}',sha),'bad asset lock');dest=base+key
    if z:entry=z.getinfo(ROOT+dest);require(entry.file_size<=LIMIT,'Unsafe seed entry');b=z.read(entry);verify(b,key,sha)
    else:require(root is not None,'Supply both input folders or --seed');b=checked_file(root,key,sha)
    put(dest,b)
 finally:
  if z:z.close()
 # All Assets entries (including folders) have unique deterministic GUIDs; asset/preset/scene links stay stable.
 assets=[f for f in files if f.startswith('Assets/')];dirs={str(p) for f in assets for p in P(f).parents if str(p).startswith('Assets/')};
 for f in sorted(set(assets)|dirs):put(f+'.meta',meta(f,f in dirs))
 put('START-HERE.md',(HERE/'START-HERE.md').read_bytes());put('OptionalVisuals/README.txt',b'Four optional render LODs for separate artist review. Not scanned, mounted, or authorized for contact. Do not replace the active instrument files. V in the bench inspects the full hook/clip.\n');put('SOURCE-MAP.json',j({'stock_main':MAIN,'bench':PHYS,'model_head':MODEL,'model_selection':MODEL_SELECTION,'kind':'independent synthetic project; no scored host, no stock loader bootstrap','exact_unmodified_imports':provenance,'model_sha256':pins,'upm_lock_input_sha256':source_manifest[MAIN+':unity/Packages/packages-lock.json']}));put('SHA256SUMS',(''.join(H(b)+'  '+f+'\n' for f,b in sorted(files.items()))).encode());return files
def main():
 a=argparse.ArgumentParser(description=__doc__);a.add_argument('--repo',type=P,required=True);a.add_argument('--seed',type=P);a.add_argument('--instruments',type=P);a.add_argument('--optional-lods',type=P);a.add_argument('--out',type=P,required=True);a.add_argument('--fetch',action='store_true',help='fetch only missing pinned commits from the known public repo');v=a.parse_args();require(v.seed is None or (v.instruments is None and v.optional_lods is None),'Choose seed or loose models');out=v.out.resolve();require(out.suffix=='.zip' and not out.exists(),'Use a new .zip output');require(not(v.seed and v.seed.resolve()==out),'not the seed');files=make(v.repo,v.seed,v.instruments,v.optional_lods,v.fetch);require(sum(map(len,files.values()))<=4*1024*1024,'Release larger than reviewed size budget');buf=io.BytesIO()
 with zipfile.ZipFile(buf,'w',compression=zipfile.ZIP_DEFLATED,compresslevel=9) as z:
  for name,b in sorted(files.items()):
   zi=zipfile.ZipInfo(ROOT+name,(2026,1,1,0,0,0));zi.create_system=3;zi.external_attr=0o100644<<16;z.writestr(zi,b,compress_type=zipfile.ZIP_DEFLATED,compresslevel=9)
 data=buf.getvalue();require(len(data)<=2*1024*1024,'ZIP budget exceeded');out.parent.mkdir(parents=True,exist_ok=True)
 with out.open('xb') as f:f.write(data)
 print(H(data),out,len(data),'bytes;',len(files),'entries')
if __name__=='__main__':
 try:main()
 except Exception as e:sys.exit('FAIL: '+str(e))
