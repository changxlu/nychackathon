# Review and evidence lane (owner B)

Reviewed by AI agents in reviewer roles (surgeon, product design). Not a clinician sign-off. Not for clinical use. Code references are to main at commit a3fa0a5 unless stated.

Documents and test scripts from the B review lane. They change no code. Every file says what it checked and what it did not.

| File | Status | What it is |
|---|---|---|
| [controls-map.md](controls-map.md) | Finished. The lead checked about 20 of its line references against the code: all matched. | Every key and mouse action in B's Unity app, the mode where each works, and the conflicts between them. |
| [chole-cvs-clinical-review.md](chole-cvs-clinical-review.md) | Supervisor draft. The citation checks and follow-ups did not finish. Treat each clinical statement as unverified until you open its source. | B's chole_cvs design checked against the published critical view of safety sources and against the code and assets on main. |
| [progress-00-35.md](progress-00-35.md) | Snapshot at 00:35 on 5 Dec. | Every B branch and PR, open A and C PRs and what B needs from them, open threads on the board. |
| [../../cs-tests/review-repros/conformance/](../../cs-tests/review-repros/conformance/) | Work in progress. It parses, but the lead has not run it end to end. It refers to a README that is not written yet. | Harness that runs the same session file through B's validator, C's scorer and the replay loaders, and flags where they disagree. |

Still being written (not in this PR): the peg transfer fidelity review, demo runbook and product review. Parked until machine load drops: the code review and cross-owner audit, per-file review with patch files, the full conformance matrix, the source replication, and the pre-merge review of ClipApplier, the Contract 2 schema, C's phase 2 and A's tool spec.

One finding to act on now (controls-map.md, section 3): Enter still starts the peg task (`unity/Assets/Scripts/Runtime/DesktopInput.cs:61`), but C and B agreed that the first grasp starts it, with no Enter key. Owner: B-main. Check: press Enter on an idle board; no `task_start` line should be written.
