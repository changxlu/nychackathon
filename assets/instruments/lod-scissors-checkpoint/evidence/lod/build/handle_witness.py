"""Recompute with the single rigid handle only, to localize the whole-instrument maxima independently."""
import argparse,json
from pathlib import Path
from glb_io import GLB
from assemble import FULL,NAMES
from exact_outline import project
from silhouette import directed
if __name__=='__main__':
 ap=argparse.ArgumentParser();ap.add_argument('--sources',type=Path,required=True);ap.add_argument('--lod',type=Path,required=True);ap.add_argument('--reports',type=Path,required=True);a=ap.parse_args();S=json.loads((a.reports/'silhouette.json').read_text());out={}
 for tool in FULL:
  row=S['pose_maxima'][tool]['0'];d=row['worst_view'];profile=json.loads((a.sources/'repo'/'assets'/'instruments'/tool/'physics_profile.json').read_text());n=tool+'_handle';f,_=project(GLB(a.sources/(FULL[tool]+'.glb')),profile,0,d,[n]);l,_=project(GLB(a.lod/(NAMES[tool]+'.glb')),profile,0,d,[n]);h=directed(f,l);assert row['lower_with_guard_mm']<=h['lower_mm']<=row['upper_with_guard_mm'];out[tool]=dict(node=n,view=d,handle_only_full_to_low=h,full_scene_pose_maxima=S['pose_maxima'][tool])
 (a.reports/'handle_witnesses.json').write_text(json.dumps(out,indent=2)+'\n')
