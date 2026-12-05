# B progress at 01:00, 5 Dec

Reviewed by AI agents in reviewer roles (surgeon, product design). Not a clinician sign-off. Not for clinical use. State read from origin at 00:58, updated 01:02; main at 3c68b56. The earlier snapshot is [progress-00-35.md](progress-00-35.md).

## Headline
- PR 77 merged: the chole_cvs task on case_001, tool-model loader, replay capture, assessed-mode overlay guard and socket late-join. Its PR title says it was play-tested in Unity; this lane did not run it.
- Everything A and C had open is merged except A's PR 31. The chole_cvs task file is on main (`contracts/tasks/chole_cvs.json`).
- Merge chain: 61, 62 and 66 merged by 01:02; 68 and 69 still open. PR 67 is held, and PR 91 waits for William.

## B merged since 00:35
| PR | Branch | What it proves (from its own description) |
|---|---|---|
| 61, 62, 66 | b/vr-input, b/data-driven-config, b/operative-look | Headset input (behind SURGSIM_XR), task and site settings as data, operative view look; each off by default |
| 77 | b/instruments-physics | chole_cvs scene, tool models, replay capture, assessed-mode guard, late-join; play-tested in Unity before merge |
| 65 | b/peg-rules | Checkpoint 1: drop only when unretrievable, start at first grasp, MRI notice |
| 83 | b/structure-ids | `Core/Ids.cs` has all ten structure IDs from `contracts/ids.json`; type-check passed |
| 84 | b/ws-port-switch | Test-only `-wsPort N`; the default stays 8765 |
| 60 | b/grasper-contact | Grasper contact rig types; nothing calls them (off by default); type-check passed |
| 72 | b/instrument-library | About 20 instrument classes, unregistered (off by default); type-check passed |
| 73 | b/case-catalog | Scans cases and checks each manifest against Contract 1 and `ids.json`; off by default |
| 75 | b/unit-tests | Editor-free unit test runner; unfinished, only `--core-only` works |
| 79, 94 | b/samples-rerun-pr65, b/chole-scores | Synthetic samples re-run on the PR 65 validator with the peg generator fixed; then rescored after C's PR 92 |
| 89, 90 | b/run-docs, b/run-docs-2 | Run instructions match main |
| 70, 71, 74 | ui-review, contact-feedback, integration-check | Screenshots and two design docs; no code |
| 63, 76, 78 | review-evidence, cp1-landed | Review docs, progress snapshot, Checkpoint 1 TASKS line |
| 80, 82, 86, 93, 96 | b/comm-* | Board messages to C and pruned threads |

## B still open
| PR | State | Note |
|---|---|---|
| 68 overlay conformance kit, 69 demo preflight | Draft | Next in the merge chain |
| 67 OR room loader | Draft, held | Must still move to A's `contracts/environment.md` |
| 91 AGENTS.md 2.11 B run line | Open | Waits for William, since it edits AGENTS.md |
| 64 HUD and score panel | Draft, do not merge | Never run in Unity; 24 open findings; needs the main session's agreement |
| 59 hologram notes for C | Draft | Instructions only |

## A and C
- Merged since 00:35. A: 51 (tool spec and frames), 55 (optional finishes), 56 (instrument target provenance), 58 (site converter fixes), 97 (patient skin surface and operating table). C: 48 (phase 2), 13 (scorer), 26 and 81 (web app with phase 2), 87 (task_launch live link), 92 (Claude coaching, no pass or level without a source), 95 (voice push-to-talk), 98 (program, insurer and skill record pages).
- Still open: A's PR 31 (grasper visual zip). It may be superseded by PR 50's `frames.json`; A should close it or say what is left.
- AGENTS.md 2.11 now has C's scorer and web app commands. B's line changes in PR 91.

## What B still owes, from the board
1. A, 23:45 and 05:09: verify grasper jaw tracking and contact against `frames.json` and the contact reference, in Unity.
2. A, 00:07: colours for the five context organs in CaseLoader.
3. A, 00:16: per-site OR from `contracts/environment.md` (PR 67 is the start).
4. A, 00:53: new display-only meshes, `body.glb` in case_001 and case_002 (manifest `surfaces`, no collider) and `assets/props/operating_table`.
5. A, 00:43: asked B to merge PR 77. Done; the asker can delete the thread.
6. C, 23:41: waits for William to confirm ACGME or AAMC for curricula.

## Review lane
- On main: controls map, chole_cvs clinical review (draft), conformance harness (WIP), both progress snapshots, and the sample re-run.
- Still writing on Opus with no builds: peg transfer fidelity, peg simulation audit, demo runbook, learner walkthrough, product review, and the chole review's citation checks. The drafts exist in the review worktree and will merge once their supervisors finish.
- Parked: code review and audit, per-file patches, full conformance matrix, source replication, pre-merge reviews. Much of what they would have reviewed has since merged, so they need re-scoping before any restart.
