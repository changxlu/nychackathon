"""Numeric release gates against exported GLBs (not a Unity/physics test)."""
from build import *
from meshlib import *
import csv,itertools
from collections import defaultdict

def wr_csv(path,rows):
 with open(path,'w') as fp:
  w=csv.DictWriter(fp,fieldnames=list(rows[0]),lineterminator='\n');w.writeheader();w.writerows(rows)

def mesh_audit(k,values,open_label=False):
 v,f,n=values;m=unit_mesh(v,f);a=m.area_faces.min();ln=np.abs(np.linalg.norm(n.astype('d'),axis=1)-1).max();assert np.isfinite(v).all() and np.isfinite(n).all() and a>1e-13 and ln<2e-5,(k,a,ln)
 if not open_label:assert m.is_volume and m.is_watertight and m.is_winding_consistent,(k,m.is_volume,m.is_watertight)
 return dict(triangles=len(f),bbox_local_mm=m.bounds.tolist(),euler_number=m.euler_number,min_triangle_area_mm2=a,max_unit_normal_residual=ln,watertight=bool(m.is_watertight),signed_volume_mm3=None if open_label else m.volume)

def angle(k,j):return -j*MAX if k.endswith('jaw_left') else j*MAX if k.endswith('jaw_right') else 0.
def posed(m,k,j):return m.rotate((angle(k,j),0,0)).translate([0,0,330 if ('jaw_' in k or 'hinge' in k) else 0])

def frames_and_profile(parts):
 C=ROOT/'companion';F=ROOT/'models/scissors.glb';L=ROOT/'models/scissors_lod.glb';Q=[0,0,0,1];Z=[0,0,330];T=lambda mm:(np.array(mm)*.001).tolist(); t=[]
 for j in [0,1]:
  pt=np.vstack([v@rotx(angle(k,j)).T+Z for k,(v,f,n) in parts.items() if 'jaw_' in k]);t.append(float(pt[:,2].max()))
 fr=[]
 def add(key,role,pos,source=None,note='',local=None):
  obj=dict(name='scissors_'+key,role=role,position_root_m=T(pos),rotation_local_to_root_xyzw=Q,source_node_path=None,mount_instructions=note)
  if source:obj.update(attachment_visual_path='scissors_root/scissors_'+source,position_in_attachment_m=T(local if local is not None else pos),rotation_local_to_attachment_xyzw=Q)
  fr.append(obj)
 add('tip_ref_closed','closed_tip_point',[0,0,t[0]],note='Fixed on the shaft axis in the farthest CLOSED blade vertex plane; not a physical edge or tissue point.')
 add('shaft_axis_origin','shaft_axis',[0,0,0],'shaft',note='+Z along shaft. Center of handle junction, root identity.')
 add('hinge_center','hinge_pivot',Z,'hinge',note='Fixed pin, axis +X. Both jaw sibling origins coincide; never add this translation to them.',local=[0,0,0])
 add('grip_reference','controller_grip',[0,-32,-50],note='Authored registration reference midway between nominal ring centers [0,-15,-67] and [0,-49,-33] mm. Orientation shaft-aligned; not measured hand calibration.')
 add('trocar_reference','trocar_pivot_reference',[0,0,163.25],note='Sidecar-only nominal center of straight 0..326.5 mm shaft interval. Not a case port or insertion recommendation.')
 from proxies import ray_section
 for side,sgn in SIDES.items():
  v,f,n=jaw_of(parts,side);lo,hi=ray_section(v[f],sgn*.12,12.5);pos=[sgn*.12,lo if sgn==1 else hi,12.5];add('edge_'+side+'_ref','moving_active_land_witness',(np.array(pos)+Z).tolist(),'jaw_'+side,note='Closed-pose witness on finite cutting land, not a whole-jaw contact point. Rotate local position about its own moving jaw. Axes align with jaw; use triangle winding for actual land normal.',local=pos)
 jd={'schema_version':1,'asset':'scissors.glb','asset_sha256':sha(F),'lod':'scissors_lod.glb','lod_sha256':sha(L),'reference_root':'scissors_root','coordinate_system':'right-handed glTF; metres; root +X transverse, +Y up, +Z distal. Quaternion XYZW frame-local to root; neutral scale 1.','rest_pose':'closed, absolute local identity on all nodes','frame_count':len(fr),'frames':fr};dump(C/'scissors_frames.json',jd)
 loose={'schema_version':1,'model':'scissors','asset_sha256':sha(F),'lod_sha256':sha(L),'cad_unit':'mm','glb_unit':'m','frame':jd['coordinate_system'],'hinge_center_mm':Z,'hinge_axis':[1,0,0],'closed_tip_ref_mm':[0,0,t[0]],'open_tip_ref_mm':[0,0,t[1]],'rest_pose':'closed','left_range_x_deg':[0,-22],'right_range_x_deg':[0,22],'ranges_from_rest':'Opening from closed; upper=left, both sibling pivots coincide; tip points lie on shaft axis in the actual farthest-vertex plane, not on an edge.','detailed_frames_member':'scissors_frames.json'};dump(ROOT/'frames.json',loose);dump(C/'frames.json',loose)
 profile={'schema_version':1,'profile_id':'scissors.rehearsal_rigid.v1','scope':'Optional asset-side bindings only. Not auto-loaded, no Unity component, no change to existing behavior or Contract 2. Training only.','tool_ids':['scissors'],'reference_commit':PIN,'assets':{'default':'scissors.glb','variants':[{'file':f.name,'sha256':sha(f),'rest_pose':'closed','default_controller':'manual_absolute_local_rotation','embedded_jaw_animation':None} for f in [F,L]],'loose_frames':'frames.json','loose_frames_sha256':sha(ROOT/'frames.json'),'companion_directory':'companion','full_frames_member':'scissors_frames.json','contact_member':'scissors_contact_reference.json','proxy_spec_member':'proxy_spec.json','proxy_visual_member':'proxy_reference.glb'},'mount':{'imported_semantic_root':'scissors_root','scale':[1,1,1],'tracking_anchor':'fixed closed reach plane on shaft axis; no equality with edge/tissue contact','authored_root_to_closed_tip_m':T([0,0,t[0]]),'tip_from_imported_visual_root':{'position_m':T([0,0,-t[0]]),'rotation_xyzw':Q},'hinge_in_tip_m':T([0,0,330-t[0]]),'raw_gltf_to_unity_position_diagonal':[-1,1,1],'raw_gltf_to_unity_quaternion_xyzw_component_factors':[1,-1,-1,1],'rule':'Let glTFast convert once; local +X rotation sign retained under MirrorX. Tip wrapper is identity, visual root gets negative reach offset. Never also move jaw pivots or use the alternative grip solve simultaneously.'},'input':{'telemetry':'j=0 closed; j=1 fully open','reset_jaw':1,'authored_jaw_at_load':0,'drive':'Clamp finite j, reject nonfinite; absolute local axis-angle about +X from identity rest. No incremental angles or secondary animation.','linear_deg_at_jaw_0_then_1':{'scissors_jaw_left':[0,-22],'scissors_jaw_right':[0,22]},'pose_table':'geometry/pose_gaps.csv'},'registration':{'root_from_asset_grip':{'position_m':[0,-.032,-.050],'rotation_xyzw':Q},'alternative_grip_solve':'world_from_root = world_from_device * device_from_asset_grip * inverse(root_from_asset_grip); calibrate per hand. Alternative to tip solve, not an extra offset.','scene_port':'No per-case port supplied; sidecar datum is an optional shaft station only.'},'contact':{'active_region_ids':['sc.active_edge.left.v1','sc.active_edge.right.v1'],'passive_back_region_ids':['sc.passive_back.left.v1','sc.passive_back.right.v1'],'gross_proxy_count':41,'external_targets_by_default':[],'physics_coefficients':None,'force_or_damage_threshold':None,'new_behavior_implemented':False,'proposed_adapter':'Gate any future cut on closing traversal and the same scenario-eligible external target reaching the two finite opposite land regions; reject back-only, entire-jaw and near-tip sphere hits. Do not emit an extra event on top of the legacy cut path.'},'binding_status':{'current_pinned_runtime':'Pinned Scissors.cs builds separate procedural 12 mm blades, independently offset hinges and 24° signed half-opening; 3 mm sphere 4.8 mm behind procedural tip. SetClosed refreshes nearest contact when the button closes before visual interpolation; guards/telemetry differ from any finite-edge adapter. These GLBs/JSON are not wired or runtime-tested.','warning':'Do not overwrite current scripts or equate nearest-sphere events with an edge sweep. B owns Unity, binding and any behavior validation. Preserve mesh names; instantiate proxy solids on separate carriers after SetVisual, which removes descendants’ colliders. Do not bind labels as solids.'},'sources':{'tool_spec':f'https://github.com/changxlu/nychackathon/blob/{PIN}/assets/instruments/TOOL_SPEC.md','runtime_scissors':f'https://github.com/changxlu/nychackathon/blob/{PIN}/unity/Assets/Scripts/Runtime/Instruments/Scissors.cs','runtime_base':f'https://github.com/changxlu/nychackathon/blob/{PIN}/unity/Assets/Scripts/Runtime/Instruments/InstrumentBase.cs'}};dump(ROOT/'physics_profile.json',profile);dump(C/'physics_profile.json',profile)

def main():
 C=ROOT/'companion';A=ROOT/'evidence';A.mkdir(exist_ok=True);F,L=[ROOT/'models'/n for n in ['scissors.glb','scissors_lod.glb']];P=C/'proxy_reference.glb';aud={};sweep=[];g,full=getmeshes(F);h,lod=getmeshes(L);assert g['nodes']==h['nodes'] and g['scenes']==h['scenes']; assert g['nodes'][0]=={'name':'scissors_root','children':[1,2,3,4,5]}
 for i,nd in enumerate(g['nodes']):
  assert nd.get('rotation',[0,0,0,1])==[0,0,0,1] and nd.get('scale',[1,1,1])==[1,1,1];n=nd['name'];assert nd.get('translation',[0,0,0])==([0,0,.330] if 'jaw_' in n or 'hinge' in n else [0,0,0]);
 for d in [g,h]:assert not any(k in d for k in ['animations','skins','textures']);assert all(not m.get('doubleSided',False) for m in d['materials']);
 pairsum={};Js=np.linspace(1,0,101);mindists={};cx=[]
 for pth,parts in [(F,full),(L,lod)]:
  audit={k:mesh_audit(k,v) for k,v in parts.items()};ct=sum(o['triangles'] for o in audit.values());assert ct<=(2500 if pth==L else 9008);aud[pth.name]=dict(sha256=sha(pth),visible_triangle_instances=ct,render_primitives_one_pass=len(audit),nodes=len(g['nodes']),parts=audit);sol={k:mf(v,f) for k,(v,f,n) in parts.items()};assert all(m.status()==md.Error.NoError for m in sol.values());rows=[];cache={};pairmins={}
  for j in Js:
   d={k:posed(m,k,j) for k,m in sol.items()}
   for k1,k2 in itertools.combinations(d,2):
    pk='|'.join([k1,k2]);moving='jaw' in pk
    if not moving and pk in cache:vol,gap=cache[pk]
    else:
     vol=(d[k1]^d[k2]).volume();gap=d[k1].min_gap(d[k2],.25)
     if not moving:cache[pk]=(vol,gap)
    assert abs(vol)<1e-8,(pth,j,k1,k2,vol);pairmins[pk]=min(pairmins.get(pk,1.),gap);rows.append(dict(tier=pth.stem,jaw=round(j,2),pair=pk,intersection_mm3=vol,minimum_distance_capped_at_0_25_mm=gap))
  sweep.extend(rows);mindists[pth.name]=pairmins;print(pth.name,ct,pairmins,flush=True)
 # Verify proxy bytes and explicit role families. Mesh nodes use parent-space vertices and no local translation.
 gp,pm=getmeshes(P);ps=json.loads((C/'proxy_spec.json').read_text());cs=json.loads((C/'scissors_contact_reference.json').read_text());pc={r['proxy_node']:r for r in ps['proxy_entries']};lab={r['proxy_node']:r for r in cs['regions']};assert set(pm)==set(pc)|set(lab);assert len(pc)==41 and len(lab)==4
 names={nd['name']:i for i,nd in enumerate(gp['nodes'])};pby={c:i for i,nd in enumerate(gp['nodes']) for c in nd.get('children',[])};psol=defaultdict(list)
 for k,(v,f,n) in pm.items():
  r=(pc|lab)[k];par=r['visual_parent_path'].split('/')[-1];assert not any(w in gp['nodes'][names[k]] for w in ['translation','rotation','scale','matrix']);cdn=gp['nodes'][pby[names[k]]];assert cdn['name']=='reference_'+par and cdn.get('translation',[0,0,0])==next(nd for nd in g['nodes'] if nd['name']==par).get('translation',[0,0,0]);ma=mesh_audit(k,(v,f,n),open_label=k in lab)
  if k in pc:
   m=unit_mesh(v,f);assert m.is_convex;psol[par].append(mf(v,f));continue
  assert not ma['watertight'] and r['solid_collider']==False;pv,pf,_=full[par];tri=pv[pf];sub=v[f];err=0;maxout=0.;
  for mapping in r['triangle_source_map']:
   tt=tri[mapping['visual_triangle_index']];ns=normed(np.cross(tt[1]-tt[0],tt[2]-tt[0]));vid=sub[mapping['proxy_triangle_indices']];d=np.abs((vid-tt[0])@ns).max();err=max(err,d);ids=np.array(mapping['proxy_triangle_indices']);assert all(np.sum(normed(np.cross(sub[ids,1]-sub[ids,0],sub[ids,2]-sub[ids,0]))*ns,axis=1)>.999999);pq=tr.triangles.closest_point(np.repeat(tt[None,:,:],len(vid)*3,axis=0),vid.reshape(-1,3));maxout=max(maxout,float(np.linalg.norm(pq-vid.reshape(-1,3),axis=1).max()));
  assert max(err,maxout)<3e-6,(k,err,maxout);cx.append(dict(region_id=r['region_id'],count=len(f),max_plane_residual_mm=err,max_visual_triangle_distance_mm=maxout,local_bounds_mm=ma['bbox_local_mm']))
 # Between named physics carriers, not among convex pieces on the same compound.
 D={par:md.Manifold.batch_boolean(vals,md.OpType.Add) for par,vals in psol.items()};proxymins={};cache={};mx=0
 for j in Js:
  d={k:posed(v,k,j) for k,v in D.items()}
  for a,b in itertools.combinations(d,2):
   pk='|'.join([a,b]);moving='jaw' in pk
   if not moving and pk in cache:vol,gap=cache[pk]
   else:
    vol=(d[a]^d[b]).volume();gap=d[a].min_gap(d[b],.25)
    if not moving:cache[pk]=(vol,gap)
   mx=max(mx,abs(vol));proxymins[pk]=min(proxymins.get(pk,1.),gap);assert abs(vol)<1e-8,(j,pk,vol);sweep.append(dict(tier='proxy_reference',jaw=round(j,2),pair=pk,intersection_mm3=vol,minimum_distance_capped_at_0_25_mm=gap))
 aud[P.name]=dict(sha256=sha(P),reference_triangle_instances=sum(len(f) for v,f,n in pm.values()),mesh_primitives=len(pm),nodes=len(gp['nodes']),nonrendering_in_scene=True,solids=len(pc),query_only_surface_labels=len(lab));
 # All 101 samples measured across several fixed stations AND finite-width bands, not just angular endpoints.
 E=surfaces(full); pose=[]
 for j in reversed(Js):
  for bd in BANDS:
   o=opening(E,j,bd);pose.append(dict(jaw=round(j,2),upper_local_x_deg=round(-22*j,8),lower_local_x_deg=round(22*j,8),included_deg=round(44*j,8),hinge_z_min_mm=bd[0],hinge_z_max_mm=bd[1],upper_floor_y_mm=round(o['upper_floor_y_mm'],9),lower_ceiling_y_mm=round(o['lower_ceiling_y_mm'],9),signed_gap_mm=round(o['signed_y_gap_mm'],9),clear_opening_mm=round(o['clear_opening_mm'],9)))
 wr_csv(C/'geometry/pose_gaps.csv',pose);wr_csv(C/'collision-qa/closing_sweep.csv',sweep)
 # Extra analytic bridge between samples for moving visual vs fixed geometry; X-slab separation is rotation invariant between the two moving jaws.
 radius=max(float(np.linalg.norm(jaw_of(full,s)[0][:,1:],axis=1).max()) for s in SIDES);halfstep=2*radius*math.sin(math.radians(.22)/4);fixed_remaining=min(z for d in mindists.values() for k,z in d.items() if k.count('jaw')==1)-halfstep;assert fixed_remaining>0
 audit=dict(schema_version=1,units='mm; volume mm³ unless a field states otherwise',full_and_lod_node_trs_and_children_equal=True,root_to_hinge_m=[0,0,.33],bytes=aud,visual_pair_min_distance_mm_capped_at_0_25=mindists,proxy_pair_min_distance_mm_capped_at_0_25=proxymins,pose_sweep={'samples':101,'inclusive_closing_jaw':[1,0],'step_deg_per_jaw':.22,'pairs_per_pose_per_tier':10,'tiers':3,'comparisons_rows':len(sweep),'fixed_pairs_cached':True,'maximum_absolute_visual_intersection_mm3':max(abs(r['intersection_mm3']) for r in sweep if r['tier']!='proxy_reference'),'maximum_absolute_gross_proxy_intersection_mm3':mx,'volume_gate_mm3':1e-8,'same_handle_implementation':'Fixed handle pieces are a compound; internal same-parent overlap not a self-collision. Each of 41 gross meshes is closed, oriented and convex. 4 label meshes intentionally have boundary and no volume.'},continuous_visual_symmetric_stroke_bound=dict(method='At every intermediate angle, closest sampled angle differs by at most 0.11 deg. A jaw point moves no farther than 2*R*sin(0.11 deg/2); subtract this from each single-moving/fixed sampled clearance. Opposing moving jaws occupy disjoint X slabs at all angles. Includes full and LOD geometry; gross proxies, contact simulations and tissue are NOT continuous-time validated.',max_blade_vertex_yz_radius_mm=radius,half_interval_max_displacement_mm=halfstep,single_moving_fixed_clearance_lower_bound_mm=fixed_remaining,opposed_jaws_invariant_x_separation_mm=float(jaw_of(full,'left')[0][:,0].min()-jaw_of(full,'right')[0][:,0].max())),surface_label_export_checks=cx,checked_pose_table_rows=len(pose),runtime='Untested in Unity');dump(C/'collision-qa/geometry_validation.json',audit);frames_and_profile(full);print('sweep',len(sweep),'continuous moving-fixed >=',fixed_remaining,'mm',flush=True)
if __name__=='__main__':main()
