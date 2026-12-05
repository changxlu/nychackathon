#!/usr/bin/env python3
"""Compile each REAL package assembly separately with SDK Roslyn against the supplied Unity 6000.3 installation's own .dll files. Not Unity batchmode, package resolution, native rendering or a Play Mode run. No package build outputs left in source tree.
Example: python3 Tools~/compile_managed.py --engine /path/to/Managed/UnityEngine --nunit /path/to/nunit.framework.dll --runner /path/to/Library/ScriptAssemblies/UnityEngine.TestRunner.dll --out /tmp/tissue-compile
"""
import argparse,hashlib,json,os,re,shutil,subprocess,sys,tempfile
from pathlib import Path
ROOT=Path(__file__).resolve().parent.parent
h=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def run():
 ap=argparse.ArgumentParser(description=__doc__);ap.add_argument('--dotnet',default=shutil.which('dotnet'));ap.add_argument('--engine',required=True,type=Path);ap.add_argument('--nunit',required=True,type=Path);ap.add_argument('--input',choices=('legacy','new'),default='legacy');ap.add_argument('--runner',required=True,type=Path,help='UnityEngine.TestRunner.dll from project Library/ScriptAssemblies or compiled from official package source');ap.add_argument('--out',required=True,type=Path);args=ap.parse_args();engine=args.engine.resolve();out=args.out.resolve();out.mkdir(parents=True,exist_ok=True);assert ROOT not in out.parents and out!=ROOT, 'out must be outside package';assert args.dotnet and args.nunit.is_file() and (engine/'UnityEngine.CoreModule.dll').is_file(), 'need actual Unity managed modules, NUnit and dotnet SDK'; ls=subprocess.check_output([args.dotnet,'--list-sdks'],text=True).splitlines();candidates=[]
 for line in ls:
  v,path=line.split(' [',1);d=Path(path.rstrip(']'))/v;ref=d.parents[1]/'packs'/'NETStandard.Library.Ref';c=d/'Roslyn'/'bincore'/'csc.dll';packs=sorted(ref.glob('*/ref/netstandard2.1')); 
  if c.is_file() and packs:candidates.append((c,packs[-1]))
 if not candidates:raise ValueError('need SDK with netstandard2.1 targeting pack')
 csc,pack=candidates[-1]; base=sorted(pack.glob('*.dll')); # Never reference monolithic duplicate editor DLL and modular editor DLL simultaneously.
 eng=sorted(engine.glob('UnityEngine.*Module.dll'));ed=[p for p in sorted(engine.glob('UnityEditor.*Module.dll'))];managed={p.stem:p for p in eng+ed};
 names={};dirs={}
 for p in sorted(ROOT.rglob('*.asmdef')):
  if any(x.endswith('~') or x.startswith('.') for x in p.relative_to(ROOT).parts):continue
  d=json.loads(p.read_text());names[d['name']]=d;assert p.parent not in dirs,'two asmdefs in one directory: '+str(p.parent);dirs[p.parent]=d['name']
 sources={n:[] for n in names};
 for p in sorted(ROOT.rglob('*.cs')):
  if any(x.endswith('~') or x.startswith('.') for x in p.relative_to(ROOT).parts):continue
  n=next((dirs[q] for q in p.parents if q in dirs),None);assert n,p;sources[n].append(p)
 external={'UnityEngine.TestRunner':args.runner.resolve()} if args.runner else {};builds={};remaining=set(names)
 while remaining:
  can=sorted(n for n in remaining if set(names[n].get('references',[]))<=(builds.keys()|external.keys()))
  if not can:raise ValueError('unresolved/circular asmdefs: '+str(remaining))
  for n in can:
   d=names[n];rs=list(base)+[external.get(r,out/(r+'.dll')) for r in d.get('references',[])];test='TestAssemblies' in d.get('optionalUnityReferences',[]);ised=d.get('includePlatforms',[])==['Editor'];assert sources[n],n
   if not d.get('noEngineReferences'):rs+=eng+(ed if ised else [])
   if test:rs.append(args.nunit.resolve())
   define='UNITY_6000_3;UNITY_6000_3_OR_NEWER;UNITY_STANDALONE;'+('ENABLE_LEGACY_INPUT_MANAGER' if args.input=='legacy' else 'ENABLE_INPUT_SYSTEM')+(';UNITY_EDITOR' if ised else '')+(';UNITY_INCLUDE_TESTS' if test else '')
   dll=out/(n+'.dll');cmd=[str(args.dotnet),str(csc),'-nologo','-noconfig','-nostdlib+','-deterministic+','-langversion:9','-target:library','-define:'+define,'-out:'+str(dll),*['-reference:'+str(p) for p in rs],*map(str,sources[n])];subprocess.run(cmd,check=True);remaining.remove(n);builds[n]={'inputs':{p.relative_to(ROOT).as_posix():h(p) for p in sources[n]},'no_engine_references':bool(d.get('noEngineReferences',False)),'references':d.get('references',[]),'test_assembly':test,'status':'PASS'}
 usedrefs={p.name:h(p) for p in eng+ed};report={'schema_version':1,'status':'PASS','kind':'Roslyn/C# 9; NETStandard2.1; separate real asmdefs; NOT a Unity run','engine_reference_sha256':usedrefs,'nunit_reference_sha256':h(args.nunit),'runner_reference_sha256':h(args.runner) if args.runner else None,'assemblies':builds,'sdk':subprocess.check_output([args.dotnet,'--version'],text=True).strip()};(out/'compile.json').write_text(json.dumps(report,indent=2)+'\n');print('PASS:',len(builds),'separate package assemblies compiled;',sum(len(s) for s in sources.values()),'actual sources; no stubs')
if __name__=='__main__':run()
