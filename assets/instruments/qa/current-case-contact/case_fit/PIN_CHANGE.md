# Supersession note · old versus corrected geometry

**Use only the current numeric outputs and transforms for playback.** The former commit `30998c5f49e178a15769e6450f820dfae67d45d1` is historical; all current endpoint and chain searches use `69cc63df7d9c3062cb56e4356f3798248b5ec2ac`. [PR #159](https://github.com/changxlu/nychackathon/pull/159) changed both target lists, both sets of cystic-artery, right-hepatic-artery and fat meshes, and the case 001 cystic duct. No previous path was simply re-stamped. The same three SHA-bound canonical visuals, contact threshold and motion tolerances were retained ([001 current targets](https://github.com/changxlu/nychackathon/blob/69cc63df7d9c3062cb56e4356f3798248b5ec2ac/assets/case_001/step_targets.json), [004 current targets](https://github.com/changxlu/nychackathon/blob/69cc63df7d9c3062cb56e4356f3798248b5ec2ac/assets/case_004/step_targets.json), [current receipts](results.json)).

| Question | Former pin (superseded) | Corrected pin (current) |
|---|---|---|
| Full-path placements with critical clearance **and** intended registration | 37/40 (24 hook, 9 clip, 4 scissors) | **38/40 (22 hook, 12 clip, 4 scissors)** ([current matrix](TARGETS.md)). |
| 001 artery clip `[1]`, RHA | `s=.6884`: hit | `s=.5075`: **6.827–6.902 mm**, candidate ([current interval](per_structure.csv)). |
| 001 artery clip `[2]`, RHA | `s=.9045`: hit | `s=.7136`: **2.888–2.985 mm**, candidate ([current interval](per_structure.csv)). |
| 004 artery clip `[2]`, RHA | `s=.799`: hit | `s=.7035`: **2.873–2.951 mm**, candidate ([current interval](per_structure.csv)). |
| Smallest positive *other-wall* interval among qualifying selected paths | 004 duct clip `[2]` → RHA, **0.020–0.043 mm** | 004 duct clip **`[1]`** → RHA, **1.015–1.086 mm**. For old slot `[2]`, the current RHA bracket is **2.946–3.034 mm** ([current matrix](TARGETS.md)). |
| Supplementary RHA failure-only grid | 3 eligible artery-clip blockers; 72,576 hit trials | **0 eligible artery-clip blockers; 0 trials**, explicitly not applicable. Two nonqualifying hook stations are outside this grid’s scope ([current grid dispatch](blocked_grid.json)). |
| Continuous clearance to all five critical meshes | 20/20 links; narrowest **1.356–1.382 mm**, 001 front `0→1`→cystic duct | 20/20 links; narrowest **2.301–2.327 mm**, 001 back `4→5`→RHA. However, final two 001 back rims now miss the fat surface ([current chain evidence](HOOK_LINKS.md)). |

Compare slots by case / step / zero-based index, **not by identical target position**. These are minima for the selected orientation and finite motion program, not guaranteed clinical safety margins or a causal estimate of how much any single geometry change helped. Neither revision establishes surface adherence along every link ([current methods and exclusions](README.md)).

## How the replay locks changed

The six endpoint lock values previously embedded in `hook_links.py` were **replaced, not disabled**. The [current golden file](endpoint_goldens.json) now pins the expected six names, their fresh SHA-256s and the exact main commit; the chain verifier rejects mismatched files or revision. The two hook outputs below are also byte-compared on reproduction. No verifier requires a predetermined number of candidates or blockers. The optional extended grid dispatches only observed RHA collision failures on artery clips, explicitly lists all other primary nonqualifiers, and permits zero eligible or zero total blockers. The independent checker now recomputes hook rim-to-wall distance and validates outside signs for off-wall targets; intended-contact failures are not transformed into critical-wall collisions ([source gates](check.py), [logic tests](test_audit.py), [hook receipt tests](test_hook_links.py)).

| Artifact | Historical SHA-256 (not a valid release golden) | Current SHA-256 |
|---|---|---|
| `results.json` | `6e255c356aeda28a7e55570f810190312bb130589cd87198c6b95f995c15c29c` | `73d09016cef1205719571de83c00ca476293eda1dcf490d09e09d6ee27eead46` |
| `per_structure.csv` | `7f79ac72e92000fc752242335797fa584a405462e73a175f2c5177175e6c41d9` | `9128e991bdda2bc24168bf072db49b523b9b1b1fff3c20e950c651fc40de212b` |
| `orientation_search.csv` | `3edbd3efc21d4d5c975ac9a1c0cb8264c41a43b1591c96b0db4507133803e765` | `b63cade7c3e964cae0523709e1a41f0418ce283fffe21194ad65c9d1d46358a5` |
| `independent_checks.json` | `33e1a84f201cba19990074b697e3b8bc4bb6da13d46b66371d07017b7430e387` | `74ff82f715769693478937e62b91a96a3a851cace42191c93990bd23b0482279` |
| `blocked_grid.json` | `7c3c9c3b324b8da5c19aadb45715d96d47df71464512a59728588efbb4e0c170` | `4c75d99257611dc0ac547c36c17e80fe1aa4c540b9ad941476edfb74c1636ae0` |
| `TARGETS.md` | `71345f2500d99b0f19fea770312f84908f1b60794f3acc87e95942b35ac7db99` | `18150eb41cf7b899301c65f0e11440a492299c217744c523032c7e29a53f0a2b` |
| `hook_links.json` | `26d263ee67a44d4179a305ac51b93d4d86f58bf236be9de309966d6bec5830f2` | `39d6eb7902459618efdefd666b8eac69239e4a0f5bced088da197e28c2a96e2e` |
| `hook_links.csv` | `7a5b166d875a588d5d94db8c6e6123a21587bb9853a084c1fe752db9c4558dcd` | `e6052f69186f0a599ad414287c76c72df78de24e961303dbf90166d8922e162d` |
