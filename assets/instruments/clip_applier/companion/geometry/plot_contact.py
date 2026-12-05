#!/usr/bin/env python3
"""Optional inspection plate. Use the final visual and its companion; no engine or STEP input."""

import sys

sys.dont_write_bytecode = True
from pathlib import Path
import json
import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib.patches import Polygon
import numpy as np
import trimesh
from clip_geometry import Glb, L, clip, bed

D = Path(__file__).resolve().parents[1]
v = Glb(D.parent / "clip_applier.glb")
p = Glb(D / "proxy_reference.glb")
ref = json.loads((D / "clip_applier_contact_reference.json").read_text())
spec = json.loads((D / "proxy_spec.json").read_text())
S = ref["seat_regions"][0]
A = ref["paired_clip_arm_regions"][0]
dark = "#193447"
muted = "#49616d"
blue = "#157277"
pale = "#b6dbd9"
gold = "#c57b18"
butter = "#f8d69a"
border = "#405662"
paper = "#ffffff"
smoke = "#e4eaec"
pfont = {"color": dark, "fontfamily": "DejaVu Sans"}
plt.rcParams.update(
    {
        "font.family": "DejaVu Sans",
        "font.size": 10,
        "axes.labelsize": 10,
        "axes.edgecolor": "#809198",
        "axes.labelcolor": muted,
        "xtick.color": muted,
        "ytick.color": muted,
        "axes.spines.top": False,
        "axes.spines.right": False,
    }
)
fig = plt.figure(figsize=(12.4, 6.7), facecolor=paper)
fig.text(
    0.055,
    0.932,
    "CLIP APPLIER   /   GEOMETRY CHECK",
    fontsize=10,
    weight="bold",
    color=blue,
)
fig.text(
    0.055,
    0.845,
    "Only the finite jaw bed is a seat.",
    fontsize=25,
    weight="bold",
    **pfont
)
fig.text(
    0.055,
    0.79,
    "Open, loaded left/upper jaw. Geometry comes from the final indexed GLBs; all axes are in millimetres.",
    fontsize=12,
    color=muted,
)
ax = fig.add_axes([0.082, 0.286, 0.415, 0.399])
ax2 = fig.add_axes([0.596, 0.286, 0.355, 0.399])
for x, title, sub in [
    (
        0.055,
        "01   Finite face",
        "Projection onto jaw-local X and Z; axes scaled separately.",
    ),
    (
        0.55,
        "02   Transverse section",
        "At jaw-local z = 12.0; upper bed height is the zero line.",
    ),
]:
    fig.text(x, 0.715, title, fontsize=13, weight="bold", **pfont)
    fig.text(x, 0.18, sub, fontsize=10, color=muted)
verts, f = v.geo(L)
poly = np.asarray(S["parent_local_polygon_rest_m"]) * 1000
ax.add_patch(
    Polygon(
        poly[:, [2, 0]], closed=True, facecolor=pale, edgecolor=blue, lw=2.2, zorder=2
    )
)
for tri in verts[f[S["triangle_ordinals_0_based"]]]:
    abc = tri[[0, 1, 2, 0]]
    ax.plot(abc[:, 2], abc[:, 0], color=blue, lw=0.6, zorder=3)
cp = np.asarray(A["root_rest_polygon_m"]) * 1000 - v.worldrest(L)
ax.add_patch(
    Polygon(
        cp[:, [2, 0]], closed=True, facecolor=butter, edgecolor=gold, lw=1.8, zorder=4
    )
)
ax.text(
    12.5,
    0.02,
    "Paired outer clip arm",
    color="#653d08",
    weight="bold",
    ha="center",
    va="center",
    fontsize=10,
    zorder=6,
    bbox=dict(facecolor=butter, edgecolor="none", pad=1.5),
)
ax.annotate(
    "Tang notch\nexcluded",
    xy=(5.25, -0.30),
    xytext=(7.05, -0.76),
    color=dark,
    fontsize=9.5,
    arrowprops=dict(arrowstyle="->", color=dark, lw=0.9),
    ha="left",
)
ax.axvline(12, color=dark, lw=0.8, ls=":", zorder=5)
ax.text(12, 0.63, "section at z = 12", ha="center", fontsize=9, color=muted)
ax.set_xlim(4, 18)
ax.set_ylim(-0.86, 0.84)
ax.set_xticks([4.8, 8, 12, 17.2])
ax.set_yticks([-0.49, 0, 0.49])
ax.set_xlabel("Z  ·  distal →")
ax.set_ylabel("X  ·  transverse")


def section(a, verts, faces, offset, style):
    m = trimesh.Trimesh(verts + offset, faces, process=True)
    cut = m.section([0, 0, 1], [0, 0, 12])
    if cut is None:
        return
    for chain in cut.discrete:
        if chain[:, 1].max() < 1.5:
            continue
        a.add_patch(
            Polygon(np.c_[chain[:, 0], chain[:, 1] - bed(12)], closed=True, **style)
        )


section(
    ax2,
    verts,
    f,
    np.zeros(3),
    dict(facecolor=smoke, edgecolor=border, lw=1.6, zorder=2),
)
for e in spec["proxies"]:
    if e["visual_parent"] == L:
        node = e["proxy_node"]
        pv, pf = p.geo(node)
        section(
            ax2,
            pv,
            pf,
            p.rest(node),
            dict(facecolor="#92a5b1", edgecolor=border, lw=1.0, zorder=3),
        )
cv, cf = v.geo(clip)
section(
    ax2,
    cv,
    cf,
    v.worldrest(clip) - v.worldrest(L),
    dict(facecolor=butter, edgecolor=gold, lw=1.8, zorder=4),
)
ax2.plot([-0.49, 0.49], [0, 0], lw=3.0, color=blue, zorder=5)
ax2.text(
    0,
    0.53,
    "Solid backing",
    ha="center",
    va="center",
    fontsize=10,
    color="#162e3d",
    weight="bold",
)
ax2.text(
    0,
    -0.235,
    "Clip",
    zorder=7,
    ha="center",
    va="center",
    color="#663f08",
    weight="bold",
)
ax2.set_xlim(-1.18, 1.18)
ax2.set_ylim(-0.56, 1.18)
ax2.set_aspect("equal", adjustable="box")
ax2.set_xlabel("X  ·  transverse")
ax2.set_ylabel("Y relative to bed")
ax2.set_xticks([-1, -0.5, 0, 0.5, 1])
ax2.set_yticks([-0.4, 0, 0.4, 0.8, 1.0])
fig.add_artist(
    plt.Line2D(
        [0.055, 0.95],
        [0.136, 0.136],
        transform=fig.transFigure,
        color="#cbd5d8",
        lw=0.9,
    )
)
fig.text(0.055, 0.087, "Bed: |x| ≤ 0.49*", fontsize=10.5, color=blue, weight="bold")
fig.text(
    0.275, 0.087, "Clip: |x| ≤ 0.40", fontsize=10.5, color="#87520a", weight="bold"
)
fig.text(
    0.485, 0.087, "Proxy rails: |x| ≥ 0.50", fontsize=10.5, color=dark, weight="bold"
)
fig.text(
    0.74, 0.087, "Backing inset: 0.040 in Y", fontsize=10.5, color=dark, weight="bold"
)
fig.text(
    0.055,
    0.04,
    "*Not a rectangle: the negative-X proximal notch is outside the seat. The opposite jaw has the mirrored notch.",
    fontsize=9,
    color=muted,
)
fig.savefig(D / "geometry" / "seat_geometry.png", dpi=150, facecolor="white")
plt.close(fig)
