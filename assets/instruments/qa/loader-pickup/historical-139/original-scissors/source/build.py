"""Rebuild both rigid visuals from the pinned geometry, not from a Studio skin.
Usage: python source/build.py [--prior-zip /path/to/verified.zip]. See REBUILD.md.
"""
from meshlib import *
import argparse,zipfile,urllib.request,tempfile,manifold3d as md
ROOT=Path(__file__).resolve().parents[1]; PIN='ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8'; PATH='assets/instruments/optional-visuals/laparoscopic-instrument-finishes-v1.zip';URL=f'https://raw.githubusercontent.com/changxlu/nychackathon/{PIN}/{PATH}'; ZIP_SHA='63baf56ec3fa0006cc2aeda3c01debf844698830dd73d28e3f08801ee4c17fc2'; MEMBER='laparoscopic-instrument-finishes-v1/models/scissors.glb';MHASH='4812e4c4188a995e56b363a306f0e6b9619139a0438bdf93d0f8eee9499e6a88';
def mf(v,f):
 m=unit_mesh(v,f);return md.Manifold(md.Mesh64(np.asarray(m.vertices),np.asarray(m.faces,dtype=np.uint64)))
def reduced(v,f,method,value):
 m=unit_mesh(v,f)
 if method=='qem':
  import vtk
  from vtk.util.numpy_support import numpy_to_vtk,numpy_to_vtkIdTypeArray,vtk_to_numpy
  # Quadric, retaining topological ring apertures. A postexport test independently checks watertight genus and silhouette.
  pd=vtk.vtkPolyData();vp=vtk.vtkPoints();vp.SetData(numpy_to_vtk(np.array(m.vertices)));pd.SetPoints(vp);cells=vtk.vtkCellArray();cells.SetData(numpy_to_vtkIdTypeArray(np.arange(len(m.faces)+1,dtype='int64')*3),numpy_to_vtkIdTypeArray(np.array(m.faces,dtype='int64').ravel()));pd.SetPolys(cells)
  dec=vtk.vtkQuadricDecimation();dec.SetInputData(pd);dec.SetTargetReduction(1-value/len(m.faces));dec.Update();out=dec.GetOutput();vv=vtk_to_numpy(out.GetPoints().GetData()).copy();ff=vtk_to_numpy(out.GetPolys().GetConnectivityArray()).copy().reshape(-1,3)
 else:
  sm=mf(v,f).simplify(value).to_mesh64();vv,ff=sm.vert_properties[:,:3],sm.tri_verts
 if method=='qem': vv[vv[:,2]>-.01,2]=0.
 return normals_split(vv,ff)
def make(p):
 g,p0=getmeshes(p); palette={'shaft':(.60,.68,.71),'jaw_left':(.78,.82,.84),'jaw_right':(.63,.70,.74),'hinge':(.47,.54,.56),'handle':(.11,.14,.16)}
 for tier in ['full','lod']:
  wr=GLB('scissors_root');ct={}
  for k,orig in zip(palette,['scissors_shaft',OLD['left'],OLD['right'],'scissors_hinge','scissors_handle']):
   name='scissors_'+k;v,f,n=p0[orig];v=v.copy()
   if k=='hinge':v[:,1:]*=.97 # polygonal pin relief; retain both endpoints along X
   if k=='handle':v[v[:,2]>-.01,2]=0. # planar ferrule junction; remove original +0.001 mm tessellation encroachment
   if tier=='lod' and k=='handle':v,f,n=reduced(v,f,'qem',860)
   if tier=='lod' and k=='shaft':v,f,n=reduced(v,f,'tolerance',.025)
   if tier=='lod' and k=='hinge':v,f,n=reduced(v,f,'tolerance',.025)
   srgb=np.array(palette[k]);linear=np.where(srgb<=.04045,srgb/12.92,((srgb+.055)/1.055)**2.4);mat=wr.material(name+'_surface',linear.tolist(),0 if k=='handle' else .58,.55 if k=='handle' else .32)
   wr.part(name,(v,f,n),mat,t=[0,0,.330] if k in ['jaw_left','jaw_right','hinge'] else None);ct[name]=len(f)
  f=ROOT/'models'/('scissors.glb' if tier=='full' else 'scissors_lod.glb');f.parent.mkdir(parents=True,exist_ok=True);wr.save(f);print(tier,ct,sum(ct.values()),sha(f))
if __name__=='__main__':
 ap=argparse.ArgumentParser();ap.add_argument('--prior-zip');args=ap.parse_args()
 with tempfile.TemporaryDirectory() as tmp:
  zp=Path(args.prior_zip) if args.prior_zip else Path(tmp)/'prior.zip'
  if not args.prior_zip:urllib.request.urlretrieve(URL,zp)
  assert sha(zp)==ZIP_SHA,(zp,sha(zp));data=zipfile.ZipFile(zp).read(MEMBER);p=Path(tmp)/'source.glb';p.write_bytes(data);assert sha(p)==MHASH;make(p)
