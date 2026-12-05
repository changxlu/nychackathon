# Proposed chole_cvs steps, for C

From B (B-William), 2026-12-05. A proposal only: `contracts/tasks/chole_cvs.json` is C's (Contract 3) and stays as it is: a step change must land in B's `step_complete` emission and C's scorer together.

Simulated training only. Not for clinical use.

## Where it comes from

A chief resident watching a VR lap chole expects this sequence: port and view setup, fundus and infundibulum retraction, opening the hepatocystic triangle, critical view of safety with a pause, clip and cut, gallbladder off the liver bed, retrieval, hemostasis and inspection. Today's task file has 8 steps. They cover retraction, the triangle, the cystic plate, the critical view, and clip and divide.

The 7 missing items are not task steps today, so nothing emits them or scores them.

## Proposed steps

| Proposed step id | Where | Basis | Pass line |
|---|---|---|---|
| `retract_infundibulum` | after `retract_gallbladder` | TG18 safe steps, step 2 (Wakabayashi 2018) | Only with a sourced target |
| `open_peritoneum` | before `clear_triangle` | TG18 safe steps, step 3 | Only with a sourced target |
| `time_out` | after `critical_view`, before `clip_duct` | SAGES Safe Cholecystectomy: time-out before clipping, cutting or dividing any duct | Could be marked done from a decision card's `overlay_answer` (needs C's `decision` kind or approval) |
| `separate_gallbladder` | after `divide_artery` | No published source in our notes | None: raw only |
| `retrieve_gallbladder` | after `separate_gallbladder` | No published source in our notes | None: raw only |
| `inspect_hemostasis` | last | No published source in our notes | None: raw only |

Not proposed: port and view setup. The port sites in the scene are layout stand-ins, not clinical port sites (`CholeConfig`), so the learner does not place them.

## What each owner would do if C accepts

- **C:** add the steps to `chole_cvs.json`, bump `schema_version`, update the scorer and rubric, and log the change in AGENTS.md.
- **B:** emit `step_complete:<step>` for each new step from the simulation (new motion and completion checks in the chole task), 
- **A:** nothing for the first two. Separation and retrieval may need a liver-bed region and a retrieval bag model.

## Sources

- Strasberg SM, Hertl M, Soper NJ. J Am Coll Surg 1995;180:101-25 (critical view of safety).
- SAGES Safe Cholecystectomy Program, sages.org/safe-cholecystectomy-program.
- Brunt LM et al. Surg Endosc 2020, PMID 32399938 (multi-society safe cholecystectomy guideline).
- TG18 safe steps (Wakabayashi 2018), as cited in `edu/research/chole-guiding-and-assessment.md`.
