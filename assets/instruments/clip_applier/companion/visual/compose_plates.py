#!/usr/bin/env python3
"""Compose two labelled plates from Blender passes and exact mesh sections. Usage: python compose_plates.py <pass-dir> [--out <plate-dir>]"""

import argparse, math, json
from pathlib import Path
from functools import lru_cache
from PIL import Image, ImageDraw, ImageFont
from clip_mesh import *
from measure_visual import weld_mm

S = 2
W = 1800
PAPER = "#F7F7F2"
INK = "#142C32"
MUT = "#4B6368"
TEAL = "#00695E"
GOLD = "#B47616"
RULE = "#C4D2CF"
WHITE = "#FFFFFF"
NAVY = "#253E49"
LIGHT = "#ABEDDF"
METAL = "#748C98"
STEEL = "#566D78"
FONTS = "/usr/share/fonts/truetype/dejavu/"
FONT_NAMES = {
    "regular": "DejaVuSans.ttf",
    "bold": "DejaVuSans-Bold.ttf",
    "sans": "DejaVuSansCondensed.ttf",
    "sans_b": "DejaVuSansCondensed-Bold.ttf",
    "serif": "DejaVuSerif.ttf",
    "mono": "DejaVuSansMono.ttf",
}


@lru_cache(None)
def font(size, style):
    return ImageFont.truetype(FONTS + FONT_NAMES[style], int(size * S))


class Board:
    def __init__(self, h):
        self.img = Image.new("RGB", (W * S, h * S), PAPER)
        self.d = ImageDraw.Draw(self.img)
        self.h = h

    def rect(self, box, fill, outline=None, w=1):
        self.d.rectangle(tuple(round(i * S) for i in box), fill, outline, int(w * S))

    def tx(self, x, y, t, size=24, fill=INK, style="regular", anchor="lt"):
        self.d.text(
            (int(x * S), int(y * S)),
            t,
            font=font(size, style),
            fill=fill,
            anchor=anchor,
            stroke_width=0,
        )

    def line(self, pts, color, w=1):
        self.d.line(
            [(int(x * S), int(y * S)) for x, y in pts],
            fill=color,
            width=max(1, round(w * S)),
            joint="curve",
        )

    def circ(self, pt, r, fill, outline=None, w=1):
        x, y = pt
        self.d.ellipse(
            ((x - r) * S, (y - r) * S, (x + r) * S, (y + r) * S),
            fill,
            outline,
            max(1, round(w * S)),
        )

    def poly(self, pts, fill):
        self.d.polygon([(round(x * S), round(y * S)) for x, y in pts], fill=fill)

    def dash(self, points, fill, w=2, on=10, off=5):
        p = np.array(points, float)
        d = np.linalg.norm(np.diff(p, axis=0), axis=1)
        cum = np.r_[0, np.cumsum(d)]

        def at(t):
            return tuple(np.interp(t, cum, p[:, i]) for i in [0, 1])

        for k in np.arange(0, cum[-1], on + off):
            last = min(k + on, cum[-1])
            idx = (cum > k) & (cum < last)
            self.line([at(k), *p[idx], at(last)], fill, w)

    def layer(self, path, x, y, width, crop=None):
        src = Image.open(path).convert("RGBA")
        src = src.crop(crop) if crop else src
        ww = round(width * S)
        hh = round(ww * src.height / src.width)
        im = src.resize((ww, hh), Image.Resampling.LANCZOS)
        self.img.paste(im, (int(x * S), int(y * S)), im)

    def save(self, p):
        self.img.resize((W, self.h), Image.Resampling.LANCZOS).save(p, optimize=True)

    def header(self, title, sub, index):
        self.rect((64, 36, 91, 42), TEAL)
        self.tx(103, 30, "SURGICAL REHEARSAL   /   INSTRUMENT ASSETS", 17, TEAL, "bold")
        self.tx(1736, 31, "CLIP APPLIER     /     " + index, 18, MUT, "mono", "rt")
        self.tx(60, 62, title, 62, INK, "serif")
        self.tx(65, 139, sub, 23, MUT)

    def footer(self, s):
        y = self.h - 56
        self.line([(64, y), (1736, y)], RULE, 1)
        self.tx(64, y + 15, s, 16, MUT, "sans")
        self.tx(1736, y + 15, "VIRTUAL EDUCATION ONLY", 15, TEAL, "bold", "rt")


def project(pt, r, ofs, w):
    t = np.array(r["target_root_m"])
    d = np.array(r["camera_from_target_root_direction"])
    d /= np.linalg.norm(d)
    rt = np.cross([0.0, 1.0, 0.0], d)
    rt /= np.linalg.norm(rt)
    up = np.cross(d, rt)
    h = w * r["resolution_xy"][1] / r["resolution_xy"][0]
    v = np.array(pt) - t
    return (
        ofs[0] + w / 2 + (v @ rt) * w / r["ortho_width_m"],
        ofs[1] + h / 2 - (v @ up) * w / r["ortho_width_m"],
    )


def tag(b, at, pts, text, tx, ty):
    b.line([at, *pts], PAPER, 1.8)
    b.circ(at, 5, NAVY, "#F2EACD", 1.6)
    f = font(20, "sans_b")
    tw = f.getlength(text) / S
    b.rect((tx - 10, ty - 7, tx + tw + 10, ty + 27), NAVY)
    b.tx(tx, ty, text, 20, WHITE, "sans_b")


def overview(passes, receipt, frames, out):
    b = Board(1088)
    b.header(
        "Clip applier",
        "A loaded virtual instrument with two rigid jaws and one detachable, shape-changing clip.",
        "01 / 02",
    )
    b.rect((64, 185, 1736, 674), "#72898C")
    b.layer(passes / "instrument.png", 64, 194, 1672)
    b.tx(87, 204, "OPEN / LOADED", 16, "#0B2026", "bold")
    b.tx(1714, 205, "ORTHOGRAPHIC STUDIO VIEW", 15, "#0B2026", "bold", "rt")
    fr = {i["role"]: i for i in frames["frames"]}
    r = receipt["views"]["instrument"]
    point = lambda xyz: project(xyz, r, (64, 194), 1672)
    at = point(fr["shaft_axis"]["position_root_m"])
    tag(
        b,
        at,
        [(at[0] + 30, 260), (at[0] + 78, 260)],
        "Shaft origin  ·  0 mm",
        at[0] + 84,
        247,
    )
    at = point(fr["default_trocar_point"]["position_root_m"])
    tag(
        b,
        at,
        [(at[0] + 26, 262), (at[0] + 47, 262)],
        "Default port  ·  160.5 mm",
        at[0] + 54,
        249,
    )
    at = point(fr["left_jaw_pivot"]["position_root_m"])
    tag(
        b,
        at,
        [(at[0] - 35, 417), (at[0] - 130, 417)],
        "Jaw pivots  ·  330 mm",
        at[0] - 322,
        406,
    )
    at = point(fr["handle_grip"]["position_root_m"])
    tag(
        b,
        at,
        [(at[0] + 32, 569), (at[0] + 64, 569)],
        "Controller-grip frame",
        at[0] + 74,
        557,
    )
    b.tx(87, 639, "+Z DISTAL  →", 16, "#0B2026", "bold")
    b.tx(
        1714,
        638,
        "Labels give +Z stations from the shaft–handle junction.",
        18,
        "#0B2026",
        "sans",
        "rt",
    )
    b.tx(65, 708, "01   /   RIG REGISTRATION", 18, TEAL, "bold")
    b.tx(64, 748, "Bind at the pin, not the nose.", 32, INK, "serif")
    b.tx(65, 804, "Left / upper and right / lower jaws share a pin centre.", 21, MUT)
    b.tx(
        65,
        838,
        "From open, set +7.5° and −7.5° about local +X at full stroke.",
        21,
        MUT,
    )
    b.tx(65, 902, "347.720 mm", 33, INK, "sans_b")
    b.tx(65, 946, "Open jaw reach", 20, MUT)
    b.tx(332, 902, "348.074 mm", 33, INK, "sans_b")
    b.tx(332, 946, "Full-stroke jaw reach", 20, MUT)
    b.line([(805, 713), (805, 975)], RULE)
    b.tx(850, 708, "02   /   PORT REGISTRATION", 18, TEAL, "bold")
    b.tx(849, 748, "Only the straight shaft defines the station.", 32, INK, "serif")
    b.tx(
        850,
        805,
        "At runtime, project the scene port onto the current shaft axis.",
        21,
        MUT,
    )
    b.tx(
        850,
        839,
        "Reject off-axis and out-of-span cases; the midpoint is only a seed.",
        21,
        MUT,
    )
    b.tx(850, 902, "0–321 mm", 33, INK, "sans_b")
    b.tx(850, 946, "Straight span  ·  Ø5.00 mm", 20, MUT)
    b.tx(1215, 902, "Ø6.70 mm", 33, INK, "sans_b")
    b.tx(1215, 946, "Distal housing  ·  no 5 mm port claim", 20, MUT)
    b.footer(
        "6 visible meshes   /   6 indexed primitives   /   5,586 triangles   /   metre-scale glTF"
    )
    b.save(out / "instrument_overview.png")


def cut(ps, k, c, normal, origin):
    v, _, f = posed(ps, "clip_applier_" + k, c)
    m = weld_mm(v, f)
    return m.section(plane_normal=normal, plane_origin=origin).discrete


def detailed(passes, receipt, frames, ps, out):
    b = Board(1440)
    b.header(
        "Clip seat & closure",
        "Same camera, same magnification. The lower sections explain what the external views conceal.",
        "02 / 02",
    )
    for x, key, h, d, txt in [
        (
            64,
            "loaded",
            "01   /   LOADED",
            "REST  ·  c = 0",
            "The open clip is already seated.",
        ),
        (
            920,
            "formed",
            "02   /   FORMED",
            "FULL STROKE  ·  c = 1",
            "Only the clip deforms; the jaws rotate rigidly.",
        ),
    ]:
        b.rect((x, 186, x + 816, 711), NAVY)
        b.tx(x + 22, 205, h, 20, LIGHT, "bold")
        b.tx(x + 794, 205, d, 18, WHITE, "mono", "rt")
        b.layer(passes / (key + ".png"), x, 236, 816, (0, 22, 935, 504))
        b.rect((x, 665, x + 816, 711), NAVY)
        b.tx(x + 22, 677, txt, 21, WHITE, "sans")
    b.tx(64, 749, "03   /   MEDIAN SECTION", 18, TEAL, "bold")
    b.tx(64, 785, "The jaws do not finish parallel.", 33, INK, "serif")
    b.tx(
        64,
        834,
        "x = 0 through the shoes and clip. Both states use the same root coordinates.",
        20,
        MUT,
        "sans",
    )
    b.line([(1117, 752), (1117, 1350)], RULE)
    b.tx(1156, 749, "04   /   TRANSVERSE SECTION", 18, TEAL, "bold")
    b.tx(1155, 785, "Inside the upper seat", 33, INK, "serif")
    b.tx(1156, 834, "Loaded at root z = 342 mm; +X is horizontal.", 20, MUT, "sans")
    # Same scale on both axes, no perspective, lines logically distinguish true cross-section from shading.
    scl = 47.0
    side = lambda z, y: (170 + (z - 334.0) * scl, 1087 - y * scl)
    b.line([side(334.1, 0), side(349.25, 0)], RULE, 1)
    for k, color in [
        ("jaw_left", "#96A8AB"),
        ("jaw_right", "#96A8AB"),
        ("clip", "#CF932E"),
    ]:
        for pts in cut(ps, k, 1, [1, 0, 0], [0, 0, 0]):
            coords = [side(z, y) for x, y, z in pts]
            b.poly(coords, color)
            b.line(coords, "#49606B" if k != "clip" else "#925906", 1.6)
    for k, color in [("jaw_left", TEAL), ("jaw_right", TEAL), ("clip", "#8C631F")]:
        for pts in cut(ps, k, 0, [1, 0, 0], [0, 0, 0]):
            coords = [side(z, y) for x, y, z in pts]
            b.dash(coords, color, 2.4 if k == "clip" else 2.1, 12, 5)
    # Local ruler independent of model outlines; same physical scale as the median panel.
    bx = 116
    by = 1273
    b.line([(bx, by), (bx + 2 * scl, by)], INK, 3)
    b.line([(bx, by - 6), (bx, by + 6)], INK, 2)
    b.line([(bx + 2 * scl, by - 6), (bx + 2 * scl, by + 6)], INK, 2)
    b.tx(bx + 2 * scl + 10, by - 8, "2 mm", 18, MUT, "mono")
    y = 1304
    b.dash([(80, y + 3), (135, y + 3)], TEAL, 2.5, 11, 5)
    b.dash([(80, y + 14), (135, y + 14)], "#8C631F", 2.5, 11, 5)
    b.tx(147, y, "Loaded / outlines", 19, MUT, "sans")
    b.rect((364, y + 1, 389, y + 17), "#96A8AB")
    b.tx(400, y, "Formed jaw", 19, MUT, "sans")
    b.rect((582, y + 1, 607, y + 17), "#CF932E")
    b.tx(618, y, "Formed clip", 19, MUT, "sans")
    b.tx(
        65,
        1350,
        "Seat angle: 20.41° open → 5.41° formed.   Relative travel: 15° total.",
        22,
        INK,
        "sans_b",
    )
    # Transverse section in millimetres, equal scale in x and y. Both traces from actual intersected triangles.
    cx = 1446
    cy = 1203
    sc = 185.0
    cross = lambda x, y: (cx + x * sc, cy - (y - 1.76) * sc)
    upper = cut(ps, "jaw_left", 0, [0, 0, 1], [0, 0, 342])[0]
    arms = cut(ps, "clip", 0, [0, 0, 1], [0, 0, 342])
    arm = max(arms, key=lambda p: p[:, 1].mean())
    uc = [cross(x, y) for x, y, _ in upper]
    ac = [cross(x, y) for x, y, _ in arm]
    b.poly(uc, "#B2C2C5")
    b.line(uc, STEEL, 2)
    b.poly(ac, "#D39A39")
    b.line(ac, "#986113", 2)
    # Register dimensions by actual face coordinates, not by stroke thickness or a perspective view.
    inner_x = np.unique(np.round(np.abs(upper[:, 0]), 5))
    lo = np.isclose(upper[:, 1], 2.08, atol=1e-4)
    rs = upper[lo]
    bed_half = min(abs(x) for x, _, _ in rs)
    cw = np.ptp(arm[:, 0])
    assert abs(2 * bed_half - 0.98) < 2e-5 and abs(cw - 0.8) < 2e-5
    bed_y = arm[:, 1].max()
    ay = arm[:, 1].min()
    u = lambda x: cross(x, 0)[0]
    b.line([cross(-bed_half, bed_y), cross(bed_half, bed_y)], TEAL, 3.2)
    top_y = 898
    btm_y = 1230
    for half, y, ref, col in [
        (bed_half, top_y, bed_y, TEAL),
        (cw / 2, btm_y, ay, "#985F0D"),
    ]:
        for sign in [-1, 1]:
            xs = u(sign * half)
            ye = cross(sign * half, ref)[1]
            b.dash([(xs, y), (xs, ye)], col, 1.4, 5, 5)
            b.line([(xs, y - 6), (xs, y + 6)], col, 2)
        b.line([(u(-half), y), (u(half), y)], col, 1.8)
    b.tx(cx, top_y - 28, "0.98 mm channel", 19, TEAL, "sans_b", "mt")
    b.tx(cx, btm_y + 12, "0.80 mm clip", 19, "#875408", "sans_b", "mt")
    b.tx(1156, 1293, "0.09 mm nominal clearance on each side.", 22, INK, "sans_b")
    b.tx(1156, 1331, "Clip-seat contact is not a tissue hit.", 21, MUT, "sans")
    b.footer(
        "GLB mesh sections in millimetres. Gold marks the separate clip; section panels have independent, undistorted scales."
    )
    b.save(out / "clip_seat_detail.png")


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("passes", type=Path)
    p.add_argument("--asset", type=Path, default=DEFAULT)
    p.add_argument("--out", type=Path, default=HERE)
    a = p.parse_args()
    a.out.mkdir(parents=True, exist_ok=True)
    j, b = read(a.asset)
    receipt = json.loads((a.passes / "render_verification.json").read_text())
    frames = json.loads((HERE.parent / "clip_applier_frames.json").read_text())
    assert receipt["source_sha256"] == frames["asset_sha256"] == sha(a.asset)
    overview(a.passes, receipt, frames, a.out)
    detailed(a.passes, receipt, frames, primitives(j, b), a.out)
