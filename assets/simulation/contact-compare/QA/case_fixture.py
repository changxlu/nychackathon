"""Immutable case_001 inputs. Runtime: Import glTF positions once, X reflected; metres throughout."""
from pathlib import Path
import hashlib,json,urllib.request,math
import numpy as np, trimesh, igl
from scipy.spatial.transform import Rotation as R
PIN='085ad4827a785312d4a93ff40032489aef0cbb1d'
HERE=Path(__file__).resolve().parent
NAMES=['liver','gallbladder','cystic_duct','cystic_artery','common_bile_duct','common_hepatic_duct','right_hepatic_artery']
FLIP=np.array([-1.,1.,1.]);Y=np.array([0.,1.,0.]); Z=np.array([0.,0.,1.]); I=R.identity()
def norm(x):return np.linalg.norm(x,axis=-1)
def unit(x):return x/np.maximum(norm(x)[...,None],1e-20)
def ease(t):t=np.clip(t,0,1);return t*t*(3-2*t)
def look(d):
 z=unit(d); x=unit(np.cross(Y,z)); y=np.cross(z,x);return R.from_matrix(np.column_stack([x,y,z]))
def sha(b):return hashlib.sha256(b).hexdigest()
def inputs(cache):
 ids=json.loads((HERE/'inputs.json').read_text());cache.mkdir(parents=True,exist_ok=True)
 for f,rec in ids.items():
  p=cache/f
  if not p.exists():
   url=('https://media.githubusercontent.com/media/' if f.endswith('.glb') else 'https://raw.githubusercontent.com/')+f'changxlu/nychackathon/{PIN}/assets/case_001/{f}'
   b=urllib.request.urlopen(url,timeout=60).read();assert sha(b)==rec['sha256'];p.write_bytes(b)
  b=p.read_bytes();assert len(b)==rec['bytes'] and sha(b)==rec['sha256'],f'{p} wrong size/hash; do not continue'
 return {Path(f).stem:Mesh(cache/f) for f in ids if f.endswith('.glb')},json.loads((cache/'step_targets.json').read_text())
class Mesh:
 def __init__(self,path):
  m=trimesh.load(path,force='scene',process=False).to_mesh();assert path.stem not in NAMES or (m.is_watertight and m.is_winding_consistent and m.volume>0)
  self.v=np.ascontiguousarray(m.vertices*FLIP);self.vmin=self.v.min(0);self.vmax=self.v.max(0);self.f=np.ascontiguousarray(m.faces[:,[0,2,1]],dtype=np.int64);self.bvh=igl.AABB();self.bvh.init(self.v,self.f);self.wn=igl.FastWindingNumberBVH();self.wn.init(self.v,self.f)
 def surfaces(self,points):
  p=np.ascontiguousarray(np.atleast_2d(points));d,_,q=self.bvh.squared_distance(self.v,self.f,p);return np.sqrt(d),q
 def sdf(self,points):
  p=np.ascontiguousarray(np.atleast_2d(points));d,_=self.surfaces(p);w=self.wn.winding_number(p);return np.where(np.abs(w)>.5,-d,d)
 def any_ray(self,a,b):
  hits=self.bvh.intersect_ray(self.v,self.f,np.atleast_2d(a),np.atleast_2d(b-a))[0];return any(1e-7<h[1]<1-1e-7 for h in hits)
def axis(v):return np.linalg.eigh(np.cov(v.T))[1][:,-1]
def centerline(v):
 # TubeModel.FitCentreline: 24 Gaussian stops, five arc reparameterizations, end extensions.
 k=24; t=(v-v.mean(0))@axis(v); t=(t-t.min())/np.ptp(t);u=np.linspace(0,1,k)
 for it in range(6):
  w=np.exp(-.5*((t[:,None]-u)*k)**2);p=(w.T@v)/w.sum(0)[:,None]
  d=np.diff(p,axis=0);l=norm(d);c=np.r_[0,np.cumsum(l)]
  if it<5:
   s=np.clip(((v[:,None]-p[:-1])*d).sum(2)/(l*l),0,1);h=p[:-1]+s[:,:,None]*d;j=np.argmin(norm(h-v[:,None]),axis=1);t=(c[j]+s[np.arange(len(v)),j]*l[j]);t=(t-t.min())/np.ptp(t)
 a=unit(p[0]-p[3]);b=unit(p[-1]-p[-4]);p=np.vstack([p[0]+a*max(0,max((v-p[0])@a)),p,p[-1]+b*max(0,max((v-p[-1])@b))]);c=np.r_[0,np.cumsum(norm(np.diff(p,axis=0)))];return np.stack([np.interp(np.linspace(0,c[-1],k+1),c,p[:,i]) for i in range(3)],axis=-1)
def anatomy(mesh,tgt):
 gb=mesh['gallbladder'].v;ln=[centerline(mesh[n].v) for n in NAMES[2:4]]
 for j,l in enumerate(ln):
  if min(norm(gb-l[0]))>min(norm(gb-l[-1])):ln[j]=l[::-1]
 pivot=(ln[0][0]+ln[1][0])/2;c=gb.mean(0);a=axis(gb);s=(gb-c)@a;i,j=np.argmin(s),np.argmax(s)
 if norm(gb[i]-pivot)<norm(gb[j]-pivot):a=-a;s=-s;i,j=j,i
 fundus=gb[i];rot=R.from_rotvec(unit(np.cross(fundus-pivot,np.array(tgt['sight']['pull_dir'])*FLIP))*np.deg2rad(tgt['sight']['pull_deg']));caps=[];span=np.ptp(s)/3
 for k in range(3):
  lo=s.min()+span*k;sv=gb[(s>=lo)&(s<=lo+span)];cc=sv.mean(0);d=sv-cc;r=np.mean(norm(d-(d@a)[:,None]*a));side=cc-c-a*((cc-c)@a);mid=c+a*(lo+span/2)+side;half=max(0,span-r)/2;caps.append([mid-a*half,mid+a*half,r])
 off=np.array([.05,-.10,-.05]);sider=unit(np.cross(Y,-off));offs=[off]+[R.from_rotvec(unit(off)*np.deg2rad(ang)).apply(R.from_rotvec(sider*np.deg2rad(deg)).apply(off)) for deg in range(5,31,5) for ang in range(0,360,45)];best=100
 for ofs in offs:
  blocked=sum(mesh['liver'].any_ray(pivot+ofs,p) for l in ln for p in l[::6]);
  if blocked<best:best=blocked;chosen=ofs
  if best==0:break
 camera=pivot+chosen;rotcam=look(-chosen);home=pivot+rotcam.apply([.035,-.012,-.035]);lh=pivot+rotcam.apply([-.035,-.012,-.035]);
 # During Scene.Build context has not been hidden. Compare pre/post nudge; this case's nudges are driven by the soft context organs, not target tubes.
 def push(p):
  for _ in range(10):
   if min(mesh[n].surfaces(p)[0][0] for n in ['liver','colon','pancreas','duodenum','stomach'])>.006:break
   p=p-.002*unit(-chosen)
  return np.clip(p,pivot-[.06,.05,.06],pivot+[.06,.05,.06])
 home=push(home);lh=push(lh);port=pivot+[.1,-.02,-.12];lport=pivot+[-.1,-.04,-.12];return dict(pivot=pivot,port=port,lport=lport,home=home,lhome=lh,fundus=fundus,rot=rot,orgpos=pivot-rot.apply(pivot),camera=camera,blocked=best,caps=caps)
def parts(tool):
 # Procedural shape: finite shaft + two individually articulated lands enclosing cross-section diagonals.
 # Roots at tip. Host's actual extracted/certified envelope can replace this matched envelope (not presumed identical).
 L={'scissors':.012,'clip_applier':.010,'grasper':.010}[tool];out=[dict(a=[0,0,-L-.30],b=[0,0,-L],r=.002,id=0,land=False,h=[0,0,0],ang=0)]
 for s in [1,-1]:
  x=s*.0004 if tool=='scissors' else 0;y=s*.0006 if tool=='clip_applier' else 0
  h=[x,y,-L];r,ang={'scissors':(np.hypot(.0003,.0011),24),'clip_applier':(np.hypot(.0011,.00035),14),'grasper':(np.hypot(.0015,.0006),28)}[tool]
  out.append(dict(a=h,b=[x,y,0],r=float(r),id=len(out),land=True,h=h,ang=float(np.deg2rad(-s*ang))))
 return out
