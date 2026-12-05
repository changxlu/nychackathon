"""Local geometry primitives. All internal lengths in mm, in identity-root Unity axes."""

import numpy as np
import fcl
import vtk
from vtk.util.numpy_support import numpy_to_vtk, numpy_to_vtkIdTypeArray, vtk_to_numpy


def unit(v):
    v = np.asarray(v, float)
    norm = np.linalg.norm(v)
    if not np.isfinite(norm) or norm < 1e-12:
        raise ValueError("undefined unit direction")
    return v / norm


def arc(line):
    return np.r_[0.0, np.linalg.norm(np.diff(line, axis=0), axis=1).cumsum()]


def at(line, s):
    a = arc(line)
    return np.stack([np.interp(np.asarray(s) * a[-1], a, x) for x in line.T], axis=-1)


def project(points, line):
    """Nearest point, arc and distance on a polyline (not nearest vertex)."""
    a = arc(line)
    d = np.diff(line, axis=0)
    p = points[:, None] - line[:-1]
    t = np.clip(np.einsum("nki,ki->nk", p, d) / (d * d).sum(axis=1), 0, 1)
    foot = line[:-1] + t[..., None] * d
    dist = np.linalg.norm(points[:, None] - foot, axis=2)
    j = dist.argmin(axis=1)
    i = np.arange(len(points))
    return foot[i, j], (a[j] + t[i, j] * np.diff(a)[j]) / a[-1], dist[i, j]


def fitted(v, gb):
    """CholeScene.BuildTube / TubeModel.FitCentreline: 24 means, 5 refits, 25 points."""
    x = v - v.mean(axis=0)
    axis = np.linalg.eigh(x.T @ x)[1][:, -1]
    t = x @ axis
    for i in range(6):
        t = (t - t.min()) / np.ptp(t)
        w = np.exp(-0.5 * ((t[None] - np.linspace(0, 1, 24)[:, None]) * 24) ** 2)
        q = w @ v / w.sum(axis=1)[:, None]
        if i < 5:
            t = project(v, q)[1]
    d0, d1 = unit(q[0] - q[3]), unit(q[-1] - q[-4])
    q = np.vstack(
        [
            q[0] + d0 * max(0.0, ((v - q[0]) @ d0).max()),
            q,
            q[-1] + d1 * max(0.0, ((v - q[-1]) @ d1).max()),
        ]
    )
    q = at(q, np.linspace(0, 1, 25))
    if np.linalg.norm(gb - q[0], axis=1).min() > np.linalg.norm(gb - q[-1], axis=1).min():
        q = q[::-1]
    return q, max(0.3, project(v, q)[2].mean())


def neck_caps(v, pivot):
    """CholeScene.BuildGallbladder: unshrunk (axis endpoints, radius) tuples."""
    c = v.mean(axis=0)
    x = v - c
    axis = np.linalg.eigh(x.T @ x)[1][:, -1]
    s = x @ axis
    if np.linalg.norm(v[s.argmin()] - pivot) < np.linalg.norm(v[s.argmax()] - pivot):
        axis, s = -axis, -s
    edges = np.linspace(s.min(), s.max(), 4)
    out = []
    for a, b in zip(edges, edges[1:]):
        sl = v[(s >= a) & (s <= b)]
        avg = sl.mean(axis=0) if len(sl) else c + axis * (a + b) / 2
        delta = sl - avg
        r = (
            max(1.0, np.linalg.norm(delta - np.outer(delta @ axis, axis), axis=1).mean())
            if len(sl)
            else (b - a) / 2
        )
        mid = avg + axis * ((a + b) / 2 - (avg - c) @ axis)
        h = max(0.0, (b - a - r) / 2)
        out.append((mid - axis * h, mid + axis * h, r))
    return out


def samples(a, b, spacing=0.5):
    """Minimum on a segment is >= min samples minus half the actual spacing (1-Lipschitz)."""
    length = np.linalg.norm(b - a)
    n = max(1, int(np.ceil(length / spacing)))
    return np.linspace(a, b, n + 1), length / (2 * n)


class Surface:
    def __init__(self, mesh):
        self.mesh = mesh
        v = np.ascontiguousarray(mesh.vertices, dtype=float)
        f = np.ascontiguousarray(mesh.faces, dtype=np.int64)
        points = vtk.vtkPoints()
        points.SetData(numpy_to_vtk(v, deep=True))
        faces = vtk.vtkCellArray()
        faces.SetData(3, numpy_to_vtkIdTypeArray(f.ravel(), deep=True))
        p = vtk.vtkPolyData()
        p.SetPoints(points)
        p.SetPolys(faces)
        self.sdf = vtk.vtkImplicitPolyDataDistance()
        self.sdf.SetInput(p)
        self.parity = vtk.vtkSelectEnclosedPoints()
        self.parity.SetTolerance(1e-10)
        self.parity.Initialize(p)
        self.polydata = p  # keep parity's surface alive
        self.lo, self.hi = v.min(axis=0), v.max(axis=0)
        bvh = fcl.BVHModel()
        bvh.beginModel(len(f), len(v))
        bvh.addSubModel(v, f)
        bvh.endModel()
        self.obj = fcl.CollisionObject(bvh)
        self.closed = mesh.is_watertight and mesh.is_winding_consistent and mesh.volume > 0

    def signed(self, points):
        if not self.closed:
            raise ValueError("signed distance requires a consistently oriented, closed solid")
        points = np.ascontiguousarray(points, dtype=float)
        pts = numpy_to_vtk(points)
        result = vtk.vtkDoubleArray()
        self.sdf.EvaluateFunction(pts, result)
        # Nearest-face pseudonormals can give the WRONG sign at thin concavities, even on
        # closed meshes. Take only magnitude from the nearest triangle; sign by ray parity.
        dist = np.abs(vtk_to_numpy(result))
        inside_box = np.all((points >= self.lo) & (points <= self.hi), axis=1)
        subset = points[inside_box]
        inside = np.fromiter(
            (self.parity.IsInsideSurface(q) for q in subset), dtype=bool, count=len(subset)
        )
        dist[np.flatnonzero(inside_box)[inside]] *= -1
        return dist

    def face_gap(self, other):
        """Exact triangle BVH separation, NOT signed solid separation; zero at crossing."""
        if fcl.collide(self.obj, other.obj, fcl.CollisionRequest(), fcl.CollisionResult()):
            return 0.0
        return max(0.0, fcl.distance(self.obj, other.obj, fcl.DistanceRequest(), fcl.DistanceResult()))


def cap_sdf(caps, pts, give=0.0):
    """Exact point distance minus radius to a chain of capsules; min is the union margin."""
    best = np.full(len(pts), np.inf)
    for a, b, r in caps:
        ab = b - a
        t = np.clip((pts - a) @ ab / max(ab @ ab, 1e-24), 0, 1)
        best = np.minimum(best, np.linalg.norm(pts - (a + np.outer(t, ab)), axis=1) - max(0.0, r - give))
    return best


def tube_band(mesh, authored, lo, hi):
    """Conservative surface superset: whole source triangles whose ring range meets the requested arc."""
    v = np.asarray(mesh.vertices)
    rings = v[:-2].reshape(len(authored), 12, 3)
    if np.linalg.norm(rings.mean(axis=1) - authored, axis=1).max() > 0.002:
        raise ValueError("unexpected tube ring registration")
    s = np.r_[np.repeat(arc(authored) / arc(authored)[-1], 12), 0, 1][mesh.faces]
    return mesh.submesh(
        [np.where((s.min(axis=1) <= hi) & (s.max(axis=1) >= lo))[0]], append=True, repair=False
    )


def segment_distance(a, b, c, d):
    """Closest finite segment pair: interior/interior or at least one endpoint."""
    u, v, w = b - a, d - c, a - c
    uu, uv, vv = u @ u, u @ v, v @ v

    def endpoint(p, x, y):
        e = y - x
        return np.linalg.norm(p - x - e * np.clip((p - x) @ e / max(e @ e, 1e-24), 0, 1))

    ds = [endpoint(a, c, d), endpoint(b, c, d), endpoint(c, a, b), endpoint(d, a, b)]
    det = uu * vv - uv * uv
    if det > 1e-12 * uu * vv:
        s, t = (uv * (v @ w) - vv * (u @ w)) / det, (uu * (v @ w) - uv * (u @ w)) / det
        if 0 < s < 1 and 0 < t < 1:
            ds.append(np.linalg.norm(w + s * u - t * v))
    return min(ds)


def blocked(mesh, a, b, r):
    """Continuous capsule/triangle intersection incl. wholly contained in a closed solid."""
    v = b - a
    length = np.linalg.norm(v)
    if length < 1e-10:
        geom, tr = fcl.Sphere(r), fcl.Transform(a)
    else:
        z = v / length
        x = unit(np.cross(z, [1.0, 0, 0] if abs(z[0]) < 0.8 else [0, 1.0, 0]))
        y = np.cross(z, x)
        geom = fcl.Capsule(r, length)
        tr = fcl.Transform(np.column_stack((x, y, z)), (a + b) / 2)
    obj = fcl.CollisionObject(geom, tr)
    return bool(
        fcl.collide(mesh.obj, obj, fcl.CollisionRequest(), fcl.CollisionResult())
        or (mesh.closed and mesh.parity.IsInsideSurface(a))
    )
