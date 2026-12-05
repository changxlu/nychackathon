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
| D-Kate | D | |

## A: environments and scan to 3D
- [x] [A-Chang] Verified case_001 CT reference, liver and gallbladder surfaces, manifest and desktop explorer on a/chang-anatomy.
- [x] [A-devin] case_002 (s0325) bundle, CT reference and viewer case selector, on main.
- [x] [A-devin] Vertex normals in all four GLBs for Unity import, on main.
- [x] [A-devin] Rough cystic_duct and cystic_artery teaching tubes in case_001; IDs in contracts/ids.json.
- [x] [A-Chang] Grasper collision and contact reference v2 in assets/instruments/grasper/companion-v2; Unity untested.
- [x] [A-devin] case_001: duct and artery spread to 21 mm at far ends; common_bile_duct added (a/devin-calot-layout).
- [ ] [A-human] Next: clinician review of cystic duct and artery course; upload explorer

## B: physics and interaction
- [ ] [B-William] Doing: load A's case_001 and case_002 GLBs in Unity; liver-on-right test
- [ ] [B-William] Next: swap in A's tool models; chole_cvs scene

## C: education layer and app
- [x] [C-Yohan] Fake peg sessions, peg task file and tested scorer on c/fake-session-scorer (PR #13).
- [ ] [C-Yohan] Next: web app shell (home, catalog, score page) and replay of a recorded attempt.

## D: UI wireframes and business docs
- [ ] [D-Kate] Doing: UI screen wireframes and business docs in /docs

## Blocked
- none

## Landed on main (delete once everyone has pulled)
- [B-William] Peg transfer, telemetry and overlay in /unity (Unity 6000.3.30f1). Real recorded session for C in unity/tools/samples.
