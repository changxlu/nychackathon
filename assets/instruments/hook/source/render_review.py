"""Optional offline appearance audit from the actual GLB (Blender, CPU):
blender -b -t 3 --python-exit-code 1 --python source/render_review.py -- <output-folder>
No transforms or materials on the deliverable are changed.
"""

import sys, math, bpy
from pathlib import Path
from mathutils import Vector, Quaternion

D = Path(__file__).resolve().parents[1]
OUT = Path(sys.argv[sys.argv.index("--") + 1]).resolve()
OUT.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=str(D / "hook.glb"))
sc = bpy.context.scene
sc.render.engine = "CYCLES"
sc.cycles.device = "CPU"
sc.cycles.samples = 56
sc.cycles.use_denoising = False
sc.render.image_settings.file_format = "PNG"
sc.render.film_transparent = True
w = bpy.data.worlds.new("neutral studio")
sc.world = w
w.use_nodes = True
bg = w.node_tree.nodes.get("Background")
bg.inputs[0].default_value = (0.55, 0.58, 0.60, 1)
bg.inputs[1].default_value = 0.45
cam = bpy.data.cameras.new("scope")
co = bpy.data.objects.new("inspection camera", cam)
sc.collection.objects.link(co)
sc.camera = co
cam.type = "ORTHO"
cam.clip_start = 0.00005
cam.clip_end = 5
parts = [o for o in sc.objects if o.type == "MESH"]
print("Imported:", [(o.name, len(o.data.polygons)) for o in parts])
assert len(parts) == 4
lamps = []
for nm, size, watt, colour in [
    ("long softbox", 0.56, 1.5, (1, 0.95, 0.90)),
    ("upper strip", 0.42, 0.7, (0.87, 0.95, 1)),
    ("rim", 0.38, 2.0, (0.80, 0.90, 1)),
]:
    la = bpy.data.lights.new(nm, "AREA")
    la.shape = "RECTANGLE"
    la.size = size
    la.size_y = 0.12
    la.energy = watt
    la.color = colour
    ob = bpy.data.objects.new(nm, la)
    sc.collection.objects.link(ob)
    lamps.append(ob)


def img(name, target, span, allowed, dy=0.12, dz=0.37, tilt=-0.10, W=1000, H=430):
    center = Vector((0, -target, 0))
    co.location = center + Vector((-0.65, dy, dz))
    rot = (center - co.location).to_track_quat("-Z", "Y")
    co.rotation_mode = "QUATERNION"
    co.rotation_quaternion = rot @ Quaternion((0, 0, 1), tilt)
    cam.ortho_scale = span
    for ob, off in zip(
        lamps, [(-0.20, -0.12, 0.38), (-0.34, 0.22, 0.06), (0.23, -0.05, 0.23)]
    ):
        ob.location = center + Vector(off)
        ob.rotation_euler = (center - ob.location).to_track_quat("-Z", "Y").to_euler()
    for ob in parts:
        ob.hide_render = ob.name not in allowed
    sc.render.resolution_x = W
    sc.render.resolution_y = H
    sc.render.resolution_percentage = 100
    sc.render.filepath = str(OUT / (name + ".png"))
    bpy.ops.render.render(write_still=True)


img("whole", 0.1135, 0.528, {o.name for o in parts}, 0.10, 0.23, -0.075, 1250, 280)
img("grip", -0.063, 0.155, {"hook_handle"}, 0.16, 0.33, -0.09, 1000, 375)
img("end", 0.340, 0.032, {"hook_neck", "hook_electrode"}, 0.06, 0.11, -0.11, 900, 340)
img("electrode", 0.348, 0.0132, {"hook_electrode"}, -0.10, 0.04, -0.10, 780, 425)
# Disposable debug colouring, export never written. Validate Blender preserved the GLB
# triangle ordering by reproducing the area of the exact indexed selection.
import json

el = bpy.data.objects["hook_electrode"]
reg = json.loads((D / "companion/hook_contact_reference.json").read_text())["regions"][
    0
]
sel = [i for a, b in reg["triangle_ranges"] for i in range(a, b)]
assert abs(sum(el.data.polygons[i].area for i in sel) * 1e6 - reg["area_mm2"]) < 0.0002
mat = bpy.data.materials.new("qa_eligible_faces_only")
mat.diffuse_color = (0.9, 0.18, 0.015, 1)
mat.use_nodes = True
mat.node_tree.nodes.get("Principled BSDF").inputs["Base Color"].default_value = (
    0.85,
    0.13,
    0.015,
    1,
)
mi = len(el.data.materials)
el.data.materials.append(mat)
for i in sel:
    el.data.polygons[i].material_index = mi
img("patch", 0.348, 0.0132, {"hook_electrode"}, -0.12, 0.12, -0.10, 780, 425)
