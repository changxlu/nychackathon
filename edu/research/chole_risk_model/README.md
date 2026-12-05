# Cost and claims by simulator-score quartile (owner C)

A Monte Carlo estimate of how complication cost and malpractice claims for laparoscopic cholecystectomy differ between surgeons in the bottom and top quartile of simulator score. Training only. Not for clinical use.

**This is an estimate from published ranges, not a score and not a validated prediction.** No study links a simulator score to claims or cost for this operation, and no public dataset holds both. Under AGENTS.md 2.6 nothing here may become a pass line, be shown to a learner as their risk, or be quoted without its range.

## Run

```bash
python -m edu.research.chole_risk_model.model   # prints the table, rewrites results.csv and sensitivity.csv
python -m unittest edu.tests.test_risk_model
```

Standard library only. 50,000 draws, seed 0, about 3 seconds.

## The chain

1. Simulator score to operative skill: a correlation, `transfer_rho`. **[Assumption]**, 0.2 to 0.6.
2. Operative skill to complications and bile duct injury: the top against bottom skill-quartile odds ratio from a meta-analysis of video-rated skill.
3. Injury to cost and claims: injury rate, care cost, share of injured patients who claim, share of claims paid, payment size.

Each input is drawn from the range between the lowest and highest published figure found. Ranges and sources are in `INPUTS` at the top of `model.py`; change one and rerun.

## Result

Median and 90% range, per simulator-score quartile.

| | Q1 bottom | Q4 top | Q1 minus Q4 |
|---|---|---|---|
| Malpractice claims per 1,000 operations | 1.61 (0.61 to 3.27) | 1.15 (0.43 to 2.36) | 0.40 (0.09 to 1.18) |
| Bile duct injuries per 1,000 operations | 3.51 (1.40 to 5.72) | 2.52 (1.01 to 4.17) | 0.85 (0.21 to 2.29) |
| Complication care cost per operation | $877 ($424 to $2,462) | $630 ($302 to $1,764) | $232 ($58 to $813) |
| Malpractice payout per operation | $328 ($103 to $944) | $235 ($73 to $676) | $83 ($16 to $312) |
| Total per operation | $1,292 ($593 to $3,045) | $927 ($423 to $2,191) | $335 ($84 to $1,049) |

The quartile ranges overlap heavily. The model supports a direction for a group, not a ranking of individual surgeons. Four inputs move the gap most (`sensitivity.csv`): the skill odds ratio, the cost of an injury, the injury rate, and `transfer_rho`.

## Limits

- `transfer_rho` has no source. Measuring it in practising surgeons is the most useful data to collect.
- The skill odds ratio comes from bariatric, colorectal and other operations, not cholecystectomy.
- Non-injury claims are assumed to scale with skill the same way injury claims do.
- Cost figures are hospital charges. Payments span United States and England, 1997 to 2023, not adjusted for inflation. Defence costs are left out.
- The share of injured patients who claim (19% to 36.7%) is from two European referral centres.
- Every figure was taken from the source's abstract or summary, none from a full read.

## Relation to `chole-guiding-and-assessment.md`

Section 7.3 there puts expected cost at about $200 per operation from first-admission cost and one claim; this model is higher because it adds later care for the injury and other surgical complications. The 19% to 36.7% range is a published basis for that file's assumption A1 (one injury in three leads to a claim).
