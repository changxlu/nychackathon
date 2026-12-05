"""Independent first-constraint, physical shaft reach and mark diagnostics; raw trace after separately executing production."""
from case_fixture import *
from observe import Oracle,stock_step
import collections,csv

def poses(tr,eng,A,m):
 p=np.array(tr['port']);sc=[];tips=[];stock=None;last=None
 for k,f in enumerate(tr['frames']):
  ob={n:(np.array(o[0]),R.from_quat(o[1])) for n,o in zip(tr['obstacles'],f['obs'])};sc.append(ob);raw=np.array(f['tip']);stock=raw if stock is None else stock_step(stock,raw,ob,A['caps'],m); dd=dict(stock=(stock,look(stock-p),norm(stock-p),f['jaw'],True,'model'))
  for mode in ['filtered','raw_engine']:
   row=eng[mode][k];dd[mode]=(np.array([float(row[x]) for x in ('tipx','tipy','tipz')]),R.from_quat([float(row[x]) for x in ('qx','qy','qz','qw')]),float(row['insertion']),float(row['jaw']),row['safe']=='True',row['status'])
  tips.append(dd)
 return sc,tips

def check(tr,m,A,eng):
 cases=tr['case'];f=tr['frames'];p=np.array(tr['port']);s,tips=poses(tr,eng,A,m);parts=tr['parts'];go=Oracle({n:m[n] for n in tr['obstacles']});full={};bind=[];marks=[];gap=[]
 def dis(pp,ob,tip,q,jaw):
  s=[]
  for d in pp:
   h=np.array(d['h']);j=R.from_rotvec([d['ang']*jaw,0,0]);aa=tip+q.apply(h+j.apply(np.array(d['a'])-h));bb=tip+q.apply(h+j.apply(np.array(d['b'])-h));
   for n,(v,r) in ob.items():
    a=r.inv().apply(aa-v);b=r.inv().apply(bb-v);s.append((go.seg(n,a,b,d['r'])*1000,n,d['id']))
  return sorted(s)
 if cases in ('divide','clip','clear'):
  for mode in ['filtered','raw_engine']:
   first=next((k for k in range(1,len(f)) if tips[k][mode][-1] not in ('Clear','model')),None)
   if first is not None:
    k=first;y=tips[k][mode];dd=dis(parts,s[k],y[0],y[1],y[3]);v,n,part=dd[0];pp=next(z for z in parts if z['id']==part);d=np.array(pp['b'])-pp['a'];pts=np.array(pp['a'])+np.linspace(0,1,2001)[:,None]*d;w=y[0]+y[1].apply(pts);r,oq=s[k][n];dist=m[n].sdf(oq.inv().apply(w-r));axax=int(np.argmin(dist));bind.append(dict(trial=tr['name'],mode=mode,frame=k,bracket_from_s=f[k-1]['t'],first_limited_s=f[k]['t'],status=y[-1],nearest_organ=n,part=part,accepted_gap_mm=v,desired_pose_proxy_gap_mm=dis(parts,s[k],np.array(f[k]['tip']),look(np.array(f[k]['tip'])-p),f[k]['jaw'])[0][0],next_different_part_gap_mm=next((x[0] for x in dd if x[1:]!=(n,part)),None),axial_mm_from_tip=-pts[axax][2]*1000,shaft_axis_to_surface_mm=dist[axax]*1000 if part==0 else '',radius_mm=pp['r']*1000,visible_or_accepted=y[4]));
  # Diagnose commanded physical MIS tool shaft independently of any envelope or solver decision.
  for key in dict.fromkeys(z['mark'] for z in f if z['mark']):
   ix=[k for k,z in enumerate(f) if z['mark']==key];k=ix[-1];want=np.array(f[k].get('landmark_xyz',f[k]['tip']));ray=want-p;rho=norm(ray);direction=unit(ray);shaft=parts[0];lo=max(0,rho+shaft['a'][2]);hi=rho+shaft['b'][2];advance=np.linspace(lo,hi,max(2,int(np.ceil((hi-lo)/.0002))+1));axis=p+advance[:,None]*direction;vals=m['liver'].sdf(axis);i=int(np.argmin(vals));
   # Independently refine nearest-surface maximum at ~2 micrometre pitch; the explicit 90.9 mm witness is checked separately.
   x=np.linspace(max(lo,advance[i]-.0005),min(hi,advance[i]+.0005),501);hits=m['liver'].sdf(p+x[:,None]*direction);j=np.argmin(hits);advance[i]=x[j];di=-float(hits[j]);lam=advance[i]/rho;rad=shaft['r'];tol=.0025;xyz=lambda q:' '.join(f'{x*1000:.4f}' for x in q);mx=np.array(A['pivot'])+[.06,.05,.06];mn=np.array(A['pivot'])-[.06,.05,.06];insidelayout=bool(np.all(want<=mx) and np.all(want>=mn));bound=(di+rad)/lam if di>0 and lam>0 else 0;kept=(rho-bound)*(1-lam)>-shaft['b'][2] and (rho+bound)*(1-lam)<-shaft['a'][2];
   for mode in ['stock','filtered','raw_engine']:
    visual=[q for q in ix if tips[q][mode][4]];err=[norm(tips[q][mode][0]-want)*1000 for q in visual];actual=tips[visual[-1]][mode][0] if visual else None
    marks.append(dict(trial=tr['name'],mark=key,mode=mode,desired_xyz_mm=xyz(want),accepted_xyz_mm=xyz(actual) if actual is not None else '',end_miss_mm=err[-1] if err else '',best_dwell_miss_mm=min(err) if err else '',reached_2p5mm=bool(err and min(err)<=2.5),dwell_accepted_frames=len(visual),dwell_rejected_frames=len(ix)-len(visual),inside_authored_reach_box=insidelayout,t0= f[ix[0]]['t'],t1=f[ix[-1]]['t'],port_to_target_mm=rho*1000,shaft_axis_inside_liver_mm=max(0,di*1000),witness_mm_proximal=(rho-advance[i])*1000,lambda_port_to_tip=lam,flat_shaft_overlap_mm=max(0,(di+rad)*1000),minimum_miss_lower_bound_mm=bound*1000 if kept else '',residual_at_tolerance_mm=(di+rad-lam*tol)*1000 if kept else ''))
 if cases in ['intent_cut','intent_cut_nopermit','intent_grasp','intent_grasp_nopermit','retract','divide','intent_bilateral','intent_bilateral_nopermit'] and (tr['hz']=='60' or 'bilateral' in cases):
  target='gallbladder' if ('grasp' in cases or cases=='retract') else 'cystic_artery';idx=[120,150,len(f)-1] if cases=='retract' else [len(f)-1];hwidth=.0023 if tr['tool']=='full_grasper' else .0007
  for k in idx:
   for mode in ['stock','filtered','raw_engine']:
    tip,q,ins,jaw,safe,st=tips[k][mode];
    if not safe:continue
    lands=[];surface=[];vo,ro=s[k][target];m0=m[target]
    for pp in parts:
     if not pp['land']:continue
     h=np.array(pp['h']);jr=R.from_rotvec([pp['ang']*jaw,0,0]);u=tip+q.apply(h+jr.apply(pp['a']-h));v=tip+q.apply(h+jr.apply(pp['b']-h));lands.append(np.array([u,v]));surface.append(dis([pp],{target:s[k][target]},tip,q,jaw)[0][0])
    a,b=lands;u=np.linspace(0,1,11);v=np.linspace(0,1,19);grid=(a[0]+u[:,None]*(a[1]-a[0]))[:,None]*(1-v)[None,:,None]+(b[0]+u[:,None]*(b[1]-b[0]))[:,None]*v[None,:,None];grid=grid[:,:,None]+q.apply([1,0,0])*np.linspace(-hwidth,hwidth,7)[None,None,:,None];sd=m0.sdf(ro.inv().apply(grid.reshape(-1,3)-vo));gap.append(dict(trial=tr['name'],mode=mode,t=f[k]['t'],target=target,accepted_jaw=jaw,root_to_authored_mm=norm(tip-np.array(f[k]['tip']))*1000,between_grid_points=sd.size,inside_between_count=int((sd<0).sum()),deepest_between_sdf_mm=sd.min()*1000,nearest_landA_mm=surface[0],nearest_landB_mm=surface[1]));
 return bind,marks,gap
