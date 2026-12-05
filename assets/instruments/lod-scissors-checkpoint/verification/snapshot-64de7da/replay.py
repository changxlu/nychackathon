#!/usr/bin/env python3
"""Offline geometry against two fixed GitHub SHAs; network GETs only. Python -B; numpy scipy shapely trimesh. .NET 8 optional if the supplied measurements.json is present."""
import argparse, concurrent.futures as cf, hashlib, io, json, math, re, sys, time, urllib.request, zipfile
from pathlib import Path
import numpy as np, trimesh
from scipy.spatial.distance import pdist
sys.dont_write_bytecode=True
HERE=Path(__file__).resolve().parent; C=HERE/'.cache'; B=C/'blobs'
PIN='64de7dae8d29b2a7648f5bee1cd248928729036e'; PR='d44d9b2c31fcc0b1abb7d7878572e3f41baaa367'; PRE='ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8'
GH='https://github.com/changxlu/nychackathon'; API='https://api.github.com/repos/changxlu/nychackathon';RAW='https://raw.githubusercontent.com/changxlu/nychackathon';MEDIA='https://media.githubusercontent.com/media/changxlu/nychackathon';ROOT='assets/instruments/lod-scissors-checkpoint/'; E=ROOT+'evidence/cases/'; RT='unity/Assets/Scripts/Runtime/'; SCS='assets/instruments/scissors/'; CASES=('case_001','case_004'); TARGETS=('cystic_duct','cystic_artery'); SC=RT+'Chole/CholeScene.cs'; TM=RT+'Chole/TubeModel.cs'; INF=SCS+'blade-interface.json'; CONTACT=SCS+'companion/scissors_contact_reference.json'; RM='assets/environments/charite_or/'; TB='assets/props/operating_table/'
MFILES=('mesh_io.py','sections.py','integrate_case_margins.py','replay_centerlines.py','acquire_case_inputs.py'); FILES=('clip_applier_lod','grasper_closed_lod','proxy_reference','scissors','scissors_lod'); SOURCES=['AGENTS.md','COMMUNICATION.md','pipeline/README.md','pipeline/model_cystic.py','contracts/tasks/chole_cvs.json','unity/docs/chole-cvs-design.md',RT+'CaseLoader.cs',SC,TM,RT+'Chole/CholeConfig.cs',RT+'Chole/ContextOrganClearance.cs',RT+'Instruments/Scissors.cs']
ZIPS={'clip_applier_lod':('eb09f824d045d1937b1a9bc36803f75cba038aa26be2d2adad9bd53b85bfc868','3bfdf3215ce00dba778900b590578387c81b8b8872149a1f80cf1b5bacb986f8',2498),'grasper_closed_lod':('540a899faa5afb894345803ba7cefeae55d31c41f8907a464839f02d4f717cb5','17f9238e82a254c88e41e828e2489c08c5f0f86e6d36e7af2a4001b491a6f6f5',2498),'proxy_reference':('e648e5e6403148aee1444d009f377881e1ecf134607d3a2914d67804abb19508','fdd1f62d65ed0c1877b85cf6f424b32c8bb27eff9fb37b0a5cd99f7913ed35ee',972),'scissors':('524e1f4b82de310ce72a6217d6dc70082d11b72ae964bf0cb6fda2d26883d0b0','f862a747ae9c7b9088bdabc75c95bc7f2d3b3e8f38e4eb8e4832119ad7f0270f',5752),'scissors_lod':('dc25e1aada882098de03ea60839dbe087bfccb90cb61546ff8ed01777a6c1966','430acce59dd99e6daf6a0a13dde8230a7ea5096be84a09291c721a2f71907d31',2490)}
def sha(b):return hashlib.sha256(b).hexdigest()
def blob(b):return hashlib.sha1(f'blob {len(b)}\0'.encode()+b).hexdigest()
def url(p,rev=PIN):return f'{GH}/blob/{rev}/{p}'
def get(f,u):
    f.parent.mkdir(parents=True,exist_ok=True)
    if not f.is_file():
        for i in range(4):
            try:
                with urllib.request.urlopen(u,timeout=50) as resp:b=resp.read()
                f.write_bytes(b);break
            except Exception:
                if i==3:raise
                time.sleep(i+1)
    return f.read_bytes()
def tr(rev):
    f=C/(rev+'.tree.json');j=json.loads(get(f,f'{API}/git/trees/{rev}?recursive=1'));assert j['sha']==rev and not j['truncated'];return {n['path']:n['sha'] for n in j['tree'] if n['type']=='blob'}
def src(p,rev=PIN):
    f=C/('pin' if rev==PIN else 'release')/p;b=get(f,f'{RAW}/{rev}/{p}');assert blob(b)==TREES[rev][p],p;return b
def write(f,b):f.parent.mkdir(parents=True,exist_ok=True);f.write_bytes(b)
def parallel(fn,ps):
    with cf.ThreadPoolExecutor(8) as ex:return list(ex.map(fn,ps))
def meta(p,rev=PIN):b=src(p,rev);return {'source':url(p,rev),'git_blob':blob(b),'sha256':sha(b)}
def geom(p):
    ptr=src(p);z=re.fullmatch(rb'version https://git-lfs.github.com/spec/v1\noid sha256:([0-9a-f]{64})\nsize (\d+)\n?',ptr);assert z,p;h=z[1].decode();n=int(z[2]);b=get(B/p,f'{MEDIA}/{PIN}/{p}');assert len(b)==n and sha(b)==h and b[:4]==b'glTF';return {'source':url(p),'git_pointer_blob':blob(ptr),'bytes':n,'sha256':h}
def count(path):
    a=inventory(path);s=trimesh.load_scene(path,process=False);ct=sum(len(s.geometry[s.graph[n][1]].faces) for n in s.graph.nodes_geometry);assert ct==a['triangles'],path;return {k:a[k] for k in ['triangles','instances']}
def radmm(x):return math.ceil(x*1000+1e-7)/1000

def verify_mesh(v,f):
    assert (v.shape,f.shape)==((302,3),(600,3));rr=v[:300].reshape(25,12,3);a=rr.mean(1);r=np.linalg.norm(rr-a[:,None],axis=-1);assert np.max(np.ptp(r,axis=1))<5e-6 and np.max(np.linalg.norm(a[[0,-1]]-v[300:],axis=1))<5e-6;side=f[(f<300).all(axis=1)]//12;assert len(side)==576 and np.all(side.max(1)-side.min(1)==1) and np.all(np.bincount(side.min(1))==24);return a

def verify_section(v,f,line,w,testmesh):
    m=testmesh;excessD=excessR=-np.inf;ncheck=0
    for aa,bb in zip(line[:-1],line[1:]):
        d=bb-aa;n=d/np.linalg.norm(d)
        for s in [.193,.483,.827]:
            c=aa+s*d;p=trimesh.intersections.mesh_plane(m,n,c).reshape(-1,3)
            if len(p)<2:continue
            excessD=max(excessD,pdist(p).max()-w['max_feret_mm']);excessR=max(excessR,np.linalg.norm(p-c,axis=1).max()-w['max_centered_radius_mm']);ncheck+=1
    assert max(excessD,excessR)<1e-5;max_diff=0.
    for ix,(key,field) in enumerate([('witness_max_feret','max_feret_mm'),('witness_max_radius','radius_mm')]):
        rec=w[key];c=np.array(rec['center_gltf_m'])*1000;n=np.array(rec['normal_xyz']);p=trimesh.intersections.mesh_plane(m,n,c).reshape(-1,3);test=pdist(p).max() if ix==0 else np.linalg.norm(p-c,axis=1).max();diff=abs(test-rec[field]);assert diff<1e-4;max_diff=max(max_diff,diff)
    broad=w['witness_max_feret'];sect=m.section(plane_normal=broad['normal_xyz'],plane_origin=np.array(broad['center_gltf_m'])*1000);contours=[] if sect is None else [p for p in sect.discrete if len(p)>3 and np.linalg.norm(p[0]-p[-1])<1e-6];return {'independent_interior_planes_checked':ncheck,'max_independent_witness_delta_mm':max_diff,'closed_loops_at_max_breadth_witness':len(contours),'max_caliper_mm_by_closed_loop_at_witness':[float(pdist(p).max()) for p in contours]}

def bounds(w,ap):
    d=w['max_feret_mm'];r=w['max_centered_radius_mm'];g=ap['gaps'];out={'D_max_feret_mm':d,'R_max_centered_mm':r,'D_up_mm':radmm(d),'R_up_mm':radmm(r),'band_total_margin_mm':g['primary_band']['signed_edge_gap_y_mm']-radmm(d),'station_total_margin_mm':g['central_station']['signed_edge_gap_y_mm']-radmm(d),'finite_per_side_margin_mm':ap['max_usable_centered_disk_radius_mm']-radmm(r),'swept_nonempty_events':w['evaluated_nonempty_events']};out['pass_band_and_finite']=min(out['band_total_margin_mm'],out['finite_per_side_margin_mm'])>0
    keys=['segment_index','s_arc_fraction','center_gltf_m','normal_xyz','u_xyz','v_xyz','basis_widths_mm','min_feret_mm','max_feret_mm','radius_mm','min_feret_direction_xyz','max_feret_direction_xyz'];out['witnesses']={k:{a:v for a,v in w[k].items() if a in keys} for k in ['witness_max_feret','witness_max_radius']};return out

def main(args):
    global TREES,inventory
    TREES={r:tr(r) for r in [PIN,PR]};parallel(lambda p:src(E+p,PR),MFILES);sys.path.insert(0,str(C/'release'/E));from mesh_io import inventory as cnt,case_geom;inventory=cnt
    from sections import sweep,csharp_line
    from integrate_case_margins import read_aperture
    import replay_centerlines as cs
    mpaths={c:f'assets/{c}/manifest.json' for c in CASES};man={c:json.loads(src(p)) for c,p in mpaths.items()};em=[p+json.loads(src(p+'manifest.json'))['mesh'] for p in [RM,TB]];paths={p for p in em};layers={}
    for c,ma in man.items():
        layers[c]={n:{x['id']:f"assets/{c}/{x['mesh']}" for x in ma[n]} for n in ['structures','surfaces','dissection']};paths.update(x for grp in layers[c].values() for x in grp.values());assert [len(layers[c][k]) for k in ['structures','surfaces','dissection']]==[10,1,2]
    paths=sorted(paths);assets=dict(zip(paths,parallel(geom,paths)));assert len(assets)==28
    source_paths=SOURCES+list(mpaths.values())+[RM+'manifest.json',TB+'manifest.json']+[f'assets/{c}/'+man[c]['centerlines'] for c in CASES];sources=dict(zip(source_paths,parallel(meta,source_paths)));tools={}
    for nf in FILES:
        name=nf+'.glb';archive=ROOT+name+'.zip';z=src(archive,PR);expected_zip,expected_member,expct=ZIPS[nf];assert sha(z)==expected_zip
        with zipfile.ZipFile(io.BytesIO(z)) as arc:assert arc.namelist()==[name] and arc.testzip() is None;b=arc.read(name)
        assert sha(b)==expected_member;f=C/'tools'/name;write(f,b);ca=count(f);assert ca['triangles']==expct;tools[nf]={'sha256':sha(b),'zip_sha256':sha(z),'triangles':expct,'source':url(archive,PR)}
    files_count={p:count(B/p) for p in paths};assets={p:dict(assets[p],**files_count[p]) for p in paths};interface=json.loads(src(INF,PR));contact=json.loads(src(CONTACT,PR));full=read_aperture(C/'tools/scissors.glb',interface,contact,'full');lod=read_aperture(C/'tools/scissors_lod.glb',interface,contact,'lod');assert all(full[k]==lod[k] for k in ['gaps','per_blade_active_root_z_mm','finite_disk_radius_limits_mm','projected_witnesses_root_zy_mm']);ap={k:v for k,v in full.items() if k not in ['glb_inventory','sha256']};
    code=(C/'pin'/TM).read_bytes();write(C/'repo'/TM,code);cso=C/'compiled-centerlines.json';existing=HERE/'measurements.json'
    if args.dotnet:
        # Vectors and unchanged source block from fixed PR's harness only. Redirect metadata (and all writes) to this pin/scratch.
        cs.PIN=PIN;cs.link=lambda p,l='':url(p)+l;cs.run(C,args.dotnet,cso);cj=json.loads(cso.read_bytes())
    else:
        if not existing.is_file():raise SystemExit('No stored line receipt; supply --dotnet /path/to/dotnet (SDK 8) on first run.')
        cj=json.loads(existing.read_bytes())['csharp_line_receipt']
    assert cj['pin']==PIN and cj['tube_model_cs_sha256']==sha(code);code_txt=code.decode();method=code_txt[code_txt.index('public static Vector3[] FitCentreline'):].rsplit('\n    }',1)[0];assert sha(method.encode())==cj['verbatim_method_block_sha256'];scene_code=src(SC).decode();start=scene_code.index('TubeModel BuildTube(');bld=scene_code[start:scene_code.index('void BuildGallbladder',start)];loader=src(RT+'CaseLoader.cs').decode();assert 'Vector3[] line = TubeModel.FitCentreline(' in bld and 'tube.Init(s, line, radius);' in bld and 'centerlines' not in bld.lower() and 'dissection' not in loader.lower() and 'centerlines' not in loader.lower() and 'm.structures.Length' in loader;results={};scenes={};checkpoint=json.loads(src(E+'finished-margins.json',PR));oldinputs=json.loads(src(E+'case-inputs.json',PR));cost=2*tools['grasper_closed_lod']['triangles']+tools['clip_applier_lod']['triangles']+tools['scissors_lod']['triangles'];assert cost==9984
    for c,ls in layers.items():
        sl=sum(assets[p]['triangles'] for p in ls['structures'].values());body=sum(assets[p]['triangles'] for p in ls['surfaces'].values());room,table=[assets[p]['triangles'] for p in em];base=sl+body+room+table;fat,plate=[assets[ls['dissection'][k]]['triangles'] for k in ('hepatocystic_fat','cystic_plate')];scenes[c]={'items':ls,'room_and_table':em,'structure_only_loader_input':sl,'body':body,'room':room,'table':table,'four_tools':cost,'scenario':{}}
        for st,add in [('neither_layer',0),('fat_only',fat),('plate_only',plate),('both_layers_full_inventory',fat+plate)]:
            b=base+add;t=b+cost;scenes[c]['scenario'][st]={'scene_base':b,'four_tool_total':t,'distance_to_100000':100000-t,'strictly_under_cap':t<100000}
        sidecar=json.loads(src(f'assets/{c}/'+man[c]['centerlines']));assert sidecar['units']=='m' and sidecar['case_id']==c;g,_,_=case_geom(B/ls['structures']['gallbladder']);g*=1000
        for sid in TARGETS:
            k=c+'/'+sid;p=ls['structures'][sid];v,f,M=case_geom(B/p);v*=1000;ac=verify_mesh(v,f);tube,=[a for a in sidecar['tubes'] if a['id']==sid];auth=np.array(tube['points'])*1000;assert len(auth)==25;err=np.linalg.norm(auth-ac,axis=1).max();assert err<.00087
            assert cj['input_glb_sha256'][k]==assets[p]['sha256'] and cj['input_glb_sha256'][c+'/gallbladder']==assets[ls['structures']['gallbladder']]['sha256'];csp=np.array(cj['case_gltf_m'][k])*1000;lines={'runtime_fit_CSharp':csp,'runtime_fit_float32_crosscheck':csharp_line(v,g,'f4'),'runtime_fit_float64_crosscheck':csharp_line(v,g),'authored_sidecar':auth,'authored_mesh_transverse':ac};m=trimesh.load_scene(B/p,process=False).to_mesh();m.vertices*=1000;fit32delta=float(np.linalg.norm(lines['runtime_fit_float32_crosscheck']-csp,axis=1).max());assert fit32delta<0.0001;assert np.allclose(M,np.eye(4)) and m.is_watertight and m.is_winding_consistent and m.volume>0
            t={'mesh_sha256':assets[p]['sha256'],'compiled_CSharp_vs_float32_max_center_delta_mm':fit32delta,'changed_target_GLB_from_original_pin':assets[p]['sha256']!=oldinputs['targets'][k]['mesh_sha256'],'old_mesh_sha256':oldinputs['targets'][k]['mesh_sha256'],'case_from_mesh_matrix':M.tolist(),'max_sidecar_minus_ring_center_mm':float(err),'current_families':{}};results[k]=t
            for n,line in lines.items():
                w=sweep(v,f,line);data=bounds(w,ap);data['independent_QA']=verify_section(v,f,line,w,m);t['current_families'][n]=data
            fits=[(n,x) for n,x in t['current_families'].items() if n.startswith('runtime_fit')];max_dw,df=max(fits,key=lambda p:p[1]['D_max_feret_mm']);max_rw,rf=max(fits,key=lambda p:p[1]['R_max_centered_mm']);pr={z:df[z] for z in ['D_max_feret_mm','D_up_mm','band_total_margin_mm','station_total_margin_mm']};pr.update({z:rf[z] for z in ['R_max_centered_mm','R_up_mm','finite_per_side_margin_mm']});pr.update(width_witness_family=max_dw,radius_witness_family=max_rw,pass_band_and_finite=min(pr['band_total_margin_mm'],pr['finite_per_side_margin_mm'])>0);t['active_runtime_conservative']=pr;old=checkpoint['case_margins'][k];t['original_pin_margins']={n:[w['primary_band_total_Y_margin_mm'],w['centered_finite_radial_margin_mm']] for n,w in old.items()};print(c,sid,'runtime total/radial',pr['band_total_margin_mm'],pr['finite_per_side_margin_mm'],flush=True)
    out={'schema':'current-case-replay/1','case_pin':PIN,'release_pin':PR,'original_case_pin':PRE,'decision':{'runtime_view_targets_passed':sum(t['active_runtime_conservative']['pass_band_and_finite'] for t in results.values()),'runtime_view_failures':[k for k,t in results.items() if not t['active_runtime_conservative']['pass_band_and_finite']],'authored_sidecar_all_pass':all(t['current_families']['authored_sidecar']['pass_band_and_finite'] for t in results.values()),'mesh_transverse_all_pass':all(t['current_families']['authored_mesh_transverse']['pass_band_and_finite'] for t in results.values()),'both_scene_inventories_under_cap':all(s['scenario']['both_layers_full_inventory']['strictly_under_cap'] for s in scenes.values()),'actual_Unity_executed':False},'repository':GH,'active_policy':'BuildTube always calls FitCentreline; no optional-sidecar reader in pinned case runtime. Numeric conservative envelope of exact-source C#/.NET 8 and separate float32/64 replays of same fit. Each target also retains its actual compiled-method numbers.','coordinates':'Case glTF metres; axis reflected once to and from Unity in numeric helper replay. All in-plane widths/distances in mm.','budget_policy':'Static same four-tool fixture: all manifest structures/surfaces, one room and one table, no culling. Both optional dissection assets are counted for acceptance upper bound; neither one is imported by pinned CaseLoader. One-layer rows are conditional, not asserted modes. No centerline/proxy/full-scissors triangles.','tools':tools,'blade':ap,'blade_evidence':{p:meta(p,PR) for p in [INF,CONTACT]},'scene_cases':scenes,'scene_assets':assets,'four_target_results':results,'case_sources':sources,'csharp_line_receipt':cj,'kernel_sources':{n:meta(E+n,PR) for n in MFILES},'sealed_original_report':url(E+'CASE_REPORT.md',PR),'section_policy':'Entire [0,1] of each piecewise linear centerline. Plane normal is local segment tangent. All section contours included. Outward-round D and R to 0.001 mm before subtraction. Positive means pass. Full and LOD aperture matched exactly for the tested terms. No arbitrary approach, deformation, Unity/clinical or cut test.'};args.out.write_text(json.dumps(out,indent=2,allow_nan=False)+'\n');print('scenes',[(k,v['scenario']) for k,v in scenes.items()]);print(args.out)
if __name__=='__main__':
    ap=argparse.ArgumentParser(description=__doc__);ap.add_argument('--dotnet',help='Path to .NET 8 SDK, or dotnet on PATH; otherwise verify cached line data from the supplied measurements.json.');ap.add_argument('--out',type=Path,default=HERE/'measurements.json');main(ap.parse_args())
