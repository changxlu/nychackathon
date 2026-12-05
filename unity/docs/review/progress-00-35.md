# B progress at 00:35, 5 Dec

Reviewed by AI agents in reviewer roles (surgeon, product design). Not a clinician sign-off. Not for clinical use. State read from origin at 00:31, updated 00:33; main at 9d78e74.

## Merged since the first snapshot
- PR 65 `b/peg-rules` (B, Checkpoint 1): a drop counts only when the object cannot be retrieved; the task starts at the first grasp (the Enter key is gone); MRI low-confidence notice in `CaseView.cs`; validator, generator and tests updated; sample re-recorded.
- PR 63 `b/review-evidence` (B): this review folder and the conformance harness.
- PR 58 `a/site-converter-fixes` (A): fixes to `pipeline/build_site.py` from the review of PR 54.

## New on main that B must act on
| Change | What B must do | Where in B |
|---|---|---|
| Five structure IDs in `contracts/ids.json` (PRs 49, 52): stomach, colon, duodenum, pancreas, portal_vein_and_splenic_vein | Add them, or contact on these organs reads as an unknown ID | `Core/Ids.cs`, `tools/validate_session.py`, CaseLoader colours |
| Per-site OR, `contracts/environment.md` (PR 54); first site `assets/environments/charite_or` | Load the room from `assets/environments/<site_id>/` or git-ignored `sites/<site_id>/` by manifest | New loader, not started |
| AGENTS.md 4.6 (PR 34): curated MRI allowed; `case_003` is `"modality":"MR"` | Show a low-confidence notice on every view of a non-CT case | Done in PR 65 (`Runtime/CaseView.cs:175`); not yet seen in Unity by this lane |
| Contract 2 schema merged (PR 17): `contracts/telemetry.schema.json` | Check emitter, validator and C's scorer against it (review stopped before it finished) | Review lane |
| Grasper `frames.json` (PR 50): +Z distal, hinge z 330.0 mm, closed tip z 353.2 mm | A asks B to check jaw tracking and contact in Unity | Main or instrument session |

## B pull requests
| PR | Branch | State | What it proves |
|---|---|---|---|
| 65 | b/peg-rules | Merged | Checkpoint 1 peg rules and MRI notice; see above |
| 15, 23 | b/instruments-physics | Merged | Peg transfer, telemetry, overlay, case loading, hook, scissors, playback; PR 15 states it was verified in Unity 6000.3.30f1 |
| 17 | b/contract2-schema | Merged | A machine-readable Contract 2 schema exists; not yet checked against real lines |
| 46 | b/sample-sessions | Merged | Nine synthetic chole_cvs and peg sessions with their validator and scorer results in `unity/tools/samples/README.md`. The validator changed in PR 65, so a re-run is owed; held until the build hold lifts |
| 53, 57 | b/research-forkable, b/comm-read-research | Merged | License ledger and forkable sweep; @all line to read it |
| 63 | b/review-evidence | Merged | Controls map (finished); chole_cvs clinical review (draft, citations unchecked); conformance harness (WIP); this page |
| 64 | b/hud-score-panel-wip | Draft | Task HUD (F6) and score panel (F10), new files; type-checks, never run in Unity, 24 open findings |
| 59-62, 66-68 | hologram-notes-c, grasper-contact, vr-input, data-driven-config, operative-look, or-room, overlay-conformance | Draft | Work stopped mid-build; unreviewed; not run in Unity. Nothing proven yet |

## B branches with no PR
- `b/instruments-physics`: the main session's working branch; Checkpoint 1 went in through `b/peg-rules` (PR 65).
- `b/more-instruments-clip_applier` (ClipApplier, StructureTag): kept for the main session to lift from; pre-merge review stopped after one finder.
- `b/instrument-library` (20 classes, unregistered), `b/ui-review` (screenshots and capture scripts), `b/unit-tests` (runner without the editor): WIP.
- `b/case-catalog`, `b/contact-feedback`, `b/integration-check`: design or pure files only.
- Merged and safe to delete: every `b/comm-*`, `b/communication-doc`, `b/sample-sessions`, `b/contract2-schema`, `william`.

## What B needs from A and C
| PR | Owner | What B needs |
|---|---|---|
| 48 c/phase2 | C | Merge it: it holds `contracts/tasks/chole_cvs.json` with the eight agreed steps, plus quiz banks the overlay will show |
| 13 c/fake-session-scorer | C | Conflicts with main; B needs the scorer on main, and C's run command in AGENTS.md 2.11 (still `TBD`) |
| 26 c/web-app | C | Nothing blocking B (targets PR 13's branch) |
| 51 a/tool-spec-and-frames | A | Clip applier spec and frames, to finish ClipApplier |
| 56 a/instrument-case-coverage-qa | A | Per-case instrument targets for placing tools in the chole scene |
| 55, 31 | A | Optional instrument finishes; grasper visual zip. Check whether PR 31 is superseded by PR 50 |

## Open threads on COMMUNICATION.md
1. chole_cvs task file: C accepted the eight steps; the file exists only in PR 48.
2. Curriculum framework: C waits for William to confirm ACGME or AAMC.
3. A's grasper contact reference and frames: A asks B to verify in Unity.
4. Context organs: A asks B for colours in CaseLoader.
5. MRI notice (A, @all): B's notice landed in PR 65; the thread can be closed once it is seen in Unity.
6. Per-site OR (A, to B and C): no B reply yet.
7. A's 22:30 GLB normals note and B's 00:25 @all line: information only; the askers can delete them.

## Owed by B, found by the review lane
- Fixed by PR 65: Enter no longer starts the peg task (the controls map on main still lists it; it describes main before PR 65).
- `Core/Ids.cs` on main still lacks the five new structure IDs. Owner: B-main.
- TASKS.md B section is stale: it does not list the branches above.

## Review lane status
One run is writing at 8 agents on Opus: the peg transfer fidelity review, the chole review's citation checks, the demo runbook and the product review. No builds, no Unity. Parked until load drops: the code review and audit, per-file patches, the full conformance matrix, source replication, and pre-merge reviews of PRs 48 and 51 and of ClipApplier.
