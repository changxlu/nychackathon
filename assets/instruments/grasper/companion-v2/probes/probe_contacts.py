#!/usr/bin/env python3
"""Reproduce V2 jaw-contact shots; all internal lengths in mm, rigid authored RH frame."""
import argparse, hashlib, json, math
from collections import Counter
from pathlib import Path
import numpy as np
import trimesh
from ccd import Body,Capsule,cast,self_test,unit

HERE=Path(__file__).resolve().parent
VIS_SHA='742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e'
JAW_SHA='759a0e571457090e87598ea3287e5df1f266128c6588e6c8d8dbe4e74701be81'
SIDES=('left','right');RADII=(1,2,4)
# Physically labeled triangle IDs on unprocessed source primitives. These sets are NOT computed
# from the classifier's polygon, normal or hit. Each range includes both endpoints.
CAPS={'left_rail_xpos':(29,31),'right_rail_xneg':(29,31),'left_rail_xneg':(14,16),
      'right_rail_xpos':(14,16),'heel':(68,75),'nose':(61,67),'visual':(468,527)}
COS=1.-1e-8        # strict numerical flat normal, not a suggested engine threshold
PLANE=2e-6         # mm (2 nm), accounts for float32 GLB vs decimal spec

def body_side(n):return next((s for s in SIDES if '_'+s in n),None)
def flat_id(n,i):
    if 'jaw_' in n:k='visual'
    elif n.startswith('px_'):k=n[3:] if 'rail' in n else n.split('_')[-1]
    else:return False
    lo,hi=CAPS.get(k,(1,0));return lo<=i<=hi

def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def jaw_hash(scene):
    h=hashlib.sha256()
    for n in sorted(scene.graph.nodes_geometry):
        if body_side(n) is None:continue
        M,g=scene.graph[n];m=scene.geometry[g]; h.update(n.encode()+b'\0')
        for arr,kind in ((m.vertices,'<f4'),(m.faces,'<u4'),(M,'<f8')):h.update(np.ascontiguousarray(arr,dtype=kind).tobytes())
    return h.hexdigest()

def rotation(side,angle):
    a=np.deg2rad(angle*(1 if side=='left' else -1));c,s=np.cos(a),np.sin(a)
    return np.array([[1,0,0],[0,c,-s],[0,s,c]])

def bodies(scene,spec,side,mode,kind):
    hinge=np.array(spec['pose']['hinge_in_root_m'])*1000; out=[]
    for n in sorted(scene.graph.nodes_geometry):
        owner=body_side(n)
        if mode=='isolated' and owner!=side:continue
        M,g=scene.graph[n];m=scene.geometry[g]
        if not (m.is_watertight and m.is_winding_consistent and m.volume>0):raise ValueError('closed shell expected: '+n)
        if not np.allclose(M[:3,:3],np.eye(3)):raise ValueError('unexpected local basis: '+n)
        O=M[:3,3]*1000-hinge; R=rotation(owner,25) if owner and mode=='full_open' else np.eye(3)
        if kind=='proxy' and n=='px_shaft_distal':
            cap=next(p for p in spec['proxies'] if p['id']==n);a,b=np.array(cap['sphere_centers_m'])*1000+O
            out.append(Capsule(n,a,b,cap['radius_m']*1000,O));continue
        out.append(Body(n,np.array(m.triangles)*1000,R,O))
    return out

def shots(s,r,mode):
    gap=1 if s=='left' else -1
    # target suffix is an intended piece; only the explicit blocker tests require that particular piece.
    def shot(name,p,e,fixture=None,goal=None):return name,np.array(p,float),np.array(e,float),fixture,goal
    def inner(name,x,z,edge=None,eligible=None,stand=.45):
        f=None if edge is None else (edge[0],edge[1],eligible)
        return shot(name,[x,gap*(r+stand),z],[x,-gap*(r+2),z],f)
    for name,x,z in [('gold_rail_pos',1.68,13.4),('gold_rail_neg',-1.68,13.4),('gold_heel',0,4.10),('gold_nose',0,22.4)]:
        yield inner(name,x,z,(x,z),True)
    for sign,sidecode in ((1,'pos'),(-1,'neg')):
        for name,x,gx,z in [('outer_strip',1.885,1.865,12.),('window_strip',1.486,1.5,15.)]:
            yield inner(name+'_'+sidecode,x*sign,z,(gx*sign,z),False)
        yield shot('side_'+sidecode,[sign*(2.3+r+.45),-gap*.615,13.4],[0,-gap*.615,13.4])
    for name,z,gz in [('heel_strip',2.70,2.80),('nose_window_strip',21.57,21.60),('distal_strip',22.78,22.765)]:
        yield inner(name,0,z,(0,gz),False)
    yield inner('seam_heel_rail',1.68,5.2,(1.68,5.2),True)
    yield inner('seam_nose_rail',-1.65,21.6,(-1.65,21.6),True)
    yield inner('rim_inside',1.855,17.,(1.855,17.),True)
    yield inner('rim_on',1.865,17.,(1.865,17.),True)
    yield inner('rim_outside',1.875,17.,(1.865,17.),False)
    yield inner('window_center',0,13.4)
    yield inner('window_off_axis',.65,13.4)
    yield shot('back_rail',[1.68,-gap*(1.23+r+.45),13.4],[1.68,gap*1.,13.4])
    yield shot('back_nose',[0,-gap*(1.23+r+.45),22.4],[0,gap*1.,22.4])
    yield shot('nose_axial',[.2,-gap*.615,23.2+r+.45],[.2,-gap*.615,20.5])
    for name,dy in [('skim_above',.02),('skim_tangent',0),('skim_below',-.02)]:
        yield shot(name,[4.5+r,gap*(r+dy),17.],[1.65,gap*(r+dy),17.])
    D=unit(np.array([.55,-gap,0.]));C=np.array([1.68,gap*r,13.4]);yield shot('oblique_gold',C-.65*D,C+(r*1.3+1)*D)
    yield shot('neighbor_nose_first',[1.68,-gap*.615,27.+r],[1.68,-gap*.615,12.],goal='px_'+s+'_rail_xpos')
    yield shot('start_on_rail',[1.68,gap*(r-.20),13.4],[1.68,-gap*2.,13.4])
    if mode=='full_open':yield inner('opposite_first',1.68,13.4,stand=31.)

def point_in_convex(q,poly):
    e=np.roll(poly,-1,axis=0)-poly;d=q-poly;c=e[:,0]*d[:,1]-e[:,1]*d[:,0];tol=PLANE*np.linalg.norm(e,axis=1)
    return (c>=-tol).all() or (c<=tol).all()

def gold_test(w,regions,strict=True):
    n,idx,q,ns,nf=w;g=regions.get(n)
    if not g:return False
    ng=g['inward_normal_local']
    return bool(abs(q[1]-1000*g['plane_y_m'])<=PLANE and nf@ng>=COS and (not strict or ns@ng>=COS) and point_in_convex(q[[0,2]],np.array(g['polygon_xz_m'])*1000))

def vis_test(w):
    n,_,q,ns,nf=w;s=body_side(n);sgn=1 if s=='left' else -1
    return bool(s and abs(q[1])<=PLANE and nf[1]*sgn>=COS and ns[1]*sgn>=COS)

def vec(a):return np.round(a,9).tolist()
def dec(v):return round(float(v),9)
def oracle_by_id(ws):
    votes={flat_id(n,i) for n,i,*_ in ws}
    return list(votes)[0] if len(votes)==1 else None

def window_oracle(x,r):
    # Independently audited central rail cross-section in (|X|, Y_into_gap), mm.
    # Maximise the vertical centre at tangency to a point on the bevel; add both limiting endpoints.
    A=np.array([1.17,-.22]); B=np.array([1.50,0.]); slope=(B[1]-A[1])/(B[0]-A[0]); nx=-slope/math.sqrt(1+slope*slope)
    xs=[A[0],B[0],np.clip(x-r*nx,A[0],B[0])]; candidates=[]
    for qx in xs:
        if abs(qx-x)<=r:
            qy=A[1]+(qx-A[0])*slope; candidates.append((qy+math.sqrt(max(0,r*r-(qx-x)**2)),qx,qy))
    return max(candidates) if candidates else None

def outcome(raw,start,end,R,r,s,kind,fixture,goal,regions,case):
    state,t,ww,starts=raw
    if not ww:return dict(status=state,overlap_owners=starts)
    center=start+unit(end-start)*t; target=[w for w in ww if body_side(w[0])==s]
    if not target or (kind=='proxy' and goal and not any(w[0]==goal for w in target)): state='occluded'
    elif kind=='visual' and ((goal and not any(5.2<=w[2][2]<=21.6 and w[2][0]>0 for w in target)) or
                             (case=='heel_strip' and all(w[2][2]<2.2 for w in target))):state='occluded'
    elif len(target)<len(ww):state='mixed_owner_tie'
    voter=gold_test if kind=='proxy' else vis_test
    preds=[voter(w,regions) if kind=='proxy' else voter(w) for w in ww]
    truth=oracle_by_id(ww); method='physical_triangle_ids' if truth is not None else 'mixed_physical_labels'
    if kind=='proxy' and fixture is not None and state=='hit':
        # Independent analytical top-cap / Minkowski-rim fixture, not the patch polygon test.
        fx,fz,label=fixture;pl=start@R; dxz=pl[[0,2]]-np.array([fx,fz]);ft=abs(pl[1])-math.sqrt(max(0,r*r-dxz@dxz))
        if abs(t-ft)>4e-6 or min(np.linalg.norm(w[2]-[fx,0,fz]) for w in ww)>4e-6:
            raise AssertionError(f'fixture time/point disagreement {s}/{fixture}: got {t}, expected {ft}')
        if not any(flat_id(n,i) for n,i,*_ in ww):raise AssertionError('expected incident physical cap')
        truth=label;method='closed_form_cap_or_rim'
    if state=='hit' and kind=='proxy' and case in ('window_center','window_off_axis'):
        pl=start@R;y,qx,qy=window_oracle(abs(pl[0]),r);sgn=1 if s=='left' else -1
        if abs(abs(pl[1])-y-t)>4e-6 or any(np.linalg.norm([abs(w[2][0])-qx,w[2][1]*sgn-qy])>4e-6 for w in ww):
            raise AssertionError('mid-window slice fixture')
        truth=False;method='closed_form_window_section'
    if state=='hit' and case=='skim_below' and (kind=='proxy' or truth is None):
        pl=start@R;gx=1.865 if kind=='proxy' else 1.900
        expected=pl[0]-gx-math.sqrt(r*r-abs(pl[1])**2)
        if abs(expected-t)>4e-6 or min(np.linalg.norm(w[2]-[gx,0,17.]) for w in ww)>4e-6:
            raise AssertionError('lateral rim fixture')
        truth=False;method='closed_form_lateral_rim'
    # Multiple triangle IDs can represent a single physical point; preserve all candidates.
    points=[]
    for w in ww:
        world_rot=rotation(body_side(w[0]),25) if body_side(w[0]) and not np.allclose(R,np.eye(3)) else np.eye(3)
        # For physical point grouping the sphere radial vector suffices, even with different body origins.
        v=w[3]@world_rot.T
        if not any(np.linalg.norm(v-u)*r<2e-5 for u in points):points.append(v)
    ws=[]
    for (n,i,q,ns,nf),vote in zip(ww,preds):
        own=body_side(n); ds=(1 if own=='left' else -1)*ns[1] if own else None
        ws.append(dict(body=n,face=i,local_point_mm=vec(q),separation_normal_local=vec(ns),facet_normal_local=vec(nf),
                       separation_dot_gap=dec(ds) if own else None,flat_face_id=flat_id(n,i),eligible=vote,
                       positive_patch=regions[n]['id'] if kind=='proxy' and vote else None))
    return dict(status=state,travel_mm=dec(t),sweep_fraction=dec(t/np.linalg.norm(end-start)),center_hinge_mm=vec(center),witnesses=ws,distinct_points=len(points),
                physical_labels_mixed=oracle_by_id(ww) is None,pred_any=any(preds),pred_all=all(preds),truth=bool(truth) if truth is not None else None,truth_basis=method,
                **({'facet_only_any':any(gold_test(w,regions,strict=False) for w in ww)} if kind=='proxy' else {}))

TASKS=('proxy_vs_gold','proxy_vs_visual_flat','visual_vs_visual_flat')
def scores(p,v):
    def score(pred,ref):
        if pred['status']!='hit':return 'skip_pred_'+pred['status']
        if ref['status']!='hit':return 'skip_truth_'+ref['status']
        if ref['truth'] is None:return 'skip_mixed_reference'
        return {(1,1):'TP',(0,0):'TN',(1,0):'FP',(0,1):'FN'}[pred['pred_any'],ref['truth']]
    return {key:score(pred,ref) for key,pred,ref in zip(TASKS,(p,p,v),(p,v,v))}

def summary(rows):
    def group(rr):
        out={'n':len(rr),'proxy_status':dict(Counter(x['proxy']['status'] for x in rr)),'visual_status':dict(Counter(x['visual']['status'] for x in rr))}
        for k in TASKS:
            c=Counter(x['scores'][k] for x in rr);out[k]={j:c.pop(j,0) for j in ('TP','FP','FN','TN')};out[k]['excluded']=dict(c)
            assert sum(out[k][j] for j in ('TP','FP','FN','TN'))+sum(c.values())==len(rr)
        return out
    return {'all':group(rows),'by_mode':{m:group([x for x in rows if x['mode']==m]) for m in ('isolated','full_open')},
            'by_radius_side':{f'{s}_r{r}':group([x for x in rows if x['jaw']==s and x['radius_mm']==r]) for s in SIDES for r in RADII},
            'by_mode_radius_side':{f'{mode}_{s}_r{r}':group([x for x in rows if x['jaw']==s and x['radius_mm']==r and x['mode']==mode]) for mode in ('isolated','full_open') for s in SIDES for r in RADII}}

def main():
    if not __debug__: raise RuntimeError('Run without -O: validation assertions are required.')
    ap=argparse.ArgumentParser(description=__doc__);ap.add_argument('--visual',required=True,type=Path)
    ap.add_argument('--proxy',type=Path,default=HERE.parent/'proxy_reference.glb');ap.add_argument('--spec',type=Path,default=HERE.parent/'proxy_spec.json')
    ap.add_argument('--manifest',type=Path,default=HERE.parent/'grasper_contact_reference.json')
    ap.add_argument('--out',type=Path,default=HERE/'results');ap.add_argument('--no-plot',action='store_true');a=ap.parse_args()
    self_test();spec=json.loads(a.spec.read_text());assert sha(a.visual)==VIS_SHA==spec['source']['sha256'],'unexpected visual file'
    vsc=trimesh.load_scene(a.visual,process=False);psc=trimesh.load_scene(a.proxy,process=False)
    assert jaw_hash(psc)==JAW_SHA,'proxy jaw shell, triangle order, or placement changed; re-audit face labels'
    manifest=json.loads(a.manifest.read_text());fingerprint=manifest['asset_fingerprints_sha256']
    assert fingerprint['proxy_reference.glb']==sha(a.proxy) and fingerprint['proxy_spec.json']==sha(a.spec)
    assert all(not b['is_gripping'] for b in manifest['bodies'])
    regs={g['body_id']:dict(id=g['id'],inward_normal_local=g['normal_into_gap_local'],plane_y_m=g['plane_y_m'],
          polygon_xz_m=np.array(g['polygon_loop_local_m'])[:,[0,2]].tolist()) for g in manifest['gold_patches'] if g['is_gripping']}
    assert len(regs)==8
    # The oracle never reads manifest polygons, primitive face-index lists or inward normals.

    rows=[]; audits=0
    for mode in ('isolated','full_open'):
        for s in SIDES:
            pbank=bodies(psc,spec,s,mode,'proxy');vbank=bodies(vsc,spec,s,mode,'visual');R=rotation(s,25 if mode=='full_open' else 0)
            for r in RADII:
                for name,p,e,fixture,goal in shots(s,r,mode):
                    P=p@R.T;E=e@R.T;rec=dict(id=f'{mode}/{s}/r{r}/{name}',mode=mode,jaw=s,radius_mm=r,case=name,start_target_local_mm=vec(p),end_target_local_mm=vec(e),required_body=goal)
                    for kind,bank in [('proxy',pbank),('visual',vbank)]:
                        rec[kind]=outcome(cast(bank,P,E,r),P,E,R,r,s,kind,fixture,goal,regs,name)
                    pp,vv=rec['proxy'],rec['visual'];rec['scores']=scores(pp,vv);rows.append(rec);audits+=pp.get('truth_basis','').startswith('closed_form')
    assert len({x['id'] for x in rows})==len(rows);summ=summary(rows)
    for row in rows:
        if row['case'].startswith('gold_'):
            expected='start_overlap' if (row['mode']=='full_open' and row['radius_mm']>1 and row['case']=='gold_heel') else 'hit'
            assert row['proxy']['status']==expected

    # Re-score unchanged first hits with only the sphere separation-normal test removed.
    control=Counter()
    for row in rows:
        pp=row['proxy']
        if row['scores']['proxy_vs_gold'] in ('TP','FP','FN','TN'):
            control[{(1,1):'TP',(0,0):'TN',(1,0):'FP',(0,1):'FN'}[pp['facet_only_any'],pp['truth']]]+=1
    control={k:control[k] for k in ('TP','FP','FN','TN')};assert control['FP']>0
    assert all(x['proxy']['status']=='miss' for x in rows if x['case']=='window_center' and x['radius_mm']==1)

    header=dict(schema_version=1,units='mm; authored RH frame, hinge-origin scene',visual_sha256=sha(a.visual),spec_sha256=sha(a.spec),
                v2_gold_classifier_records_sha256=hashlib.sha256(json.dumps(regs,sort_keys=True).encode()).hexdigest(),
                proxy_jaw_local_mesh_and_placement_sha256=jaw_hash(psc),visual_jaw_local_mesh_and_placement_sha256=jaw_hash(vsc),
                first_contact_analytic_fixture_checks=audits,facet_only_ablation_vs_gold=control,proxy_file_sha256=sha(a.proxy),**summ)
    a.out.mkdir(parents=True,exist_ok=True)
    (a.out/'shots.jsonl').write_text(''.join(json.dumps(v,separators=(',',':'),allow_nan=False)+'\n' for v in rows),encoding='utf8')
    (a.out/'confusion.json').write_text(json.dumps(header,indent=2,allow_nan=False)+'\n',encoding='utf8')
    if not a.no_plot:
        from plot_contacts import overlay
        overlay(a.out/'first_contact_overlay.png',rows,vsc,psc,regs)
    print(json.dumps(summ['all'],indent=2));print(f'{audits} analytic fixture checks; wrote {a.out}')
    gold=summ['all']['proxy_vs_gold']
    if gold['FP'] or gold['FN']: raise SystemExit('Regression: strict gold classification disagrees with scored physical reference.')
if __name__=='__main__':main()
