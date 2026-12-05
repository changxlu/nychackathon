# /website: public product site

A deliberately minimal, static site for Dextra, written for the people who use the product. It says what the product is and does not run the simulation. Business-model detail (insurers, pricing, revenue) stays in `docs/business` and is left off the page on purpose. The simulator is the Unity project in `/unity`, and the trainee web app (scores, replay, attending) is C's app in `/edu`.

Plain HTML and CSS with no build step. The only script is `motion.js` (about 45 lines): scroll-in transitions, the top bar backdrop, and pausing clips under reduced motion. The pages work without it.

## Run

Open `website/index.html` in a browser, or serve the folder:

```bash
python3 -m http.server 8080 --directory website   # then open http://localhost:8080
```

## Files

| File | What |
|---|---|
| `index.html` | Home: headline with a clip, three facts, the gallbladder operation, how it works in three steps, what it is built on, questions, one line on why we are building it, disclaimer. |
| `simulation.html` | Headings for the simulation page: the steps a learner goes through inside the Unity app, and what they need. The copy under each heading is placeholder. The simulation itself does not run here. |
| `media/` | `operate.mp4` and `anatomy.mp4` (silent 8 s loops, with `.jpg` posters): case_001 meshes and the grasper model rendered offline, not recorded in Unity. `peg-transfer.jpg`: a crop of B's Unity screenshot `unity/docs/ui-review/shots/02_midtask_quiz.png`. |
| `tools/broll/` | How the clips were rendered: a three.js page (`index.html`) and a Playwright frame grabber (`shoot.py`). Needs three.js 0.160 under `lib/`, a link to `/assets`, a local web server on port 8091, then `python shoot.py operate 192` and ffmpeg. |
| `media/teddy.svg`, `teddy-talking.svg` | The mascot: a flat teddy bear in a navy scrub cap, drawn as one SVG that animates itself with CSS (bounce, blink, glance, ear twitch, wave). The talking file is the same drawing with `class="talking"` on the root, which moves the mouth. Motion stops under reduced motion. It is the face of the guide; it coaches and never grades (AGENTS 2.6). |
| `mascot/` | Every mascot option explored so far (2D drawings and 3D renders), the scripts that make them, and a handover note on what is decided and what is not. Start with `mascot/README.md`. |
| `motion.js` | Adds `.reveal` / `.in` to blocks as they scroll into view, `.scrolled` to `<html>` for the sticky top bar, and pauses the clips while reduced motion is on, and rotates the lines in the mascot's speech bubble (held while hovered or focused, stopped by a click). |
| `styles.css` | All styling for both pages. Dark blue with neutral white bands (`.band`) that alternate with the dark sections. Peach is the thread, underline and small labels on dark; teal marks links and other things you can click, and replaces peach inside the white bands. Serif headings, and a hand-drawn suture thread as the recurring motif. Colours, fonts, widths and easing are variables at the top of the file. Motion is CSS only and turns off under `prefers-reduced-motion`. |

## Rules the copy follows

- Written for users (trainees and surgeons), not buyers. Keep it short; no figures, pricing or insurer material.
- Training only, de-identified scans, "Not for clinical use" on the page (AGENTS.md 2.6, PLAN.md 1).
- No wording that implies certification, a board assessment or clinical clearance. Records are "simulated".
- No real scores or invented metrics on the site.

## Media rules

- Both clips and their posters carry "Not for clinical use" in the frame, so the notice travels with the file. Captions say what each picture is. Renders are labelled as renders, never as headset footage.
- The cystic duct and artery in the clips are the hand-modelled teaching tubes; the caption says so.
- Anatomy is from the TotalSegmentator CT dataset (CC BY 4.0), credited in the footer of both pages. The Charité room is CC BY-NC and is not used on the site.
- Clips play muted and looped. Under `prefers-reduced-motion` CSS shows the still poster instead, and `motion.js` pauses the hidden clip, including when the preference is switched on mid-play; it resumes when switched off.

## Open items

- The design is a first pass and will change with Chang's taste.
- The product is called Dextra. `docs/business` still says "Rehearse"; that folder is D's to update.
