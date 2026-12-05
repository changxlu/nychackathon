# Administrator dashboard: what it should contain

A brief for whoever draws and builds the administrator view (program director, simulation centre lead, risk manager). It lists what to show, where each value comes from, and what must not be shown. It is a request, not a spec: C owns the web app and the data behind it (AGENTS.md section 1).

Simulated training only. Not for clinical use.

## Rules every panel keeps (AGENTS.md 2.6)

- Every number comes from an existing endpoint or report. The page computes nothing and no LLM text supplies a number.
- Practice and assessed attempts are never in the same column, total or chart.
- A measure with no published source is shown raw, with no pass line, colour or "met" label.
- Estimates sit in their own panel, visually apart from scores, and always show their range and the words "estimate" and "simulated".
- No wording that implies certification, clearance, an individual's clinical risk or a premium discount.

## 1. Cohort overview (landing view)

| Show | Source |
|---|---|
| Learners, assessed attempts, practice attempts, recordings that could not be scored | `GET /api/program` |
| Grid of learners by task, assessed and practice in separate columns; passes, attempts, simulated level | `GET /api/program` (`edu/reports/program.py`, `program_grid`) |
| Best and median time per learner and task, completed attempts only | same |
| Assists, and assessed attempts flagged for help | same |
| Filter by task, curriculum, mode; sort by any column | page only |

The simulated level appears only after three judged attempts. Colour it by level, never by an unsourced number.

## 2. Curriculum progress

| Show | Source |
|---|---|
| Each requirement of the chosen curriculum per learner: met, not met, or "no source, not judged" | `GET /api/program`, `curriculum_progress` |
| The published source of each requirement, one click away | curriculum file |
| Site overrides marked as site policy, next to the base requirement they replace | `edu/data/curricula/*.json` (`extends`) |

## 3. Learner drill-down

| Show | Source |
|---|---|
| One learner's tasks, requirements and attempts in order | `GET /api/learners/<user_id>` |
| Five-area assessment per attempt (technical, safety, decisions, communication, learning) with the simulated performance index and how much of the hundred it rests on | `GET /api/attempts/<id>/areas` |
| Attempts needed to first meet the benchmark; whether it was still met at the 30 and 90 day re-tests | `edu/reports/history.py` |
| Safety events per attempt: critical contacts by structure, rules broken (for example a clip before the critical view) | score output `flags` and `metrics` |
| Link from each attempt to its score page: result, coaching, replay | `GET /api/attempts/<id>/score`, `/coaching` |

The index is this simulator's own formula. Label it "simulated performance index" and never draw a pass line on it.

## 4. Estimated cost and liability (estimate panel)

Source: `python -m edu.reports liability` (`edu/reports/liability.py`, open in PR 169; no web endpoint yet, C adds one when the panel is drawn).

| Show | Notes |
|---|---|
| Per learner: first and latest index, estimated cost per operation at the latest index, change since the first attempt | median with 90% range, always together |
| Cohort: mean change per learner in cost per operation and in claims per 1,000 operations | median with 90% range |
| The estimate at the reference average, as the comparison line | same report |
| The reference average and spread in use, with their basis text | `edu/data/liability_reference.json`; now a placeholder with no source |
| The limits list, printed in full under the panel | `limits` in the report |
| Link to the model's inputs and sources | `edu/research/chole_risk_model/README.md` |

Must not show: a single dollar figure without its range; a ranking of learners by estimated cost; a figure for any task other than `chole_cvs`; totals multiplied by a case volume the system has not been given; the word "savings" without "estimated".

What the evidence supports: a direction for a group. Bottom against top quarter of simulator scores is estimated at about $335 more per operation (90% range $84 to $1,049). One input, how well a simulator score tracks operative skill, is an assumption.

## 5. Insurer record (export)

| Show | Source |
|---|---|
| Assessed attempts only, per learner and task | `GET /api/insurer` |
| Every limit and rule with its published source | same |
| "Limits of this record" in full | same |
| Download as Markdown | `GET /api/insurer.md` |
| Optional attachment: the liability estimate, as a separate document with its own notice | `python -m edu.reports liability --format md` |

## 6. Data quality

| Show | Source |
|---|---|
| Recordings not scored, with the reason for each | `unscored` in every report |
| Attempts without an index, attempts with no saved start time | liability report, history |
| Share of the index that could be scored per attempt | `scored_weight` |

Shown, never hidden: an administrator who cannot see what was left out cannot defend the record.

## 7. Adding procedures and techniques

Today a new procedure is added as data files, with no code change. The dashboard should show what exists and what a new one still lacks; an in-browser editor is not built and is not requested here.

| A new procedure needs | Where | Owner |
|---|---|---|
| Task ID, steps and metrics with a published source for each target | `contracts/tasks/<task_id>.json` | C (Contract 3) |
| Rubric: sourced rules | `edu/data/rubrics/<task_id>.json` | C |
| Step guide and quiz bank | `edu/data/guides/`, `edu/data/quiz/` | C |
| Benchmark file for the five-area assessment | `edu/data/benchmarks/<task_id>.json` | C |
| Curriculum requirement, base or site | `edu/data/curricula/` | C |
| Anatomy case and any new structure IDs | `assets/<case_id>/`, `contracts/ids.json` | A |
| The playable task and its events | `/unity` | B |

Panel to draw: a "Procedures" list with one row per task and a readiness column for each line above (present, missing, or present without a source). A procedure with no sourced target is listed as "recorded, not judged".

A liability estimate for a new procedure needs its own published complication, cost and claims figures. Until a model exists for it, the estimate panel says "no estimate for this procedure".

## 8. Not available yet

- No real cohort: the repo holds generated and sample recordings only, so every screen should be drawn to work with zero learners.
- No wall-clock date in telemetry; dates come from the overlay log when it exists.
- No case volume per learner, so no annual dollar totals.
- No link to real complications or claims. Nothing on the dashboard is validated against outcomes.
