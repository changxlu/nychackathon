#!/usr/bin/env python3
"""Developer preflight: compile the five actual project asmdefs against LEGITIMATE local Unity + glTFast references. Not a native import. No DLL copied into shipping files."""
import argparse,pathlib,shutil,json,subprocess,sys,tempfile
P=pathlib.Path;a=argparse.ArgumentParser(description=__doc__);a.add_argument('project',type=P);a.add_argument('--managed',type=P,required=True,help='Directory holding exact Unity {Editor,Engine}.*Module.dll files');a.add_argument('--registry',type=P,required=True,help='Directory holding real glTFast.dll and Unity.Collections.dll, e.g. resolved project Library/ScriptAssemblies');a.add_argument('--runner',type=P,required=True);a.add_argument('--nunit',type=P,required=True);a.add_argument('--dotnet',type=P,required=True);v=a.parse_args();sdk=sorted((v.dotnet.resolve().parent/'sdk').glob('*/Roslyn/bincore/csc.dll'))[-1];std=sorted((v.dotnet.resolve().parent/'packs/NETStandard.Library.Ref').glob('*/ref/netstandard2.1'))[-1];allbase=list(std.glob('*.dll'));dll=lambda p,n:p/(n+'.dll');project=v.project.resolve();defs={};sources={}
for adef in (project/'Assets').rglob('*.asmdef'):
 obj=json.loads(adef.read_text());defs[adef.parent]=obj;sources[obj['name']]=[]
for src in (project/'Assets').rglob('*.cs'):
 d=next((defs[p]for p in src.parents if p in defs),None);assert d,src;sources[d['name']].append(src)
with tempfile.TemporaryDirectory(prefix='Dextra compiled ')as t:
 t=P(t);known={'glTFast':dll(v.registry,'glTFast'),'Unity.Collections':dll(v.registry,'Unity.Collections'),'UnityEngine.TestRunner':v.runner};todo=list(defs.values());
 while todo:
  ready=[x for x in todo if all(n in known for n in x.get('references',[]))];assert ready,'cycle'
  for spec in ready:
   n=spec['name'];ed=spec.get('includePlatforms',[])==['Editor'];test='TestAssemblies'in spec.get('optionalUnityReferences',[]);src=sorted(sources[n]);assert src,n;refs=allbase+[known[x] for x in spec.get('references',[])];refs+=[] if spec.get('noEngineReferences') else list(v.managed.glob('UnityEngine.*Module.dll'));refs+=list(v.managed.glob('UnityEditor.*Module.dll')) if ed else [];refs+=[v.nunit]if test else [];define='UNITY_6000_3;UNITY_6000_3_OR_NEWER;UNITY_STANDALONE;UNITY_EDITOR;ENABLE_LEGACY_INPUT_MANAGER'+(';UNITY_INCLUDE_TESTS'if test else '');assert all(p.is_file()for p in refs),n;subprocess.run([str(v.dotnet),str(sdk),'-nologo','-noconfig','-nostdlib+','-deterministic+','-langversion:9','-target:library','-define:'+define,'-out:'+str(dll(t,n)),*['-reference:'+str(p)for p in refs],*map(str,src)],check=True);known[n]=dll(t,n);todo.remove(spec);print('PASS',n,len(src),'actual .cs sources',flush=True)
