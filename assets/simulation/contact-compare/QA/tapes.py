"""Source-derived authored commands and separately labelled adversarial motions. No solver output used as input."""
from case_fixture import *
ZERO=np.zeros(3); UNPERM=('',ZERO,0.,0.)
def schedules(end,key):
 hz=60 if key=='spike' else int(key);t=[0.];injected=False
 while t[-1]<end-1e-9:
  dt=1/hz
  if key=='spike' and not injected and t[-1]>=.55-1e-8:dt=.115;injected=True
  t.append(min(end,t[-1]+dt))
 return t

def make(mesh,T,A,profiles):
 s=T['steps'];H=A['home'];P=A['port'];left=A['lport'];den=M=lambda x:np.asarray(x)*FLIP
 rest=(ZERO,I); gbturn=(A['orgpos'],A['rot']);trials=[]
 def tape(case,role,key,tool,port,ids,end,func):
  times=schedules(end,key);out=[]
  for n,t in enumerate(times):
   p,jaw,org,permit,stage,land=func(t);vec=p-port;q=look(vec).as_quat();obs=[org if k=='gallbladder' else rest for k in ids];out.append(dict(t=t,dt=times[n]-times[n-1] if n else 0.,q=q.tolist(),ins=norm(vec),jaw=jaw,tip=p.tolist(),obs=[[v.tolist(),r.as_quat().tolist()] for v,r in obs],permit=[permit[0],np.asarray(permit[1]).tolist(),*permit[2:]],stage=stage,mark=land))
  trials.append(dict(name=f'{case}_{key}',case=case,role=role,hz=key,port=port.tolist(),tool=tool,parts=profiles[tool],obstacles=ids,pivot=(A["pivot"].tolist() if case=="retract" else None),frames=out))
 def seq(name,key,tool,marks,dur,hold):
  extends=len(marks)*(dur+hold);p0=H
  def fn(t):
   k=min(len(marks)-1,int((t+1e-10)/(dur+hold)));local=t-k*(dur+hold);id1,tar=marks[k];start=marks[k-1][1] if k else p0;w=ease(local/dur);p=start+w*(tar-start);return p,1.,gbturn,(id1,tar,.006,.0006),'move' if local<dur-1e-8 else 'dwell',f'{k+1}:{id1}' if local>=dur-1e-8 else ''
  tape(name,'#188 authored targets',key,tool,P,NAMES,extends,fn)
 for key in ['30','60','90','spike']:
  seq('divide',key,'scissors',[(s[k]['structure'],M(s[k]['cut']['pos'])) for k in ('divide_duct','divide_artery')],1.6,1.1)
 marks=[];gb=mesh['gallbladder'];aa=axis(gb.v);ext=gb.v[np.argsort(gb.v@aa)[[0,-1]]];neck=ext[np.argmin(norm(ext-A['pivot']))]
 for n in ['cystic_duct','cystic_artery']:
  l=centerline(mesh[n].v)
  if min(norm(gb.v-l[0]))>min(norm(gb.v-l[-1])):l=l[::-1]
  cd=np.r_[0,np.cumsum(norm(np.diff(l,axis=0)))];cd=cd/cd[-1]
  for s0 in [.3,.5,.7]:marks.append((n,np.array([np.interp(s0,cd,l[:,k]) for k in range(3)])))
 li=mesh['liver'];yd=1-2*(np.arange(64)+.5)/64;rad=np.sqrt(1-yd*yd);phi=np.pi*(3-np.sqrt(5))*np.arange(64);d=np.column_stack((rad*np.cos(phi),yd,rad*np.sin(phi)));tn=np.cross(li.v[li.f[:,1]]-li.v[li.f[:,0]],li.v[li.f[:,2]]-li.v[li.f[:,0]])
 for s0 in [.72,.82,.92]:
  pt=A['fundus']*(1-s0)+neck*s0;ray=li.bvh.intersect_ray(li.v,li.f,np.tile(pt,(64,1)),d);valid=[(t,pt+d[i]*t) for i,rows in enumerate(ray) for tri,t,_,_ in rows if 0<t<.04 and tn[tri]@d[i]<0];h=min(valid,key=lambda x:x[0])[1] if valid else pt+.02*unit((li.vmin+li.vmax)/2-pt);pts=[]
  for aa,bb,r in A['caps']:
   vv=bb-aa;mid=aa+np.clip((h-aa)@vv/max(vv@vv,1e-18),0,1)*vv;delta=h-mid;pts.append(mid+unit(delta)*min(norm(delta),r))
  c=min(pts,key=lambda q:norm(h-q));marks.append(('gallbladder',A['orgpos']+A['rot'].apply(c)))
 seq('clear','60','hook',marks,1.,.70)
 seq('clip','60','clip_applier',[(s[k]['structure'],M(mark['pos'])) for k in ('clip_duct','clip_artery') for mark in s[k]['clips']],1.3,.70)
 def retract(t):
  f=A['fundus'];u=ease((t-2.5)/3.5);r=R.from_rotvec(A['rot'].as_rotvec()*u);gb=A['pivot']+r.apply(f-A['pivot']);tip=(1-ease(t/2))*A['lhome']+ease(t/2)*f if t<2 else gb;return tip,1.,(A['pivot']-r.apply(A['pivot']),r),('gallbladder',gb,.006,.0006),'turn' if t>2.5 else 'approach','fundus' if 2<=t<=2.5 or t>5.9 else ''
 tape('retract','#188 authored moving fundus','60','full_grasper',left,NAMES,6.,retract)
 # Supplement: target front face where original cut line FIRST meets the actual liver.
 target=M(s['divide_duct']['cut']['pos']);d=unit(target-P);li=mesh['liver'];hits=li.bvh.intersect_ray(li.v,li.f,P[None],d[None])[0];it,ds,_,_=min((h for h in hits if h[1]>0),key=lambda h:h[1]);surface=P+d*ds;tri=li.v[li.f[it]];normal=unit(np.cross(tri[1]-tri[0],tri[2]-tri[0]));assert normal@d<0;side=unit(np.cross(normal,Y));start=surface+normal*.01
 for key in ['30','60','90','spike']:
  def slide(t):
   if t<=.6:p=start+ease(t/.6)*(-normal*.013);stage='press'
   elif t<=1.45:p=surface-normal*.003+side*.013*ease((t-.6)/.85);stage='slide'
   elif t<=2.0:p=surface-normal*.003+side*.013;stage='hold'
   else:p=surface-normal*.003+side*.013+normal*.015*ease((t-2)/.6);stage='release'
   return p,1.,rest,UNPERM,stage,('release' if t>=2.55 else '')
  tape('slide_hold','supplement: same original port, local actual liver',key,'scissors',P,['liver'],2.6,slide)
 # Prescribe a fixed-port fast lateral step plus short oscillation; same tool and original liver. A frame-spike can skip the 50-ms transition.
 for key in ['30','60','90','spike']:
  def fast(t):
   if t<.55:delta=0
   elif t<.585:delta=.034*ease((t-.55)/.035)
   else:delta=.034
   p=start+side*(delta+(.001*np.sin(2*np.pi*14*t) if .72<t<1.16 else 0));return p,1.,rest,UNPERM,'step' if t<.72 else ('noise' if t<1.16 else 'hold'),'recovery' if t>1.24 else ''
  tape('rotation','supplement: rapid fixed-port turn and 14 Hz oscillation',key,'scissors',P,['liver'],1.35,fast)
 # Moving anatomy onto a stationary tool; obstacle-only, no frozen-scene fake pass. Keep a nonzero moving interval, previous pose provided every frame.
 def moving(t):
  tip=A['fundus']+unit(A['fundus']-A['pivot'])*.022;travel=unit(tip-A['fundus'])*.045*ease((t-.25)/.45);return tip,1.,(travel,I),UNPERM,'moving' if .25<t<.7 else 'hold',''
 tape('moving_organ','supplement: translated case gallbladder onto stationary tool','spike','scissors',left,['gallbladder'],.95,moving)
 # Forced sub-frame crossing on a closed real organ. Same tool command at both ends, neither endpoint overlaps. No collision exemption.
 q=look(start-P);center=np.mean(mesh['gallbladder'].v,axis=0);axial=start+q.apply([0,0,-.04]);side=q.apply([1,0,0]);sa=axial-center-.08*side;sb=axial-center+.08*side
 def transit(t):return start,1.,(sa if t<1e-9 else sb,I),UNPERM,'moving',''
 tape('between_frames','supplement: full case GB crosses held physical shaft during single 115ms tick','30','scissors',P,['gallbladder'],1/30,transit);trials[-1]['frames'][1]['t']=trials[-1]['frames'][1]['dt']=.115;trials[-1]['name']='between_frames_spike';trials[-1]['hz']='spike'
 # Positive control: a path to an actual authored artery cut site from its authored approach, not the #188 port. Only intended tube is enabled; tests gap and ~.6 mm exception, not full-scene reach.
 ct=s['divide_artery']['cut'];center=M(ct['pos']);direc=-unit(M(ct['approach']));pp=center-.08*direc;end=center+.0021*direc
 for permit in [True,False]:
  def cut(t):
   p=center+direc*(-.012+.0141*ease(t/.75));jaw=1-.42*ease((t-.85)/.35);return p,jaw,rest,('cystic_artery',center,.006,.0006) if permit else UNPERM,'close' if t>.85 else 'approach','opposed_lands' if t>1.18 else ''
  tape('intent_cut' if permit else 'intent_cut_nopermit','supplement: alternate port, target-only comparison','60','scissors',pp,['cystic_artery'],1.25,cut)
 # Isolate a *true* permit distinction. Independently chosen transverse artery approach from a small orientation sweep. This is deliberately not the default port, and excludes other anatomy. Do not use it as default-case or comparative reach evidence.
 tan=unit(M(ct['tangent']));d=R.from_rotvec(tan*np.pi).apply(unit(np.cross(tan,Y)));pg=center-.09*d
 for enabled in [True,False]:
  def permitted(t):
   z=center+d*(-.012+.0145*ease(t/.75));jaw=.65*(1-ease((t-.85)/.48));return z,jaw,rest,('cystic_artery',center,.006,.0006) if enabled else UNPERM,'close' if t>.85 else 'approach','lands' if t>1.35 else ''
  tape('intent_bilateral' if enabled else 'intent_bilateral_nopermit','supplement: transverse target-only artery, pre-open .65; discriminating shallow local-permit control','30','scissors',pg,['cystic_artery'],1.5,permitted)
 # Geometric feasibility control: opposed *hashed full grasper* lands close around the tapered fundus on a separately labelled pole approach. Only GB active; no claim that #188 closed a jaw or used this port.
 fund=A['fundus'];d=unit(A['pivot']-fund);pg=fund-.095*d
 for enabled in [True,False]:
  def grasp(t):
   p=fund+d*(-.014+.020*ease(t/.90));jaw=1.-.6*ease((t-.95)/.55);return p,jaw,rest,('gallbladder',fund,.006,.0006) if enabled else UNPERM,'close' if t>.95 else 'approach','opposed_lands' if t>1.5 else ''
  tape('intent_grasp' if enabled else 'intent_grasp_nopermit','supplement: pole approach, GB only; no synthesized task action','60','full_grasper',pg,['gallbladder'],1.6,grasp)
 return trials
