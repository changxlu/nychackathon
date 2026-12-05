"""Minimal binary glTF I/O, scoped to the two authenticated indexed triangle assets."""
import struct,json
from pathlib import Path
import numpy as np
TYPES={5121:'u1',5123:'<u2',5125:'<u4',5126:'<f4'}
N={'SCALAR':1,'VEC2':2,'VEC3':3,'VEC4':4}
class GLB:
 def __init__(self,path):
  self.bytes=Path(path).read_bytes(); magic,ver,size,L,T=struct.unpack_from('<4sIIII',self.bytes,0);assert (magic,ver,size,T)==(b'glTF',2,len(self.bytes),0x4e4f534a)
  self.j=json.loads(self.bytes[20:20+L]);l,t=struct.unpack_from('<II',self.bytes,20+L);assert t==0x004E4942;self.bin=self.bytes[28+L:];assert len(self.bin)==l
 def arr(self,i):
  a=self.j['accessors'][i];v=self.j['bufferViews'][a['bufferView']];assert not v.get('byteStride') and not a.get('sparse');x=np.frombuffer(self.bin,dtype=TYPES[a['componentType']],count=a['count']*N[a['type']],offset=v.get('byteOffset',0)+a.get('byteOffset',0));return x.reshape(-1,N[a['type']])
 def parts(self):
  for m in self.j['meshes']:
   p,=m['primitives'];assert p.get('mode',4)==4
   yield m['name'],self.arr(p['attributes']['POSITION']),self.arr(p['attributes']['NORMAL']),self.arr(p['indices']).reshape(-1,3)
