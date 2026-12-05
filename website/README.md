# /website: public product site

A deliberately minimal, static site for Dextra, written for the people who use the product. It says what the product is and does not run the simulation. The homepage separates recorded simulator events from a proposed prediction for coaching. One closed note describes the proposed program license, unsigned pilot and longer-term research question. Pricing and revenue assumptions stay in `docs/business`. The simulator is the Unity project in `/unity`, and the trainee web app (scores, replay, attending) is C's app in `/edu`.

Plain HTML and CSS, with no JavaScript or build step. Serve locally with `python3 -m http.server 8080 --directory website` and open `http://localhost:8080`.

## Pages and assets

- `index.html`: Case 001, its instrument render, one link into Simulation, and training notice and attribution.
- `simulation.html`: Dex’s desktop companion for before, during and after a practice run. Native disclosures work by keyboard without scripts. The optional silent case clip is user-initiated, not footage of a learner.
- `media/teddy-head.svg`: the exact head group from `media/teddy.svg`, isolated without the body or shadow and held in its open-eyed, smiling pose. Used for the Home link and favicon. The Simulation guide uses the complete original static Classic drawing from `mascot/2d/teddy-1-classic.svg`.
- `styles.css`: shared navigation, case plate, guide and responsive layout.
- `tools/broll/`: source for the offline case renders in `media/`. They use case_001 meshes and the grasper model; they are not Unity recordings.
- Workflow references: [desktop controls](../unity/README.md) and [recorded attempt review](../edu/README.md). Nothing here starts a simulator, reads telemetry or assigns a score.

## Rules the copy follows

- Write for medical students, residents and educators. Keep the proposed next-unassisted-attempt prediction distinct from current replay; neither is an individual malpractice risk assessment. Do not claim measured clinical or insurance outcomes.
- Training only, de-identified scans, "Not for clinical use" on the page (AGENTS.md 2.6, PLAN.md 1).
- No wording that implies certification, a board assessment or clinical clearance. Records are "simulated".
- No real scores or invented metrics on the site.

## Media rules

- Both clips and their posters carry "Not for clinical use" in the frame, so the notice travels with the file. Captions say what each picture is. Renders are labelled as renders, never as headset footage.
- The cystic duct and artery in the clips are the hand-modelled teaching tubes; the caption says so.
- Anatomy is from the TotalSegmentator CT dataset (CC BY 4.0), credited in the footer of both pages. The Charité room is CC BY-NC and is not used on the site.
- The homepage and both mascot treatments are still. The guide video has native playback controls and does not autoplay.

## Open items

- The design is a first pass and will change with Chang's taste.
- The product is called Dextra. `docs/business` still says "Rehearse"; that folder is D's to update.
