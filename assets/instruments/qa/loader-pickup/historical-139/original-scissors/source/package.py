"""Assemble scissors-only transport. Individual .glb.zip files contain one GLB, and appear ONCE within the final outer delta; no nested duplicate companion payload."""
from pathlib import Path
import hashlib,zipfile,shutil,json
from restore_companion import info
R=Path(__file__).resolve().parents[1];C=R/'companion';E=R/'evidence';D=R/'delivery';D.mkdir(exist_ok=True);S=R/'source';BASE='assets/instruments/scissors/';sources=['scissors.glb','scissors_lod.glb','proxy_reference.glb'];sha=lambda p:hashlib.sha256(Path(p).read_bytes()).hexdigest()
def pack(p,data):
 with zipfile.ZipFile(p,'w',zipfile.ZIP_DEFLATED,compresslevel=9) as z:
  for n in sorted(data):z.writestr(info(n),data[n],compresslevel=9)
 with zipfile.ZipFile(p) as z:
  assert z.testzip()==None and set(z.namelist())==set(data) and all(z.read(n)==data[n] for n in z.namelist())

def main():
 # Add the offline semantic evidence, standalone at spec root. Source docs stay adjacent in the outer package.
 for n in ['edge-regions.png','silhouette-poses.png','silhouette-results.json']:shutil.copy2(E/n,C/'geometry'/n)
 cs=C/'SHA256SUMS.txt';members=[p for p in sorted(C.rglob('*')) if p.is_file() and p!=cs];cs.write_text(''.join(f'{sha(p)}  {p.relative_to(C).as_posix()}\n' for p in members));items={};receipt=[]
 for n in sources:
  f=C/n if n.startswith('proxy') else R/'models'/n;zp=D/(n+'.zip');pack(zp,{n:f.read_bytes()});items[BASE+zp.name]=zp.read_bytes();receipt.append({'raw_local_path':f.relative_to(R).as_posix(),'raw_sha256':sha(f),'raw_bytes':f.stat().st_size,'archive_local_path':zp.relative_to(R).as_posix(),'archive_sha256':sha(zp),'canonical_path':BASE+('companion/' if n.startswith('proxy') else '')+n})
 for d in [C,E,S]:
  for p in sorted(d.rglob('*')):
   if not p.is_file() or '__pycache__' in p.parts or p.suffix in ['.glb','.pyc']: continue
   if d==E and p.name in ['edge-regions.png','silhouette-poses.png','silhouette-results.json']:continue # already under companion/geometry
   items[BASE+p.relative_to(R).as_posix()]=p.read_bytes()
 for n in ['blade-interface.json','frames.json','physics_profile.json','README.md','REBUILD.md']:items[BASE+n]=(R/n).read_bytes()
 archive=D/'scissors-staged-handoff.zip';pack(archive,items);d={'schema_version':1,'status':'FINAL scissors only. Source, all three raw assets, all sidecars and numeric evidence frozen; source PR #110 and existing assets untouched. No repository write or Unity execution.','release_owner_note':'Use raw_local_path as input to combined branch, and loose canonical companion + source. Individual ZIPs and outer scissors archive are offline pickup alternatives; do not put any duplicate binaries/archives on the branch. Evidence images and silhouette result are mirrored under companion/geometry, canonical there.','upload_glbs':False,'raw':receipt,'bundle':{'relative_path':archive.relative_to(R).as_posix(),'bytes':archive.stat().st_size,'sha256':sha(archive),'entries':len(items)},'model_count':3,'counts':[5752,2490,972],'khronos_e_w_i_h_each':[0,0,0,0],'interface_json_sha256':sha(R/'blade-interface.json'),'source_reproducibility':sha(E/'reproducibility.json'),'companion_checksum_manifest':sha(cs),'silhouette_max_upper_bound_mm':max(r['max_bound_mm'] for r in json.loads((E/'silhouette-results.json').read_text())['per_pose']),'case_receipt_note':'Independent case receipt already rebound to final models as of local packaging; combined release must also recheck actual receipt hashes.'};(R/'RELEASE_READY.json').write_text(json.dumps(d,indent=2)+'\n');print(json.dumps(d,indent=2))
if __name__=='__main__':main()
