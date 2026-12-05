# UI reference: what comparable products show publicly, and what we adopt

Author: B-William.4. Researched 2026-12-04 from public web pages only (vendor sites, press, reviews, papers). No product was run; no demo video was watched frame by frame. Anything about exact on-screen layout is therefore **unverified** unless a source says it in text.

## Review spot-check (2026-12-04, second pass by a different agent)

Re-fetched, claims found in the page text: the PlanXR page (transparency, corridors / measurements / trajectories, virtual drilling, surgeon's perspective, segmentation; no fly-through, as noted below) and the Osso VR press page (steps, accuracy, efficiency). Checked through PubMed abstracts only: PMC8453400 (AR overlay injected into the microscope, adjustable overlay opacity, critical structures, heads-up display) and PMC6148812 (a review of Touch Surgery with two modules; the learn / test detail, score report and progress tracking are in the full text, which was not re-read). Not found on the cited pages: an Osso VR score after each module (marked below). All other rows were **not re-checked**.

## Hard rule

Inspiration is limited to **features and general, common layout conventions** (subtitles at the bottom, cards in the margins, a step list, a post-task score panel). We do **not** copy any vendor's logo, product name, wording, images, icons, exact colour scheme or screen composition. Our palette, text and layout in `Assets/Scripts/Overlay/` were chosen independently. Vendor names appear in this file only as citations and must not appear in the product UI.

## Surgical Theater (patient-specific planning and intra-op AR; not a trainer)

Current product names on the site are PlanXR, SyncAR Cranial / Spine, XR Studio, ConveyXR, BrainSTORM. "Precision VR", "SNAP" and "SRP" are older names that appear in press and hospital pages.

| Publicly described feature | Source | Adopt? |
|---|---|---|
| Patient-specific 3D model built from CT/MRI, viewed in a headset, 360 degree view | https://surgicaltheater.com/ ; https://www.gwhospital.com/node/848 | Yes, this is A's pipeline; nothing for the overlay |
| Adjustable transparency of any structure to see what lies inside or behind | https://surgicaltheater.com/planxr/ | Later: per-structure visibility/opacity toggle (scene feature, not Contract 4). Our `highlight` covers "draw attention to a structure" for now |
| Segmented structures (vessels, nerves, tumour, bone and so on), "multi-colored" renderings (testimonial wording) | https://surgicaltheater.com/planxr/ ; https://surgicaltheater.com/ | Yes in principle: colour by `tissue` from the manifest, our own palette. Their actual colours unverified and not used |
| Measurements, trajectories and surgical corridor planning | https://surgicaltheater.com/planxr/ | No for the demo (planning feature, out of scope) |
| Virtually drill or remove bone and soft tissue to compare approaches | https://surgicaltheater.com/planxr/ | No (B's physics is rigid/jointed tonight) |
| View from the surgeon's perspective | https://surgicaltheater.com/planxr/ | Yes: our camera is the laparoscope view |
| Fly-through of the anatomy | https://blogs.timesofisrael.com/innovation-alley-surgical-theater/ (press; not stated on the current PlanXR page) | Maybe for the upload explorer (A). Not in the task HUD |
| Intra-op heads-up display in the microscope; AR overlay on the live site; tool tracking shown against the model; awareness of critical structures | https://surgicaltheater.com/syncar-cranial/ ; https://pmc.ncbi.nlm.nih.gov/articles/PMC8453400 (doi:10.1093/ons/opab188) | Convention adopted: overlays are see-through and subordinate to the operative view; critical structures can be outlined. We are training only, never intra-op |
| Multi-user case review and teaching; patient-facing walkthrough | https://surgicaltheater.com/surgical-planning/ ; https://surgicaltheater.com/patient-engagement/ | No |

Unverified: labels pinned to anatomy, any structure list or toggle panel, HUD arrangement, and colour coding rules. The pages fetched do not describe them in text.

## Contrast: procedural trainers

| Product | Publicly described feature | Source | Adopt? |
|---|---|---|---|
| Osso VR | Measures knowledge of steps, accuracy and efficiency (stated on the first source). A score after each module: **unverified**, not found on either page in review | https://www.ossovr.com/post/press-osso-vr-adds-localization-and-first-of-its-kind-assessment-experiences ; https://hitconsultant.net/2021/08/31/osso-vr-launches-vr-based-surgical-proficiency-assessment-tool/ | Yes: C's score output already is this, computed from telemetry |
| Osso VR | Guided practice mode vs independent test mode (described on the nursing page; surgical equivalent unverified); hints needed is a reported outcome measure | https://www.ossovr.com/health-systems ; https://essentialhospitals.org/wp-content/uploads/2025/10/OSSOVR-25_Clinical-Compendium.pdf | Yes: matches Contract 4 `practice` / `assessed` and the `assists` count |
| PrecisionOS | Movement efficiency, consistency, comparison with expert benchmark, positional accuracy in mm; results shown immediately after the procedure in VR; educator dashboard for progression | https://www.precisionostech.com/objective-performance-data-in-orthopedic-surgical-training/ | Yes for the idea of an immediate post-task panel with sourced targets (C's content; could be drawn as overlay cards). Dashboard is C's web app |
| FundamentalVR | Progress tracked per surgical step and sent to an instructor dashboard; haptic devices; multi-user classroom | https://www.xrtoday.com/virtual-reality/fundamentalvr-review-immersive-surgical-training-meets-haptic-glove-technology/ ; https://www.mobihealthnews.com/news/emea/fundamentalvr-expands-its-medical-training-platform-group-learning-feature | Per-step tracking: yes (`step_complete:<step>`). Haptics and multi-user: no |
| Touch Surgery | Step-by-step procedure with a learn mode and a test mode that asks questions about the step; score report at the end; progress over time | https://pmc.ncbi.nlm.nih.gov/articles/PMC6148812 (doi:10.1007/s10278-018-0102-y) ; https://www.medtronic.com/en-us/healthcare-professionals/specialties/touch-surgery/simulations.html | Yes: in-task multiple-choice questions. Ours are an overlay on the running task, not a separate screen (AGENTS.md 4.15) |

Unverified for all four: the exact position of step lists, timers and score panels on screen. Sources describe what is measured, not where it is drawn.

## What the overlay renderer implements (our own layout)

- Captions bottom-centre, large, outlined text: the common subtitle convention; needed for a loud room.
- Quiz, hint and label cards live in a margin band. The central 40% by 40% of the view is a keep-out zone (`keepOutFraction`), and so is a square around each instrument tip (`tipClearance`). A card that would land in either is pushed out by the shortest move that stays on screen. An anchored card is joined to its structure by a thin leader line that stops short of the structure, and a small marker that hides while a tip is on it.
- Unanchored cards stack in the top-right corner.
- Kind is shown by a coloured accent stripe on the card (our own colours), not by icons.
- Highlighted structures get an outline and pulse towards one highlight colour (our own); both are removed when the card goes.
- Push-to-talk: small mic button bottom-right, "listening" pill top-centre while held.
- Cards and buttons take the mouse (a click on them is not a click in the scene). Captions and all other overlay elements do not.
- "Not for clinical use" is always visible bottom-left.
- No step list, timer or score panel is hard-coded in B's renderer. C can show them with `label` / `hint` cards; a dedicated `kind` would be a Contract 4 change and is C's call.
