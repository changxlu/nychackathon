"""Finite projected gap envelopes. Distances in mm; all internal angles in radians.

2-D only, entire contour's convex hull, with free in-plane rotation/translation.
The hinge is not a point contact; depth is bounded at BOTH gold-face ends.
"""

import math
import numpy as np

R0, R1 = 2.8, 22.765
TAU = 2 * np.pi
# Numerical tolerance on the projected inequalities; practical angular target.
EPS = 1e-9
RES_DEG = 0.0125


def fit(h, normal_angles, angle, zlo, zhi):
    """Maximise the smaller of depth and (cos(angle)-scaled) side slack over ALL yaw.

    With z=(cos t,sin t), y=rot90(z), let h(d) be support of section hull in d.
    Seat its farthest-z vertex at zhi (most generous lateral budget). Free lateral
    translation exists exactly when reduced constraints D<=d_cap and S<=s_cap
    hold. D=h(z)+h(-z). S=h(y*cos A-z*sin A)+h(-y*cos A-z*sin A)+2*sin A*h(z).
    Support vertex can change only at an edge's outward normal. Between those
    events D and S are sinusoids: the maximum min slack is at an endpoint, a
    stationary point of one sinusoid, or a root of d_cap-D=s_cap-S.
    """
    sa = np.sin(angle)
    shifts = np.array([0.0, np.pi, np.pi / 2 + angle, -np.pi / 2 - angle])
    breaks = np.sort(np.r_[0.0, ((normal_angles[:, None] - shifts) % TAU).ravel(), TAU])
    lo = breaks[:-1]
    hi = breaks[1:]
    mid = (lo + hi) / 2
    t = shifts[:, None] + mid
    # Vectors per support direction evaluated at each yaw cell midpoint.
    idx = (h[:, 0, None, None] * np.cos(t) + h[:, 1, None, None] * np.sin(t)).argmax(
        axis=0
    )
    v = h[idx]
    co, si = np.cos(shifts)[:, None], np.sin(shifts)[:, None]
    C = np.stack(
        (v[:, :, 0] * co + v[:, :, 1] * si, -v[:, :, 0] * si + v[:, :, 1] * co), axis=-1
    )
    D = C[0] + C[1]
    S = C[2] + C[3] + 2 * sa * C[0]
    dc = zhi - zlo
    sc = 2 * zhi * sa
    U = D - S
    V = np.linalg.norm(U, axis=1)
    phi = np.arctan2(U[:, 1], U[:, 0])
    gamma = np.arccos(np.clip((dc - sc) / np.maximum(V, 1e-16), -1, 1))
    sd = np.arctan2(D[:, 1], D[:, 0])
    ss = np.arctan2(S[:, 1], S[:, 0])
    theta = np.stack(
        [
            lo,
            hi,
            sd % TAU,
            (sd + np.pi) % TAU,
            ss % TAU,
            (ss + np.pi) % TAU,
            (phi + gamma) % TAU,
            (phi - gamma) % TAU,
        ]
    )
    theta = np.clip(theta, lo, hi)
    co, si = np.cos(theta), np.sin(theta)
    slack = np.minimum(
        dc - D[:, 0] * co - D[:, 1] * si, sc - S[:, 0] * co - S[:, 1] * si
    )
    i = np.unravel_index(slack.argmax(), slack.shape)
    return float(slack[i]), float(theta[i])


def real_margin(h, yaw, alpha, zlo, zhi):
    z = h @ np.array([np.cos(yaw), np.sin(yaw)])
    y = h @ np.array([-np.sin(yaw), np.cos(yaw)])
    Z = zhi + z - z.max()
    low = (y - Z * np.tan(alpha)).max()
    high = (y + Z * np.tan(alpha)).min()
    return min(Z.min() - zlo, (high - low) * np.cos(alpha))


def bound(h, w):
    """Bracket globally smallest ideal angle; no monotonic-feasibility assumption.

    For A<=alpha<=B relaxed envelope {r0 cos B<=Z<=r1 cos A, |Y|<=Z tan B}
    contains every true wedge in that interval. Negative best slack for this
    enlarged wedge excludes the entire alpha/yaw rectangle. If not, subdivide.
    """
    h = h - h.mean(axis=0)
    ed = np.roll(h, -1, axis=0) - h
    # SciPy's 2-D ConvexHull is CCW: outward normal is the right normal.
    ns = np.arctan2(-ed[:, 0], ed[:, 1])
    assert (
        (
            ed[:, 0] * np.roll(ed, -1, axis=0)[:, 1]
            - ed[:, 1] * np.roll(ed, -1, axis=0)[:, 0]
        )
        >= -1e-9
    ).all()
    low = np.arcsin(min(1, w / (2 * R1)))
    high = np.arccos(min(1, w / (R1 - R0)))
    if w > (R1 - R0) + EPS or low > high + 1e-12:
        return dict(
            ideal_status="impossible_any_angle_width_depth",
            ideal_lower_deg=None,
            ideal_witness_deg=None,
            ideal_witness_yaw_deg=None,
        )

    def sample(t):
        s, y = fit(h, ns, t, R0 * np.cos(t), R1 * np.cos(t))
        m = real_margin(h, y, t, R0 * np.cos(t), R1 * np.cos(t))
        assert abs(m - s) < 1e-7
        return m, y

    # Do not assume feasibility increases with opening: usable length shrinks.
    # Record lowest not-excluded lower bound and the earliest found true fit.
    earliest = None

    def scan(a, b):
        nonlocal earliest
        ss, _ = fit(h, ns, b, R0 * np.cos(b), R1 * np.cos(a))
        if ss < -EPS:
            return None
        if b - a > math.radians(RES_DEG):
            m = (a + b) / 2
            x = scan(a, m)
            return x if x is not None else scan(m, b)
        if earliest is None:
            earliest = a
        for v in (a, (a + b) / 2, b):
            m, y = sample(v)
            if m >= -EPS:
                return v, y
        return None

    result = scan(low, high)
    if result is None:
        return dict(
            ideal_status=(
                "impossible_any_angle_envelope"
                if earliest is None
                else "unresolved_no_witness"
            ),
            ideal_lower_deg=None if earliest is None else float(np.degrees(earliest)),
            ideal_witness_deg=None,
            ideal_witness_yaw_deg=None,
        )
    v, y = result
    return dict(
        ideal_status="bracketed_ideal_min",
        ideal_lower_deg=float(np.degrees(earliest)),
        ideal_witness_deg=float(np.degrees(v)),
        ideal_witness_yaw_deg=float(np.degrees(y)),
    )
