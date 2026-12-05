"""Witness containment of true pinned grasper and true procedural corner geometry in the *production* exported capsule union. No patient data ships."""
from case_fixture import *
import itertools
G_SHA='742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e'
G_BYTES=195484

def glb_check(cache,profiles):
 p=cache/'grasper_closed.glb';
 if not p.exists():
  b=urllib.request.urlopen(f'https://media.githubusercontent.com/media/changxlu/nychackathon/{PIN}/assets/instruments/grasper/grasper_closed.glb',timeout=45).read();assert sha(b)==G_SHA;p.write_bytes(b)
 assert p.stat().st_size==G_BYTES and sha(p.read_bytes())==G_SHA
 s=trimesh.load(p,force='scene',process=False);w=[];pairs={'grasper_handle':[2],'grasper_shaft':[0],'grasper_hinge':[1],'grasper_jaw_left':[10,11],'grasper_jaw_right':[20,21]}; angles={'grasper_jaw_left':25,'grasper_jaw_right':-25};pp=profiles['full_grasper'];partsMapped={a['id']:a for a in pp};assert set(s.graph.nodes_geometry)==set(pairs)
 def rad(P,a):
  v=np.array(a['b'])-a['a'];z=P-a['a'];t=np.clip((z@v)/(v@v),0,1);return norm(z-v*t[:,None])-a['r']
 for node,ids in pairs.items():
  tr,k=s.graph.get(node);m=s.geometry[k].copy();m.apply_transform(tr);p0=np.asarray(m.vertices)*FLIP-[0,0,.3532]
  for jaw in [0,.5,1]:
   ang=np.deg2rad(angles.get(node,0))*jaw;h=np.array([0,0,-.0232]);q=R.from_rotvec([ang,0,0]);v=h+q.apply(p0-h);dist=[]
   for i in ids:
    d=partsMapped[i];hh=np.array(d['h']);qr=R.from_rotvec([d['ang']*jaw,0,0]);local=hh+qr.inv().apply(v-hh);dist.append(rad(local,d))
   miss=np.min(dist,axis=0).max()*1000;w.append(dict(profile='actual_grasper',part=node,jaw=jaw,points=len(v),max_outside_mm=round(max(0,miss),7),inside_margin_min_mm=round(-miss,7)));assert miss<.001, (node,miss)
 # Cube corners prove complete convex rectangular blade is enclosed by continuous collinear capsule segments of equal radius.
 for tk,L,dx,dy,angle,hxs,hys in [('scissors',.012,.0003,.0011,24,.0004,0),('clip_applier',.01,.0011,.00035,14,0,.0006)]:
  for si,side in enumerate([1,-1]):
   h=np.array([side*hxs,side*hys,-L]);src=np.array([h+q for q in itertools.product([-dx,dx],[-dy,dy],[0,L])]);sel=[d for d in profiles[tk] if d['id'] in (10+10*si,11+10*si)];assert len(sel)==2
   for jaw in [0,.5,1]:
    pos=h+R.from_rotvec([-side*np.deg2rad(angle)*jaw,0,0]).apply(src-h);dist=[]
    for d in sel:
     hh=np.array(d['h']);qr=R.from_rotvec([d['ang']*jaw,0,0]);dist.append(rad(hh+qr.inv().apply(pos-hh),d))
    miss=np.min(dist,axis=0).max()*1000;w.append(dict(profile=tk,part='blade_'+str(si),jaw=jaw,points=len(src),max_outside_mm=round(max(0,miss),7),inside_margin_min_mm=round(-miss,7)));assert miss<.001,(tk,miss)
 return w
