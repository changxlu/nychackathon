# Review and evidence lane (owner B)

Reviewed by AI agents in reviewer roles (surgeon, product design). Not a clinician sign-off. Not for clinical use. Each document names its own base commit. Main is now ffee2b9; the Status column says which documents were re-checked there.

Documents and test scripts from the B review lane. They change no code. Every file says what it checked and what it did not. Paths that start with `<scratch>` point at the review machine's local scratch folder; they are not in the repo.

| File | Status | What it is |
|---|---|---|
| [INDEX-surgical-product.md](INDEX-surgical-product.md) | Read this first. Base f507f4c. Re-checked on ffee2b9 at 02:45 (status block). Some section 3 and section 4 items were not re-checked one by one. | Index of five of the reviews: top actions for tonight, where the reports disagree, what is still unverified, and messages the lead may post. |
| [chole-cvs-clinical-review.md](chole-cvs-clinical-review.md) | Base f507f4c. Re-checked on ffee2b9 by reading. Its status block and "Changed on main" section say which findings main has overtaken (hidden organs, chole now listed by C). Line numbers stay at f507f4c. | B's chole_cvs task checked against the published critical view of safety sources and against the code, assets and C's scorer. case_001 only. |
| [controls-map.md](controls-map.md) | Base f507f4c. Re-checked on ffee2b9: no key changed, only line numbers moved. No key was pressed in Unity. | Every key and mouse action in B's Unity app, the mode where each works, conflicts K1 to K24, and a proposed one-key-one-meaning scheme. |
| [demo-runbook.md](demo-runbook.md) | Base f507f4c. Re-checked on ffee2b9: browser and voice steps now use `/api` routes or are cut. Never rehearsed; no key pressed. | Pre-flight checks, a three-minute script, presenter rules, fallbacks and failure drills for showing B's part of the demo. |
| [fls-peg-transfer-fidelity.md](fls-peg-transfer-fidelity.md) | Base f507f4c. Re-checked on ffee2b9 by reading; moved lines are listed at the end. | FLS peg transfer rules against the sim: ranked changes, a hand-off rule design, a telemetry proposal, seat tolerance, and the targets C may use. |
| [learner-walkthrough.md](learner-walkthrough.md) | Base f9bb44c. Re-checked on ffee2b9; its status block lists the findings main has fixed or changed. Line numbers stay at f9bb44c. | A first session in the desktop app, moment by moment, from the seat of an imagined first-year resident (a role an AI agent took). Friction points L1 to L28. |
| [peg-transfer-sim-audit.md](peg-transfer-sim-audit.md) | Base 96ab222. Re-checked on ffee2b9; its status block lists what is out of date. Line numbers stay at 96ab222. | What the peg transfer sim really does (board, rules, grasp and seat help, drops, clock, HUD, scorer), each with code lines. Input to the fidelity review. |
| [product-review.md](product-review.md) | Base f507f4c. Re-checked on ffee2b9; items that pointed at C's removed pages are marked in its status block. | Learner experience and demo readiness: ranked changes, wording fixes, controls and demo risks, and follow-ups on replay, assists, hand-off, provenance, `task_launch` and D's business docs. |
| [progress-00-35.md](progress-00-35.md) | Snapshot at 00:35, 5 Dec, main 9d78e74. Not re-checked on ffee2b9; kept as a record. | Every B branch and PR, open A and C PRs and what B needed from them, and open board threads at that time. |
| [progress-01-00.md](progress-01-00.md) | Snapshot at 01:00, 5 Dec, main 3c68b56. Not re-checked on ffee2b9; kept as a record. | What merged since 00:35, B's open PRs, what B still owed other owners, and review lane status at that time. |
| [../../cs-tests/review-repros/conformance/](../../cs-tests/review-repros/conformance/) | Work in progress. It parses, but the lead has not run it end to end. It refers to a README that is not written yet. | Harness that runs the same session file through B's validator, C's scorer and the replay loaders, and flags where they disagree. |

Start with [INDEX-surgical-product.md](INDEX-surgical-product.md). It ranks the actions from five of these documents and lists where they disagree. Parked: the code review and cross-owner audit, per-file patches, the full conformance matrix, the source replication and the pre-merge reviews. Much of what they would review has merged since, so they need re-scoping first.

Done in PR 65: Enter no longer starts the peg task; the first grasp does. controls-map.md now marks this fixed (K2).
