# /website: public product site

A minimal, static marketing site for Rehearse (working name). It explains the product and the business model in `docs/business/business-model.md`; it does not run the simulation. The simulator is the Unity project in `/unity`, and the trainee web app (scores, replay, attending) is C's app in `/edu`.

Plain HTML and CSS, no build step and no JavaScript.

## Run

Open `website/index.html` in a browser, or serve the folder:

```bash
python3 -m http.server 8080 --directory website   # then open http://localhost:8080
```

## Files

| File | What |
|---|---|
| `index.html` | All page content, in section order: hero, two values, how it works, evidence, buyers, revenue layers, principles, pilot, sources. |
| `styles.css` | All styling. Colours, font, widths and spacing are variables at the top of the file, taken from Kate's wireframe in `docs/ui-screens`. |

## Rules the copy follows

- Facts and figures come from `docs/business/business-model.md`, with its source numbers. Change the business doc first, then the site.
- Training only, de-identified scans, "Not for clinical use" on the page (AGENTS.md 2.6, PLAN.md 1).
- No wording that implies certification, a board assessment or clinical clearance. Records are "simulated".
- No real scores or invented metrics on the site.

## Open items

- The design is a first pass and will change with Chang's taste.
- Contact details for the pilot section are a placeholder.
- The name differs between the business docs ("Rehearse") and the `/edu` app ("Dextra"); the site uses "Rehearse" until the team picks one.
