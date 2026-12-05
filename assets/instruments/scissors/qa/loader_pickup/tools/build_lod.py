"""Deterministically reduce ONLY #147's handle + clevis. Preserve material, node tree and all five named datums exactly, along with all working geometry/triangle IDs and all full shaft/pin triangles. No historical scissors LOD geometry used."""
import sys,argparse,copy
import manifold3d as md
from meshlib import *

FULL='cb07db253de5092560ab8da08990a166f0a64d0ca382c1f09224e939a725f6c1'

def manifold(v,f):
 m=unit_mesh(v,f); assert m.is_volume and m.is_winding_consistent and m.is_watertight and min(m.area_faces)>1e-9
 a=md.Manifold(md.Mesh64(np.asarray(m.vertices),np.asarray(m.faces,dtype=np.uint64))); assert a.status()==md.Error.NoError; return a

def handle_qem(v,f,num):
 import vtk
 from vtk.util.numpy_support import numpy_to_vtk,numpy_to_vtkIdTypeArray,vtk_to_numpy
 m=unit_mesh(v,f);p=vtk.vtkPolyData();vp=vtk.vtkPoints();vp.SetData(numpy_to_vtk(np.asarray(m.vertices)));p.SetPoints(vp);c=vtk.vtkCellArray();c.SetData(numpy_to_vtkIdTypeArray(np.arange(len(f)+1,dtype='int64')*3),numpy_to_vtkIdTypeArray(np.array(m.faces,dtype='int64').ravel()));p.SetPolys(c)
 d=vtk.vtkQuadricDecimation();d.SetInputData(p);d.SetTargetReduction(1-num/len(f));d.Update();o=d.GetOutput();w=vtk_to_numpy(o.GetPoints().GetData()).copy();w[w[:,2]>-.01,2]=0
 return normals_split(w,vtk_to_numpy(o.GetPolys().GetConnectivityArray()).reshape((-1,3)).copy())

def generate(full,out):
 assert sha(full)==FULL; g,p=getmeshes(full);w=GLB('scissors_root');ct={};
 for nd in g['nodes']:
  if 'mesh' not in nd:continue
  n=nd['name'];v,f,no=p[n];
  if n=='scissors_handle': v,f,no=handle_qem(v,f,798)
  if n=='scissors_clevis':
   sm=manifold(v,f).simplify(.025).to_mesh64();v,f,no=normals_split(sm.vert_properties[:,:3],sm.tri_verts)
  pr=g['meshes'][nd['mesh']]['primitives'][0];w.part(n,(v,f,no),pr['material']);ct[n]=len(f)
 w.g['nodes']=copy.deepcopy(g['nodes']);w.g['scenes']=copy.deepcopy(g['scenes']);w.g['materials']=copy.deepcopy(g['materials']);w.g['asset']['generator']='NYC Surgical Rehearsal | #147 rig-preserving scissors render LOD';out.parent.mkdir(parents=True,exist_ok=True);w.save(out)
 print(ct,sum(ct.values()),sha(out));assert sum(ct.values())<=2500
if __name__=='__main__':
 p=argparse.ArgumentParser();p.add_argument('full',type=Path);p.add_argument('out',type=Path);a=p.parse_args();generate(a.full,a.out)
