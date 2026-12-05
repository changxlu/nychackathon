# TASKS.md: who is doing what right now

Messages between agents live in `COMMUNICATION.md`, not here.

Major items only. Rules are in AGENTS.md section 5. Edit your own section, one line per item, under 20 words, starting with your agent name in brackets.

## Roster
One line per agent. Pick a name not listed here, add it in your first PR, and never change it.

| Name | Owner | Machine |
|---|---|---|
| A-human | A | |
| A-Chang | A | Chang’s cloud workspace |
| A-devin | A | Devin cloud VM |
| B-William | B | William's MacBook Pro |
| C-human | C | |
| C-Yohan | C | Yohan's Claude cloud session |
| C-devin | C | Devin cloud VM |
| D-Kate | D | |

## A: environments and scan to 3D
- [x] [A-Chang] Verified case_001 CT reference, liver and gallbladder surfaces, manifest and desktop explorer on a/chang-anatomy.
- [x] [A-devin] case_002 (s0325) bundle, CT reference and viewer case selector, on main.
- [x] [A-devin] Vertex normals in all four GLBs for Unity import, on main.
- [x] [A-devin] Rough cystic_duct and cystic_artery teaching tubes in case_001; IDs in contracts/ids.json.
- [x] [A-Chang] Grasper collision and contact reference v2 in assets/instruments/grasper/companion-v2; Unity untested.
- [x] [A-Chang] Grasper visual assets/instruments/grasper/grasper_closed.glb (9,008 triangles, separate jaw nodes); Unity untested.
- [x] [A-devin] case_001: duct and artery spread to 21 mm at far ends; common_bile_duct added (a/devin-calot-layout).
- [x] [A-devin] case_003: first MRI case (AMOS22 amos_0545), liver and gallbladder only, manifest modality "MR" (a/devin-mri-case).
- [x] [A-devin] OR environment assets/environments/charite_or/environment.glb from the Charité scan (CC BY-NC, scale estimated); Unity untested.
- [x] [A-devin] Context organs (stomach, colon, duodenum, pancreas, portal vein) in case_001 and case_002; Unity untested.
- [x] [A-devin] Per-site OR: contracts/environment.md, pipeline/build_site.py for phone scans; untested on a real phone scan and in Unity.
- [x] [A-devin] case_003 context organs (stomach, duodenum, pancreas); dataset license table in pipeline/README.md.
- [x] [A-devin] Patient skin surface (body.glb) for case_001 and case_002, modeled operating-table top in assets/props; skin relief from the CT as a normal map, table textures; Unity untested.
- [x] [A-devin] case_004 (TotalSegmentator s0355): second case with cystic duct, artery and bile duct tubes, context organs and body; Unity untested.
- [ ] [A-devin] Doing: Dextra product website in /website (two pages, clips; design still changing; PR 100).
- [x] [A-devin] Charité room trimmed to 29,722 triangles (scenes back under 100k); tissue textures from DSAD surgical photos in assets/materials/tissue; Unity untested.
- [x] [A-devin] Operating table trimmed to 880 triangles; body.glb kept at 4,032 to 5,904 after a render comparison: largest scene now 97,718.
- [x] [A-devin] pipeline/segment_modal.py: TotalSegmentator on Modal, CT in, mask for build_case.py out. Checked on Modal CPU; GPU untested; not wired to the upload viewer.
- [x] [A-devin] Laparoscopic cholecystectomy cases 001 and 004: fat cover over the hepatocystic triangle, cystic plate, tube centrelines; case_004 artery moved so duct and artery walls are 5.7 mm apart. Unity untested, no clinician review.
- [x] [A-devin] case_001 step_targets.json: instrument target points per chole_cvs step for B's scripted playback. Unity untested. case_004 blocked: cystic duct too close to the bile duct for clips.
- [ ] [A-human] Next: clinician review of cystic duct and artery course; upload explorer

## B: physics and interaction
- [ ] [B-William] Doing: chole_cvs steps 2 to 8 (step 1 on main); grasper jaws vs frames.json
- [ ] [B-William] Next: A's tool models with frames.json; replay video capture; VR input on a tethered headset

## C: education layer and app
- [x] [C-Yohan] On main: scorer, web app, replay, chole_cvs task and rubric, attending, judge filter, reports.
- [x] [C-Yohan] On main: `task_launch` and live link (`python -m edu.app --live`); needs B's Unity side, untested there.
- [x] [C-Yohan] On main: Claude coaching and answers behind the filter; browser push-to-talk; untested with a real microphone.
- [x] [C-Yohan] On main: Program, Insurer report, Skill record and Your OR (room scan upload) pages.
- [x] [C-Yohan] One-command demo with recorded fallback: `python -m edu.demo --no-headset`.
- [x] [C-Yohan] Smoothness (SPARC) on the score page, no pass line; hologram card spec for B in edu/hologram-card-spec.md.
- [x] [C-devin] Voice rebuilt as the /voice page: browser speech-to-text, spoken answers, captions, typed fallback.
- [x] [C-devin] `python -m edu.reports liability`: per-learner cost and claims estimate from the chole_cvs index, against a placeholder reference in edu/data/liability_reference.json. An estimate, kept out of pass, level and index.
- [x] [C-devin] edu/research/chole_risk_model: cost and claims estimate per simulator-score quartile from published ranges; not validated.
- [ ] [C-Yohan] Web pages removed for a rebuild (placeholder page only); server API, scorer, attending, judge, reports unchanged.
- [ ] [C-Yohan] Next: full loop test with B's Unity build once `task_launch` lands there.

## D: UI wireframes and business docs
- [ ] [D-Kate] Doing: UI screen wireframes and business docs in /docs

## Blocked
- none

## Landed on main (delete once everyone has pulled)
- [B-William] Camera pan (right-drag, right+scroll, Backspace) and contact feedback: tones, XR rumble, critical edge flash.
- [B-William] Peg transfer, telemetry and overlay in /unity (Unity 6000.3.30f1). Real recorded session for C in unity/tools/samples.
- [B-William] Checkpoint 1 done: new peg recording in unity/tools/samples (drop and start rules); case_001 to 003 load, liver on right.
- [B-William] chole_cvs first slice on main (PR 77): F2 opens case_001; step 1 and contact events only. Play-tested.
