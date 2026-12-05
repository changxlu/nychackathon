"""Optional repeatable CPU render pass for photographic evidence, run via Blender -b --python."""
import bpy, math, os
from pathlib import Path
from mathutils import Vector, Matrix, Quaternion
root=Path(__file__).resolve().parents[1];tmp=root/'.scratch/render';tmp.mkdir(parents=True,exist_ok=True)
# author vector -> Blender's native glTF importer world coordinates
def gl(v):return Vector([v[0],-v[2],v[1]])
bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.gltf(filepath=str(root/'models/scissors.glb'));scene=bpy.context.scene;scene.render.engine='CYCLES';scene.cycles.device='CPU';scene.cycles.samples=16;scene.cycles.use_denoising=False;scene.render.film_transparent=False;scene.render.image_settings.file_format='PNG';scene.render.resolution_percentage=100
world=bpy.data.worlds.new('Neutral studio');scene.world=world;world.use_nodes=True;dn=world.node_tree.nodes.get('Background');dn.inputs['Color'].default_value=(.60,.68,.76,1);dn.inputs['Strength'].default_value=.34
# Use a different uniform world color only for camera rays; reflections stay neutral.
nd=world.node_tree.nodes;lk=world.node_tree.links;cam_bg=nd.new('ShaderNodeBackground');cam_bg.inputs['Color'].default_value=(.78,.83,.89,1);cam_bg.inputs['Strength'].default_value=1.;sw=nd.new('ShaderNodeMixShader');lp=nd.new('ShaderNodeLightPath');lk.new(lp.outputs['Is Camera Ray'],sw.inputs[0]);lk.new(dn.outputs[0],sw.inputs[1]);lk.new(cam_bg.outputs[0],sw.inputs[2]);lk.new(sw.outputs[0],nd.get('World Output').inputs['Surface']);scene.view_settings.view_transform='AgX'
for nd in bpy.context.selected_objects:nd.select_set(False)
camd=bpy.data.cameras.new('Camera');cam=bpy.data.objects.new('Camera',camd);scene.collection.objects.link(cam);scene.camera=cam;camd.type='ORTHO';camd.clip_start=.0001;camd.clip_end=5
lights=[]
for name in ['key','rim','fill']:
 da=bpy.data.lights.new(name,'AREA');ob=bpy.data.objects.new(name,da);scene.collection.objects.link(ob);lights.append(ob)

def take(name,tgt,eye,span,px,py,j):
 cam_bg.inputs['Color'].default_value=(.032,.055,.071,1) if name=='beauty_tip' else (.78,.83,.89,1)
 for n,sgn in [('scissors_jaw_left',-1),('scissors_jaw_right',1)]:
  jaw=bpy.data.objects[n];jaw.rotation_mode='QUATERNION';jaw.rotation_quaternion=Quaternion((1,0,0),math.radians(22*j*sgn))
 center=gl(tgt)*.001; e=gl(eye).normalized(); guide=gl([0,0,1]); x=(guide-e*guide.dot(e)).normalized();y=e.cross(x).normalized();cam.matrix_world=Matrix((x,y,e)).transposed().to_4x4();cam.location=center+e*span*.001*2;camd.ortho_scale=span*.001;scene.render.resolution_x=px;scene.render.resolution_y=py
 for l,(sx,sy,sz,w,rad) in zip(lights,[(-.55,.9,1.4,2.8,1.1),(.7,.55,-.5,1.6,.75),(.4,-.9,.9,.85,.7)]):
  off=(sx*x+sy*y+sz*e)*span*.001;l.location=center+off;l.rotation_euler=(-off).to_track_quat('-Z','Y').to_euler();l.data.energy=w*(span*.001/.25)**2;l.data.shape='DISK';l.data.size=rad*span*.001
 scene.render.filepath=str(tmp/(name+'.png'));bpy.ops.render.render(write_still=True)
take('beauty_full',[0,-17,132],[-1,.20,.12],458,1360,360,.5)
take('beauty_tip',[0,-1.65,338.0],[-1,.15,.12],31,900,590,1)
take('beauty_handle',[0,-26,-39],[-1,.32,.32],106,860,660,0)
