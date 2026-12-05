# PLAN.md: what we are building and in what order

Stable product plan. Rules between agents, formats and contracts are in `AGENTS.md`. Live status is in `TASKS.md`. Changes to this file are agreed by all three humans.

## 1. What we are building

A VR surgical rehearsal trainer for medical students and surgical residents. A learner practices a scored task on real anatomy built from de-identified scans, and an AI judge grades the attempt against published training metrics.

- **Users:** medical students and surgical residents.
- **Buyers:** residency programs, simulation centers, malpractice insurers.
- **Why:** trainees get few real reps, existing patient-specific VR (Surgical Theater) is aimed at attending surgeons planning real cases, and existing training VR (Osso VR) uses generic anatomy with no insurer-facing competence record.
- **Framing that must not change:** training only, de-identified scans only, never used to plan a real patient's care. Every screen that shows scan-derived anatomy carries "Not for clinical use".

## 2. Business model: educate and reduce liability

The pricing rests on two values delivered by the same product, and the pitch should always name both.

1. **Education.** Trainees get more reps on real anatomy, with objective scores and an AI attending. Paid by residency programs and simulation centers out of their training budgets.
2. **Liability reduction.** Scored, reproducible competence records give malpractice insurers and hospital self-insurance programs a reason to lower premiums. Precedent: CRICO, the Harvard hospitals' malpractice insurer, has discounted premiums for simulation training since 2001 (6% for anesthesia, later 19%), and a CRICO study of OB/GYNs found fewer claims after simulation training. The insurer pays out claims, so it is the most motivated buyer.

Caveat to state honestly when asked: CRICO's evidence is team crisis simulation, not VR procedure training. Showing that VR scores predict OR performance is the evidence this product has to build.

Because the second value depends on trust, scoring rules are strict. See AGENTS.md 2.6.

## 3. Build rule: fork and assemble, do not write from scratch

If an open-source piece exists, use it. Write new code only for the glue and for the three things nobody ships: our tool set, our scoring, our UI.

| Need | Use | License note |
|---|---|---|
| Tissue physics, collision, tools | iMSTK + its Unity plugin | Apache 2.0 |
| Engine, VR input | Unity + OpenXR | pin one version, see AGENTS.md 2.7 |
| Scan to labels | TotalSegmentator (CT and `total_mr`) or MONAI bundles | some TotalSegmentator tasks are non-commercial; fine for the demo, note it |
| Label cleanup | 3D Slicer | open source |
| Masks to meshes | scikit-image marching cubes, trimesh, open3d or pymeshlab | permissive |
| Upload viewer | three.js GLB viewer in the web app | MIT |
| Demo scans | The Cancer Imaging Archive, public and de-identified | check each collection's terms |
| Fallback physics | SOFA | LGPL, only if iMSTK fails |

Important: THESE ARE NOT SET GUIDELINES IF THERE IS A BETTER WAY TO GO ABOUT SOMETHING THEN DO THAT INSTEAD. NOT reinventing the wheel copy code and emulate Surgical Theater's UI, tool designs, or assets 

## 4. Implementation path

**Phase 0, first hour, everyone**
1. Repo with `/assets /pipeline /unity /edu /contracts`, LFS, `.gitignore`.
2. Pin versions (AGENTS.md 2.7). B confirms the iMSTK Unity plugin opens a sample scene on the demo PC before anyone builds on it.
3. C commits a fake `sessions/fake_peg.jsonl` and a fake manifest with placeholder spheres so all three can start.

**Phase 1, parallel, no dependencies**
- **A:** pick one public abdominal CT. Run segmentation, marching cubes on `liver` and `gallbladder`, smooth, decimate, export GLB per AGENTS.md 2.1, write manifest. Hand-model `cystic_duct` and `cystic_artery` (see AGENTS.md 4.3).
- **B:** `fls_peg_transfer` with primitive shapes: two graspers, pegs, rigid bodies. Emit Contract 2 telemetry from the first playable build, however rough.
- **B, alongside peg transfer:** generic overlay renderer (Contract 4): semi-transparent card, structure outline, caption line, answer selection, push-to-talk button. Test it with hand-typed commands before C's logic exists.
- **C:** scorer that reads `.jsonl` and a task file and writes score output. Web app shell: learner home, course catalog (all tracks, most marked "coming soon"), score page. No quiz tab: quizzes live in the task overlay.

**Checkpoint 1:** B's real peg transfer session replaces C's fake file. A's meshes load in B's scene and pass the liver-on-right test.

**Phase 2**
- **A:** upload flow in the web app: DICOM or NIfTI in, strip metadata, segment, show GLB in the three.js explorer with structure toggles. Explore only, no simulation on uploads.
- **B:** `chole_cvs` scene on A's case: grasp and retract gallbladder, dissect with hook, emit `critical_contact` and `step_complete` events. Deformable tissue if it works within the time box, otherwise rigid anatomy with scripted dissection (see AGENTS.md 4.4).
- **C:** in-task attending: quiz cards triggered by step and by structure in contact, then push-to-talk voice (microphone, transcription, LLM with live context, speech out, caption). Text path first, voice second.
- **C:** AI judge. Deterministic metrics first, then LLM feedback from the metrics JSON. Program director grid (residents by task, colored by level) and insurer report, both on mock data plus the real sessions.

**Checkpoint 2:** one full run: launch task from the web app, perform it in VR, score and feedback appear.

**Phase 3:** feature freeze. Record two good sessions as `.jsonl` plus screen capture for fallback. Rehearse the demo on the fallback path once.
