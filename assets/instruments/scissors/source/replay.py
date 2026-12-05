"""Regenerate numeric evidence in an unseeded working directory. Assets and sidecars must match, not just triangle totals."""
from pathlib import Path
from tempfile import TemporaryDirectory
import hashlib,json,shutil,subprocess as sp,os,sys
R=Path(__file__).resolve().parents[1]; sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
with TemporaryDirectory(prefix='replay-',dir=R/'.scratch') as name:
 root=Path(name);shutil.copytree(R/'source',root/'source',ignore=shutil.ignore_patterns('__pycache__'));[(root/d).mkdir(parents=True,exist_ok=True) for d in ['models','evidence','companion/geometry','companion/collision-qa']];cmds=[['build.py'],['interface.py','models/scissors.glb','models/scissors_lod.glb'],['proxies.py'],['verify.py'],['extra_checks.py'],['silhouette.py']]
 for cmd in cmds:
  print('replay',cmd,flush=True);sp.run([sys.executable,'source/'+cmd[0],*cmd[1:]],cwd=root,env={**os.environ,'OPENBLAS_NUM_THREADS':'1'},check=True,stdout=sp.DEVNULL)
 sp.run(['node','source/validate_gltf.cjs'],cwd=root,check=True,stdout=sp.DEVNULL)
 names=['models/scissors.glb','models/scissors_lod.glb','companion/proxy_reference.glb','blade-interface.json','companion/proxy_spec.json','companion/scissors_contact_reference.json','frames.json','physics_profile.json','companion/frames.json','companion/physics_profile.json','companion/scissors_frames.json','companion/geometry/pose_gaps.csv','companion/collision-qa/closing_sweep.csv','companion/collision-qa/geometry_validation.json','companion/collision-qa/transform_checks.json',*sorted(p.relative_to(root).as_posix() for p in (root/'companion/collision-qa').glob('khronos*json')),'evidence/khronos.json','evidence/silhouette-results.json'];rows=[]
 for n in names:
  a=sha(R/n);b=sha(root/n);assert a==b,(n,a,b);rows.append({'relative_path':n,'sha256':a,'bytes':(R/n).stat().st_size,'equal':True})
 (R/'evidence/reproducibility.json').write_text(json.dumps({'schema_version':1,'clean_scratch_directories':True,'independently_downloaded_pinned_blob':True,'procedure':'Fresh empty model/evidence/companion paths; copied only scripts; fresh immutable raw ZIP retrieval with checks; exported the full, LOD, proxy and regenerated/compared numerical evidence, mandatory sidecars and official Khronos. Optional graphics and historical local-baseline receipt not part of this equality test.','byte_identical_outputs':len(rows),'outputs':rows},indent=2)+'\n');print('clean replay: byte-identical',len(rows),flush=True)
