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

## A: environments and scan to 3D
- [x] [A-Chang] Verified case_001 CT reference, liver and gallbladder surfaces, manifest and desktop explorer on a/chang-anatomy.
- [x] [A-devin] case_002 (s0325) bundle, CT reference and viewer case selector on a/devin-second-case, unmerged.
- [x] [A-devin] Vertex normals in all four GLBs for Unity import on a/devin-unity-assets, unmerged.
- [ ] [A-human] Next: hand-model cystic duct and artery; upload explorer

## B: physics and interaction
- [ ] [B-William] Doing: Unity project on built-in physics (iMSTK dropped); pin Unity version
- [ ] [B-William] Next: peg transfer with primitives emitting telemetry

## C: education layer and app
- [x] [C-Yohan] Fake peg sessions, peg task file and tested scorer on c/fake-session-scorer (PR #13).
- [ ] [C-Yohan] Next: web app shell (home, catalog, score page) and replay of a recorded attempt.

## Blocked
- none

## Landed on main (delete once everyone has pulled)
- none
