#!/usr/bin/env python3
"""Verify both full #147 GLBs and sidecars by SHA-256, parse real jaw rest matrices,
marker parenting, active blade segments and finite grasper faces. Never downloads,
stages, or substitutes a model. Emits the offline geometry regression input.
"""
import argparse, hashlib, json, math, struct, sys
from pathlib import Path
HEAD='759708f4aec2a2b7e97b97acbeb28f33fddf5df2'
HASHES={'grasper/grasper_closed.glb':'742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e','grasper/tool.json':'5aa906e7d67c82e0dea004cc596151fb8d5fd796d34ebc494ca9a003429be809','grasper/loader-v2/contact_reference.json':'b3796907859d0dd52921fc3cf91206f06666372d0570c625d446e39e67888a14','scissors/scissors.glb':'cb07db253de5092560ab8da08990a166f0a64d0ca382c1f09224e939a725f6c1','scissors/tool.json':'3b5c2badb79256bd04d1a1cbaaf940ae0dbf712c723fe3b363076d167cbae281','scissors/frames.json':'b3371c840fe62e5db7a861060daee015da34c8ada5f579b0c9d6d41bfaa82e74'}
def must(ok,msg):
 if not ok: raise ValueError(msg)
def near(a,b,eps=1e-8):return len(a)==len(b) and max(abs(x-y) for x,y in zip(a,b))<eps
def trans(n):
 if 'matrix' in n:
  M=n['matrix'];must(near(M[:12],[1,0,0,0,0,1,0,0,0,0,1,0]) and M[15]==1,'unexpected scale/rotation in frozen matrix');return M[12:15]
 must(near(n.get('rotation',[0,0,0,1]),[0,0,0,1]) and near(n.get('scale',[1,1,1]),[1,1,1]),'nonidentity frozen rest TRS');return n.get('translation',[0,0,0])
def extract(root):
 parts={}
 for k,h in HASHES.items():
  d=(root/k).read_bytes();must(hashlib.sha256(d).hexdigest()==h,f'Wrong or unhydrated {k}; expected {h}. No fallback.');parts[k]=d
 def j(k):return json.loads(parts[k]);
 out={'schema_version':1,'source_commit':HEAD,'source_url':'https://github.com/changxlu/nychackathon/pull/147','source_sha256':HASHES,'units':'metres, authored glTF local coordinates; reflect X once for imported mesh-local points','grasper_patch_pairs':[]}
 for t,filename in [('grasper','grasper_closed.glb'),('scissors','scissors.glb')]:
  d=parts[t+'/'+filename]; magic,version,total,k,ctype=struct.unpack_from('<4sIII4s',d,0);must((magic,version,total,ctype)==(b'glTF',2,len(d),b'JSON'),'not a complete GLB');g=json.loads(d[20:20+k]);nodes=g['nodes']; names={x['name']:i for i,x in enumerate(nodes)};must(len(names)==len(nodes),'duplicate node');spec=j(t+'/tool.json'); root_id=names[t+'_root'];must(g['scenes'][g['scene']]['nodes']==[root_id],'ambiguous GLB root');rn=nodes[root_id];must(near(trans(rn),[0,0,0]),'nonidentity root'); tip=names[spec['tip_node']];must(tip in rn['children'],'fixed mount not a direct root child'); tippos=trans(nodes[tip]);must(near(tippos,[0,0,.3532]),'unexpected fixed mount'); data={'ids':spec['tool_ids'],'fixed_tip_m':tippos,'poses':[]};out[t]=data
  for row in spec['jaws']:
   jaw=row['node'];idx=names[jaw];n=nodes[idx];must(idx in rn['children'] and 'mesh' in n,'unmounted or non-rendered jaw');must(near(row['axis'],[1,0,0]) and row['closed_deg']==0,'unsupported hinge');hinge=trans(n);must(near(hinge,[0,0,.33]),'wrong pivot');outp={'node':jaw,'hinge_m':hinge,'open_deg':row['open_deg']};data['poses'].append(outp)
   if t=='scissors':
    f=j('scissors/frames.json')['cutting_frames']['blades'][jaw.split('_')[-1]];idx2=names[f['name']];must(idx2 in n['children'],'marker not bound to expected moving jaw');material=trans(nodes[idx2]);p=[hinge[i]+material[i] for i in range(3)];must(near(p,[x*.001 for x in f['closed_datum_root_mm']]),'moving marker is not at calibrated closed position');outp.update(marker_name=f['name'],marker_m=material,land_endpoints_m=[[v*.001 for v in x] for x in f['active_straight_endpoints_blade_local_mm']]);must(f['signed_open_degrees']==row['open_deg'],'GLB frame and tool spec disagree')
 jg=j('grasper/loader-v2/contact_reference.json');pg={x['id']:x for x in jg['gold_patches']};must(len(pg)==8,'missing finite faces')
 for name,station in sorted(jg['station_definitions'].items()):
  b={'station':name,'point_m':station['jaw_local_point_m']};out['grasper_patch_pairs'].append(b)
  for side in ['left','right']:
   f=pg[station[side+'_patch_id']];must(f['is_gripping'] and f['visual_parent_path'].endswith('/grasper_jaw_'+side),'wrong patch owner');b[side]={'id':f['id'],'loop_m':f['polygon_loop_local_m'],'normal':f['normal_into_gap_local']}
 return out
def main():
 ap=argparse.ArgumentParser(description=__doc__);ap.add_argument('instruments',type=Path);ap.add_argument('--write',type=Path,help='emit JSON to this separate path');ap.add_argument('--compare',type=Path,help='compare output to a committed fixture');a=ap.parse_args();o=extract(a.instruments);b=(json.dumps(o,indent=2,sort_keys=True)+'\n').encode();
 if a.compare:must(b==a.compare.read_bytes(),'fixture differs from verified bytes')
 if a.write:a.write.write_bytes(b)
 print('PASS: 2 full meshes, 4 mounted jaws, 2 moving scissors markers, 8 paired grasper face regions; projection SHA256 '+hashlib.sha256(b).hexdigest())
if __name__=='__main__':
 try: main()
 except (ValueError,OSError,KeyError,IndexError) as e:sys.exit('FAIL: '+str(e))
