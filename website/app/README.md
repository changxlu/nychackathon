# Student app and instructor view: friendly layout

For William (B) to implement. These are his two exported prototypes (`original/`) with one layer added on top of the Dextra design package. No component, class or token is renamed, so the layer can be dropped into the package as is.

| File | What it is |
|---|---|
| `student.html`, `instructor.html` | The reworked prototypes. Open in a browser (they load React from a CDN). |
| `friendly.css` | The whole change: token overrides and layout rules, appended after the package styles. |
| `apply_friendly.py` | Rebuilds the two files from `original/`: `python3 apply_friendly.py original/student.html student.html` |
| `original/` | William's exports, unchanged. |

## What changed

Aimed at a medical student or resident. Dark navy to match the Dextra website, with cues from Khan Academy: its type pairing, a solid blue action colour, green for "met", a colour per course, one obvious next action and thick progress bars.

- **Dark navy by default.** Surfaces use the website's navy (`#0C1728` page, `#08101D` sidebar, `#13223A` cards) and its peach (`#F3B79A`) for small labels. Set `data-theme="light"` on `<html>` for the light version. Adds four tokens: `--surface-card`, `--good`, `--good-soft`, `--warm`.
- **Type.** Lato for text and Source Serif 4 for headings and the wordmark, replacing Inter (the font `@import` at the top of the file is swapped). Body 13px to 16px, page titles 22px to 32px.
- **Colour.** Primary buttons are solid blue (`#1865F2`); links, the current page and progress are light blue; "Met", "Ready now" and "Low" badges are green. Caution, critical and anatomy colours keep their meaning.
- **Student Home order.** "Next for you" with its Launch button is first, as a banner. To do and calendar follow, then the trend chart. This is the only JS change (three lines in `Home`).
- **Courses.** Each course card has its own colour band; "coming soon" cards stay grey.
- **Sidebar and targets.** Current page marked in blue; buttons 28px to 40px tall, sidebar links about 40px.
- **Phone.** The package hides the sidebar below 760px, which removes the only navigation. The layer shows it as a scrolling bar across the top instead.
- **Instructor.** Larger readiness counts and roomier table rows. Nothing reordered.

Not changed: wording of scores, "simulated" labels, sources, practice/assessed separation, the mascot, and the sample data and logic in William's files.

Checked by screenshot at 1440px and 390px on student Home, Courses, a course, Skill acquisition, a task and Library, and instructor Readiness, Courses and Operating rooms. No sideways page overflow and no script errors. The light version, dialogs, Setup, Controls and Settings were not looked at.
