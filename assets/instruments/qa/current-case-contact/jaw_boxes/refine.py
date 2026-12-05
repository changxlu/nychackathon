"""Refine all 9 OBB parameters with full-solid witness exchange and independent checkpoints."""

from fit import Field, cloud
from bounds import *
from scipy.optimize import linprog
from argparse import ArgumentParser


def serialize(c, h, r, names):
    return [
        dict(
            id=n,
            type="oriented_box",
            center_m=(x / 1000).tolist(),
            size_m=(d / 500).tolist(),
            rotation_xyzw=Rotation.from_matrix(R).as_quat(canonical=True).tolist(),
        )
        for n, x, d, R in zip(names, c, h, r)
    ]


def run(root, cache, k, side, variant, iters, initial=None):
    m = jaw(inputs(root, k)[0], k, side)
    F = Field(m, cache / (k + side + "-075.npz"))
    S = Dist(m)
    base = json.loads((cache / (k + side + str(variant) + ".json")).read_text())
    names = base["names"]
    B = (
        pack(np.array(base["parameters_mm_rad"]), names)
        if initial is None
        else json.loads(Path(initial).read_text())["boxes"]
    )
    par = unpack(B)
    q = cloud(m)
    sa, fi = trimesh.sample.sample_surface(m, 11000, seed=199)
    q = np.vstack([q, sa])
    nb = 12
    limit = 0.194
    mix = 0.14
    pen = 11
    out = cache / (k + side + str(variant) + "-refined.json")
    U = []
    cuts = [[] for _ in names]
    best = 1e5
    trust = 0.11
    stab = 0
    trace = []
    for h in par[1]:
        u = np.stack(
            np.meshgrid(
                *[
                    np.linspace(-1, 1, max(n, 2 * int(np.ceil(d / 0.25)) + 1))
                    for n, d in zip([5, 7, 11], h)
                ],
                indexing="ij"
            ),
            axis=-1,
        ).reshape(-1, 3)
        U.append(u)

    def evaluate(par):
        c, h, r = par
        D = np.stack([dbox(q, x, y, z) for x, y, z in zip(c, h, r)])
        d = D.min(axis=0)
        near = D.argmin(axis=0)
        gb = np.clip(
            ((q[:, 2] - m.bounds[0, 2]) / np.ptp(m.bounds[:, 2]) * nb).astype(int),
            0,
            nb - 1,
        )
        inds = [np.where(gb == j)[0] for j in range(nb)]
        g = np.array([d[ii].max() for ii in inds])
        active = []
        E = []
        for j, (u, x, v, R) in enumerate(zip(U, c, h, r)):
            p = (u * v) @ R.T + x
            approx = F.val(p)
            ids = set(np.argpartition(approx, -40)[-40:])
            oc = (u > 0).dot([1, 2, 4])
            for a in range(8):
                ii = np.flatnonzero(oc == a)
                ids.update(ii[np.argsort(approx[ii])[-5:]])
            w = u[list(sorted(ids))]
            w = np.vstack([w, np.array(cuts[j]).reshape(-1, 3)])
            P = (w * v) @ R.T + x
            sg = S(P)
            active.append((w, P, sg))
            E.append(sg.max())
        return D, d, near, inds, g, active, np.array(E)

    def cost(r):
        return r[1].max() + mix * r[4].mean() + pen * np.maximum(0, r[-1] - limit).sum()

    def update(par, dp, s):
        c, h, r = par
        return (
            c + s * dp[:, :3],
            h + s * dp[:, 3:6],
            Rotation.from_rotvec(s * dp[:, 6:9]).as_matrix() @ r,
        )

    def checkpoint(it, par):
        nonlocal q, best
        B = serialize(*par, names)
        mv = underreach(m, B, 0.003)
        q = np.vstack([q, mv["witness_jaw_local_mm"]])
        e = []
        for j, b in enumerate(B):
            ev = excess(m, [b], 0.003)
            e.append(ev["numerical_upper_bound_mm"])
            w = np.array(ev["witness_jaw_local_mm"])
            c, h, r = par
            cuts[j].append(np.clip((w - c[j]) @ r[j] / h[j], -1, 1))
        merit = mv["numerical_upper_bound_mm"] + 35 * max(0, max(e) - 0.2)
        trace.append([it, max(e), mv["numerical_upper_bound_mm"]])
        print(
            k,
            side,
            variant,
            it,
            round(max(e), 5),
            round(mv["numerical_upper_bound_mm"], 5),
            round(trust, 4),
            flush=True,
        )
        if merit < best:
            best = merit
            out.write_text(
                json.dumps(
                    dict(
                        boxes=B,
                        seed_variant=variant,
                        certified_checkpoint_miss_upper_mm=mv[
                            "numerical_upper_bound_mm"
                        ],
                        certified_checkpoint_excess_upper_mm=max(e),
                        checkpoints=trace.copy(),
                    ),
                    indent=2,
                )
                + "\n"
            )

    for it in range(iters):
        if it % 8 == 0:
            checkpoint(it, par)
        c, h, r = par
        res = evaluate(par)
        D, d, near, inds, g, active, err = res
        nv = 46 + nb + 5
        M = []
        Y = []
        bd = []
        loss = cost(res)
        for j, (u, p, sg) in enumerate(active):
            # central differences on the original triangle solid, not fields used for selecting active rows
            e = np.eye(3) * 0.00015
            gw = np.stack([(S(p + v) - S(p - v)) / 0.00030 for v in e], axis=1)
            gr = np.c_[gw, (gw @ r[j]) * u, np.cross(p - c[j], gw)]
            blk = np.zeros((len(p), nv))
            blk[:, 9 * j : 9 * j + 9] = gr
            blk[:, 46 + nb + j] = -1
            M.append(blk)
            Y.append(limit - sg)
            arm = max(h[j])
            bd.extend(
                [(-trust, trust)] * 3
                + [(max(-trust, 0.055 - v), trust) for v in h[j]]
                + [(-trust / arm, trust / arm)] * 3
            )
        for b, ii in enumerate(inds):
            chosen = set(ii[np.argsort(d[ii])[-20:]])
            for j in range(5):
                ss = ii[near[ii] == j]
                chosen.update(ss[np.argsort(d[ss])[-6:]])
            ix = np.array(sorted(chosen))
            blk = np.zeros((len(ix), nv))
            for j in range(5):
                rows = near[ix] == j
                if not rows.any():
                    continue
                pts = q[ix[rows]]
                t = (pts - c[j]) @ r[j]
                delta = t - np.clip(t, -h[j], h[j])
                lg = delta / np.maximum(
                    np.linalg.norm(delta, axis=1, keepdims=True), 1e-12
                )
                wg = lg @ r[j].T
                blk[rows, 9 * j : 9 * j + 9] = np.c_[
                    -wg, -abs(lg), -np.cross(pts - c[j], wg)
                ]
            blk[:, 46 + b] = -1
            M.append(blk)
            Y.append(-d[ix])
            w = np.zeros(nv)
            w[46 + b] = 1
            w[45] = -1
            M.append(w[None])
            Y.append([0])
        if k == "G":
            for j, n, b in [
                (0, np.array([1.0, 0, 0]), 1.081),
                (1, np.array([-1.0, 0, 0]), 1.081),
                (2, np.array([0, 0, 1.0]), 21.151),
            ]:
                # Keep every OBB vertex on its supporting side of the true projected hole.
                w = (CORN * h[j]) @ r[j].T
                g = np.c_[
                    np.tile(-n, (8, 1)),
                    -(n @ r[j]) * CORN,
                    -np.cross(w, np.tile(n, (8, 1))),
                ]
                blk = np.zeros((8, nv))
                blk[:, 9 * j : 9 * j + 9] = g
                M.append(blk)
                Y.append((w + c[j]) @ n - b)
        v = linprog(
            np.r_[np.zeros(45), 1, np.full(nb, mix / nb), np.full(5, pen)],
            np.vstack(M),
            np.concatenate(Y),
            bounds=bd + [(0, None)] * (nv - 45),
            method="highs",
        )
        if not v.success:
            break
        dp = v.x[:45].reshape(5, 9)
        for s in (1.0, 0.5, 0.25, 0.125, 0.0625):
            t = update(par, dp, s)
            if cost(evaluate(t)) < loss - 1e-7:
                par = t
                trust = min(0.18, trust * (1.25 if s == 1 else 0.85))
                break
        else:
            trust *= 0.55
        if trust < 0.0006:
            checkpoint(it + 1, par)
            stab += 1
            trust = 0.045
            if stab >= 3:
                break
    checkpoint(it + 1, par)


if __name__ == "__main__":
    ap = ArgumentParser()
    ap.add_argument("--repo", required=True)
    ap.add_argument("--cache", type=Path, required=True)
    ap.add_argument("--key", required=True)
    ap.add_argument("--side", default="left")
    ap.add_argument("--variant", type=int, required=True)
    ap.add_argument("--iterations", type=int, default=88)
    ap.add_argument("--initial")
    a = ap.parse_args()
    run(a.repo, a.cache, a.key, a.side, a.variant, a.iterations, a.initial)
