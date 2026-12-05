"""Clay-style 3D quokka mascot, built from primitives and rendered with Cycles (bpy 3.6)."""
import bpy, bmesh, math, os, sys
from mathutils import Vector

FUR, FUR_D, CREAM, PINK = (0.30, 0.15, 0.065), (0.17, 0.08, 0.035), (0.87, 0.70, 0.50), (0.80, 0.42, 0.33)
NAVY, NAVY_D, INK = (0.035, 0.085, 0.27), (0.02, 0.045, 0.15), (0.012, 0.008, 0.012)


def mat(name, rgb, rough=0.55, sss=0.08, spec=0.4, coat=0.0):
    m = bpy.data.materials.new(name); m.use_nodes = True
    b = m.node_tree.nodes['Principled BSDF']
    b.inputs['Base Color'].default_value = (*rgb, 1)
    b.inputs['Roughness'].default_value = rough
    b.inputs['Specular'].default_value = spec
    b.inputs['Subsurface'].default_value = sss
    b.inputs['Subsurface Color'].default_value = (*[min(1, c * 1.5) for c in rgb], 1)
    b.inputs['Subsurface Radius'].default_value = (0.2, 0.12, 0.08)
    b.inputs['Sheen'].default_value = 0.4
    b.inputs['Clearcoat'].default_value = coat
    return m


def ball(name, loc, scale, m, rot=(0, 0, 0), parent=None, seg=48):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg, ring_count=seg // 2, location=loc, rotation=rot)
    o = bpy.context.object; o.name = name; o.scale = scale
    bpy.ops.object.shade_smooth(); o.data.materials.append(m)
    if parent: o.parent = parent; o.matrix_parent_inverse = parent.matrix_world.inverted()
    return o


def tube(name, pts, radius, m, parent=None, taper=None):
    cu = bpy.data.curves.new(name, 'CURVE'); cu.dimensions = '3D'; cu.bevel_depth = radius; cu.bevel_resolution = 8; cu.use_fill_caps = True
    sp = cu.splines.new('NURBS'); sp.points.add(len(pts) - 1); sp.use_endpoint_u = True; sp.order_u = min(4, len(pts))
    for i, (p, pt) in enumerate(zip(pts, sp.points)):
        pt.co = (*p, 1); pt.radius = taper[i] if taper else 1
    o = bpy.data.objects.new(name, cu); bpy.context.collection.objects.link(o); o.data.materials.append(m)
    if parent: o.parent = parent; o.matrix_parent_inverse = parent.matrix_world.inverted()
    return o


def build(variant='clay'):
    minimal = variant == 'minimal'
    teddy = variant.startswith('teddy')
    lift = lambda c, f: tuple(min(1, x * f) for x in c)  # fur shadows itself, so plush colours start lighter
    M = {k: mat(k, v) for k, v in dict(fur=lift(FUR, 2.0) if teddy else FUR, fur_d=lift(FUR_D, 2.2) if teddy else FUR_D, cream=lift(CREAM, 1.12) if teddy else CREAM, pink=PINK, navy=NAVY, navy_d=NAVY_D).items()}
    M['ink'] = mat('ink', INK, rough=0.12, sss=0, spec=0.6, coat=1.0)
    root = bpy.data.objects.new('quokka', None); bpy.context.collection.objects.link(root); bpy.context.view_layer.update()
    hs = 1.12 if minimal else 1.0  # head scale
    # body
    body = ball('body', (0, 0, 0.56), (0.50, 0.44, 0.52), M['navy'] if variant == 'scrubs' else M['fur'], parent=root)
    if variant == 'scrubs':
        ball('neck', (0, -0.05, 0.99), (0.30, 0.26, 0.10), M['fur'], parent=root)
        tube('vneck', [(-0.2, -0.33, 0.93), (0, -0.445, 0.72), (0.2, -0.33, 0.93)], 0.022, M['navy_d'], parent=root)
        ball('pocket', (0.2, -0.385, 0.6), (0.1, 0.03, 0.09), M['navy_d'], parent=root)
    else:
        ball('belly', (0, -0.15, 0.52), (0.35, 0.33, 0.39), M['cream'], parent=root)
    for s in (-1, 1):
        ball(f'foot{s}', (s * 0.25, -0.22, 0.11), (0.21, 0.33, 0.12), M['fur_d'], parent=root)
    arm_m = M['navy'] if variant == 'scrubs' else M['fur_d']
    ball('arm_l', (-0.50, -0.10, 0.62), (0.125, 0.125, 0.26), arm_m, rot=(0.25, -0.35, 0), parent=root)
    if variant == 'scrubs': ball('hand_l', (-0.585, -0.16, 0.42), (0.11, 0.11, 0.11), M['fur_d'], parent=root)
    arm = bpy.data.objects.new('arm_r', None); bpy.context.collection.objects.link(arm); arm.location = (0.44, -0.08, 0.84); arm.parent = root; bpy.context.view_layer.update()
    ball('arm_r_mesh', (0.44 + 0.0, -0.08, 0.84 - 0.22), (0.125, 0.125, 0.26), arm_m, parent=arm)
    if variant == 'scrubs': ball('hand_r', (0.44, -0.08, 0.84 - 0.44), (0.11, 0.11, 0.11), M['fur_d'], parent=arm)
    arm.rotation_euler = (-0.25, -2.35, 0)
    if variant != 'teddy': tube('tail', [(0.25, 0.3, 0.2), (0.7, 0.42, 0.13), (1.05, 0.38, 0.3), (1.08, 0.3, 0.72)], 0.13, M['fur_d'], parent=root, taper=[1.15, 1.1, 0.9, 0.6])
    if variant != 'teddy': ball('tail_tip', (1.08, 0.3, 0.72), (0.078, 0.078, 0.078), M['fur_d'], parent=root)
    # head
    head = bpy.data.objects.new('head', None); bpy.context.collection.objects.link(head); head.location = (0, 0, 0.98); head.parent = root; bpy.context.view_layer.update()
    hz = 0.98 + 0.50 * hs
    H = (0.76 * hs, 0.66 * hs, 0.62 * hs)
    ball('skull', (0, 0, hz), H, M['fur'], parent=head, seg=64)
    for s in (-1, 1):
        ball(f'ear{s}', (s * (0.56 if teddy else 0.63) * hs, 0.02, hz + (0.47 if teddy else 0.37) * hs), ((0.25 if teddy else 0.21) * hs, 0.10 * hs, (0.25 if teddy else 0.21) * hs), M['fur_d'], parent=head)
        ball(f'earin{s}', (s * (0.555 if teddy else 0.62) * hs, -0.055 * hs, hz + (0.46 if teddy else 0.36) * hs), ((0.15 if teddy else 0.12) * hs, 0.06 * hs, (0.15 if teddy else 0.12) * hs), M['pink'], parent=head)
    def on_head(x, z, out=0.0):  # y of the head surface at offset (x, z) from its centre
        v = 1 - (x / H[0]) ** 2 - (z / H[2]) ** 2
        return -H[1] * math.sqrt(max(v, 0)) - out
    ex, ez, er = (0.30 * hs, 0.02 * hs, 0.085 * hs) if minimal else (0.29, 0.04, 0.088 if teddy else 0.075)
    eyes = []
    for s in (-1, 1):
        e = ball(f'eye{s}', (s * ex, on_head(s * ex, ez, 0.045 if teddy else -0.02), hz + ez), (er, er * 0.8, er * (1.25 if minimal else 1.1)), M['ink'], parent=head)
        eyes.append(e)
    if not minimal:
        mz = -0.17
        my = -0.075 if teddy else 0.0  # plush hides a flush muzzle, so it sits further forward
        ball('muzzle', (0, -0.44 + my, hz + mz), (0.33, 0.27, 0.235), M['cream'], parent=head)
        ball('nose', (0, -0.685 + my, hz + mz + 0.075), (0.095, 0.06, 0.065), M['ink'], parent=head)
        w = [(-0.13, -0.655 + my, hz + mz - 0.06), (-0.07, -0.69 + my, hz + mz - 0.105), (0, -0.705 + my, hz + mz - 0.055), (0.07, -0.69 + my, hz + mz - 0.105), (0.13, -0.655 + my, hz + mz - 0.06)]
        cu = bpy.data.curves.new('mouth', 'CURVE'); cu.dimensions = '3D'; cu.bevel_depth = 0.016; cu.bevel_resolution = 6; cu.use_fill_caps = True
        sp = cu.splines.new('BEZIER'); sp.bezier_points.add(len(w) - 1)
        for p, bp in zip(w, sp.bezier_points): bp.co = p; bp.handle_left_type = bp.handle_right_type = 'AUTO'
        sp.bezier_points[2].handle_left_type = sp.bezier_points[2].handle_right_type = 'VECTOR'
        mo = bpy.data.objects.new('mouth', cu); bpy.context.collection.objects.link(mo); mo.data.materials.append(M['ink']); mo.parent = head; mo.matrix_parent_inverse = head.matrix_world.inverted()
    else:
        ball('nose', (0, on_head(0, -0.13 * hs, 0.0), hz - 0.13 * hs), (0.085, 0.05, 0.055), M['ink'], parent=head)
    # scrub cap: the top of a slightly larger ellipsoid, thickened, with a band and ties
    cz = 0.27 * hs
    cf = 1.045 if teddy else 1.0  # the cap sits clear of the plush
    bpy.ops.mesh.primitive_uv_sphere_add(segments=64, ring_count=48, location=(0, 0, hz + 0.01))
    cap = bpy.context.object; cap.name = 'cap'; cap.scale = (H[0] * 1.045 * cf, H[1] * 1.06 * cf, H[2] * 1.13 * cf)
    bm = bmesh.new(); bm.from_mesh(cap.data)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < cz / (H[2] * 1.13)], context='VERTS')
    bm.to_mesh(cap.data); bm.free()
    cap.modifiers.new('solid', 'SOLIDIFY').thickness = 0.05
    cap.modifiers.new('sub', 'SUBSURF').levels = 1
    bpy.ops.object.shade_smooth(); cap.data.materials.append(M['navy']); cap.parent = head; cap.matrix_parent_inverse = head.matrix_world.inverted()
    k = math.sqrt(1 - (cz / (H[2] * 1.13)) ** 2)
    bpy.ops.mesh.primitive_torus_add(major_radius=1, minor_radius=0.05, major_segments=96, minor_segments=16, location=(0, 0, hz + 0.01 + cz))
    band = bpy.context.object; band.name = 'band'; band.scale = (H[0] * 1.045 * cf * k * 1.005, H[1] * 1.06 * cf * k * 1.005, 1.15)
    bpy.ops.object.shade_smooth(); band.data.materials.append(M['navy_d']); band.parent = head; band.matrix_parent_inverse = head.matrix_world.inverted()
    bx = H[0] * 1.045 * cf * k
    tube('tie1', [(bx * 0.93, 0.26, hz + cz), (bx + 0.16, 0.3, hz + cz - 0.02), (bx + 0.25, 0.26, hz + cz - 0.2)], 0.032, M['navy_d'], parent=head)
    tube('tie2', [(bx * 0.93, 0.28, hz + cz), (bx + 0.09, 0.34, hz + cz - 0.1), (bx + 0.1, 0.3, hz + cz - 0.3)], 0.032, M['navy_d'], parent=head)
    if teddy and not os.environ.get('NOFLUFF'): fluff(M)
    return root, head, arm, eyes


def fluff(M, length=0.011):
    """Short plush fur on every fur-coloured part."""
    bpy.context.view_layer.update()
    for o in list(bpy.context.scene.objects):
        if o.type not in ('MESH', 'CURVE') or not o.data.materials or o.data.materials[0].name not in ('fur', 'fur_d', 'cream'): continue
        if o.name.startswith('earin') or o.name == 'muzzle': continue
        bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o
        if o.type == 'CURVE': bpy.ops.object.convert(target='MESH')
        mw = o.matrix_world.copy(); loc, rot, sca = mw.decompose()
        from mathutils import Matrix
        S = Matrix.Diagonal((*sca, 1)); o.data.transform(S)
        o.matrix_world = Matrix.Translation(loc) @ rot.to_matrix().to_4x4()
        area = sum(p.area for p in o.data.polygons)
        base = o.data.materials[0]; hn = base.name + '_hair'
        hm = bpy.data.materials.get(hn)
        if not hm:
            hm = bpy.data.materials.new(hn); hm.use_nodes = True; nt = hm.node_tree
            b = nt.nodes['Principled BSDF']; b.inputs['Base Color'].default_value = base.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value
            b.inputs['Roughness'].default_value = 0.9; b.inputs['Specular'].default_value = 0.05; b.inputs['Sheen'].default_value = 0.6
        o.data.materials.append(hm)
        ps = o.modifiers.new('fur', 'PARTICLE_SYSTEM').particle_system.settings
        ps.material = 2
        ps.type = 'HAIR'; ps.count = int(area * 3000); ps.hair_length = length * (0.4 if o.data.materials[0].name == 'cream' else 1)
        ps.hair_step = 4; ps.child_type = 'INTERPOLATED'; ps.rendered_child_count = 40; ps.child_nbr = 4
        ps.clump_factor = 0.1; ps.roughness_1 = 0.008; ps.roughness_2 = 0.012; ps.roughness_endpoint = 0.006; ps.child_length = 1.0
        ps.root_radius = 0.9; ps.tip_radius = 0.15; ps.radius_scale = 0.004; ps.shape = 0.3
        ps.brownian_factor = 0.0; ps.normal_factor = 0.02; ps.factor_random = 0.004
    bpy.context.scene.cycles.use_denoising = True


def stage(transparent=False, res=1000, samples=64):
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = samples; sc.cycles.use_denoising = True
    sc.render.resolution_x = sc.render.resolution_y = res; sc.render.film_transparent = transparent
    sc.view_settings.view_transform = 'Filmic'; sc.view_settings.look = 'Medium High Contrast'
    w = bpy.data.worlds.new('w'); w.use_nodes = True; w.node_tree.nodes['Background'].inputs[0].default_value = (0.012, 0.016, 0.028, 1); sc.world = w
    bpy.ops.mesh.primitive_plane_add(size=40); fl = bpy.context.object; fl.data.materials.append(mat('floor', (0.004, 0.006, 0.012), rough=0.7, sss=0, spec=0.2))
    if transparent: fl.is_shadow_catcher = True
    def area(loc, energy, size, color=(1, 1, 1)):
        bpy.ops.object.light_add(type='AREA', location=loc); l = bpy.context.object
        l.data.energy = energy; l.data.size = size; l.data.color = color
        l.rotation_euler = (Vector((0, 0, 1.1)) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
    area((-2.6, -3.4, 4.2), 520, 4.0, (1.0, 0.96, 0.9))      # key
    area((3.4, -2.0, 1.6), 110, 3.0, (0.75, 0.85, 1.0))      # fill
    area((2.2, 3.4, 3.2), 420, 2.5, (0.55, 0.72, 1.0))       # rim
    area((-3.0, 2.6, 2.0), 160, 2.0, (1.0, 0.75, 0.6))       # warm kicker
    bpy.ops.object.camera_add(location=(0.35, -7.6, 1.75)); cam = bpy.context.object; cam.data.lens = 85
    cam.rotation_euler = (Vector((0.08, 0, 1.06)) - cam.location).to_track_quat('-Z', 'Y').to_euler(); sc.camera = cam


if __name__ == '__main__':
    args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else sys.argv[1:]
    variant, out = args[0], args[1]
    transparent = 'alpha' in args
    bpy.ops.wm.read_factory_settings(use_empty=True)
    root, head, arm, eyes = build(variant)
    root.rotation_euler = (0, 0, math.radians(-12))
    head.rotation_euler = (0, math.radians(4), 0)
    stage(transparent, int(os.environ.get('RES', 1000)), int(os.environ.get('SAMPLES', 64)))
    bpy.context.scene.render.filepath = out
    bpy.ops.render.render(write_still=True)
