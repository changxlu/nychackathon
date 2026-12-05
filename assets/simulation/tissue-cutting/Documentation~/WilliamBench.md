# William's tissue feel bench

**Start here: F1 → T, then F3 → T.** Both pulls use the same intact sheet, starting pose, 10 mm depth / 4 mm lateral motion, and fixed 120 Hz input. The HUD keeps the last two centre-excursion readings; you are comparing synthetic compliance, not measured tissue properties.

## Open the no-binary demo

1. Use a blank **3D (Built-In Render Pipeline)** project in [the repo's Unity 6000.3.30f1](https://github.com/changxlu/nychackathon/blob/8908c1848858d41fa436b76d3595bb3a0c66a932/unity/ProjectSettings/ProjectVersion.txt), or the repo project launched with `-noBootstrap` as in **Mounts.md**. In **Window → Package Management → Package Manager**, choose **+ → Install package from disk** and select **`assets/simulation/tissue-cutting/package.json`** from the assembled checkout. A local installation may be tested entirely offline once Unity's project dependencies are available.
2. Choose **Tools → NYCH Tissue → Open tuning bench (locators)** while not playing. The menu asks before replacing a modified scene and creates an unsaved scene; do not save it under `/unity`. Press **Play**, then click the **Game** tab (≥800×500 recommended). The camera, work light and metre-scale tissue are created for this bench. Press **P** to run the deterministic smoke exercise. No GLB, case or headset is needed. The colored jaw contours are explicitly **synthetic working locators**, not loaded instruments.
3. Watch the **gold seam sites turn green**. The amber scissors have two independent finite lands. Blue is left and violet is right; a held jaw turns green. The HUD counts paired geometry separately from accepted splits. With the Balanced preset the tape should finish with **9/9 split, two holds, and a visible gap**. Press **2**, then an arrow or RMB-drag to pull the free bank; **O** releases both. Press **R** for exactly the same initial sheet and open tool poses, not another random sample.

| Game focus | Action |
|---|---|
| `1`, `2`, `3` | Left grasper, right grasper, scissors. The other grasper can stay closed and continue holding. |
| Arrows or right-mouse drag | Translate the active working area in the plane of the sheet; Shift speeds keyboard motion. |
| `W/S` or mouse wheel | Move toward/away from the viewing side in depth. |
| Space or left click | Toggle the selected jaws. Open → move → close on actual material; moving a pre-closed tool nearby does nothing. |
| `[` / `]` | Aim at the previous/next of nine seam sites (for graspers: 3 mm onto their bank). Keep scissors open when repositioning. |
| `O`; `R` | Open all tools; reset identical geometry and poses while preserving the chosen profile. |
| `F1`, `F2`, `F3` | Firm, Balanced/default, Soft. Each resets the identical fixture; F2 restores all stock tuning values. |
| `T`; `P` | Replay the standardized **intact tug**, or **cut + independently retract**. Locator demo only. Both replay from reset. |

## Change a value that actually affects motion

**Tools → NYCH Tissue → Select live feel (Play)** selects the named `TissueFeel` ScriptableObject in the Inspector. Its controls apply to the running solver, not just labels. To save a personal profile, make **Assets → Create → NYCH → Tissue feel** in your disposable local project and drag it into the bench's **Initial Feel** field *before* Play. The package's `Runtime/Resources/WilliamBalanced.asset` is the shipped baseline; Play clones the selected asset, so tuning never changes it on disk. Each profile comparison resets the **geometry**, not the scene.

| Knob | Suggested sweep | What to watch |
|---|---|---|
| Stretch compliance (m/N) | `.002` Firm → `.018` Balanced → `.12` Soft; allowed `0–2` | Elastic response of distance constraints. With `T`, read centre travel on the intact sheet; a detached free bank does not test stretch well. |
| Grip compliance (m/N) | `.032` default; increase modestly, allowed `0–2` | Relative lag between a held point and its grasper under retraction. Does not alter capture footprint. |
| Bend compliance (m/N) | `.12` default; `0–5` | Folding around an out-of-plane pull; these are bending-chord constraints, not an elastic modulus. |
| Damping (s⁻¹) | `14` default; `0–60` | How quickly post-release oscillation settles. |
| Solver iterations (passes / 1/240 s) | `6` default; `1–16` | Convergence vs CPU; hold this fixed when comparing materials. |

No freely adjustable “cut radius” enlarges the working geometry. The 0.70 mm numerical witness allowance is downstream of finite, bilateral, crossed-edge tests, not a tip sphere. The sheet has a prescribed seam and artificial support; it is not arbitrary remeshing, a calibrated material, patient-specific physics, haptics or a scored exercise. For actual hydrated tools or an existing tool-only rack, use `Documentation~/Mounts.md`.

## Repeatable tests

* **Portable** (`.NET 8`, assembled package root): `dotnet run --project "Tests~/Adapter/InteractionSmoke.csproj"`. This exercises the exact kernel and core including catches, misses, closure, opening, release and one-tape comparisons. For an independent full-GLB pose reconstruction: `python3 -m pip install numpy scipy`; `python3 "Tests~/Adapter/export_glb_tape.py" /absolute/hydrated/assets/instruments /tmp/poses.csv`; then `dotnet run --project "Tests~/Adapter/InteractionSmoke.csproj" -- /tmp/poses.csv`. No raw GLB is redistributable through this component; supply the two authorized files and descriptors. The script checks their SHA-256 before reading. A numeric transform replay is not a glTFast or Unity run.
* **Unity**: ensure the Unity Test Framework is available in your **local test project** and add `"testables": ["com.nych.tissue-cutting"]` at the top level of its `Packages/manifest.json` (do not commit a host change). In **Window → General → Test Runner**, run the `Nych.Tissue.EditorTests` and `Nych.Tissue.PlayTests` assemblies on their respective tabs. Ordinary Play tests run the rendered locator tape and reject named-but-unloaded hosts. The optional hydrated test skips unless explicitly requested. To require the hydrated pass, launch the repo Editor with **`-noBootstrap -instrumentsDir /absolute/hydrated/assets/instruments -tissueHydratedTest`**, then run Play tests. Once requested, missing real models are a failure, not a skipped test. Batch equivalent: `"$UNITY" -batchmode -nographics -projectPath /absolute/test-copy/unity -noBootstrap -instrumentsDir /absolute/hydrated/assets/instruments -tissueHydratedTest -runTests -testPlatform PlayMode -assemblyNames Nych.Tissue.PlayTests -testResults /tmp/tissue-play.xml -logFile /tmp/tissue-play.log`.
* **Local measurement, not Play Mode**: the final production CPU tape produced a 5.59 mm Balanced centre-bank gap at the end of `P`; the intact `T` tape produced 6.30 mm Firm versus 6.70 mm Soft centre excursion. These are comparison readings for exactly this sheet/tape, not performance or anatomy claims. Visually inspect the real Editor and both mounted tools before approving B's integration.
