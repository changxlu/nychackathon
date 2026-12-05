#!/usr/bin/env python3
"""Reproduce the closed-reach mount. No geometry, morph, joint or original marker edited."""
import hashlib,json,struct,sys
from pathlib import Path
H=lambda b:hashlib.sha256(b).hexdigest()
def build(src,frames,dst):
 b=Path(src).read_bytes();assert H(b)=='7fa6c49bf0c430ec24d50fabdc72cac9dbc2a776a47b82979679977ad011b9b5'
 n,t=struct.unpack_from('<II',b,12); assert t==0x4e4f534a and len(b)==struct.unpack_from('<I',b,8)[0]
 doc=json.loads(b[20:20+n]); tail=b[20+n:]; root=doc['scenes'][doc['scene']]['nodes'];assert root==[0] and doc['nodes'][0]['name']=='clip_applier_root'
 f=next(f for f in json.loads(Path(frames).read_bytes())['frames'] if f['name']=='clip_applier_tip_ref_closed');p=f['position_root_m'];assert p==[0,0,.348074072223] and f['source_node_path'] is None
 assert not any(n.get('name')==f['name'] for n in doc['nodes']);doc['nodes'][0]['children'].append(len(doc['nodes']));doc['nodes'].append({'name':f['name'],'translation':p});j=json.dumps(doc,separators=(',',':'),ensure_ascii=False).encode();j+=b' '*(-len(j)%4);out=b[:8]+struct.pack('<III',20+len(j)+len(tail),len(j),t)+j+tail
 check=json.loads(out[20:20+len(j)]);marker=check['nodes'].pop();del check['nodes'][0]['children'][-1]; assert check==json.loads(b[20:20+n]) and out[20+len(j):]==tail
 Path(dst).parent.mkdir(parents=True,exist_ok=True);Path(dst).write_bytes(out);return {'base_sha256':H(b),'output_sha256':H(out),'unchanged_bin_chunk_sha256':H(tail),'original_nodes':len(check['nodes']),'added_root_child':marker,'unchanged_after_removing_single_node_and_child_index':True}
if not __debug__: raise RuntimeError('Do not disable validation with -O')
if __name__=='__main__':print(json.dumps(build(*sys.argv[1:]),indent=2))
