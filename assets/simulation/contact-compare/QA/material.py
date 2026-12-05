#!/usr/bin/env python3
"""Do the *actual source blades/GLB jaw triangles*, not their enclosing proxy capsules, reach the material? Reads primary run.py's external scratch."""
from run import *
from diagnose import poses
from observe import Oracle
import fcl,itertools

def meshobj(v,f):
 b=fcl.BVHModel();b.beginModel(len(f),len(v));b.addSubModel(np.array(v),np.array(f,dtype=np.int32));b.endModel();return fcl.CollisionObject(b)

def assess(w,cache,o):
 M,T=inputs(cache);A=anatomy(M,T);g=Oracle(M);scene=trimesh.load(cache/'grasper_closed.glb',force='scene',process=False);ee=collections.defaultdict(lambda:collections.defaultdict(list));ts=json.loads((w/'tapes.json').read_text());results=[]
 for row in csv.DictReader((w/'engine.csv').open()):ee[row['trial']][row['kind']].append(row)
 for tr in ts['trials']:
  if tr['name'] not in ('retract_60','intent_grasp_60','intent_grasp_nopermit_60','intent_bilateral_30','intent_bilateral_nopermit_30','divide_60'):continue
  gg=tr['tool']=='full_grasper';tar='gallbladder' if gg else 'cystic_artery';sc,posed=poses(tr,ee[tr['name']],A,M);ix=[120,150,len(sc)-1] if tr['case']=='retract' else [len(sc)-1];
  for k in ix:
   for mode in ['stock','filtered','raw_engine']:
    tip,q,ins,jaw,ok,st=posed[k][mode];shift,rot=sc[k][tar]
    for side in [1,-1]:
     if gg:
      name='grasper_jaw_left' if side==1 else 'grasper_jaw_right';mat,geom=scene.graph.get(name);s=scene.geometry[geom].copy();s.apply_transform(mat);h=np.array([0,0,-.0232]);v=s.vertices*FLIP-[0,0,.3532];z=h+R.from_rotvec([side*np.deg2rad(25)*jaw,0,0]).apply(v-h);v=rot.inv().apply(tip+q.apply(z)-shift);jawobj=meshobj(v,s.faces[:,[0,2,1]]);pts=np.concatenate([v,np.mean(v[s.faces],axis=1)]);profile='full actual fenestrated GLB jaw mesh'
     else:
      # Independently authored *source* box: only last 2.5 mm (the permitted terminal land). The full 12 mm blade would include forbidden proximal material; that is tracked by primary oracle.
      h=np.array([side*.0004,0,-.012]);rr=R.from_rotvec([-side*np.deg2rad(24)*jaw,0,0]);box=np.array([.0006,.0022,.0025]);center=tip+q.apply(h+rr.apply([0,0,.012-.00125]));bq=rot.inv()*q*rr;bc=rot.inv().apply(center-shift);jawobj=fcl.CollisionObject(fcl.Box(*box),fcl.Transform(bq.as_matrix(),bc));
      grid=np.vstack([p for p in itertools.product(np.linspace(-1,1,7),np.linspace(-1,1,19),np.linspace(-1,1,21)) if np.any(np.isclose(np.abs(p),1))]);pts=bc+bq.apply(grid*(box/2));profile='actual procedural terminal box, not diagonal capsule'
     hit=fcl.collide(g.f[tar],jawobj,fcl.CollisionRequest(),fcl.CollisionResult());d=fcl.distance(g.f[tar],jawobj,fcl.DistanceRequest(),fcl.DistanceResult());s=M[tar].sdf(pts);results.append(dict(trial=tr['name'],mode=mode,time=tr['frames'][k]['t'],anatomy=tar,side=side,geometry=profile,material_triangles_intersect=bool(hit),outside_gap_mm=max(0,d)*1000,closest_sample_signed_mm=s.min()*1000,samples=len(pts),sample_points_inside=int((s<0).sum())))
 export(o/'visual-material.csv',results);return results
if __name__=='__main__':
 if not __debug__:raise RuntimeError('Refuse optimized execution')
 p=argparse.ArgumentParser(description=__doc__);p.add_argument('--cache',required=True,type=Path);p.add_argument('--work',required=True,type=Path);p.add_argument('--out',required=True,type=Path);a=p.parse_args();r=assess(a.work,a.cache,a.out);print([(x['trial'],x['side'],round(x['outside_gap_mm'],3),round(x['closest_sample_signed_mm'],3)) for x in r if x['mode']=='filtered'])
