#!/usr/bin/env python3
"""Apply the same fixed mount as the primary clip integration visual to its exact original #139 render LOD."""
import hashlib,json,struct,sys
from pathlib import Path
H=lambda b:hashlib.sha256(b).hexdigest()
def decode(b):n=struct.unpack_from('<I',b,12)[0];return json.loads(b[20:20+n]),b[20+n:]
def build(donor,full,out):
 b=donor.read_bytes();f=full.read_bytes();assert H(b)=='3bfdf3215ce00dba778900b590578387c81b8b8872149a1f80cf1b5bacb986f8' and H(f)=='6ed9b86e047492de38d3901625a9043c4a4ba42d2048b1a3837dc920f155acfa';d,tail=decode(b);fm,_=decode(f);mark=fm['nodes'][-1];assert mark=={'name':'clip_applier_tip_ref_closed','translation':[0,0,0.348074072223]};assert d['nodes'][0]['name']=='clip_applier_root' and not any(n.get('name')==mark['name'] for n in d['nodes']);d['nodes'][0]['children'].append(len(d['nodes']));d['nodes'].append(mark);j=json.dumps(d,separators=(',',':'),ensure_ascii=False).encode();j+=b' '*(-len(j)%4);o=b'glTF'+struct.pack('<III4s',2,20+len(j)+len(tail),len(j),b'JSON')+j+tail;out.parent.mkdir(parents=True,exist_ok=True);out.write_bytes(o);dj,bt=decode(o);dj['nodes'].pop();dj['nodes'][0]['children'].pop();assert dj==decode(b)[0] and bt==tail
 return {'input_sha256':H(b),'output_sha256':H(o),'preserved_entire_original_json_with_only_one_child_and_marker_added':True,'binary_chunk_sha256_unchanged':H(tail),'added':mark}
if __name__=='__main__':print(json.dumps(build(*map(Path,sys.argv[1:])),indent=2))
