# Student app and instructor view: friendly layout

For William (B) to implement. These are his two exported prototypes (`original/`) with one layer added on top of the Dextra design package. No component, class or token is renamed, so the layer can be dropped into the package as is.

| File | What it is |
|---|---|
| `student.html`, `instructor.html` | The reworked prototypes. Open in a browser (they load React from a CDN). |
| `friendly.css` | The whole change: token overrides and layout rules, appended after the package styles. |
| `apply_friendly.py` | Rebuilds the two files from `original/`: `python3 apply_friendly.py original/student.html student.html` |
| `original/` | William's exports, unchanged. |

## What changed

Aimed at a medical student or resident, with cues from Khan Academy: one obvious next action, visible progress, larger type and targets.

- **Blue.** `--brand` and `--primary` go from teal/black to blue (`#1B5FD9` light, `#8AB4FF` dark); `--surface-000` gets a light blue tint. Caution, critical and anatomy colours are untouched.
- **Student Home order.** "Next for you" with its Launch button is now first, as a tinted banner with a thick progress bar. To do and calendar follow, then the trend chart. This is the only JS change (three lines in `Home`).
- **Type and targets.** Body 13px to 15px, page titles 22px to 30px, buttons 28px to 38px tall, sidebar links about 40px tall.
- **Sidebar.** Current page shown in blue with a left marker; group titles as small caps.
- **Page column.** Header and body share one centred column (max 1080px); cards have more padding and rounder corners.
- **Instructor.** Larger readiness counts and roomier table rows. Nothing reordered.

Not changed: wording of scores, "simulated" labels, sources, practice/assessed separation, the mascot.

Checked by screenshot at 1440px (student Home, Courses, Skill acquisition; instructor Readiness, Courses) and for sideways overflow at 390px. Other screens and dark theme were not looked at.
