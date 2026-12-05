"""Evaluates independent finite-shape spatial/temporal witnesses and motion quality, not the engine's depth."""
from case_fixture import *
from observe import Oracle,stock_step
import csv,collections
import numpy as np
from functools import lru_cache

def qblend(r,s,t):return r*R.from_rotvec((r.inv()*s).as_rotvec()*t)
def ds(a,b):return norm(a-b)

def score_trial(tr,m,A,eng,fnlog=None,geometric=True):
 f=tr['frames'];frames=len(f);t=np.array([x['t'] for x in f]);dt=np.diff(t);dst=np.array([x['tip'] for x in f]);p=np.array(tr['port']);obsnames=tr['obstacles'];geo=Oracle({n:m[n] for n in obsnames});pt=tr['parts'];total=[];outtrace=[];cache={};
 sc=[{n:(np.array(x['obs'][j][0]),R.from_quat(x['obs'][j][1])) for j,n in enumerate(obsnames)} for x in f];
 if not eng:eng={}
 def interp(ob0,ob1,g):
  out={}
  for n in ob0:
   p0,r0=ob0[n];p1,r1=ob1[n];q=qblend(r0,r1,g);pos=p0+g*(p1-p0)
   if n=='gallbladder' and tr.get('pivot') is not None:
    pv=np.array(tr['pivot']);v0=r0.inv().apply(pv-p0);v1=r1.inv().apply(pv-p1);pos=pv-q.apply(v0+g*(v1-v0))
   out[n]=(pos,q)
  return out
 def signed(q,ins,jaw,ob,perm):
  key=(q.as_quat().round(11).tobytes(),round(ins,11),round(jaw,9),tuple((n,tuple(x[0].round(9)),tuple(x[1].as_quat().round(10))) for n,x in ob.items()),str(perm));
  if key not in cache:cache[key]=geo.pose(p,q.as_quat(),ins,jaw,pt,ob,perm)
  return cache[key]
 for mode in ['stock','filtered','raw_engine']:
  if mode!='stock' and mode not in eng:continue
  safe=[];tt=[];qq=[];ii=[];jj=[];c=[];raw=[];ids=[];statuses=[];rms=[];bound=[];paths=[];mid_hits=0;ambig=0;observed=0;mxdeep=0;worstbound=0
  for k,x in enumerate(f):
   if mode=='stock':
    tip=dst[k] if not k else stock_step(tt[-1],dst[k],sc[k],A['caps'],m);d=tip-p;rot=look(d);ins=norm(d);jaw=x['jaw'];valid=True;stat='model'
   else:
    r=eng[mode][k];rot=R.from_quat([float(r[h]) for h in ('qx','qy','qz','qw')]);ins=float(r['insertion']);jaw=float(r['jaw']);tip=np.array([float(r[h]) for h in ('tipx','tipy','tipz')]);valid=r['safe']=='True';stat=r['status']
   if valid and ds(tip,p+rot.apply([0,0,ins]))>3e-7:raise ValueError('off-port accepted pose')
   paths.append([] if mode=="stock" else [[float(u) for u in s.split(":")] for s in r.get("path","").split("|") if s]);statuses.append(stat);safe.append(valid);tt.append(tip);qq.append(rot);ii.append(ins);jj.append(jaw)
   if valid and geometric:v,rawv,who=signed(rot,ins,jaw,sc[k],x['permit']);c.append(v);raw.append(rawv);ids.append(who)
   else:c.append(float('nan'));raw.append(float('nan'));ids.append('')
  tt=np.array(tt);safe=np.array(safe);c=np.array(c);raw=np.array(raw);movement=np.diff(dst,axis=0);actual=np.diff(tt,axis=0);pairs=safe[1:]&safe[:-1];lenwant=norm(movement);mov=lenwant>1e-9;den=lenwant.sum();progress=np.clip((actual*unit(movement)).sum(1),0,lenwant);qualprogress=100*progress[pairs].sum()/max(1e-12,den);errors=norm(tt-dst);stage=np.array([z['stage'] for z in f]);markset={z['mark'] for z in f if z['mark']};reached=sum(any(safe[i] and z['mark']==s and norm(tt[i]-np.array(z.get('landmark_xyz',z['tip'])))<=.0025 for i,z in enumerate(f)) for s in markset); span=0;globworst='';interval_count=0;sample_count=0;rawpeak=0
  if geometric:
   # Endpoint transforms compose as fixed-port slerp, linear insertion/jaw. Independently bound motion of *every* capsule point, incl. mobile anatomy. Conservative Hausdorff bound controls adaptive midpoint checks.
   rmax=max(max(norm(np.array(a['a'])),norm(np.array(a['b'])))+a['r']+2*norm(np.array(a['h']))*abs(a['ang']) for a in pt); jl=max(max(norm(np.array(a['a'])-a['h']),norm(np.array(a['b'])-a['h']))*abs(a['ang']) for a in pt); radii={n:float(np.max(norm(m[n].v))) for n in obsnames};
   for k in range(1,frames):
    if not pairs[k-1]:continue
    interval_count+=1;z=f[k];ob0=sc[k-1];ob1=sc[k];p0=f[k-1]['permit'];p1=z['permit'];
    # Each change to permit/center is discontinuous permission, so clearance certificate uses no exception for that interval. Report accepted permitted contacts separately.
    same=p0==p1;permit=p1 if same else ['', [0,0,0],0,0];v0=c[k-1] if same else raw[k-1];v1=c[k] if same else raw[k];
    knots=[(0,qq[k-1],ii[k-1],jj[k-1],v0)]
    for knot in paths[k]:
     u,qx,qy,qz,qw,il,jl2=knot;r=R.from_quat([qx,qy,qz,qw]);ob=interp(ob0,ob1,u);val,_,_=signed(r,il,jl2,ob,permit);knots.append((u,r,il,jl2,val));sample_count+=1
    knots.append((1,qq[k],ii[k],jj[k],v1));organ=max(ds(ob0[n][0],ob1[n][0])+(ob0[n][1].inv()*ob1[n][1]).magnitude()*radii[n] for n in obsnames)
    if tr.get('pivot') is not None:
     n='gallbladder';pp=np.array(tr['pivot']);u0,r0=ob0[n];u1,r1=ob1[n];org0=r0.inv().apply(pp-u0);org1=r1.inv().apply(pp-u1);organ=max(organ,norm(org1-org0)+(r0.inv()*r1).magnitude()*(radii[n]+max(norm(org0),norm(org1))))
    for (t0,q0,i0,j0,c0),(t1,q1,i1,j1,c1) in zip(knots,knots[1:]):
     di=i1-i0;dj=j1-j0;angle=(q0.inv()*q1).magnitude();L=angle*(max(i0,i1)+rmax)+abs(di)+abs(dj)*jl+organ*(t1-t0)+2e-9
     def at(u):
      g=t0+(t1-t0)*u;q=qblend(q0,q1,u);ins=i0+di*u;jaw=j0+dj*u;return q,ins,jaw,interp(ob0,ob1,g)
     def clearance(u):
      q,ins,jaw,ob=at(u);return signed(q,ins,jaw,ob,permit)[:2]
     def continuous_permit(u,pad):
      if not permit[0]:return False
      q,ins,jaw,_=at(u);tip=p+q.apply([0,0,ins]);center=np.array(permit[1]);lands=[]
      for v in pt:
       if not v['land']:continue
       h=np.array(v['h']);jr=R.from_rotvec([v['ang']*jaw,0,0]);ends=tip+q.apply(h+jr.apply(np.array([v['a'],v['b']])-h))-center
       if max(norm(ends))+v['r']+pad>min(.012,permit[2]):return False
       lands.append(ends)
      if len(lands)!=2:return False
      n=unit(lands[0].mean(0)-lands[1].mean(0));return np.min(lands[0]@n)>pad and np.max(lands[1]@n)<-pad
     def interval(a,b,sa,sb,depth):
      nonlocal mid_hits,ambig,observed,mxdeep,worstbound,sample_count
      va,ra=sa;vb,rb=sb;motion=L*(b-a)/2;u=.5*(a+b);base=min(ra,rb);e=.00015 if base<=0 else 3e-8;lb=base-motion-e
      if lb<0 and (va>ra or vb>rb) and continuous_permit(u,motion+3e-8):
       base=min(va,vb);lb=base-motion-e
      bad=min(va,vb)<-.00001
      if lb>=0 or motion<(.001 if bad else .00008) or depth>=12:
       observed+=int(bad);ambig+=int(lb<0 and not bad);mxdeep=max(mxdeep,0,-min(va,vb));worstbound=max(worstbound,0,-lb);return
      sc=clearance(u);sample_count+=1
      if sc[0]<-.00001 and va>=0 and vb>=0:mid_hits+=1
      interval(a,u,sa,sc,depth+1);interval(u,b,sc,sb,depth+1)
     interval(0,1,clearance(0),clearance(1),0)
   if np.any(np.isfinite(c)):
    kk=np.nanargmin(c);globworst=ids[kk];mxdeep=max(mxdeep,max(0,-c[kk]));rawpeak=max(0,-np.nanmin(raw))
  attr=lambda x,default='':float(x) if np.isfinite(x) else default
  vel=actual/np.maximum(dt,1e-12)[:,None];truth=movement/np.maximum(dt,1e-12)[:,None];slide=(stage[1:]=='slide')&(stage[:-1]=='slide')&pairs;hold=(stage=='hold')&safe;noise=(stage=='noise')&safe
  def RMS(arr):return np.sqrt(np.mean(np.sum(arr*arr,axis=-1))) if len(arr) else np.nan
  vnoise=vel-truth;adj=slide[1:]&slide[:-1];jumps=np.diff(vnoise,axis=0)[adj];
  lateral=0.;tag=np.flatnonzero(stage=='slide');
  if len(tag)>1:
   ai,bi=tag[0],tag[-1];delt=dst[bi]-dst[ai];lateral=(tt[bi]-tt[ai])@unit(delt)/norm(delt)*100 if safe[ai] and safe[bi] else 0
  mxerr=np.nanmax(errors[safe]) if safe.any() else np.nan
  # Residual jitter = accepted posture RMS centered per interval. A constant bias produces zero jitter but shows up in lag and task reach.
  item=dict(trial=tr['name'],mode=mode,frames=frames,unsafe=int(np.sum(~safe)),coverage_pct=100*safe.mean(),desired_travel_mm=den*1000,progress_pct=qualprogress,marks_hit=reached,marks_total=len(markset),p95_lag_mm=attr(np.quantile(errors[safe],.95)*1000 if safe.any() else np.nan),peak_lag_mm=attr(mxerr*1000),last_error_mm=attr(errors[-1]*1000) if safe[-1] else '',slide_progress_pct=round(lateral,4) if len(tag)>1 else '',hold_rms_mm=attr(RMS(tt[hold]-tt[hold].mean(0))*1000) if hold.any() else '',noise_rms_mm=attr(RMS(tt[noise]-tt[noise].mean(0))*1000) if noise.any() else '',slide_residual_vel_jump_rms_mm_s=attr(RMS(jumps)*1000),peak_velocity_jump_mm_s=attr(np.max(norm(np.diff(vel,axis=0))[pairs[1:]&pairs[:-1]])*1000 if np.any(pairs[1:]&pairs[:-1]) else np.nan),peak_forbidden_depth_mm=(mxdeep*1000 if geometric and safe.any() else ''),worst_interval_bound_mm=(worstbound*1000 if geometric and safe.any() else ''),peak_raw_depth_mm=(rawpeak*1000 if geometric and safe.any() else ''),crossing_mid_only=mid_hits,uncertain_leaves=ambig,assessed_intervals=interval_count,mid_evals=sample_count,worst_region=globworst,statuses=';'.join(k+':'+str(v) for k,v in sorted(collections.Counter(statuses).items())))
  total.append(item)
  for k in range(frames):
   if k%max(1,int(round(frames/18))) and k!=frames-1:continue
   outtrace.append(dict(trial=tr['name'],mode=mode,t=t[k],accepted=int(safe[k]),stage=stage[k],want_xyz_mm=' '.join(f'{v*1000:.3f}' for v in dst[k]),accepted_xyz_mm=' '.join(f'{v*1000:.3f}' for v in tt[k]) if safe[k] else '',forbidden_depth_mm=f'{max(0,-c[k])*1000:.4f}' if np.isfinite(c[k]) else '',status=statuses[k]))
 return total,outtrace
