#!/usr/bin/env python3
"""Check the four pinned pickup tools (not a general GLB validator). Python 3.8+, stdlib.
Usage: python3 check_tools.py path/to/assets/instruments
A stricter publication policy than the stock loader: precisely one loose visual per tool.
"""
from pathlib import Path
import hashlib,json,math,struct,sys
# id/folder => model, fixed mount, ground-truth rest, left end angle, visual SHA, stock proxy SHA
TOOLS={
 'grasper':('grasper_closed.glb','tip_ref_closed','closed',25,'742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e','b3796907859d0dd52921fc3cf91206f06666372d0570c625d446e39e67888a14'),
 'clip_applier':('clip_applier_loader.glb','clip_applier_tip_ref_closed','open_loaded',7.5,'6ed9b86e047492de38d3901625a9043c4a4ba42d2048b1a3837dc920f155acfa','c3228ab972a96d8c08900d7a0adc985d2b9e7dea368a568872dc3507b9b65c04'),
 'scissors':('scissors.glb','scissors_closed_tip_ref','closed',-22,'cb07db253de5092560ab8da08990a166f0a64d0ca382c1f09224e939a725f6c1','707dae12ed18b8f32a0f87503ba3ca9d1982e3ac194ad494e1b12c59f5963d1b'),
 'hook':('hook.glb','hook_active_tip','fixed',None,'7b47ea4c072eca259ae7d6bf1fef5c3a02a370ef9d04b8638804702bb410ee85','67e8f350f9ca9c0c87deae9f97ec258dfcf51d8f2f1c1fc70df0c32c20bae99f')}
KEYS={'schema_version','tool_ids','visual','tip_node','distal_axis','jaws','tint_nodes','proxies','proxy_contact_offset_m'}
def expect(ok,why):
 if not ok:raise ValueError(why)
def pairs(ps):
 d={}
 for k,v in ps:expect(k not in d,'duplicate JSON key: '+k);d[k]=v
 return d
def read(p):return json.loads(p.read_bytes(),object_pairs_hook=pairs,parse_constant=lambda s:(_ for _ in ()).throw(ValueError('nonfinite '+s)))
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def numbers(seq):return isinstance(seq,list) and all(type(x) in (float,int) and math.isfinite(x) for x in seq)
def loose(p):return sorted(f for f in p.iterdir() if f.is_file() and f.suffix.lower()=='.glb')
def inferred_proxies(folder,depth=2):
 for x in folder.iterdir():
  if x.is_file() and x.name.lower().endswith('contact_reference.json'):yield x
  elif depth and x.is_dir() and not x.name.startswith('.'):yield from inferred_proxies(x,depth-1)
def gltf(p):
 b=p.read_bytes();expect(b[:4]==b'glTF' and len(b)>=28,'not a binary GLB or is LFS pointer');v,length,n,typ=struct.unpack_from('<4I',b,4);expect(v==2 and length==len(b) and typ==0x4e4f534a and b[24+n:28+n]==b'BIN\0','malformed GLB');return json.loads(b[20:20+n],object_pairs_hook=pairs)
def tree(g):
 paths={}; seen=set()
 def walk(i,parent):
  n=g['nodes'][i];p=(parent+'/' if parent else '')+n['name'];expect(p not in paths and i not in seen,'ambiguous GLB node '+p); seen.add(i);paths[p]=n
  for c in n.get('children',[]):walk(c,p)
 for i in g['scenes'][g['scene']]['nodes']:walk(i,'')
 return paths
def verify_tool(folder):
 t=folder.name;file,tip,rest,amp,vis_hash,proxy_hash=TOOLS[t];s=read(folder/'tool.json');f=read(folder/'frames.json');expect(set(s)==KEYS or set(s)==KEYS|{'source'},'wrong/missing tool.json keys');expect(type(s['schema_version']) is int and s['schema_version']==1,'schema_version');expect('source' not in s or isinstance(s['source'],str),'source type')
 ids=['grasper_L','grasper_R'] if t=='grasper' else [t];expect(s['tool_ids']==ids,'wrong tool IDs');expect(s['visual']==file and loose(folder)==[folder/file],'ambiguous, wrong or missing loose GLB');expect((folder/file).resolve().parent==folder.resolve(),'visual escapes tool folder');p=folder/file;g=gltf(p);paths=tree(g);root=t+'_root';expect(root in paths,'missing model root')
 def resolve(name):
  hits=[k for k in paths if (k==name if '/' in name else k.split('/')[-1]==name)];expect(len(hits)==1,'missing/ambiguous node: '+name);return hits[0]
 fixed=resolve(s['tip_node']);expect(fixed==root+'/'+tip,'wrong or moving tip');n=paths[fixed];m=n.get('matrix');point=m[12:15] if m else n.get('translation',[0,0,0]);datum=f['closed_tip_ref_mm'];expect(numbers(datum) and len(datum)==3 and max(abs(a-b/1000) for a,b in zip(point,datum))<1e-8,'tip and frame disagree');expect(s['distal_axis']==[0,0,1] and numbers(s['distal_axis']),'wrong distal axis')
 expect(f.get('rest_pose','closed' if t=='grasper' else None)==rest,'frame rest semantics');jaws=[t+'_jaw_left',t+'_jaw_right'] if amp is not None else [];expect(type(s['jaws']) is list and len(s['jaws'])==len(jaws),'wrong jaw count')
 for k,(j,name) in enumerate(zip(s['jaws'],jaws)):
  expect(set(j)=={'node','axis','open_deg','closed_deg'} and resolve(j['node'])==root+'/'+name,'wrong moving node/keys');expect('mesh'in paths[root+'/'+name],'non-rendered jaw');expect(j['axis']==f['hinge_axis']==[1,0,0] and numbers(j['axis']) and numbers(f['hinge_axis']),'wrong hinge axis')
  rr=f[('left' if k==0 else 'right')+'_range_x_deg'];expect(numbers(rr) and rr==[0,amp*(-1 if k else 1)],'wrong frame range');angles=[j['closed_deg'],j['open_deg']];expect(numbers(angles) and angles==(rr[::-1] if rest=='open_loaded' else rr),'wrong signed angle/rest semantics for '+name)
 if not jaws:expect(f['hinge_axis'] is None and f['left_range_x_deg'] is None and f['right_range_x_deg'] is None,'rigid frame changed')
 expect([resolve(x) for x in s['tint_nodes']]==[root+'/'+x for x in (jaws or ['hook_electrode'])],'wrong tint nodes');expect(type(s['proxy_contact_offset_m']) in (int,float) and s['proxy_contact_offset_m']==.0003,'wrong contact offset')
 proxy_rel=s['proxies'];expect(proxy_rel=='loader-v2/contact_reference.json','wrong proxy path or suffix/depth');pp=folder/proxy_rel;expect(folder.resolve() in pp.resolve().parents,'proxy escapes folder');proxy=read(pp);expect(proxy['schema_version']==2 and proxy['tool_instance_ids']==ids and proxy['frame']['length_unit'] in ('m','metre','meter'),'incompatible proxy schema/IDs/units');bodies=[b for b in proxy['bodies'] if b.get('is_independent_collider',True)];expect(len(bodies)==proxy['counts']['independent_colliders']>0,'bad collider count');
 for b in bodies:resolve(b['visual_parent_path']);expect(b['shape_type'] in ('analytic_capsule','convex_hull'),'unknown collider shape')
 expect(sha(p)==vis_hash,'noncanonical visual hash');expect(sha(pp)==proxy_hash,'changed/incorrect stock proxy hash');return ids

def run(root):
 expect(root.is_dir() and not loose(root),'instrument root missing or contains direct GLB/duplicate ID');claimed=[]
 for p in sorted(q for q in root.iterdir() if q.is_dir() and not q.name.startswith('.')):
  if p.name in TOOLS:
   try:claimed+=verify_tool(p)
   except Exception as e:raise ValueError(str(p)+': '+str(e)) from e
  else:
   expect(not ((p/'tool.json').exists() or loose(p)),'unexpected scanned folder/possible competing tool ID: '+str(p))
   expect(len(list(inferred_proxies(p)))<2,'ambiguous inferred proxies in '+str(p))
 expect(sorted(claimed)==sorted(['grasper_L','grasper_R','hook','clip_applier','scissors']),'missing canonical tool(s)');return claimed
if __name__=='__main__':
 try: print('PASS: '+', '.join(run(Path(sys.argv[1]))))
 except Exception as e: sys.exit('FAIL: '+str(e))
