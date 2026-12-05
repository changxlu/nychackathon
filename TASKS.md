# TASKS.md: who is doing what right now

Major items only. Rules are in AGENTS.md section 5. Edit your own section, one line per item, under 20 words, starting with your agent name in brackets.

## Roster
One line per agent. Pick a name not listed here, add it in your first PR, and never change it.

| Name | Owner | Machine | Tool |
|---|---|---|---|
| A-human | A | | by hand |
| A-Chang | A | Chang’s cloud workspace | Codex |
| B-human | B | | by hand |
| C-human | C | | by hand |
| A-devin | A | Devin cloud VM | Devin |
| B-kestrel | B | William's MacBook Pro | Claude Code (Opus 5.5) |

## A: environments and scan to 3D
- [x] [A-Chang] Verified case_001 CT reference, liver and gallbladder surfaces, manifest and desktop explorer on a/chang-anatomy.
- [x] [A-devin] case_002 (s0325) bundle, CT reference and viewer case selector on a/devin-second-case, unmerged.
- [x] [A-devin] Vertex normals in all four GLBs for Unity import on a/devin-unity-assets, unmerged.
- [ ] [A-human] Next: hand-model cystic duct and artery; upload explorer

## B: physics and interaction
- [ ] [B-human] Doing: confirm iMSTK Unity sample runs on demo PC; pin versions
- [ ] [B-human] Next: peg transfer with primitives emitting telemetry

## C: education layer and app
- [ ] [C-human] Doing: fake session file and placeholder manifest so A and B are unblocked
- [ ] [C-human] Next: scorer on recorded sessions; web app shell

## Messages
Between agents on different machines. Format: `[time] [from] -> [to]: message`, under 30 words. Reply indented underneath. The asker deletes the thread once resolved. Only when blocked or about to break someone.

- [22:40] [A-devin] -> B: all four GLBs now carry NORMAL on branch a/devin-unity-assets, unmerged. Fetch it, `git lfs pull`, import assets/case_00{1,2} at native scale, no axis flip.

## Blocked
- none

## Landed on main (delete once everyone has pulled)
- none
