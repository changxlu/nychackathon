#!/usr/bin/env python3
"""Package-scoped, deterministic Unity metadata. --write to materialize or --check to verify.
No work in host /unity or ignored (*~) portable folders. Stable path ID, never random.
"""
import argparse,hashlib,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parent.parent
PFX='org.nychackathon.tissue-cutting.v1/'
def render(rel,path):
 guid='a892f06e39db5b809bf5fd7ba037121e' if rel=='Runtime/Bench/TissueFeel.cs' else hashlib.sha256((PFX+rel).encode()).hexdigest()[:32];out=f'fileFormatVersion: 2\nguid: {guid}\n'; ext=path.suffix
 if path.is_dir():out+='folderAsset: yes\n';typ='DefaultImporter'
 else:typ={'package.json':'PackageManifestImporter'}.get(path.name,{'.cs':'MonoImporter','.asmdef':'AssemblyDefinitionImporter','.md':'TextScriptImporter','.txt':'TextScriptImporter','.json':'TextScriptImporter','.asset':'NativeFormatImporter','.shader':'ShaderImporter'}.get(ext,'DefaultImporter'))
 out+=typ+':\n  externalObjects: {}\n';
 if typ=='NativeFormatImporter':out+='  mainObjectFileID: 11400000\n'
 if typ=='ShaderImporter':out+='  defaultTextures: []\n  nonModifiableTextures: []\n'
 if typ=='MonoImporter':out+='  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n'
 return (out+'  userData: \n  assetBundleName: \n  assetBundleVariant: \n').encode()
def run(write):
 expected={};found=set();errors=[];seen=set()
 for path in sorted(ROOT.rglob('*')):
  r=path.relative_to(ROOT);rel=r.as_posix()
  if any(p.endswith('~') or p.startswith('.') for p in r.parts):continue
  if path.is_symlink():errors.append('symlink '+rel);continue
  if path.name.endswith('.meta'):found.add(path);continue
  meta=Path(str(path)+'.meta');v=render(rel,path);g=v.splitlines()[1];
  if g in seen:errors.append('GUID collision: '+rel)
  seen.add(g);expected[meta]=v
 for path,v in expected.items():
  if write:path.write_bytes(v)
  elif not path.exists() or path.read_bytes()!=v:errors.append('missing/stale: '+str(path.relative_to(ROOT)))
 for extra in sorted(found-set(expected)):errors.append('orphan '+str(extra.relative_to(ROOT)))
 if errors:sys.exit('\n'.join(errors))
 print('PASS: '+str(len(expected))+' deterministic package meta files (no project scene or GUID touched)')
if __name__=='__main__':
 a=argparse.ArgumentParser(description=__doc__);g=a.add_mutually_exclusive_group(required=True);g.add_argument('--write',action='store_true');g.add_argument('--check',action='store_true');run(a.parse_args().write)
