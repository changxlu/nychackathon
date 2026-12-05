#!/usr/bin/env python3
"""Render three registered orthographic views of the actual GLB with VTK; annotate with Pillow.
The original GLB is opened read-only. Open jaws in panel C are posed only in renderer memory.
"""

from __future__ import annotations
import argparse, json, os, sys
from pathlib import Path

sys.dont_write_bytecode = True
if sys.platform.startswith("linux"):
    os.environ.setdefault("VTK_DEFAULT_OPENGL_WINDOW", "vtkEGLRenderWindow")
import numpy as np
from PIL import Image, ImageDraw, ImageFont
import vtk
from vtk.util.numpy_support import numpy_to_vtk, numpy_to_vtkIdTypeArray, vtk_to_numpy
from build_frames import inputs, build, HERE, ROOT, R_x, unit

W, H = 2100, 1440
S = 2
WHITE = "#ffffff"
PAPER = "#ffffff"
HERO = "#edf3f2"
PANEL = "#f3f5f5"
INK = "#162d32"
TEXT = "#2d454a"
SUB = "#405b60"
FAINT = "#a7b8b9"
HAIR = "#c6d3d3"
CL = "#a14735"
CR = "#365d93"
CPORT = "#126d64"
CGRIP = "#066e68"
CTIP = "#946018"
CSHAFT = "#325d70"
CFACE = "#edbc3c"
SANS = "DejaVuSans"
MONO = "DejaVuSansMono"
BG = Image.new("RGB", (W * S, H * S), PAPER)


def rgb(h):
    return tuple(int(h[i : i + 2], 16) / 255 for i in (1, 3, 5))


def xy(p):
    return tuple(int(round(a * S)) for a in p)


def rect(values):
    return tuple(int(round(a * S)) for a in values)


class Plate:
    def __init__(self, fonts):
        self.fonts = fonts
        self.draw = ImageDraw.Draw(BG)
        self.font_cache = {}

    def font(self, n, bold=False, mono=False):
        k = (n, bold, mono)
        if k not in self.font_cache:
            face = (MONO if mono else SANS) + ("-Bold.ttf" if bold else ".ttf")
            self.font_cache[k] = ImageFont.truetype(str(self.fonts / face), round(n * S))
        return self.font_cache[k]

    def text(self, x, y, t, n=25, c=INK, bold=False, mono=False, anchor="lt"):
        self.draw.text(xy((x, y)), t, font=self.font(n, bold, mono), fill=c, anchor=anchor)

    def line(self, points, col, width=2):
        self.draw.line([xy(p) for p in points], fill=col, width=max(1, round(width * S)), joint="curve")

    def box(self, x, y, X, Y, c):
        self.draw.rectangle(rect([x, y, X, Y]), fill=c)

    def circle(self, p, r, fill, edge=None, w=2):
        x, y = p
        self.draw.ellipse(
            rect([x - r, y - r, x + r, y + r]), fill=fill, outline=edge, width=round(w * S)
        )

    def diamond(self, p, r, c):
        x, y = p
        self.line([(x, y - r), (x + r, y), (x, y + r), (x - r, y), (x, y - r)], WHITE, 5.6)
        self.line([(x, y - r), (x + r, y), (x, y + r), (x - r, y), (x, y - r)], c, 2.4)

    def id(self, x, y, n, c):
        self.draw.rounded_rectangle(rect([x, y, x + 41, y + 29]), radius=7 * S, fill=c)
        self.text(x + 20.5, y + 14.0, n, 17, WHITE, True, True, "mm")

    def call(self, x, y, number, label, col, body=None):
        self.id(x, y, number, col)
        self.text(x + 53, y + 2, label, 26, INK, True)
        if body:
            self.text(x + 53, y + 40, body, 20, SUB)

    def arrow(self, a, b, c, width=3, tip=9):
        a, b = np.array(a), np.array(b)
        v = unit(b - a)
        g = np.array([-v[1], v[0]])
        p = b - v * tip
        self.line([a, b - v * (tip * 0.5)], c, width)
        self.draw.polygon([xy(b), xy(p + g * tip * 0.46), xy(p - g * tip * 0.46)], fill=c)

    def mark(self, p, c, r=5):
        self.circle(p, r + 2.7, WHITE)
        self.circle(p, r, c)

    def dash(self, a, b, c, width=1.8, seg=8):
        a, b = np.array(a, dtype=float), np.array(b, dtype=float)
        dist = np.linalg.norm(b - a)
        v = unit(b - a)
        for l in np.arange(0, dist, seg * 1.75):
            self.line([a + v * l, a + v * min(dist, l + seg)], c, width)

    def section(self, x, y, letter, title, tag=None, right=None):
        self.text(x, y + 2, letter, 20, CPORT, True, True)
        self.line([(x + 31, y + 1), (x + 31, y + 22)], HAIR, 2)
        self.text(x + 47, y, title, 25, INK, True)
        if tag:
            self.text(right, y + 3, tag, 17, SUB, False, True, "rt")


class View:
    """Exact orthographic pixel registration: the VTK camera and annotations use the same basis and scale."""

    def __init__(self, box, anchor, origin, eye, px_per_m, bg):
        self.box = box
        self.origin = np.array(origin)
        self.anchor = np.array(anchor, dtype=float)
        self.eye = unit(np.array(eye, dtype=float))
        self.r = unit(np.cross([0, 1, 0], self.eye))
        self.u = np.cross(self.eye, self.r)
        self.scale = px_per_m
        self.bg = bg

    def pt(self, root):
        d = np.array(root) - self.origin
        return self.anchor + self.scale * np.array([d @ self.r, -d @ self.u])

    def paste(self, scene, names, angle=0, tint=False):
        xl, yt, xr, yb = self.box
        w = xr - xl
        h = yb - yt
        mid = np.array([(xl + xr) / 2, (yt + yb) / 2])
        focus = (
            self.origin
            + ((mid[0] - self.anchor[0]) * self.r - (mid[1] - self.anchor[1]) * self.u) / self.scale
        )
        ren = vtk.vtkRenderer()
        ren.SetBackground(*rgb(self.bg))
        ren.AutomaticLightCreationOff()
        win = vtk.vtkRenderWindow()
        win.SetOffScreenRendering(1)
        win.SetMultiSamples(0)
        win.SetSize(w * S, h * S)
        win.AddRenderer(ren)
        cam = vtk.vtkCamera()
        cam.SetPosition(*(focus + self.eye * 0.7))
        cam.SetFocalPoint(*focus)
        cam.SetViewUp(*self.u)
        cam.ParallelProjectionOn()
        cam.SetParallelScale(h / (2 * self.scale))
        cam.SetClippingRange(0.15, 1.26)
        ren.SetActiveCamera(cam)
        # Structured lighting aids silhouette, frame targets and front/back edges without changing any source material.
        for off, intensity in [
            ((-0.8, 1.0, 1.0), 0.78),
            ((0.9, 0.5, 0.9), 0.32),
            ((-0.5, 0.7, -0.8), 0.32),
        ]:
            dr = unit(self.r * off[0] + self.u * off[1] + self.eye * off[2])
            light = vtk.vtkLight()
            light.SetLightTypeToSceneLight()
            light.SetPosition(*(focus + dr * 0.6))
            light.SetFocalPoint(*focus)
            light.SetPositional(False)
            light.SetIntensity(intensity)
            ren.AddLight(light)
        for name in names:
            mesh = scene.geometry[name]
            T = scene.graph.get(name, ROOT)[0]
            A = T[:3, :3]
            t = T[:3, 3]
            col = np.asarray(mesh.visual.material.baseColorFactor)[:3] / 255.0
            if name.endswith("jaw_left") or name.endswith("jaw_right"):
                sign = 1 if name.endswith("jaw_left") else -1
                A = A @ R_x(sign * angle)
                if tint:
                    col = rgb("#cb7860" if sign == 1 else "#779cd0")
            v = np.ascontiguousarray(mesh.vertices @ A.T + t)
            normals = np.ascontiguousarray(mesh.vertex_normals @ A.T, dtype=np.float32)
            f = np.ascontiguousarray(mesh.faces, dtype=np.int64)
            vp = vtk.vtkPoints()
            vp.SetData(numpy_to_vtk(v, deep=True))
            cells = vtk.vtkCellArray()
            offsets = np.arange(0, 3 * len(f) + 1, 3, dtype=np.int64)
            cells.SetData(
                numpy_to_vtkIdTypeArray(offsets, deep=True),
                numpy_to_vtkIdTypeArray(f.ravel(), deep=True),
            )
            poly = vtk.vtkPolyData()
            poly.SetPoints(vp)
            poly.SetPolys(cells)
            poly.GetPointData().SetNormals(numpy_to_vtk(normals, deep=True))
            mapper = vtk.vtkPolyDataMapper()
            mapper.SetInputData(poly)
            mapper.ScalarVisibilityOff()
            act = vtk.vtkActor()
            act.SetMapper(mapper)
            prop = act.GetProperty()
            prop.SetColor(*col)
            prop.SetInterpolationToPhong()
            prop.SetAmbient(0.22)
            prop.SetDiffuse(0.68)
            prop.SetSpecular(0.34 if not name.endswith("handle") else 0.22)
            prop.SetSpecularPower(42)
            ren.AddActor(act)
        win.Render()
        # Independent check: compare our analytical pixel registration against VTK's own WorldToDisplay.
        for world in (self.origin, self.origin + np.array([0.01, 0.02, 0.03])):
            ren.SetWorldPoint(*world, 1.0)
            ren.WorldToDisplay()
            x, y, _ = ren.GetDisplayPoint()
            expect = np.array([xl + x / S, yb - y / S])
            assert np.linalg.norm(expect - self.pt(world)) < 1e-5
        cap = vtk.vtkWindowToImageFilter()
        cap.SetInput(win)
        cap.SetInputBufferTypeToRGB()
        cap.ReadFrontBufferOff()
        cap.Update()
        im = cap.GetOutput()
        arr = vtk_to_numpy(im.GetPointData().GetScalars()).reshape(h * S, w * S, 3)[::-1].copy()
        BG.paste(Image.fromarray(arr), (xl * S, yt * S))
        win.Finalize()


def plate(scene, data, report, out, fonts):
    z = {v["name"]: v for v in data["frames"]}
    at = lambda name: np.array(z[name]["position_root_m"])
    pin = at("grasper_jaw_left")
    fig = Plate(fonts)
    hero = View((60, 197, 2040, 650), (510, 350), [0, 0, 0], [-1, 0.22, 0.06], 3830, HERO)
    handle = View((60, 674, 912, 1360), (440, 857), [0, 0, 0], [-1, 0.40, 0.68], 4100, PANEL)
    jaw = View((934, 674, 2040, 1360), (1233, 978), pin, [-1, 0.4, 0.48], 19800, PANEL)
    hero.paste(scene, list(scene.geometry))
    handle.paste(scene, ["grasper_handle"])
    jaw.paste(scene, ["grasper_hinge", "grasper_jaw_left", "grasper_jaw_right"], 25, True)
    fig.line([(63, 42), (95, 42)], CPORT, 6)
    fig.text(109, 33, "INSTRUMENT GEOMETRY", 19, CPORT, True, True)
    fig.text(2039, 33, "FRAME PLATE   /   01", 19, SUB, False, True, "rt")
    fig.text(59, 71, "Grasper reference frames", 65, INK, True)
    fig.text(
        65,
        155,
        "Six named frames in grasper_root  ·  right-handed glTF  ·  coordinates in metres",
        24,
        SUB,
    )
    fig.section(91, 224, "A", "Full instrument")
    fig.text(2004, 225, "CLOSED  /  BOTH JAWS 0°", 17, SUB, True, True, "rt")
    # Only the sidecar graphics are coloured in the overview. The model is not edited or re-authored.
    p = hero.pt(at("shaft_axis_origin"))
    fig.line([p, (538, 320), (561, 320)], CSHAFT, 2)
    fig.call(566, 300, "02", "Shaft axis", CSHAFT)
    fig.mark(p, CSHAFT, 5)
    fig.arrow(p + np.array([10, -1]), p + np.array([116, 0.3]), "#e4f4fa", 4.8, 12)
    fig.arrow(p + np.array([10, -1]), p + np.array([116, 0.3]), CSHAFT, 2.1, 8)
    fig.text(631, 367, "+Z  distal", 16, CSHAFT, True, True)
    p = hero.pt(at("grasper_trocar_pivot"))
    fig.circle(p, 11, None, WHITE, 5)
    fig.circle(p, 11, None, CPORT, 2.7)
    fig.line([p + (0, 13), (p[0], 409), (1165, 433)], CPORT, 2)
    fig.call(1169, 421, "05", "Trocar rest point", CPORT, "s₀ = 0.16275 m from the root")
    p = hero.pt(at("tip_ref_closed"))
    fig.diamond(p, 10, CTIP)
    fig.line([p + (2, -12), (1877, 303), (1847, 303)], CTIP, 2)
    fig.call(1640, 269, "01", "Closed tip", CTIP)
    # Full-tool locator badges repeat the detail numbers without inventing independent pivot positions.
    p = hero.pt(at("grasper_vr_grip"))
    fig.circle(p, 6, None, CGRIP, 2)
    fig.line([p - (8, -3), (160, 565), (133, 565)], CGRIP, 2)
    fig.id(92, 551, "06", CGRIP)
    p = hero.pt(pin)
    fig.circle(p, 5, None, INK, 2)
    fig.line([p + (0, 7), (p[0], 414), (1749, 433)], SUB, 2)
    fig.id(1663, 425, "03", CL)
    fig.id(1707, 425, "04", CR)
    fig.line([(690, 530), (1050, 530)], HAIR, 1.5)
    fig.text(690, 546, "INSERTION", 17, CPORT, True, True)
    fig.text(
        690,
        575,
        "Advance through a held scene port → its root-space station moves toward the handle.",
        23,
        TEXT,
    )
    fig.section(91, 705, "B", "Handle registration")
    fig.text(92, 753, "Sidecar frame on the proximal finger loop.", 23, SUB)
    g = at("grasper_vr_grip")
    B = z["grasper_vr_grip"]["basis_root"]
    g0 = handle.pt(g)
    # Trace the actual CAD ellipse over the mesh section, not the outer contour.
    r_major, r_minor = report["handle_section_vs_cad"]["cad_inner_major_minor_semi_axes_m"]
    a = np.linspace(0, 2 * np.pi, 181)
    curve = g + (r_minor * np.cos(a))[:, None] * B["+Y"] + (r_major * np.sin(a))[:, None] * B["+Z"]
    fig.line([handle.pt(v) for v in curve], "#6aad9c", 2.3)
    for k, c, L, shift in [
        ("+X", "#7f3e5b", 0.021, (8, -7)),
        ("+Y", "#3d627c", 0.022, (-15, -27)),
        ("+Z", "#006b60", 0.024, (7, 2)),
    ]:
        tip = handle.pt(g + np.array(B[k]) * L)
        fig.arrow(g0, tip, c, 3.6, 10)
        fig.text(tip[0] + shift[0], tip[1] + shift[1], k, 18, c, True, True)
    fig.circle(g0, 5, CGRIP, WHITE, 2)
    fig.line([g0 + (-5, 4), (124, 1050), (112, 1050), (112, 1063)], CGRIP, 2)
    fig.id(91, 1063, "06", CGRIP)
    fig.call(477, 845, "06", "VR grip frame", CGRIP)
    fig.text(478, 898, "X", 20, "#7f3e5b", True, True)
    fig.text(511, 898, "Through the aperture", 21, TEXT)
    fig.text(478, 936, "Y", 20, "#3d627c", True, True)
    fig.text(511, 936, "Short in-plane axis", 21, TEXT)
    fig.text(478, 974, "Z", 20, "#006b60", True, True)
    fig.text(511, 974, "Long axis toward the tip", 21, TEXT)
    fig.line([(91, 1152), (872, 1152)], HAIR, 1.7)
    fig.text(91, 1176, "ROOT POSITION", 17, CPORT, True, True)
    fig.text(91, 1210, "(0, −0.051, −0.076) m", 29, INK, True, True)
    fig.text(91, 1261, "The aperture centre is in air. This is a tool attachment,", 21, TEXT)
    fig.text(91, 1294, "not a calibrated OpenXR controller pose.", 21, TEXT)
    fig.section(965, 705, "C", "Jaw pivots & contact witnesses")
    fig.text(966, 753, "Open 25° per jaw; both opening axes share one pin.", 23, SUB)
    P = jaw.pt(pin)
    a1 = jaw.pt(pin + np.array([0.0073, 0, 0]))
    a2 = jaw.pt(pin - np.array([0.0073, 0, 0]))
    # Opposite signed opening vectors are collinear through the very same root point.
    fig.arrow(P, a1, "#f6ebe5", 7.0, 17)
    fig.arrow(P, a2, "#e8f1f7", 7.0, 17)
    fig.arrow(P, a1, CL, 4.5, 14)
    fig.arrow(P, a2, CR, 4.5, 14)
    fig.circle(P, 6, INK, WHITE, 2)
    fig.text(a1[0] - 6, a1[1] - 68, "+X  L", 19, CL, True, True)
    fig.line([(a1[0] + 7, a1[1] - 43), (a1[0] + 7, a1[1] - 25), a1 + (2, -4)], CL, 1.5)
    fig.text(a2[0] - 10, a2[1] + 8, "−X  R", 19, CR, True, True, "rt")
    fig.text(974, 889, "Shared pivot", 21, INK, True)
    fig.line([(1036, 921), (1098, 921), P + (-13, -5)], SUB, 2)
    for n, sign, col, tag, label, title_y in [
        ("right", -1, CR, "04", "Right jaw", 824),
        ("left", 1, CL, "03", "Left jaw", 1170),
    ]:
        w = next(w for w in data["moving_contact_witnesses"] if w["name"] == n + "_contact_ref")
        point = pin + R_x(sign * 25) @ w["position_jaw_local_m"]
        p = jaw.pt(point)
        fig.circle(p, 7.2, CFACE, INK, 2.5)
        y = title_y + 21
        fig.line([p + (9, 0), (1666, p[1]), (1704, y), (1716, y)], col, 2)
        fig.call(1726, title_y, tag, label, col)
        fig.text(
            1727,
            title_y + 44,
            "0° → " + ("−" if sign < 0 else "+") + "25° about +X",
            19,
            TEXT,
            False,
            True,
        )
    p = jaw.pt(at("tip_ref_closed"))
    fig.diamond(p, 10, CTIP)
    fig.line([p + (11, 0), (1705, p[1]), (1718, 1033)], CTIP, 2)
    fig.call(1726, 1019, "01", "Fixed closed tip", CTIP)
    fig.text(1727, 1060, "Not a face witness.", 20, TEXT)
    fig.line([(966, 1279), (2006, 1279)], HAIR, 1.7)
    fig.circle((978, 1314), 6.5, CFACE, INK, 2)
    fig.text(998, 1303, "Moving distal face witnesses: 18.933 mm apart at 25°.", 21, TEXT)
    fig.line([(60, 1382), (2040, 1382)], HAIR, 1.5)
    fig.text(60, 1400, "MODEL-SPACE REFERENCE ONLY", 16, CPORT, True, True)
    fig.text(
        454,
        1399,
        "Jaw colours identify parts, not eligible contact surfaces. No runtime or device calibration is implied.",
        18,
        SUB,
    )
    out.parent.mkdir(parents=True, exist_ok=True)
    BG.resize((W, H), Image.Resampling.LANCZOS).save(out, format="PNG", optimize=True, dpi=(170, 170))
    print(out)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--source", type=Path, required=True)
    p.add_argument("--companion", type=Path, default=HERE.parent)
    p.add_argument("--out", type=Path, default=HERE / "frame_overlay.png")
    p.add_argument(
        "--font-dir",
        type=Path,
        default=Path("/usr/share/fonts/truetype/dejavu"),
        help="Directory containing DejaVuSans[Mono][-Bold].ttf",
    )
    args = p.parse_args()
    d = inputs(args.source, args.companion)
    definition, report, scene = build(d)
    saved = json.loads((args.companion / "grasper_frames.json").read_bytes())
    if saved != definition:
        raise ValueError(
            "Stored frame sidecar diverges from verified source; refusing to label a different transform."
        )
    if args.out.resolve().suffix.lower() != ".png":
        raise ValueError("Output must be a PNG, not a model or numeric input.")
    plate(scene, saved, report, args.out, args.font_dir)


if __name__ == "__main__":
    main()
