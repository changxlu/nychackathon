#!/usr/bin/env python3
"""Offline C# API check of the actual staged source, not Unity import or Play Mode.
Use Unity's matching Managed directory and the ScriptAssemblies folder from an imported
project with the same lockfile (or equivalent DLLs compiled from those exact packages).
Product binaries are created IN THE OUTPUT DIRECTORY ONLY. No substitutes or stubs.
"""
import argparse, hashlib, json, os, re, subprocess, sys, tempfile
from pathlib import Path

MODULES = ['glTFast','Unity.Burst','Unity.Mathematics','Unity.Collections','UnityEngine.UI','Unity.InternalAPIEngineBridge.004']
DEFINES = ['UNITY_EDITOR','UNITY_STANDALONE','ENABLE_LEGACY_INPUT_MANAGER','NET_STANDARD_2_1','NET_STANDARD_2_0','UNITY_64','ENABLE_AUDIO','ENABLE_ANIMATION','ENABLE_PHYSICS','UNITY_6000_3'] + [f'UNITY_{y}_{i}_OR_NEWER' for y in (2017,2018,2019,2020,2021,2022,2023,6000) for i in range(4)]
sha = lambda p: hashlib.sha256(p.read_bytes()).hexdigest()

def main():
    a=argparse.ArgumentParser(description=__doc__); a.add_argument('--project',type=Path,required=True,help='staged .../unity'); a.add_argument('--managed',type=Path,required=True,help='original 6000.3.30f1 managed engine/editor modules'); a.add_argument('--packages',type=Path,required=True,help='actual package reference DLLs'); a.add_argument('--out',type=Path,required=True); a.add_argument('--dotnet',default='dotnet'); args=a.parse_args()
    project=args.project.resolve(); assets=project/'Assets'; output=args.out.resolve(); version=(project/'ProjectSettings/ProjectVersion.txt').read_text(); assert '6000.3.30f1' in version
    if output.exists(): raise ValueError('Choose a new compilation output directory.')
    if output==project or project in output.parents: raise ValueError('Do not write typecheck outputs inside the Unity project.')
    jd=subprocess.check_output([args.dotnet,'--list-sdks'],text=True); sdks=[Path(p)/v for v,p in re.findall(r'(?m)^(\S+) \[([^\]]+)\]',jd)]; sdk=next((d for d in reversed(sdks) if int(d.name.split('.')[0])>=8),None)
    if not sdk:raise ValueError('Install .NET SDK 8 or later.')
    framework=sorted(sdk.parents[1].glob('packs/NETStandard.Library.Ref/*/ref/netstandard2.1/*.dll')); assert framework,'Install .NET Standard 2.1 targeting pack.'
    def keyref(root,name):
        files=list(root.rglob(name+'.dll')); assert files, f'Missing real reference {name} under {root}'; return sorted(files,key=lambda p:(len(p.parts),str(p)))[0].resolve()
    # UnityEditor.dll monolith and the modular editor assemblies must NOT both be referenced.
    managed=args.managed.resolve(); refs={p.stem:p for p in sorted(managed.rglob('*.dll')) if re.fullmatch(r'Unity(?:Engine|Editor)\..*Module',p.stem)}
    assert 'UnityEngine.CoreModule' in refs and 'UnityEditor.CoreModule' in refs,'Matching modular Unity references required.'
    pkg={k:keyref(args.packages,k) for k in MODULES}; sources=sorted(p for p in assets.rglob('*.cs') if 'Editor' not in p.relative_to(assets).parts); editor=sorted(p for p in assets.rglob('*.cs') if 'Editor' in p.relative_to(assets).parts); assert sources and editor
    defs=DEFINES+[{'darwin':'UNITY_EDITOR_OSX','win32':'UNITY_EDITOR_WIN'}.get(sys.platform,'UNITY_EDITOR_LINUX')]
    output.mkdir(parents=True); csc=sdk/'Roslyn/bincore/csc.dll'; summary={'scope':'managed typecheck only; NOT Unity import / PhysX / rendering / Play Mode','unity_version':'6000.3.30f1','sdk':sdk.name,'runtime_source_count':len(sources),'editor_source_count':len(editor),'package_hashes':{k:sha(v) for k,v in pkg.items()},'source_hashes':{str(p.relative_to(project).as_posix()):sha(p) for p in sources+editor},'native':False,'outputs':{}}
    def build(name,src,extra):
        dest=output/(name+'.dll'); rp=output/(name+'.rsp'); flags=['-nologo','-unsafe-','-nostdlib+','-deterministic+','-langversion:9','-warn:0','-target:library','-define:'+';'.join(defs),'-out:"'+str(dest)+'"']; rp.write_text('\n'.join(flags+['-r:"'+str(f)+'"' for f in [*framework,*refs.values(),*pkg.values(),*extra]]+['"'+str(f)+'"' for f in src])); subprocess.run([args.dotnet,str(csc),'@'+str(rp)],check=True); summary['outputs'][name]=sha(dest); return dest
    runtime=build('Assembly-CSharp',sources,[]); build('Assembly-CSharp-Editor',editor,[runtime]); (output/'compile.json').write_text(json.dumps(summary,indent=2)+'\n'); print(f'PASS: {len(sources)} runtime + {len(editor)} editor sources; {output / "compile.json"}. No native execution.')
if __name__=='__main__':
    try: main()
    except (AssertionError,OSError,ValueError,subprocess.CalledProcessError) as e: sys.exit('Typecheck failed: '+str(e))
