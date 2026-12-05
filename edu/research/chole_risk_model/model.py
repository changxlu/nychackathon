"""Monte Carlo chain: simulator-score quartile -> operative skill -> bile duct injury (BDI)
and complications -> care cost and malpractice claims, for laparoscopic cholecystectomy.

An estimate from published ranges, not a learner score and not validated on any surgeon.
Simulated training only. Not for clinical use. Every input names its source (AGENTS.md 2.6);
`transfer_rho` has none and is marked as an assumption.

    python -m edu.research.chole_risk_model.model
"""
import csv
import math
import random
from pathlib import Path
from statistics import NormalDist

HERE = Path(__file__).resolve().parent
DRAWS = 50_000
SEED = 0
QUARTILES = ("Q1 (bottom)", "Q2", "Q3", "Q4 (top)")
GAP = "Q1 minus Q4"

# name: (distribution, low, high, source). For "lognormal_ci95", low and high are the 95% CI.
INPUTS = {
    "transfer_rho": ("uniform", 0.2, 0.6,
        "[Assumption] correlation between simulator score and real operative skill. "
        "No published value for practising surgeons."),
    "skill_or": ("lognormal_ci95", 0.23, 0.83,
        "Top against bottom skill quartile, odds ratio for reoperation 0.44 (0.23 to 0.83), "
        "bariatric, colorectal and other operations, not cholecystectomy. "
        "https://pmc.ncbi.nlm.nih.gov/articles/PMC9913064/"),
    "bdi_rate": ("uniform", 0.001, 0.005,
        "BDI per operation: 0.1% (https://pmc.ncbi.nlm.nih.gov/articles/PMC10431520/) to "
        "0.2 to 0.8% (https://pubmed.ncbi.nlm.nih.gov/11839335/), upper end cut at 0.5%."),
    "comp_rate": ("uniform", 0.018, 0.026,
        "Surgical complications per operation: 1.8% (https://pmc.ncbi.nlm.nih.gov/articles/PMC3662743/) "
        "to 2.6% serious complications (https://doi.org/10.7759/cureus.14937)."),
    "comp_cost": ("uniform", 9_695, 11_231,
        "Added hospital charge per surgical complication, Nationwide Inpatient Sample 1998 to 2013. "
        "https://www.sages.org/meetings/annual-meeting/abstracts-archive/"
        "intraoperative-cholangiogram-during-laparoscopic-cholecystectomy-a-good-investment/"),
    "bdi_cost": ("loguniform", 60_000, 587_491,
        "Care cost per BDI: over $60,000 in one year after operative repair "
        "(https://doi.org/10.7759/cureus.14937), to $587,491 average "
        "charges (https://pubmed.ncbi.nlm.nih.gov/11839335/)."),
    "p_claim_given_bdi": ("uniform", 0.19, 0.37,
        "Share of BDI patients who start a claim: 19% (https://pubmed.ncbi.nlm.nih.gov/17784698) "
        "to 36.7% (https://www.hpbonline.org/article/S1365-182X(23)00017-5/fulltext). Both European."),
    "bdi_share_of_claims": ("uniform", 0.41, 0.78,
        "BDI share of cholecystectomy claims: 41% (https://doi.org/10.1111/j.1742-1241.2009.02200.x) "
        "to 78% (https://jamanetwork.com/journals/jamasurgery/fullarticle/398750)."),
    "p_paid": ("uniform", 0.57, 0.65,
        "Claims ending in a payment: 57% and 60% "
        "(https://jamanetwork.com/journals/jamasurgery/fullarticle/398750) to 65% "
        "(https://journals.lww.com/annalsofsurgery/abstract/2010/04000/15_years_of_litigation_following_laparoscopic.16.aspx)."),
    "payment": ("loguniform", 168_337, 723_844,
        "Mean payment per paid claim: $168,337 (England, same source as p_paid) to $723,844 "
        "(https://doi.org/10.1007/s13304-019-00633-4). Not adjusted for inflation."),
}

METRICS = (
    "risk_multiplier",
    "bdi_per_1000",
    "complications_per_1000",
    "claims_per_1000",
    "care_cost_per_case_usd",
    "payout_per_case_usd",
    "total_cost_per_case_usd",
)

_NORMAL = NormalDist()
_CUTS = (-math.inf, _NORMAL.inv_cdf(0.25), 0.0, _NORMAL.inv_cdf(0.75), math.inf)
# Mean skill of the top quartile minus the bottom quartile, in standard deviations (2.54).
_QUARTILE_GAP_SD = 2 * _NORMAL.pdf(_NORMAL.inv_cdf(0.75)) / 0.25


def _cdf(x):
    return 0.0 if x == -math.inf else 1.0 if x == math.inf else _NORMAL.cdf(x)


def draw_input(rng, spec):
    kind, low, high, _ = spec
    if kind == "uniform":
        return rng.uniform(low, high)
    if kind == "loguniform":
        return math.exp(rng.uniform(math.log(low), math.log(high)))
    if kind == "lognormal_ci95":
        mu = (math.log(low) + math.log(high)) / 2
        sigma = (math.log(high) - math.log(low)) / (2 * 1.96)
        return rng.lognormvariate(mu, sigma)
    raise ValueError(f"unknown distribution {kind!r}")


def quartile_risk_multipliers(rho, skill_or):
    """Relative risk of a technical complication per simulator-score quartile, bottom to top.

    Operative skill is rho * simulator z-score plus independent noise, and risk is log-linear
    in operative skill, scaled so the top against bottom operative-skill quartile gives
    `skill_or`. The four multipliers average to 1, so the average surgeon keeps the base rate.
    """
    slope = rho * math.log(skill_or) / _QUARTILE_GAP_SD
    return [(_cdf(hi - slope) - _cdf(lo - slope)) / 0.25 for lo, hi in zip(_CUTS, _CUTS[1:])]


def score_risk_multiplier(z, rho, skill_or):
    """Relative risk at a simulator score `z` standard deviations above the reference mean.

    Same assumptions as `quartile_risk_multipliers`, read at one score instead of averaged
    over a quarter. Averages to 1 over a standard normal spread of scores.
    """
    slope = rho * math.log(skill_or) / _QUARTILE_GAP_SD
    return math.exp(slope * z - slope * slope / 2)


def simulate(draws=DRAWS, seed=SEED):
    """Returns (inputs, outputs): inputs[name] is a list of draws, outputs[metric][quartile] too."""
    rng = random.Random(seed)
    inputs = {name: [] for name in INPUTS}
    outputs = {metric: {q: [] for q in QUARTILES + (GAP,)} for metric in METRICS}
    for _ in range(draws):
        d = {name: draw_input(rng, spec) for name, spec in INPUTS.items()}
        for name, value in d.items():
            inputs[name].append(value)
        row = {}
        for quartile, mult in zip(QUARTILES, quartile_risk_multipliers(d["transfer_rho"], d["skill_or"])):
            bdi = d["bdi_rate"] * mult
            complications = d["comp_rate"] * mult
            claims = bdi * d["p_claim_given_bdi"] / d["bdi_share_of_claims"]
            care = complications * d["comp_cost"] + bdi * d["bdi_cost"]
            payout = claims * d["p_paid"] * d["payment"]
            row[quartile] = (mult, bdi * 1000, complications * 1000, claims * 1000, care, payout, care + payout)
        for i, metric in enumerate(METRICS):
            for quartile in QUARTILES:
                outputs[metric][quartile].append(row[quartile][i])
            outputs[metric][GAP].append(row[QUARTILES[0]][i] - row[QUARTILES[-1]][i])
    return inputs, outputs


def percentile(sorted_values, p):
    k = (len(sorted_values) - 1) * p / 100
    lo = math.floor(k)
    hi = min(lo + 1, len(sorted_values) - 1)
    return sorted_values[lo] + (sorted_values[hi] - sorted_values[lo]) * (k - lo)


def summarise(outputs):
    rows = []
    for metric in METRICS:
        for quartile in QUARTILES + (GAP,):
            values = sorted(outputs[metric][quartile])
            rows.append({"metric": metric, "score_quartile": quartile,
                         "median": percentile(values, 50), "p5": percentile(values, 5),
                         "p95": percentile(values, 95)})
    return rows


def _ranks(values):
    ranks = [0] * len(values)
    for rank, i in enumerate(sorted(range(len(values)), key=values.__getitem__)):
        ranks[i] = rank
    return ranks


def spearman(xs, ys):
    rx, ry = _ranks(xs), _ranks(ys)
    mean = (len(xs) - 1) / 2
    cov = sum((a - mean) * (b - mean) for a, b in zip(rx, ry))
    var = sum((a - mean) ** 2 for a in rx)
    return cov / var


def sensitivity(inputs, outputs):
    """Rank correlation of each input with the Q1 minus Q4 total cost gap, largest first."""
    gap = outputs["total_cost_per_case_usd"][GAP]
    rows = [{"input": name, "spearman_with_cost_gap": spearman(values, gap)} for name, values in inputs.items()]
    return sorted(rows, key=lambda r: -abs(r["spearman_with_cost_gap"]))


def write_csv(path, rows, digits):
    with open(path, "w", newline="", encoding="utf-8") as f:
        writer = csv.DictWriter(f, fieldnames=list(rows[0]), lineterminator="\n")
        writer.writeheader()
        for row in rows:
            writer.writerow({k: round(v, digits) if isinstance(v, float) else v for k, v in row.items()})


def main():
    inputs, outputs = simulate()
    summary, drivers = summarise(outputs), sensitivity(inputs, outputs)
    write_csv(HERE / "results.csv", summary, 2)
    write_csv(HERE / "sensitivity.csv", drivers, 2)
    for row in summary:
        print(f"{row['metric']:<26}{row['score_quartile']:<13}"
              f"{row['median']:>10,.2f}  ({row['p5']:,.2f} to {row['p95']:,.2f})")
    print()
    for row in drivers:
        print(f"{row['input']:<22}{row['spearman_with_cost_gap']:>6.2f}")


if __name__ == "__main__":
    main()
