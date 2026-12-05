"""Movement smoothness of each tool as spectral arc length (SPARC).

Method and parameters are those of Balasubramanian, Melendez-Calderon,
Roby-Brami and Burdet, "On the analysis of movement smoothness", Journal of
NeuroEngineering and Rehabilitation 12:112 (2015), https://doi.org/10.1186/s12984-015-0090-9:
the speed profile's magnitude spectrum, normalised to its peak, zero-padded
to 16 times the next power of two, cut at 10 Hz and at the last frequency
whose magnitude reaches 0.05; SPARC is minus the arc length of that curve.
Values are negative; closer to zero is smoother.

That paper defines the measure. Nothing published sets a target for it on
these tasks, so it is reported without a pass line (AGENTS.md 2.6) and it
never affects pass or the simulated level.

It is computed over the whole attempt, pauses included, from the positions
in the telemetry. Standard library only.
"""
from __future__ import annotations

import cmath
import math

SOURCE = ("Spectral arc length (SPARC): Balasubramanian et al., J NeuroEngineering Rehabil 12:112 (2015), "
          "https://doi.org/10.1186/s12984-015-0090-9. Defines the measure; no published target for this task.")
PAD_LEVEL = 4
CUTOFF_HZ = 10.0
AMPLITUDE_THRESHOLD = 0.05
MIN_SAMPLES = 60          # two seconds at 30 Hz; less is not a movement record
RATE_TOLERANCE = 0.25     # a gap this far from the usual step means the rate is not steady


def _fft(values: list) -> list:
    """Iterative radix-2 FFT; len(values) must be a power of two."""
    n = len(values)
    out = [complex(v) for v in values]
    j = 0
    for i in range(1, n):
        bit = n >> 1
        while j & bit:
            j ^= bit
            bit >>= 1
        j ^= bit
        if i < j:
            out[i], out[j] = out[j], out[i]
    size = 2
    while size <= n:
        step = cmath.exp(-2j * cmath.pi / size)
        half = size // 2
        for start in range(0, n, size):
            w = 1 + 0j
            for k in range(start, start + half):
                a, b = out[k], out[k + half] * w
                out[k], out[k + half] = a + b, a - b
                w *= step
        size *= 2
    return out


def sparc_of_speed(speed: list, rate_hz: float):
    """SPARC of one speed profile sampled at a steady rate, or None when the tool never moved."""
    n_fft = 2 ** (math.ceil(math.log2(len(speed))) + PAD_LEVEL)
    spectrum = [abs(v) for v in _fft(list(speed) + [0.0] * (n_fft - len(speed)))]
    peak = max(spectrum)
    if not peak > 0 or not math.isfinite(peak):
        return None
    step = rate_hz / n_fft
    count = min(n_fft, int(CUTOFF_HZ / step) + 1)
    magnitude = [v / peak for v in spectrum[:count]]
    above = [i for i, v in enumerate(magnitude) if v >= AMPLITUDE_THRESHOLD]
    first, last = above[0], above[-1]
    if last == first:
        return 0.0
    span = (last - first) * step
    return -sum(math.hypot(step / span, magnitude[i + 1] - magnitude[i]) for i in range(first, last))


def sparc(points: list):
    """(value, reason): SPARC from [(t, x, y, z), ...] in time order. value is None with a reason when it cannot be measured."""
    if len(points) < MIN_SAMPLES:
        return None, "too_few_samples"
    steps = [b[0] - a[0] for a, b in zip(points, points[1:])]
    usual = sorted(steps)[len(steps) // 2]
    if not usual > 0:
        return None, "uneven_sample_rate"
    if any(abs(step - usual) > RATE_TOLERANCE * usual for step in steps):
        return None, "uneven_sample_rate"
    speed = [math.dist(a[1:], b[1:]) / usual for a, b in zip(points, points[1:])]
    value = sparc_of_speed(speed, 1.0 / usual)
    return (value, None) if value is not None else (None, "tool_did_not_move")


def motion(samples: dict, t0: float, t1: float) -> dict:
    """Smoothness of every tool between task_start and task_end.

    `samples` maps a tool ID to [(t, x, y, z, ...), ...]. Kept apart from the
    score output: it has no pass line, so it is never part of pass or the level.
    """
    tools = {}
    for tool in sorted(samples):
        points = sorted((tuple(s[:4]) for s in samples[tool] if t0 <= s[0] <= t1), key=lambda s: s[0])
        value, reason = sparc(points)
        tools[tool] = {"sparc": None if value is None else round(value, 2), "not_measured": reason}
    return {"smoothness": tools, "source": SOURCE, "pass_line": None}
