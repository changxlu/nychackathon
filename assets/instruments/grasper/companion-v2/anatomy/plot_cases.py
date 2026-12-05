#!/usr/bin/env python3
"""Plot actual organ armature sections from companion case_fit.json; no model bytes embedded."""

import sys

sys.dont_write_bytecode = True
from assess_cases import (
    arr,
    load_case,
    prepare_tool,
    section,
    tm,
    np,
    Path,
    CO,
    SI,
    CASE_INFO,
)
import argparse, json, csv
import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib.lines import Line2D
from matplotlib.patches import Rectangle, Patch
from shapely.geometry import Polygon

INK = "#172D36"
MUT = "#455F69"
GRID = "#DCE5E4"
TEAL = "#0F716D"
FILL = "#D2EBE6"
GOLD = "#A56808"
GOLDF = "#F0CD80"
VIO = "#5734A1"
FAIL = "#A74237"


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--assets", type=Path, required=True)
    ap.add_argument("--visual", type=Path, required=True)
    ap.add_argument("--spec", type=Path, required=True)
    ap.add_argument("--results", type=Path, required=True)
    a = ap.parse_args()
    D = a.results
    J = json.loads((D / "case_fit.json").read_text())
    rows = list(csv.DictReader((D / "section_calipers.csv").open()))
    poses = {p["pose_id"]: p for p in J["full_poses"]}
    search = {p["pose_id"]: p for p in J["searches"]}
    meshes = prepare_tool(a.visual, a.spec)[0]
    plt.rcParams.update(
        {
            "font.family": "DejaVu Sans",
            "font.size": 10,
            "text.color": INK,
            "axes.labelcolor": MUT,
            "axes.edgecolor": "#92A5A8",
            "xtick.color": MUT,
            "ytick.color": MUT,
            "svg.fonttype": "none",
        }
    )
    fig = plt.figure(figsize=(16.0, 10.85), facecolor="white")
    gs = fig.add_gridspec(
        2,
        3,
        width_ratios=[1.04, 1, 1],
        left=0.065,
        right=0.977,
        top=0.758,
        bottom=0.258,
        hspace=0.55,
        wspace=0.26,
    )
    fig.text(
        0.047,
        0.959,
        "A N A T O M Y   /   R I G I D   G E O M E T R Y",
        color=TEAL,
        weight="bold",
        size=10,
    )
    fig.text(
        0.047, 0.904, "A narrow contour is not a jaw-fit test", weight="bold", size=31
    )
    fig.text(
        0.047,
        0.865,
        "Two native CT-derived gallbladder meshes  •  ±25° accepted visual jaws  •  section calipers, then finite 3-D placements",
        size=13,
        color=MUT,
    )
    fig.add_artist(
        Line2D(
            [0.047, 0.975],
            [0.839, 0.839],
            transform=fig.transFigure,
            color="#A5C6BF",
            lw=1.2,
        )
    )
    for j, (x, txt) in enumerate(
        zip(
            [0.065, 0.41, 0.70],
            [
                "01   Whole-section width",
                "02   Inferior cap in the jaws",
                "03   Midbody margin in the jaws",
            ],
        )
    ):
        fig.text(x, 0.805, txt, size=14, weight="bold")
    for row, (cid, info) in enumerate(CASE_INFO.items()):
        m = load_case(a.assets / cid / "gallbladder.glb")
        cs = [r for r in rows if r["case_id"] == cid]
        w = arr([float(r["min_feret_mm"]) for r in cs])
        s = arr([int(r["s_percent"]) for r in cs])
        ax = fig.add_subplot(gs[row, 0])
        ax.axvspan(34, 66, color="#ECF3F2", lw=0)
        ax.plot(s, w, color=TEAL, lw=2.7)
        ax.axhline(18.933298, color=GOLD, ls="--", lw=1.5)
        ax.text(
            34, 15.6, "18.93 mm distal witnesses", color=GOLD, size=9, weight="bold"
        )
        ax.text(50, 4, "body proxy", ha="center", color=MUT, size=9)
        ax.scatter([50], [w[49]], s=27, color=TEAL, zorder=4)
        ax.annotate(
            f"{w[49]:.1f}",
            (50, w[49]),
            xytext=(-2, 8),
            textcoords="offset points",
            ha="center",
            color=TEAL,
            weight="bold",
            size=10,
        )
        ax.set(
            xlim=(0, 100),
            ylim=(0, 38),
            xticks=[0, 25, 50, 75, 100],
            yticks=[0, 10, 20, 30],
            xlabel="Inferior → superior axis position (%)",
            ylabel="Minimum caliper (mm)",
        )
        ax.set_title(
            f"{cid}   /   {info[0]}",
            loc="left",
            pad=8,
            weight="bold",
            size=12,
            color=INK,
        )
        ax.grid(axis="y", color=GRID, lw=0.65)
        ax.spines[["top", "right"]].set_visible(False)
        for j in (1, 2):
            ax = fig.add_subplot(gs[row, j])
            cap = j == 1
            pid = (
                (f"{cid}-s" + ("03" if row == 0 else "01") + "-whole")
                if cap
                else f"{cid}-s50-margin"
            )
            p = poses.get(
                pid, search[pid]["first_or_least_overlapping_tested_candidate"]
            )
            B, H = arr(p["basis_columns_tool_XYZ_in_case"]), arr(p["hinge_case_xyz_mm"])

            # Map case points to this full open hinge-relative coordinate system; axial sections are actual triangle-plane loops.
            def loops(mesh, x, case):
                if case:
                    normal = B[:, 0]
                    org = H + x * normal
                else:
                    normal = arr([1, 0, 0])
                    org = arr([x, 0, 0])
                seg = section(mesh, normal, org)
                if len(seg) == 0:
                    return []
                ll = tm.load_path(seg).discrete
                if case:
                    ll = [(l - H) @ B for l in ll]
                return [l[:, [2, 1]] for l in ll]

            witem = None
            if "witnesses" in p:
                candidates = [
                    w for w in p["witnesses"] if w["patch_pair"].startswith("rail")
                ]
                witem = (
                    max(candidates, key=lambda w: w["inside_mesh_chord_mm"])
                    if candidates
                    else p["max_chord_witness"]
                )
                x = witem["local_x_mm"]
            else:
                x = 1.68  # inward toward broader neighboring section
            core = loops(m, x, True)
            mid = loops(m, 0, True)
            jawloops = [l for jaw in meshes[:2] for l in loops(jaw, x, False)]
            realpoly = [Polygon(l).buffer(0) for l in core]
            for l in core:
                ax.fill(*l.T, facecolor=FILL, edgecolor=TEAL, lw=1.6, zorder=2)
            for l in jawloops:
                ax.fill(*l.T, facecolor=GOLDF, edgecolor=GOLD, lw=1, zorder=4)
                for poly in realpoly:
                    hit = Polygon(l).buffer(0).intersection(poly)
                    if not hit.is_empty:
                        for f in (hit.geoms if hasattr(hit, "geoms") else [hit]):
                            if f.geom_type == "Polygon" and f.area > 0.005:
                                ax.fill(
                                    *np.asarray(f.exterior.coords).T,
                                    facecolor=FAIL,
                                    edgecolor=FAIL,
                                    hatch="////",
                                    zorder=6,
                                )
            if cap:
                for l in mid:
                    ax.plot(*l.T, color="#284C5C", ls=(0, (4, 2)), lw=1.3, zorder=5)
            if witem:
                ent = (arr(witem["entry_case_xyz_mm"]) - H) @ B
                ex = (arr(witem["exit_case_xyz_mm"]) - H) @ B
                s0 = witem["local_z_mm"]
                ax.plot(
                    [s0 * CO] * 2, [-s0 * SI, s0 * SI], ":", lw=1.5, color=VIO, zorder=7
                )
                ax.plot([ent[2], ex[2]], [ent[1], ex[1]], lw=3, color=VIO, zorder=8)
                ax.scatter([ent[2], ex[2]], [ent[1], ex[1]], s=13, color=VIO, zorder=8)
            ax.set_aspect("equal", adjustable="box")
            ax.spines[["right", "top"]].set_visible(False)
            ax.set_xlabel("Tool +Z distal (mm)", labelpad=3)
            ax.set_ylabel("Tool Y (mm)", labelpad=1)
            ax.tick_params(labelsize=9)
            ax.grid(color=GRID, lw=0.55)
            ax.set_axisbelow(True)
            if cap:
                ax.set(
                    xlim=(-2, 33),
                    ylim=(-14, 14),
                    xticks=[0, 10, 20],
                    yticks=[-10, 0, 10],
                )
                title = (
                    "3%   •   clear entry"
                    if row == 0
                    else "1%   •   this pose hits gallbladder"
                )
                sub = (
                    "8.35 mm central caliper" if row == 0 else "6.26 mm central caliper"
                )
            else:
                allpts = np.vstack(core + jawloops)
                lo = allpts.min(axis=0)
                hi = allpts.max(axis=0)
                ax.set(xlim=(lo[0] - 2, hi[0] + 2), ylim=(lo[1] - 3, hi[1] + 3))
                title = "50%   •   " + (
                    f'clear entry (tilt {p["tilt_deg"]}°)'
                    if p["entry_status"].startswith("all_five")
                    else "this pose hits liver"
                )
                sub = f'{witem["inside_mesh_chord_mm"]:.2f} mm rail chord; not a whole span'
            ax.set_title(
                title,
                loc="left",
                pad=7,
                weight="bold",
                size=11,
                color=(INK if "clear" in title else FAIL),
            )
            ax.text(
                0.0, -0.30, sub, transform=ax.transAxes, ha="left", size=9.5, color=MUT
            )
    fig.add_artist(
        Line2D(
            [0.047, 0.975],
            [0.154, 0.154],
            transform=fig.transFigure,
            color="#A5C6BF",
            lw=1.0,
        )
    )
    handles = [
        Patch(facecolor=FILL, edgecolor=TEAL, label="Gallbladder at sampled rail"),
        Line2D([0], [0], ls="--", color="#284C5C", label="Central cap plane"),
        Patch(facecolor=GOLDF, edgecolor=GOLD, label="Actual jaw at same rail"),
        Line2D([0], [0], lw=3, color=VIO, label="Inside-mesh chord"),
        Patch(facecolor=FAIL, hatch="////", label="Same-plane overlap"),
    ]
    fig.legend(
        handles=handles,
        loc="upper left",
        bbox_to_anchor=(0.046, 0.145),
        borderaxespad=0,
        ncol=5,
        frameon=False,
        fontsize=10,
        handlelength=1.65,
        columnspacing=1.6,
    )
    fig.text(
        0.047,
        0.100,
        "Case 002: the illustrated poses fail. These are not impossibility findings for all placements. The liver was tested in 3-D but is not drawn.",
        size=10.4,
        color=MUT,
    )
    fig.text(
        0.047,
        0.075,
        "Calipers measure the exterior silhouette, not lumen or wall thickness. Cap and midbody denote geometric locations, not reviewed landmarks.",
        size=10,
        color=MUT,
    )
    fig.text(
        0.047,
        0.051,
        "Case meshes: TotalSegmentator CT s0306 / s0325, Wasserthal et al. (CC BY 4.0). Pinned main 685fc948. Sections and placements: this analysis.",
        size=9.5,
        color=MUT,
    )
    fig.text(0.047, 0.021, "Not for clinical use", size=12, weight="bold", color=INK)
    fig.text(
        0.975,
        0.021,
        "COMPANION V2   /   ANATOMY",
        ha="right",
        size=8.5,
        color=MUT,
        weight="bold",
    )
    fig.savefig(
        D / "case_profiles_and_poses.png",
        dpi=150,
        metadata={
            "Title": "Case profiles and finite jaw poses — Not for clinical use",
            "Description": "TotalSegmentator, Wasserthal et al., https://zenodo.org/records/10047292 ; CC BY 4.0 https://creativecommons.org/licenses/by/4.0/ ; derived organ sections and instrument overlays.",
        },
    )
    plt.close(fig)


if __name__ == "__main__":
    main()
