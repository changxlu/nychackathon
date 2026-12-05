"""Finite box distances in hinge millimetres. Two deliberately different kernels.

Primary: for these width-contained fixtures, exact local U/Z projection with
closed polygon distance and a lifted X witness. Independent: 3-D Minkowski
polytope, containing every vertex pair, without projection or width assumptions.
"""

import math
import numpy as np
from scipy.spatial import ConvexHull
from shapely.geometry import MultiPoint, Polygon
from shapely.ops import unary_union, nearest_points

W = 3.0
D = 3.0
R = 22.4
X_TOL = 1e-8  # mm; only witness reconstruction, not offset/geometry inflation


def cs(a):
    a = math.radians(a)
    return math.cos(a), math.sin(a)


def world(v, angle, side):
    """Rest GLB x,y,z -> signed hinge world; RH left +theta, right -theta."""
    c, s = cs(angle if side == "left" else -angle)
    return np.asarray(v) @ np.array([[1, 0, 0], [0, c, s], [0, -s, c]])


def corners(t, z0, delta=0):
    return np.array(
        [[x, y, z] for x in [-W, W] for y in [-t / 2, t / 2] for z in [z0 + delta, z0 + delta + D]]
    )


def rect_local(angle, t, z0, delta=0):
    # Coordinates (u,z), u = material-side y (left reflected), z axial.
    c, s = cs(angle)
    a = z0 + delta
    b = a + D
    h = t / 2
    return Polygon([(c * U - s * Z, s * U + c * Z) for U, Z in [(-h, a), (h, a), (h, b), (-h, b)]])


def u_z(v, side):
    v = np.array(v, dtype=float, copy=True)
    if side == "left":
        v[:, 1] *= -1
    return v


def full3(a, b, witness=False):
    """Distance(conv(a),conv(b)) by origin-to-convex-hull(a-b), full 3-D.
    Also lifts closest Minkowski triangle barycentrics to witnesses on both sets.
    b is always full-dimensional; qhull errors are not silently downgraded.
    """
    a, b = np.asarray(a), np.asarray(b)
    dif = (a[:, None, :] - b[None, :, :]).reshape(-1, 3)
    hull = ConvexHull(dif)
    if hull.equations[:, 3].max() <= 1e-13:
        return (0.0, None, None) if witness else 0.0
    # The Minkowski boundary can include slivers from nearly coplanar vertices.
    tri = dif[hull.simplices]
    # Handle even tiny nondegenerate normals without scale-dependent snapping:
    # compute all edge projections, AND plane feet inside every triangle via
    # scaled cross products. No absolute area cutoff eliminating a real face.
    A, B, C = tri.transpose(1, 0, 2)
    AB = B - A
    AC = C - A
    N = np.cross(AB, AC)
    N2 = np.einsum("ij,ij->i", N, N)
    safe = np.where(N2 > 0, N2, 1.0)
    P = N * (np.einsum("ij,ij->i", A, N) / safe)[:, None]
    beta = np.einsum("ij,ij->i", np.cross(P - A, AC), N) / safe
    gamma = np.einsum("ij,ij->i", np.cross(AB, P - A), N) / safe
    weights = np.stack([1 - beta - gamma, beta, gamma], axis=1)
    good = (N2 > 0) & (weights.min(1) >= -2e-12)
    ds = np.where(good, np.linalg.norm(P, axis=1), np.inf)
    idx = int(np.argmin(ds))
    best = float(ds[idx])
    w = weights[idx].copy()
    for i, j in [(0, 1), (1, 2), (2, 0)]:
        e = tri[:, j] - tri[:, i]
        den = np.einsum("ij,ij->i", e, e)
        f = np.clip(-np.einsum("ij,ij->i", tri[:, i], e) / np.where(den > 0, den, 1), 0, 1)
        q = tri[:, i] + f[:, None] * e
        ds = np.linalg.norm(q, axis=1)
        k = int(ds.argmin())
        if ds[k] < best:
            idx = k
            best = float(ds[k])
            w = np.zeros(3)
            w[i] = 1 - f[k]
            w[j] = f[k]
    if not witness:
        return best
    ai, bi = np.divmod(hull.simplices[idx], len(b))
    pa = w @ a[ai]
    pb = w @ b[bi]
    assert abs(np.linalg.norm(pa - pb) - best) < 2e-9
    return best, pa, pb


def projected(poly):
    return MultiPoint(poly[:, 1:]).convex_hull


def lifted_x(poly, target):
    """Intersections of vertical-in-X line with a convex 3-D planar polygon.
    A full-rank projected facet contributes a single X; an edge-on face can
    contribute a closed interval. No fake triangle-diagonal edge labels.
    """
    v = poly[:, 1:]
    target = np.asarray(target)
    ans = []
    for i in range(1, len(v) - 1):
        A, B, C = v[[0, i, i + 1]]
        M = np.array([B - A, C - A]).T
        det = np.linalg.det(M)
        if abs(det) > 1e-11:
            uv = np.linalg.solve(M, target - A)
            w = np.array([1 - uv.sum(), *uv])
            if w.min() >= -2e-8:
                ans.append(float(w @ poly[[0, i, i + 1], 0]))
    for a, b in zip(poly, np.roll(poly, -1, axis=0)):
        e = b[1:] - a[1:]
        q = target - a[1:]
        den = e @ e
        if den < 1e-25:
            if np.linalg.norm(q) < X_TOL:
                ans.extend([a[0], b[0]])
        else:
            f = np.clip((q @ e) / den, 0, 1)
            if np.linalg.norm(q - f * e) < X_TOL:
                ans.append(a[0] + f * (b[0] - a[0]))
    return None if not ans else [float(min(ans)), float(max(ans))]


class Feature:
    def __init__(self, body, name, role, polys):
        self.body = body
        self.name = name
        self.role = role
        self.side = "left" if "_left_" in body else "right"
        self.polys = [u_z(v, self.side) for v in polys]  # local x,u,z
        self.geom = unary_union([projected(v) for v in self.polys])
        assert all(max(abs(p[:, 0])) < W for p in self.polys)

    def d(self, rect):
        return float(self.geom.distance(rect))

    def independent(self, angle, t, z0, delta):
        b = corners(t, z0, delta)
        # Single convex solid for each body. Disconnected face groups must NOT
        # be convexified together: check each member then take the minimum.
        if self.role == "body":
            polys = [np.unique(np.concatenate(self.polys), axis=0)]
        else:
            polys = self.polys
        return min(full3(world(u_z(p, self.side), angle, self.side), b) for p in polys)

    def witness(self, angle, t, z0, delta=0):
        rect = rect_local(angle, t, z0, delta)
        d = self.d(rect)
        pp, bb = nearest_points(self.geom, rect)
        p = np.array(pp.coords[0])
        b = np.array(bb.coords[0])
        intervals = []
        for v in self.polys:
            f = lifted_x(v, p)
            if f is not None:
                intervals.append(f)
        assert intervals, (self.name, p, angle)
        intervals.sort()
        spans = []
        for l, r in intervals:
            if spans and l - spans[-1][1] < X_TOL:
                spans[-1][1] = max(spans[-1][1], r)
            else:
                spans.append([l, r])
        chosen = max(spans, key=lambda f: f[1] - f[0])
        x = sum(chosen) / 2
        sign = -1 if self.side == "left" else 1
        local = np.array([x, sign * p[0], p[1]])
        jaw = world(local, angle, self.side)
        slab = world(np.array([x, sign * b[0], b[1]]), angle, self.side)
        # Independently verify that this finite-box point is the actual
        # Cartesian clamp of the jaw witness, not a fitted infinite plane.
        expected = np.clip(jaw, [-W, -t / 2, z0 + delta], [W, t / 2, z0 + delta + D])
        assert np.linalg.norm(expected - slab) < 4e-8
        assert abs(np.linalg.norm(jaw - slab) - d) < 4e-8
        n = world(np.array([0.0, -sign, 0.0]), angle, self.side)
        dot = float(np.dot((slab - jaw) / d, n)) if d > 1e-9 else None
        return {
            "distance": d,
            "local": local.tolist(),
            "jaw": jaw.tolist(),
            "slab": slab.tolist(),
            "x_spans": spans,
            "gold_normal_dot": dot,
        }


def first(fn, lo, hi, threshold):
    """Small parameter is closer; finite-distance monotonicity is proved in README.
    Returns [inside-or-at, outside] bracket and corresponding signed margins.
    """
    f = fn(lo) - threshold
    g = fn(hi) - threshold
    assert g > 0, ("initial pose already within threshold", g)
    if f > 2e-12:
        return None
    assert f <= 0
    for _ in range(56):
        if hi - lo < 1e-9:
            break
        m = (lo + hi) / 2
        fm = fn(m) - threshold
        if fm <= 0:
            lo, f = m, fm
        else:
            hi, g = m, fm
    return [float(lo), float(hi), float(f), float(g)]
