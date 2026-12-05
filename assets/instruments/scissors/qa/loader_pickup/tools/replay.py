"""Portable read-only replay from a materialized asset tree (or explicit --tool, --assets). No git or LFS command. All outputs to a new directory. Requires dependencies in requirements.txt and local gltf-validator via NODE_PATH."""
import argparse,json,subprocess,struct,sys,hashlib,zipfile,os,shutil
from pathlib import Path
from build_lod import generate,FULL
from verify_rig import validate,LOD
from cutting_frames import augment
from sync_profile import sync
from case_poses import run as case_run
from pose_crosscheck import run as pose_compare
from silhouette import run as outline
from meshlib import sha
HERE=Path(__file__).resolve().parent;REF=HERE.parent/'reports'

def main(a):
 tool=a.tool; full=tool/'scissors.glb';lod=tool/'lod/scissors_lod.glb';contact=tool/'companion/scissors_contact_reference.json';assert sha(full)==FULL and sha(lod)==LOD;work=a.out;work.mkdir(parents=True,exist_ok=False);p=lambda x:work/x;orig=REF/'frames.147.original.json';phys=REF/'physics-profile.147.original.json';assert sha(phys)=='ccf91849124533e1b9492caa5f259bc95c06825526721c5229e61353f0e32852';assert sha(contact)=='458eddfed4ef46c35f20f431ae3f1bc65470315b28f71c2e3c1ee9dae8855fe9';assert sha(tool/'companion/proxy_reference.glb')=='174b9f325c1e050aef0eed17f6b6153fd1c7cf5d9f429cdeec8ffefbee60dec7';generate(full,p('scissors_lod.glb'));assert sha(p('scissors_lod.glb'))==sha(lod);augment(full,contact,orig,p('frames.json'));assert p('frames.json').read_bytes()==(tool/'frames.json').read_bytes();sync(phys,p('frames.json'),p('physics_profile.json'));assert p('physics_profile.json').read_bytes()==(tool/'physics_profile.json').read_bytes();validate(full,lod,p('frames.json'),orig,contact,p('rig.json'));outline(full,lod,p('silhouette.json'))
 kwargs={'tool':full,'frames':p('frames.json'),'assets':a.assets,'lines':REF/'compiled-centerlines.json','out':p('case-poses.json')};case_run(argparse.Namespace(**kwargs));pose_compare(full,lod,p('frames.json'),a.assets,kwargs['lines'],kwargs['out'],p('pose-crosscheck.json'))
 for path,out in [(full,'khronos-full.json'),(lod,'khronos-lod.json'),(tool/'companion/proxy_reference.glb','khronos-proxy.json')]:subprocess.run(['node',str(HERE/'khronos.cjs'),str(path),str(p(out))],check=True)
 for name in ['rig.json','silhouette.json','case-poses.json','pose-crosscheck.json','khronos-lod.json','khronos-full.json','khronos-proxy.json']:
  assert json.loads((REF/name).read_text())==json.loads(p(name).read_text()), name
 print('PASS exact LOD and frames, both six-component rigs, all four poses and semantic markers, pose contours, three Khronos receipts.')
if __name__=='__main__':
 a=argparse.ArgumentParser();a.add_argument('--tool',type=Path,required=True,help='Canonical materialized scissors folder');a.add_argument('--assets',type=Path,required=True,help='Existing directory with case_001/case_004 and SHA-checked GLBs plus centerlines.json');a.add_argument('--out',type=Path,required=True,help='New empty output location, must not exist');main(a.parse_args())
