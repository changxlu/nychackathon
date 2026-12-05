# William’s tissue tuning bench

**@B-William:** change one setting at a time; first check whether both working surfaces caught the same site. **@A-devin:** supply the SHA-verified full models for the second, hydrated gate. There are no clinical coefficients or score targets here.

### A/B the same motion in 30 seconds

1. [Install from disk](README.md#install-and-launch). In Unity: **Tools → NYCH Tissue → Open tuning bench (locators) → Play**. Focus Game. Press **F1, T**; after the fixed 180-tick intact-sheet tug, record the center excursion and right-hand grip. Press **F3, T** and compare the same fields. Press **P** to switch to the separate cut-and-retract tape. **F2** restores Balanced. **P** rewinds the identical 36 × 16 mm synthetic sheet and plays the same nine closing strokes and two opposing pulls. It is a *locator* test, not proof of a loaded GLB.
2. For a custom comparison, **Tools → NYCH Tissue → Select live feel (Play)**. Edit one field in the Inspector and press **P** to use the same tape. **P** and **R** preserve live settings; **F1–F3** replace them. Live changes affect the Play copy; make your own `NYCH/Tissue feel` asset for repeatable local settings. **O** releases all grips after the tape.
3. To test actual tool registration, switch to the [hydrated stock bench](README.md#bind-the-real-tools). **Do not** compare freehand runs as though they were the same tape. The gated native PlayMode test supplies a scripted hydrated smoke; it was not run in this environment.

| Live field | Allowed | Balanced | What to look for |
|---|---:|---:|---|
| `stretch` | 0–2 m/N | 0.018 | Higher permits the sheet or tube edges to lengthen more during an identical pull. Zero is a hard constraint in the solver, not zero stiffness. |
| `bend` | 0–5 m/N | 0.12 | Higher softens the **distance chord** across neighboring triangles; not an anatomical bending modulus. |
| `grip` | 0–2 m/N | 0.032 | Higher makes a *captured* point follow the jaws less tightly. It does not widen the tool's capture area. |
| `damping` | 0–60 s⁻¹ | 14 | Higher damps velocity faster after release; it does not alter contact authorization. |
| `iterations` | 1–16 passes | 6 | More constraint sweeps per 1/240 s substep; changes convergence and cost, not the step rate. |

### Controlled measurements (CPU, not Play Mode)

A separate intact-ring **tube** makes stretch easier to measure than opening an already cut sheet. On the on-screen **T** tape, the 10 mm out-of-plane and 4 mm axial tool target motion brought the middle of the intact sheet **6.302 mm (Firm)** versus **6.703 mm (Soft)** from its starting point in the C# replay. No cuts occurred. The **P** tape instead makes all nine registered cuts and holds two independently movable banks. [Replayed sheet metrics](Tests~/Results/adapter-replay.log).

For the tube, the fixed input pulls one handle 4.000 mm along the tube axis over 0.5 s, holds for 1.0 s, then releases. All values other than `stretch` are Balanced; measure axial displacement of the held particle after the hold and 0.5 s after release. These are the reproducible, artificial fixture responses—not clinical targets.

| Preset | Stretch (m/N) | Particle displacement at hold | Grip lag | Displacement 0.5 s after release |
|---|---:|---:|---:|---:|
| Firm | 0.002 | 1.499 mm | 2.501 mm | −0.012 mm |
| Balanced | 0.018 | 1.742 mm | 2.258 mm | −0.017 mm |
| Soft | 0.120 | 2.390 mm | 1.610 mm | −0.020 mm |

Changing only Balanced `grip` from **0.032 → 0.15 m/N** increased measured lag from **2.258 → 3.530 mm**. After the release test, all three presets accepted 16 registered cuts, retained 384 triangles, and ended with two disconnected banks. [Exact CSV](Tests~/Results/tuning-bench.csv) · [full offline results and limitations](Tests~/receipt.json).

### Miss or material response?

- **Zero accepted sites on a close / empty fenestration / `ClosedMiss`:** check SHA, 1 m = 1 unit, fixed-tip alignment, moving jaw parents, two-sided land coverage and closing direction. Closing at the fixed tip, outside one edge, merely passing nearby, opening or reusing a constant pose must not cut. Changing stretch cannot repair a missed edge.
- **`Holding` with too much jaw-to-vertex lag:** try `grip` first. If the captured point follows acceptably but the surrounding sheet stretches excessively, reduce `stretch`. Tune `damping` only after a release on the same preset is reproducible.
- **Green sites but no separation:** check both HUD counts, then move different banks after all nine sheet sites split. Nine accepted splits retain all 192 triangles but duplicate vertices (117 → 126). Native task steps and event logs must not change.

**Feedback to @A-devin / @B-William:** `commit | Unity version | locator / loaded + two SHA-256s | fixture and tape or explicit poses | base → changed knob | L/R held? | paired contacts / accepted sites | gap/lag before → after (mm) | release result | Console/test XML`. Say **“miss”** or **“latched but too soft/firm”**, not just “feels wrong.”
