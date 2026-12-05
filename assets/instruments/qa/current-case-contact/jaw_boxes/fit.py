"""Deterministic multistart minimax fit; scratch-only output. A fit is not a certificate."""

from geometry import *
from scipy.ndimage import map_coordinates
from scipy.optimize import linprog
from argparse import ArgumentParser


def start(k, s, v):
    def b(x1, x2, y1, y2, z1, z2, a=0):
        return [
            (x1 + x2) / 2,
            (y1 + y2) / 2,
            (z1 + z2) / 2,
            (x2 - x1) / 2,
            (y2 - y1) / 2,
            (z2 - z1) / 2,
            np.deg2rad(a),
        ]

    if k == "G":
        p = [
            b(1.081, 2.2, -1.19, -0.04, 3.45, 21.95),
            b(-2.2, -1.081, -1.19, -0.04, 3.45, 21.95),
            b(-1.52, 1.52, -1.2, -0.03, 21.151, 22.72),
        ]
        opts = [
            [
                b(-1.27, -0.045, -1.55, -0.58, -0.72, 4.45, -12),
                b(-1.23, -0.05, -0.05, 1.08, -1, 1.7, -52),
            ],
            [
                b(-1.55, 1.55, -1.25, -0.02, 2.82, 5.8),
                b(-1.25, -0.05, -1.25, -0.52, -0.89, 3.69, -16),
            ],
            [
                b(-1.25, -0.05, -1.43, -0.56, -0.8, 4.7, -14),
                b(-1.25, -0.05, 0.37, 1.25, -1.1, 1.8, -17),
            ],
            [
                b(-1.25, -0.05, -1.55, 0.52, 0.65, 3.65, -15),
                b(-1.25, -0.05, -0.87, 0.87, -1.27, -0.56, 0),
            ],
        ]
        p += opts[v]
        names = ["xpos_rail", "xneg_rail", "nose", "heel_and_tang", "pin_lug"]
    elif k == "C":
        p = [
            b(-1.02, 1.02, 2.26, 3.39, 4.8, 17.55, 10),
            b(-1.42, -0.09, 0.09, 1.78, 0.7, 6.3, 16),
            b(-1.43, -0.08, 0.73, 1.40, -1, 0.8, 5),
            b(-1.43, -0.08, -1.40, -0.74, -1, 1.48, 4),
            b(-1.43, -0.08, -0.95, 0.94, -1.32, -0.73, 0),
        ]
        names = ["backing_and_guides", "tang", "upper_lug", "lower_lug", "rear_lug"]
        if v == 1:
            p[1] = b(-1.42, -0.09, -0.15, 1.85, 0.65, 6.3, 18)
            p[2] = b(-1.43, -0.08, 0.75, 1.38, -1, 2.3, 9)
            p[3] = b(-1.43, -0.08, -1.43, -0.97, -1, 1.7, 4)
    else:
        if s == "left":
            p = [
                b(0.06, 0.84, -0.25, 1.31, 0.71, 12.5, -2),
                b(0.06, 0.83, -1.40, -0.25, 12.5, 23.1, -10),
                b(0.055, 0.85, 0.65, 1.38, -1.1, 1.2, 2),
                b(0.055, 0.85, -1.42, -0.63, -1, 1.38),
                b(0.055, 0.85, -0.94, 0.95, -1.32, -0.6),
            ]
        else:
            p = [
                b(-0.84, -0.06, -1.53, 0, 0.73, 12.3, -4),
                b(-0.84, -0.06, -1.95, -0.96, 12.3, 23.1, -7),
                b(-0.85, -0.055, 0.64, 1.42, -1, 1.25),
                b(-0.85, -0.055, -1.39, -0.65, -1.1, 1.4),
                b(-0.85, -0.055, -0.96, 0.96, -1.32, -0.6),
            ]
        if v == 1:
            x = (0.055, 0.85) if s == "left" else (-0.85, -0.055)
            y = (
                [(-0.25, 1.32, 0), (-0.70, 0.9, -5), (-1.77, -0.8, -11)]
                if s == "left"
                else [(-1.34, 0.21, 0), (-1.55, -0.10, -3), (-2, -1.05, -9)]
            )
            p = [
                b(*x, y0, y1, z0, z1, a)
                for (y0, y1, a), (z0, z1) in zip(
                    y, [(0.75, 7.5), (7.55, 15.8), (15.8, 23.12)]
                )
            ] + [b(*x, 0.14, 1.02, -1.31, 0.95, 57), b(*x, -1.1, -0.35, -1, 0.95, -38)]
        names = (
            ["working_proximal", "working_distal", "upper_lug", "lower_lug", "rear_lug"]
            if v == 0
            else [
                "working_proximal",
                "working_middle",
                "working_distal",
                "upper_lug",
                "lower_lug",
            ]
        )
    if k == "C" and v == 2:
        # Reuse backing+guides as one distal section; let BOTH lug flanks also track the tang.
        p = [
            b(-1.08, 1.02, 2.38, 3.44, 4.65, 17.55, 10),
            b(-1.43, -0.08, 0.05, 1.75, 0.76, 6.20, 18),
            b(-1.43, -0.08, 1.46, 2.10, -0.86, 6.15, 10),
            b(-1.43, -0.08, -0.48, 0.30, -0.65, 5.5, 24),
            b(-1.43, -0.08, -0.96, 0.96, -1.33, -0.73),
        ]
    if k == "S" and v in (2, 3):
        # Equal-tangent rim layouts; the third rim side is the proximal working blade.
        x = (0.055, 0.85) if s == "left" else (-0.85, -0.055)
        y = (
            [(-0.27, 1.35, -1), (-0.70, 0.90, -6), (-1.77, -0.80, -12)]
            if s == "left"
            else [(-1.37, 0.27, -1), (-1.57, -0.12, -5), (-2.0, -1.09, -9)]
        )
        p = [
            b(*x, y0, y1, z0, z1, a)
            for (y0, y1, a), (z0, z1) in zip(
                y, [(0.65, 7.8), (7.8, 16.5), (16.5, 23.06)]
            )
        ]
        da = 0 if v == 2 else 12
        p += [
            b(*x, 0.58, 1.22, -1.77, 0.77, 30 + da),
            b(*x, -1.22, -0.58, -1.77, 0.77, -30 + da),
        ]
        names = [
            "working_proximal",
            "working_middle",
            "working_distal",
            "upper_lug",
            "lower_lug",
        ]
    if k == "S" and v in (4, 5):
        # A pin flank also doubles as a working spine strip; the long free edge can
        # then get a different slope and breakpoint from the back of the blade.
        names = [
            "working_proximal",
            "working_distal",
            "upper_lug_and_spine",
            "lower_lug_and_spine",
            "rear_lug",
        ]
        x = (0.055, 0.85) if s == "left" else (-0.85, -0.055)
        if s == "right":
            end = 20.5 if v == 4 else 16.5
            split = 14.5 if v == 4 else 16.8
            p = [
                b(*x, -1.35, 0.23, 0.6, split, -4),
                b(*x, -2.04, -1.07, split, 23.05, -11),
                b(*x, 0.68, 1.44, -1.05, 1.48, -9),
                b(
                    *x,
                    -1.51 - 0.046 * (end / 2),
                    -0.81 - 0.046 * (end / 2),
                    -0.86,
                    end,
                    -2.7
                ),
                b(*x, -0.99, 0.99, -1.36, -0.61),
            ]
        else:
            end = 10.5 if v == 4 else 6.8
            split = 15.0 if v == 4 else 16.7
            p = [
                b(*x, -0.42, 1.15, 0.62, split, -4),
                b(*x, -1.64, -0.67, split, 23.05, -13.0),
                b(*x, 0.67, 1.36, -0.8, end, -1.0),
                b(*x, -1.44, -0.64, -1.0, 1.50, 9),
                b(*x, -0.99, 0.99, -1.36, -0.61),
            ]
    return np.array(p), names


class Field:
    def __init__(self, m, path, step=0.075):
        self.step = step
        self.lo = np.floor(m.bounds[0]) - 1.5
        if path.exists():
            self.grid = np.load(path)["d"]
            return
        coords = [
            np.arange(lo, hi + 1.65, step)
            for lo, hi in zip(self.lo, np.ceil(m.bounds[1]))
        ]
        dist = Dist(m)
        chunks = []
        for xs in np.array_split(coords[0], max(1, len(coords[0]) // 5)):
            p = np.stack(np.meshgrid(xs, *coords[1:], indexing="ij"), axis=-1)
            chunks.append(dist(p).reshape(p.shape[:-1]))
        self.grid = np.concatenate(chunks)
        np.savez_compressed(path, d=self.grid)

    def val(self, p):
        return map_coordinates(
            self.grid,
            ((p - self.lo) / self.step).T,
            order=1,
            mode="nearest",
            prefilter=False,
        )

    def grad(self, p):
        return np.stack(
            [(self.val(p + v) - self.val(p - v)) / 0.024 for v in np.eye(3) * 0.012],
            axis=1,
        )


def cloud(m):
    q = [m.vertices, trimesh.sample.sample_surface(m, 7000, seed=64)[0]]
    for a, b in m.vertices[m.edges_unique]:
        n = int(np.linalg.norm(b - a) / 0.3)
        if n:
            q.append(np.linspace(a, b, n + 2)[1:-1])
    p = np.stack(
        np.meshgrid(
            *[np.arange(lo + 0.01, hi, 0.31) for lo, hi in zip(*m.bounds)],
            indexing="ij"
        ),
        axis=-1,
    ).reshape(-1, 3)
    q.append(p[Dist(m)(p) <= 0])
    return np.unique(np.vstack(q), axis=0)


def xform(v, U):
    c = v[:3]
    h = v[3:6]
    co, si = np.cos(v[6]), np.sin(v[6])
    w = U * h
    return c + np.stack(
        [w[:, 0], w[:, 1] * co + w[:, 2] * si, -w[:, 1] * si + w[:, 2] * co], axis=1
    )


def pbox(q, v, grad=False):
    c = v[:3]
    h = v[3:6]
    co, si = np.cos(v[6]), np.sin(v[6])
    p = q - c
    t = np.stack(
        [p[:, 0], p[:, 1] * co - p[:, 2] * si, p[:, 1] * si + p[:, 2] * co], axis=1
    )
    d = np.maximum(0, abs(t) - h)
    n = np.linalg.norm(d, axis=1)
    if not grad:
        return n
    u = d / np.maximum(n[:, None], 1e-11)
    s = u * np.sign(t)
    return np.c_[
        -s[:, 0],
        -s[:, 1] * co - s[:, 2] * si,
        s[:, 1] * si - s[:, 2] * co,
        -u[:, 0],
        -u[:, 1],
        -u[:, 2],
        -s[:, 1] * t[:, 2] + s[:, 2] * t[:, 1],
    ]


def boxgrad(P, U, v, F):
    g = F.grad(P)
    co, si = np.cos(v[6]), np.sin(v[6])
    w = P - v[:3]
    return np.c_[
        g,
        g[:, 0] * U[:, 0],
        (g[:, 1] * co - g[:, 2] * si) * U[:, 1],
        (g[:, 1] * si + g[:, 2] * co) * U[:, 2],
        g[:, 1] * w[:, 2] - g[:, 2] * w[:, 1],
    ]


def run(k, s, var, m, F, out, its):
    par, names = start(k, s, var)
    q = cloud(m)
    nb = 20
    U = [
        np.stack(
            np.meshgrid(
                *[
                    np.linspace(-1, 1, max(b, 2 * int(np.ceil(h / 0.23)) + 1))
                    for b, h in zip([5, 7, 11], v[3:6])
                ],
                indexing="ij"
            ),
            axis=-1,
        ).reshape(-1, 3)
        for v in par
    ]
    octants = [(u > 0).dot([1, 2, 4]) for u in U]
    gb = np.minimum(
        ((q[:, 2] - m.bounds[0, 2]) / np.ptp(m.bounds[:, 2]) * 10).astype(int), 9
    ) * 2 + (q[:, 1] > np.median(q[:, 1]))
    bins = [np.where(gb == j)[0] for j in range(nb)]
    limit = 0.18
    pen = 12.0
    mix = 0.55

    def evaluate(p):
        D = np.stack([pbox(q, v) for v in p])
        d = D.min(axis=0)
        h = np.array([max(d[ii], default=0) for ii in bins])
        e = [F.val(xform(v, u)) for v, u in zip(p, U)]
        E = np.array([x.max() for x in e])
        return D.argmin(axis=0), d, h, e, E

    def cost(r):
        return r[1].max() + mix * r[2].mean() + pen * np.maximum(0, r[4] - limit).sum()

    trust = 0.19
    nv = 36 + nb + 5
    for it in range(its):
        r = evaluate(par)
        near, d, h, e, E = r
        loss = cost(r)
        mat = []
        rhs = []
        bds = []
        if it % 10 == 0:
            print(
                k,
                s,
                var,
                it,
                round(loss, 4),
                E.round(3),
                round(d.max(), 4),
                round(trust, 4),
                flush=True,
            )
        for j, (v, u, ex) in enumerate(zip(par, U, e)):
            ids = set(np.argsort(ex)[-32:])
            for a in range(8):
                ii = np.where(octants[j] == a)[0]
                ids.update(ii[np.argsort(ex[ii])[-6:]])
            ix = np.array(sorted(ids))
            blk = np.zeros((len(ix), nv))
            blk[:, j * 7 : j * 7 + 7] = boxgrad(xform(v, u[ix]), u[ix], v, F)
            blk[:, 36 + nb + j] = -1
            mat.append(blk)
            rhs.append(limit - ex[ix])
            for t, val in enumerate(v):
                lo = -trust
                hi = trust
                if 3 <= t <= 5:
                    lo = max(lo, 0.05 - val)
                if t == 6:
                    lo = -trust / max(1, v[5])
                    hi = -lo
                if k == "G" and j < 3 and t == 6:
                    lo = hi = 0
                bds.append((lo, hi))
        for b, ii in enumerate(bins):
            if not len(ii):
                continue
            ids = set(ii[np.argsort(d[ii])[-16:]])
            for j in range(5):
                jj = ii[near[ii] == j]
                ids.update(jj[np.argsort(d[jj])[-6:]])
            ix = np.array(sorted(ids))
            blk = np.zeros((len(ix), nv))
            for j in range(5):
                z = near[ix] == j
                if z.any():
                    blk[z, j * 7 : j * 7 + 7] = pbox(q[ix[z]], par[j], True)
            blk[:, 36 + b] = -1
            mat.append(blk)
            rhs.append(-d[ix])
            w = np.zeros(nv)
            w[36 + b] = 1
            w[35] = -1
            mat.append(w[None])
            rhs.append([0])
        if k == "G":
            for j, sign in [(0, 1), (1, -1)]:
                w = np.zeros(nv)
                w[7 * j] = -sign
                w[7 * j + 3] = 1
                mat.append(w[None])
                rhs.append([sign * par[j, 0] - par[j, 3] - 1.081])
            w = np.zeros(nv)
            w[16] = -1
            w[19] = 1
            mat.append(w[None])
            rhs.append([par[2, 2] - par[2, 5] - 21.151])
        res = linprog(
            np.r_[np.zeros(35), 1, np.full(nb, mix / nb), np.full(5, pen)],
            np.vstack(mat),
            np.concatenate(rhs),
            bounds=bds + [(0, None)] * (nv - 35),
            method="highs",
        )
        assert res.success, res.message
        dp = res.x[:35].reshape(5, 7)
        for step in (1.0, 0.5, 0.25, 0.125):
            trial = par + step * dp
            if cost(evaluate(trial)) < loss - 1e-7:
                par = trial
                trust = min(0.27, trust * (1.25 if step == 1 else 0.84))
                break
        else:
            trust *= 0.54
        if trust < 0.0007:
            break
    r = evaluate(par)
    o = dict(
        key=k,
        side=s,
        variant=var,
        parameters_mm_rad=par.tolist(),
        names=names,
        sampled_fit_miss_mm=float(r[1].max()),
        sampled_fit_excess_mm=float(r[-1].max()),
        loss=float(cost(r)),
        iterations=it + 1,
    )
    out.write_text(json.dumps(o, indent=2) + "\n")
    print(
        "result",
        s,
        var,
        o["sampled_fit_miss_mm"],
        o["sampled_fit_excess_mm"],
        flush=True,
    )


if __name__ == "__main__":
    a = ArgumentParser()
    a.add_argument("--repo", required=True)
    a.add_argument("--cache", required=True, type=Path)
    a.add_argument("--key", required=True, choices=IDS)
    a.add_argument("--side", default="left")
    a.add_argument("--variants", nargs="+", type=int, default=[0])
    a.add_argument("--iterations", type=int, default=80)
    o = a.parse_args()
    o.cache.mkdir(parents=True, exist_ok=True)
    m = jaw(inputs(o.repo, o.key)[0], o.key, o.side)
    f = Field(m, o.cache / (o.key + o.side + "-075.npz"))
    [
        run(
            o.key,
            o.side,
            i,
            m,
            f,
            o.cache / (o.key + o.side + str(i) + ".json"),
            o.iterations,
        )
        for i in o.variants
    ]
