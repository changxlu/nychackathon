"""Compare local-search candidates against the same frozen solids (not a global lower bound)."""

from bounds import *
from argparse import ArgumentParser
import csv


def compare(repo, cache, path):
    fields = [
        "tool",
        "side",
        "seed_variant",
        "stage",
        "excess_lower_mm",
        "excess_upper_mm",
        "underreach_lower_mm",
        "underreach_upper_mm",
        "window_blocked_mm2",
        "eligible_to_compare",
        "chosen",
    ]
    rows = []
    for k in IDS:
        a = inputs(repo, k)[0]
        for s in (["left", "right"] if k == "S" else ["left"]):
            m = jaw(a, k, s)
            group = []
            for p in sorted(cache.glob(k + s + "*.json")):
                d = json.loads(p.read_text())
                ref = "boxes" in d
                if ref:
                    B = d["boxes"]
                    v = d["seed_variant"]
                else:
                    B = pack(np.array(d["parameters_mm_rad"]), d["names"])
                    v = d["variant"]
                E = excess(m, B, 0.0004)
                M = underreach(m, B, 0.0004)
                area = window(m, B)["blocked_area_mm2"] if k == "G" else None
                eligible = E["numerical_upper_bound_mm"] <= 0.2 and (
                    area is None or area <= 1e-8
                )
                group.append(
                    [
                        IDS[k],
                        s,
                        v,
                        "refined" if ref else "initial",
                        E["numerical_lower_bound_mm"],
                        E["numerical_upper_bound_mm"],
                        M["numerical_lower_bound_mm"],
                        M["numerical_upper_bound_mm"],
                        area,
                        eligible,
                        False,
                    ]
                )
            best = min((r for r in group if r[-2]), key=lambda r: r[7])
            best[-1] = True
            rows.extend(group)
            print("selected", best, flush=True)
    with path.open("w", newline="") as f:
        w = csv.writer(f)
        w.writerow(fields)
        w.writerows(rows)


if __name__ == "__main__":
    ap = ArgumentParser()
    ap.add_argument("--repo", required=True)
    ap.add_argument("--cache", type=Path, required=True)
    ap.add_argument("--out", type=Path, required=True)
    a = ap.parse_args()
    compare(a.repo, a.cache, a.out)
