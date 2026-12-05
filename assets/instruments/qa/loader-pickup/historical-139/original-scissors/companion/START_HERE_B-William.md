# Scissors pickup · B-William / A-devin

**Use one visual and one controller per instance.** `scissors.glb` is the full rigid visual; `scissors_lod.glb` is its interchangeable 2,490-triangle version. `proxy_reference.glb` is separate reference geometry: do not put it on a visible rendering layer or attach a collider to every mesh. These files implement no cutting, contact events, physics coefficients or haptics. **Untested in Unity.**

## 1 · Install and identify

Extract the one-member full and LOD ZIPs to `assets/instruments/scissors/`. Keep `frames.json` and `physics_profile.json` beside them. In the extracted companion root place `proxy_reference.glb` alongside `proxy_spec.json`, `scissors_contact_reference.json`, `scissors_frames.json`, `START_HERE_B-William.md` and `SHA256SUMS.txt`. Keep `geometry/` and `collision-qa/`. Verify the companion with `sha256sum -c SHA256SUMS.txt` from its root. On a hash mismatch, stop binding instead of guessing by name. Layout follows the [pinned tool contract](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/assets/instruments/TOOL_SPEC.md).

| Payload (unwrapped GLB) | SHA-256 | Triangle instances |
|---|---|---:|
| `scissors.glb` | `f862a747ae9c7b9088bdabc75c95bc7f2d3b3e8f38e4eb8e4832119ad7f0270f` | 5,752 visible |
| `scissors_lod.glb` | `430acce59dd99e6daf6a0a13dde8230a7ea5096be84a09291c721a2f71907d31` | 2,490 visible |
| `proxy_reference.glb` | `fdd1f62d65ed0c1877b85cf6f424b32c8bb27eff9fb37b0a5cd99f7913ed35ee` | 972 reference only; exclude from scene budget |

## 2 · Mount at unit scale and animate

Both visuals have the same six named nodes, identical child order and identical rest transforms. Right-handed glTF, **metres**, +Z from handle to tip, +Y up, +X along the hinge. Origin: shaft center at the handle junction. Accept exactly one importer handedness conversion; do not add a mirror or a second metre conversion ([project spatial rules](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/AGENTS.md#L25-L36)).

```text
scissors_root                      identity – shaft center at handle junction
├── scissors_shaft                 identity
├── scissors_jaw_left              at (0,0,0.330) m; upper, +X blade
├── scissors_jaw_right             at (0,0,0.330) m; lower, −X blade
├── scissors_hinge                 at (0,0,0.330) m; fixed pin
└── scissors_handle                identity; fixed rendering mesh
```

The two jaws are **siblings**, not children of one another or children of the pin. Their lateral offsets are in the vertices. Both load closed with identity rotation. For telemetry opening `j`, reject nonfinite input, clamp to `[0,1]`, set the left local rotation to `AngleAxis(-22*j°, +X)` and the right to `AngleAxis(+22*j°, +X)`. These are absolute rotations, not deltas. Closed / half / open included angles: 0° / 22° / 44°. Apply the current opening immediately when swapping LOD/visual; do not copy stale world transforms. There is no skin, morph, embedded animation, linkage or moving handle.

`scissors_frames.json` contains seven sidecar frames: shaft origin, hinge, closed-tip reach, controller-grip reference, axial trocar reference and one moving witness per edge. Quaternion order is XYZW. The fixed closed-tip *plane* is 348.590029 mm from root. It is not the end of a finite edge or a tissue contact. Under a tip-tracked wrapper place the visual at `[0,0,-0.348590029329]` m. Both pivots already exist on their jaw nodes. The alternative grip mount in `physics_profile.json` requires device calibration; do not apply both solves. No port or per-case start pose is specified.

## 3 · Tell cutting lands from passive backs

`scissors_contact_reference.json` is authoritative for the finite polygons. The two active IDs are `sc.active_edge.left.v1` and `sc.active_edge.right.v1`. Each maps to an inward-facing **0.18 mm wide** land, clipped to **3.0–17.7 mm in jaw-local +Z**. Each consists of eight reference triangles linked to the exact parent visual faces. Orange/teal in the reference aid inspection, not logic. Explicit opposite labels `sc.passive_back.{left,right}.v1` are noncutting. Everything outside the specified finite lands is noncutting too—including rounded tips, other bevel faces and the rest of a partly mapped triangle. There is a 0.060 mm *lateral* gap, not a free opening in +Y, between the closed bypass planes.

`proxy_spec.json` binds **41 passive convex solids** and **4 nonsolid surface labels** to exact visual parents. Gross pieces cover the sleeve, fixed cheeks, pin, open grip rings/arms and blade cores. Place each mesh once in its visual parent's local frame. The six carrier/root transforms in the proxy GLB are for standalone preview: do not transfer their hinge offset twice. Keep same-tool interactions filtered; handle chords share the same stationary compound. A whole jaw, blade core, trigger sphere, socket, material or back-only hit is **not** an active edge. Default external allow-list is empty. B owns any future same-target/closing-sweep gate; do not double-emit a legacy event.

## 4 · Aperture – what the numbers mean

All Z below are measured **from the 330 mm hinge along the fixed distal shaft axis**, not along a tilted blade. At every opening the interval is jointly inside both finite edge spans. Each station/interval value subtracts the highest lower-blade Y from the lowest upper-blade Y, considering every blade triangle, full thickness and both lateral offsets; negative signed values mean projected bypass overlap and clamp to zero free width. For intervals those two extrema may occur at *different* Z. See `geometry/pose_gaps.csv` (101 poses × 6 stations/bands, including signed gaps) and `geometry/edge-regions.png`.

| Opening j | Left / right ° | At Z=8 mm | At Z=12.5 mm | **Across Z=10.5–14.5 mm** |
|---:|---:|---:|---:|---:|
| 0.00 | 0 / 0 | 0.000 mm | 0.000 mm | **0.000 mm** |
| 0.25 | −5.5 / +5.5 | 0.942 mm | 1.998 mm | **1.274 mm** |
| 0.50 | −11 / +11 | 2.504 mm | 4.463 mm | **3.624 mm** |
| 0.75 | −16.5 / +16.5 | 4.117 mm | 7.016 mm | **5.781 mm** |
| 1.00 | −22 / +22 | 5.830 mm | 9.772 mm | **8.073 mm** |

Full-open band floors: upper `+3.468751794` mm; lower `−4.604104524` mm. Gap `8.072856318` mm. This clearance applies over the stated **4 mm** band, not over an arbitrary length or orientation. It is not a tip-gap claim, a promise that an elongated target fits, or a test of surrounding anatomy. Per-case target breadth, orientation-specific margins and finite-disk tests belong to the checkpoint's separate case evidence.

## 5 · Verified offline / untested in Unity

**Verified:** both full/LOD blade meshes have identical indexed positions, normals and geometry; both handles retain two ring openings; 101 symmetric closing poses × ten pairs × three tiers produced zero inter-carrier intersection volume. Four query labels lie on their source faces within `0.000000174` mm; all 96 positive/negative edge, back, proximal, tip, bevel and sidewall witnesses classified as expected (`collision-qa/label_witnesses.json`). The projected whole-tool silhouette bound is below 0.544 mm in the six measured directions, at closed, half and open; the working blades are identical. Khronos Validator `2.0.0-dev.3.10` reported zero errors, warnings, infos and hints for all three new GLBs. See `collision-qa/`, `geometry/` and the checkpoint evidence.

**Untested:** Unity import/binding, play mode, XR calibration, actual cut/contact events, target policy, collision response, frame time, scoring, haptics, clinical usefulness or physical performance. The [pinned Scissors component](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/unity/Assets/Scripts/Runtime/Instruments/Scissors.cs) uses procedural 12 mm blades opening 24° each, a nearest-contact sphere, and evaluates closure at the input transition; this companion does not replace that behavior. The [base SetVisual implementation](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/unity/Assets/Scripts/Runtime/Instruments/InstrumentBase.cs) zeroes the supplied transform and removes descendant colliders: use a wrapper with an offset visual child and, if explicitly enabled in a future adapter, install separate bound contact carriers after setup. No `/unity` changes were made.
