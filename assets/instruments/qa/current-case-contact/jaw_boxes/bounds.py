"""Deterministic full-solid directed Hausdorff enclosures, double precision (mm).
No dependence on fitting samples or TSDF grids. Inputs are serialized oriented boxes.
"""

from geometry import *
from scipy.spatial import cKDTree
from shapely.geometry import Polygon, MultiPoint, box as rect
from shapely.ops import unary_union
import heapq, math

GUARD = 2e-7  # mm, arithmetic allowance, NOT exact rational/interval arithmetic


def final(low, high, witness, extra):
    assert high >= low - 1e-7
    return dict(
        observed_lower_witness_mm=float(low),
        numerical_lower_bound_mm=max(0, float(low) - GUARD),
        numerical_upper_bound_mm=float(max(low, high)) + GUARD,
        witness_jaw_local_mm=np.asarray(witness).tolist(),
        **extra,
    )


def excess(m, B, tol=0.003):
    S = Dist(m)
    c, h, r = unpack(B)
    tri = np.array(m.triangles)
    samp, idx = trimesh.sample.sample_surface(m, 10000, seed=21)
    samples = np.vstack([samp, tri.mean(axis=1)])
    indices = np.r_[idx, np.arange(len(tri))]
    tree = cKDTree(samples)
    low = -1.0
    w = None
    high = 0.0
    count = 0
    # Explicit solid interior seeds as well as all 6 faces, 12 edges, 8 corners per box.
    for i in range(len(B)):
        u = np.stack(
            np.meshgrid(
                *[
                    np.linspace(-v, v, max(3, int(np.ceil(2 * v / 0.21)) + 1))
                    for v in h[i]
                ],
                indexing="ij",
            ),
            axis=-1,
        ).reshape(-1, 3)
        p = u @ r[i].T + c[i]
        v = np.maximum(0, S(p))
        j = v.argmax()
        if v[j] > low:
            low = v[j]
            w = p[j]
    # Initial cells cover each *entire* closed solid box. Split in its own axes.
    for i in range(len(B)):
        cen = np.zeros((1, 3))
        half = h[i, None].copy()
        depth = 0
        while len(cen):
            count += len(cen)
            depth += 1
            assert (
                depth < 100 and len(cen) < 5000000
            ), "cell budget exceeded; no certificate"
            wc = cen @ r[i].T + c[i]
            sg = S(wc)
            j = sg.argmax()
            if sg[j] > low:
                low = sg[j]
                w = wc[j]
            ub = np.maximum(0, sg + np.linalg.norm(half, axis=1))
            use = np.flatnonzero(ub > low + tol)
            if len(use):
                # For every cell, choose ONE frozen boundary triangle near its center (needn't be nearest).
                # d(point,solid) <= d(point,triangle); d(.,triangle) convex: max at box vertices.
                for jj in np.array_split(use, max(1, math.ceil(len(use) / 3000))):
                    v = (cen[jj, None, :] + CORN * half[jj, None, :]) @ r[i].T + c[i]
                    ix = indices[tree.query(wc[jj])[1]]
                    v = v.reshape(-1, 3)
                    t = np.repeat(tri[ix], 8, axis=0)
                    nearest = trimesh.triangles.closest_point(t, v)
                    weights = trimesh.triangles.points_to_barycentric(
                        t, nearest, method="cross"
                    )
                    weights = np.maximum(0, np.nan_to_num(weights))
                    bad = weights.sum(axis=1) < 1e-20
                    weights[bad] = [1, 0, 0]
                    weights /= weights.sum(axis=1)[:, None]
                    nearest = np.einsum("ni,nij->nj", weights, t)
                    uv = np.linalg.norm(nearest - v, axis=1).reshape(-1, 8).max(axis=1)
                    ub[jj] = np.minimum(ub[jj], uv)
            stay = ub > low + tol
            if (~stay).any():
                high = max(high, float(ub[~stay].max()))
            cen = cen[stay]
            half = half[stay]
            n = len(cen)
            if not n:
                break
            a = np.argmax(half, axis=1)
            dd = np.zeros_like(half)
            dd[np.arange(n), a] = half[np.arange(n), a] * 0.5
            half -= dd
            cen = np.concatenate([cen - dd, cen + dd])
            half = np.concatenate([half, half])
    return final(
        low,
        high,
        w,
        dict(
            cells_checked=count,
            tolerance_mm=tol,
            method="signed-distance Lipschitz and convex triangle vertex upper bounds on a binary partition of all five solid OBBs",
        ),
    )


def clip_half(p, k, x, left):
    d = p[:, k] - x
    mask = d <= 0 if left else d >= 0
    if mask.all():
        return p
    if not mask.any():
        return None
    out = []
    for i in range(len(p)):
        j = (i + 1) % len(p)
        if mask[i]:
            out.append(p[i])
        if mask[i] != mask[j]:
            t = d[i] / (d[i] - d[j])
            q = p[i] + t * (p[j] - p[i])
            q[k] = x
            out.append(q)
    return np.array(out) if out else None


def underreach(m, B, tol=0.002):
    b = unpack(B)
    S = Dist(m)
    low = 0.0
    w = np.array(m.vertices[0])
    heap = []
    idx = 0
    top = 0.0
    count = 0

    def push(lo, hi, polys):
        nonlocal low, w, heap, idx, count, top
        count += 1
        corn = (lo + hi) / 2 + CORN * ((hi - lo) / 2)
        sg = S(corn)
        boundary = np.vstack(polys) if len(polys) else np.empty((0, 3))
        inside = np.vstack([boundary, corn[sg <= 0]])
        safe = np.vstack([inside, corn[(sg > 0) & (sg < GUARD)]])
        # ambiguous corner only widens enclosure
        if not len(safe):
            return
        d = np.array([dbox(safe, c, h, r) for c, h, r in zip(*b)])
        u = d.max(axis=1).min()
        if len(inside):
            v = d[:, : len(inside)].min(axis=0)
            j = v.argmax()
            if v[j] > low:
                low = v[j]
                w = safe[j]
        if u > low + tol:
            idx += 1
            heapq.heappush(heap, (-u, idx, lo, hi, polys))
        else:
            top = max(top, u)

    push(*np.asarray(m.bounds), list(np.asarray(m.triangles)))
    while heap:
        nu, i, lo, hi, polys = heapq.heappop(heap)
        u = -nu
        if u <= low + tol:
            top = max(top, u)
            break  # all other queued upper bounds <= this one
        a = np.argmax(hi - lo)
        mid = (lo[a] + hi[a]) / 2
        lmax = hi.copy()
        lmax[a] = mid
        rmin = lo.copy()
        rmin[a] = mid
        for left, lowcell, highcell in ((True, lo, lmax), (False, rmin, hi)):
            pp = [q for p in polys if (q := clip_half(p, a, mid, left)) is not None]
            push(lowcell, highcell, pp)
        assert count < 300000, "no certificate; cell budget exceeded"
    return final(
        low,
        top,
        w,
        dict(
            cells_checked=count,
            tolerance_mm=tol,
            method="convex bounds on clipped visual cells; witnesses from frozen boundary polygons AND contained cell corners; target is the whole union",
        ),
    )


def window(m, B):
    # Orthogonal projection along jaw-local Y. A planar hole here is a column through the entire jaw.
    polys = [
        p for t in np.asarray(m.triangles) if (p := Polygon(t[:, [0, 2]])).area > 0
    ]
    V = unary_union(polys)
    members = list(V.geoms) if V.geom_type == "MultiPolygon" else [V]
    holes = sorted(
        [Polygon(r) for p in members for r in p.interiors],
        key=lambda p: p.area,
        reverse=True,
    )
    assert holes[0].area > 20 and sum(p.area > 1e-8 for p in holes) == 1
    hole = holes[0]
    boxes = unpack(B)
    P = unary_union(
        [
            MultiPoint(((CORN * h) @ r.T + c)[:, [0, 2]]).convex_hull
            for c, h, r in zip(*boxes)
        ]
    )
    intr = hole.intersection(P)
    clear = hole.difference(P)
    R = rect(-0.95, 7, 0.95, 19.8)
    assert hole.contains(R) and P.disjoint(R)
    return dict(
        projection="XZ shadow; parallel through-rays along local Y, entire solid and all 5 boxes including overlaps",
        visual_open_area_mm2=hole.area,
        blocked_area_mm2=intr.area,
        remaining_open_area_mm2=clear.area,
        fraction_open=clear.area / hole.area,
        visual_window_bounds_xz_mm=list(hole.bounds),
        connected_open_components=sum(
            x.area > 1e-8
            for x in (
                list(clear.geoms) if clear.geom_type == "MultiPolygon" else [clear]
            )
        ),
        clear_test_rectangle_bounds_xz_mm=list(R.bounds),
        clear_test_rectangle_area_mm2=R.area,
        rectangle_to_visual_shadow_mm=R.distance(V),
        rectangle_to_proxy_shadow_mm=R.distance(P),
        projection_area_roundoff_mm2=1e-8,
    )
