"""Small read-only glTF 2.0 binary reader for the enumerated static assets (numpy/scipy)."""
from pathlib import Path
import json,struct,hashlib
import numpy as np
from scipy.spatial.transform import Rotation

def load(path):
    b=Path(path).read_bytes();magic,ver,n=struct.unpack_from('<4sII',b);assert (magic,ver,n)==(b'glTF',2,len(b)); chunks={};pos=12
    while pos<n:
        k,t=struct.unpack_from('<I4s',b,pos);chunks[t]=b[pos+8:pos+8+k];pos+=8+k
    assert pos==n
    return json.loads(chunks[b'JSON']),chunks.get(b'BIN\x00',b''),hashlib.sha256(b).hexdigest()
def accessor(doc,buf,idx):
    ac=doc['accessors'][idx]; bv=doc['bufferViews'][ac['bufferView']]; assert bv['buffer']==0 and 'sparse' not in ac and not ac.get('normalized',False)
    typ=np.dtype({5121:'u1',5123:'<u2',5125:'<u4',5126:'<f4'}[ac['componentType']]);d={'SCALAR':1,'VEC3':3,'VEC4':4}[ac['type']]; offset=bv.get('byteOffset',0)+ac.get('byteOffset',0);st=bv.get('byteStride',d*typ.itemsize)
    return np.ndarray((ac['count'],d),dtype=typ,buffer=buf,offset=offset,strides=(st,typ.itemsize))
def local(node):
    if 'matrix' in node:return np.asarray(node['matrix']).reshape(4,4,order='F')
    mat=np.eye(4);mat[:3,:3]=Rotation.from_quat(node.get('rotation',[0,0,0,1])).as_matrix()@np.diag(node.get('scale',[1,1,1]));mat[:3,3]=node.get('translation',[0,0,0]);return mat
def instances(doc):
    def visit(idx,parent,path,anc):
        assert idx not in anc;nd=doc['nodes'][idx];assert not {'EXT_mesh_gpu_instancing','KHR_node_visibility'}&set(nd.get('extensions',{}));mat=parent@local(nd);p=path+'/'+nd.get('name','node_'+str(idx));
        if 'mesh' in nd:
            mesh=doc['meshes'][nd['mesh']]
            for k,pr in enumerate(mesh['primitives']):
                assert pr.get('mode',4)==4  # Morphing/skinning does not change a render primitive's index count.
                mi=pr.get('material');material=doc.get('materials',[])[mi] if mi is not None else {};alpha=material.get('alphaMode','OPAQUE');factor=material.get('pbrMetallicRoughness',{}).get('baseColorFactor',[1,1,1,1])[-1];assert alpha=='OPAQUE' or factor>0
                count=doc['accessors'][pr['indices'] if 'indices'in pr else pr['attributes']['POSITION']]['count'];assert count%3==0
                yield {'node_path':p,'node_index':idx,'mesh_index':nd['mesh'],'primitive_index':k,'triangles':count//3,'alpha_mode':alpha},mat,pr
        for child in nd.get('children',[]):yield from visit(child,mat,p,anc|{idx})
    for root in doc['scenes'][doc.get('scene',0)]['nodes']:yield from visit(root,np.eye(4),'',set())
def inventory(path):
    d,_,h=load(path);rows=[r for r,m,p in instances(d)];return {'sha256':h,'scene_index':d.get('scene',0),'instances':rows,'triangles':sum(r['triangles'] for r in rows)}
def case_geom(path):
    d,b,h=load(path); rows=list(instances(d));assert len(rows)==1; r,m,p=rows[0];assert 'targets' not in p and 'skin' not in d['nodes'][r['node_index']];v=accessor(d,b,p['attributes']['POSITION']).astype('f8');f=accessor(d,b,p['indices']).reshape(-1,3).astype(int);return v@m[:3,:3].T+m[:3,3],f,m
