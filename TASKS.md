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

## A: environments and scan to 3D
- [x] [A-Chang] Verified case_001 CT reference, liver and gallbladder surfaces, manifest and desktop explorer on a/chang-anatomy.
- [x] [A-devin] case_002 (s0325) bundle, CT reference and viewer case selector, on main.
- [x] [A-devin] Vertex normals in all four GLBs for Unity import, on main.
- [x] [A-devin] Rough cystic_duct and cystic_artery teaching tubes in case_001; IDs in contracts/ids.json.
- [ ] [A-human] Next: clinician review of cystic duct and artery course; upload explorer

## B: physics and interaction
- [ ] [B-William] Doing: chole_cvs scene on case_001: tools at the anatomy, contact and critical_contact events
- [ ] [B-William] Next: swap in A's tool models; VR input on a tethered headset

## C: education layer and app
- [ ] [C-human] Doing: fake session file and placeholder manifest so A and B are unblocked
- [ ] [C-human] Next: scorer on recorded sessions; web app shell

## Blocked
- none

## Landed on main (delete once everyone has pulled)
- [B-William] Peg transfer, telemetry and overlay in /unity (Unity 6000.3.30f1). Real recorded session for C in unity/tools/samples.
- [B-William] case_001 and case_002 load in Unity (press V); liver-on-right test passes. Unity +X is patient's left.
