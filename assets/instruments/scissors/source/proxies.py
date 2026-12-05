"""Build separate rigid gross proxies and *non-solid* finite analytic query surfaces (all geometry in mm internally)."""
from build import *
from scipy.spatial import ConvexHull
IDQ=[0,0,0,1];IDT=dict(position_m=[0,0,0],rotation_xyzw=IDQ)
def convex(points):return tr.convex.convex_hull(np.asarray(points),qhull_options='Qt')
def cyl(a,b,r,N=10):return tr.creation.cylinder(r,sections=N,segment=np.array([a,b]))
def back(t,sign):
 fn=normed(np.cross(t[:,1]-t[:,0],t[:,2]-t[:,0]));ids=np.where((fn[:,1]*sign>.75) & (np.ptp(t[:,:,0],axis=1)>.17)&(t[:,:,2].min(1)<ACTIVE_Z[1])&(t[:,:,2].max(1)>ACTIVE_Z[0]))[0];return [(int(i),clip(t[i],2,*ACTIVE_Z)) for i in ids]
def ray_section(t,x,z):
 zs=[clip(a,2,z,z) for a in t if a[:,2].min()<=z<=a[:,2].max()];ys=[clip(a,0,x,x) for a in zs if a[:,0].min()<=x<=a[:,0].max()];points=np.vstack([q for q in ys if len(q)]);return np.min(points[:,1]),np.max(points[:,1])
def framepath(k):return 'scissors_root/scissors_'+k

def main():
 full=ROOT/'models/scissors.glb';lod=ROOT/'models/scissors_lod.glb';g,parts=getmeshes(full);S=surfaces(parts);wr=GLB('scissors_proxy_reference_root');C=ROOT/'companion';C.mkdir(exist_ok=True);regs=[];proxies=[]
 M=[wr.material(n,c,mt,r,d) for n,c,mt,r,d in [('scissors_passive_gross_reference',[.12,.21,.29],.1,.6,False),('scissors_active_land_reference',[.95,.36,.035],0,.62,True),('scissors_passive_back_reference',[.06,.57,.71],0,.62,True)]]
 carriers={k:wr.node('reference_scissors_'+k,t=[0,0,.33] if ('jaw' in k or k=='hinge') else None) for k in ['shaft','jaw_left','jaw_right','hinge','handle']}
 def solid(name,parent,m,role):
  assert m.is_volume and m.is_convex,(name,m.is_volume,m.is_convex);nx='scissors_proxy_'+name;wr.part(nx,normals_split(m.vertices,m.faces,.80),M[0],parent=carriers[parent]);proxies.append({'proxy_node':nx,'visual_parent_path':framepath(parent),'visual_parent_from_proxy_mesh':IDT,'mesh_units':'m','class':'passive_gross_solid','shape':'convex mesh','role':role,'active_for_cut':False})
 def label(side,classn,ps):
  name='scissors_label_'+classn+'_'+side;parent='jaw_'+side;vs=[];fs=[];ns=[];pp=[]
  for sourceid,poly in ps:
   ix=[]
   for i in range(1,len(poly)-1):
    t=np.array([poly[0],poly[i],poly[i+1]]);norm=np.cross(t[1]-t[0],t[2]-t[0]);
    if np.linalg.norm(norm)<1e-10:continue
    n=norm/np.linalg.norm(norm);ix.append(len(fs));fs.append(np.arange(3)+len(vs));vs.extend(t);ns.extend([n]*3)
   if ix:pp.append(dict(visual_primitive=0,visual_triangle_index=sourceid,proxy_triangle_indices=ix,polygon_jaw_local_m=(poly*.001).tolist()))
  isact=classn=='active_edge';vs,fs,ns=fold_normals(np.array(vs),np.array(ns));wr.part(name,(vs,fs,ns),M[1 if isact else 2],parent=carriers[parent]);r={'region_id':f'sc.{classn}.{side}.v1','proxy_node':name,'class':'active_cutting_land' if isact else 'passive_noncutting_back','visual_parent_path':framepath(parent),'visual_parent_from_proxy_mesh':IDT,'solid_collider':False,'query_only':True,'active_for_cut':isact,'finite_boundary_rule':'clipped triangle polygons; no radius inflation, no extrapolation past either end or across opposite solid. Key by IDs, never by color.','triangles':len(fs),'triangle_source_map':pp};regs.append(r)
 solid('sleeve','shaft',cyl([0,0,.02],[0,0,326.35],2.35,12),'inscribed broad contact; stops before clevis opening')
 for sg,name in [(1,'pos'),(-1,'neg')]:
  m=tr.creation.box([.50,1.20,2.25]);m.apply_translation([sg*1.62,0,327.51]);solid('fork_'+name,'shaft',m,'short fixed cheek pad; does not bridge bypass slot')
 solid('pin','hinge',cyl([-2.1,0,0],[2.1,0,0],.59,12),'fixed pin broad phase only; intentionally undersized')
 solid('grip_barrel','handle',cyl([0,-.3,-35],[0,0,-.03],3.15,12),'proximal barrel; never active')
 solid('thumb_arm','handle',cyl([0,-3,-31],[0,-12.5,-54],2.0,8),'proximal handle arm')
 solid('finger_arm','handle',cyl([0,-4.7,-22.3],[0,-35,-31.6],2.1,8),'proximal handle arm')
 # Open ring channel: convex chords, never a solid through the opening. Same fixed parent only.
 for name,y,z,ay,az,tilt,rad in [('thumb',-15,-67,11.8,15,-18,2.00),('finger',-49,-33,12,17,27,2.00)]:
  u=np.radians(tilt);a=np.array([0,np.cos(u),np.sin(u)]);b=np.array([0,-np.sin(u),np.cos(u)]);orig=np.array([0,y,z]);N=12;pp=[orig+ay*np.cos(2*np.pi*i/N)*a+az*np.sin(2*np.pi*i/N)*b for i in range(N)]
  for i in range(N):solid(f'{name}_ring_{i:02}', 'handle',cyl(pp[i],pp[(i+1)%N],rad,6),'one passive ring chord; does not fill finger hole')
 for side,sgn in SIDES.items():
  t,active=S[side];label(side,'active_edge',active);label(side,'passive_back',back(t,sgn));vv,ff,_=jaw_of(parts,side);whole=mf(vv,ff)
  for i,(za,zb) in enumerate([(2.55,5.9),(5.92,9.3),(9.32,12.3),(12.32,15),(15.02,17.25)]):
   pts=[]
   for z in [za,zb]:
    for x in np.array([.14,.50])*sgn:
     lo,hi=ray_section(t,x,z)
     for w in [.40,.68]:pts.append([x,lo+(hi-lo)*w,z])
   m=convex(pts);outside=(mf(m.vertices,m.faces)-whole).volume();assert outside<1e-7,(side,i,outside);solid(f'blade_core_{side}_{i:02}','jaw_'+side,m,'inscribed passive collision core; NOT the cutting surface')
 outfile=C/'proxy_reference.glb';wr.save(outfile);hdr={'schema_version':1,'tool':'scissors','units':'m','authored_basis':'glTF RH; +Z distal +Y up +X transverse','full_sha256':sha(full),'lod_sha256':sha(lod),'proxy_reference_sha256':sha(outfile),'rig_mode':'Reference carrier hierarchy replicates full model rest. Instantiate under real visual parents with the listed parent-local identity (vertices already have local offsets). DO NOT retain the proxy carrier root plus its hinge translations a second time.'}
 spec=dict(hdr,description='Reference geometry. Import detached, hidden and disabled by default. Use gross entries only as optional convex passive contact proxies; do not create colliders for surface labels. No active logic, contact offset, forces or triggers supplied.',self_filter='Ignore the whole instrument against itself. Adjoining inscribed chords, barrel and grip arms on their same stationary handle carrier may overlap intentionally; they are a single compound. Separate shaft/pin/moving jaws tested in sweep.',proxy_entries=proxies,labels=[{k:v for k,v in r.items() if k!='triangle_source_map'} for r in regs],counts={'passive_convex_solids':len(proxies),'non_solid_labels':len(regs),'active_labels':2,'passive_back_labels':2},coverage_limits='Gross approximations: no finger-hole fill, hinge bore is not a collision interface, tip and edge contacts are NOT approximated by blade gross cores. Contact reference is exact finite mesh data, not a Unity action.')
 dump(C/'proxy_spec.json',spec);dump(C/'scissors_contact_reference.json',dict(hdr,coordinate_definition='Each polygon and winding is in its named visual jaw LOCAL coordinates, metres, before pose; all transforms rigid. Query exact clipped polygons. Triangle indexes zero-based in that visual primitive; use clipping even on indexed faces that extend outside patch.',default_external_target_ids=[],active_pair=['sc.active_edge.left.v1','sc.active_edge.right.v1'],exclusions='Blade backs, bevel outside the lands, tip beyond 17.7 mm, bearing, fork, shaft and handle never qualify as active cut contacts.',reference_only_gating='If B authors a new training adapter: require the same eligible simulated target on finite opposite active lands during a closing sweep. On missing/ambiguous registration disable this proposed edge-based result. No change to existing Scissors.SetClosed, guards, event taxonomy or training policy.',regions=regs));print(len(proxies),[(r['region_id'],r['triangles']) for r in regs],sha(outfile))
if __name__=='__main__':main()
