# /website: public product site

A deliberately minimal, static site for Rehearse (working name), written for the people who use the product. It says what the product is and does not run the simulation. Business-model detail (insurers, pricing, revenue) stays in `docs/business` and is left off the page on purpose. The simulator is the Unity project in `/unity`, and the trainee web app (scores, replay, attending) is C's app in `/edu`.

Plain HTML and CSS, no build step and no JavaScript.

## Run

Open `website/index.html` in a browser, or serve the folder:

```bash
python3 -m http.server 8080 --directory website   # then open http://localhost:8080
```

## Files

| File | What |
|---|---|
| `index.html` | Home: headline, three features, one line on why we are building it, disclaimer. |
| `simulation.html` | Headings for the simulation page: the steps a learner goes through inside the Unity app, and what they need. The copy under each heading is placeholder. The simulation itself does not run here. |
| `styles.css` | All styling for both pages. Dark blue with one warm accent, serif headings, and a hand-drawn suture thread as the recurring motif. Colours, fonts, widths and easing are variables at the top of the file. Motion is CSS only and turns off under `prefers-reduced-motion`. |

## Rules the copy follows

- Written for users (trainees and surgeons), not buyers. Keep it short; no figures, pricing or insurer material.
- Training only, de-identified scans, "Not for clinical use" on the page (AGENTS.md 2.6, PLAN.md 1).
- No wording that implies certification, a board assessment or clinical clearance. Records are "simulated".
- No real scores or invented metrics on the site.

## Open items

- The design is a first pass and will change with Chang's taste.
- The name differs between the business docs ("Rehearse") and the `/edu` app ("Dextra"); the site uses "Rehearse" until the team picks one.
