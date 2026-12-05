"""Blender 4.3 headless: real orthographic PBR views of FINAL GLB. Intermediate transparent layers only.
blender -b -t 5 --factory-startup --disable-autoexec --python-exit-code 1 --python render_studio.py -- ASSET OUT_DIR
"""

import bpy, math, sys, json, hashlib
from mathutils import Vector, Matrix, Quaternion
from pathlib import Path

args = sys.argv[sys.argv.index("--") + 1 :]
file = Path(args[0]).resolve()
out = Path(args[1]).resolve()
out.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=str(file), merge_vertices=False)
scene = bpy.context.scene
scene.render.engine = "CYCLES"
scene.cycles.device = "CPU"
scene.cycles.samples = 64
scene.cycles.use_denoising = False
scene.render.film_transparent = True
scene.render.image_settings.file_format = "PNG"
scene.render.image_settings.color_mode = "RGBA"
scene.view_settings.view_transform = "AgX"
scene.view_settings.look = "AgX - Medium High Contrast"
scene.render.resolution_percentage = 100
w = bpy.data.worlds.new("Neutral studio")
w.use_nodes = True
w.node_tree.nodes.get("Background").inputs[0].default_value = (0.82, 0.87, 0.92, 1)
w.node_tree.nodes.get("Background").inputs[1].default_value = 0.65
scene.world = w
cv = lambda p: Vector((p[0], -p[2], p[1]))
objs = {
    k: bpy.data.objects["clip_applier_" + k]
    for k in [
        "root",
        "shaft",
        "jaw_left",
        "jaw_right",
        "handle",
        "clip",
        "clip_mount",
        "hinge",
    ]
}
assert objs["clip"].parent == objs["clip_mount"]
clipkeys = objs["clip"].data.shape_keys.key_blocks
assert clipkeys.get("Formed")
rest = {k: objs[k].matrix_basis.copy() for k in ["jaw_left", "jaw_right"]}
cam_data = bpy.data.cameras.new("Visual camera")
cam = bpy.data.objects.new("Visual camera", cam_data)
scene.collection.objects.link(cam)
scene.camera = cam
cam_data.type = "ORTHO"
cam_data.clip_start = 0.0001
cam_data.clip_end = 3


def aim(obj, target):
    obj.rotation_euler = (target - obj.location).to_track_quat("-Z", "Y").to_euler()


def plane_light(name, p, power, size, color, target):
    d = bpy.data.lights.new(name, "AREA")
    d.energy = power
    d.shape = "DISK"
    d.size = size
    d.color = color
    o = bpy.data.objects.new(name, d)
    scene.collection.objects.link(o)
    o.location = cv(p)
    aim(o, cv(target))
    return o


lights = []
receipt = {}


def illuminate(target, wide):
    for o in lights:
        bpy.data.objects.remove(o, do_unlink=True)
    lights.clear()
    g = 1 if wide else 0.18
    for name, delta, power, size, color in [
        ("Key", (-0.25, 0.39, -0.14), 5, 0.38, (1, 0.93, 0.83)),
        ("Rim", (0.14, 0.22, 0.25), 7, 0.31, (0.83, 0.94, 1)),
        ("Fill", (-0.18, -0.15, 0.12), 2.7, 0.32, (0.82, 0.88, 1)),
    ]:
        p = [target[i] + delta[i] * g for i in range(3)]
        lights.append(plane_light(name, p, power * g * g, size * g, color, target))


def render_one(name, target, direction, width, res, closure):
    for k, sign in [("jaw_left", 1), ("jaw_right", -1)]:
        objs[k].matrix_basis = rest[k] @ Matrix.Rotation(
            math.radians(sign * 7.5 * closure), 4, "X"
        )
    clipkeys["Formed"].value = closure
    bpy.context.view_layer.update()
    target = tuple(target)
    d = cv(direction).normalized()
    t = cv(target)
    cam.location = t + d * 0.50
    # Quat explicitly preserves the projection of tool +Y as page-up, independently of Blender axes.
    up = cv((0, 1, 0))
    right = up.cross(d).normalized()
    u = d.cross(right).normalized()
    cam.rotation_mode = "QUATERNION"
    cam.rotation_quaternion = Matrix((right, u, d)).transposed().to_quaternion()
    cam_data.ortho_scale = width
    # Independently evaluate Blender's imported morph and joint geometry in its scene coordinates.
    dg = bpy.context.evaluated_depsgraph_get()
    bounds = {}
    for k in ("jaw_left", "jaw_right", "clip"):
        node = objs[k].evaluated_get(dg)
        me = node.to_mesh()
        root_pts = [node.matrix_world @ v.co for v in me.vertices]
        bounds[k] = round(max(-v.y for v in root_pts), 10)
        node.to_mesh_clear()
    expected = (
        (0.3477200008, 0.3470000001) if closure == 0 else (0.3480740722, 0.3472748601)
    )
    assert (
        max(
            abs(bounds[k] - ex)
            for k, ex in [
                ("jaw_left", expected[0]),
                ("jaw_right", expected[0]),
                ("clip", expected[1]),
            ]
        )
        < 2e-7
    ), (name, bounds, expected)
    receipt[name] = {
        "target_root_m": target,
        "camera_from_target_root_direction": direction,
        "ortho_width_m": width,
        "resolution_xy": res,
        "closure": closure,
        "actual_blender_scene_max_z_distal_m": bounds,
        "morph_weight": clipkeys["Formed"].value,
    }
    scene.render.resolution_x, scene.render.resolution_y = res
    illuminate(target, name == "instrument" or name == "grip")
    scene.render.filepath = str(out / (name + ".png"))
    bpy.ops.render.render(write_still=True)


render_one("instrument", (0, -0.030, 0.138), (-1, 0.24, 0.14), 0.454, (1720, 480), 0)
render_one("grip", (0, -0.036, -0.033), (-1, 0.16, 0.13), 0.123, (720, 600), 0)
for suffix, c in [("loaded", 0), ("formed", 1)]:
    render_one(suffix, (0, 0, 0.33975), (-1, 0.44, 1.03), 0.0270, (990, 580), c)

(out / "render_verification.json").write_text(
    json.dumps(
        {
            "source_sha256": hashlib.sha256(file.read_bytes()).hexdigest(),
            "blender": bpy.app.version_string,
            "engine": "Cycles CPU / 64 samples / orthographic",
            "views": receipt,
        },
        indent=2,
    )
    + "\n"
)
