# Grasper frames · @B-William / Devin

Read [`../grasper_frames.json`](../grasper_frames.json) as **six closed-pose transforms relative to `grasper_root`**, not as new nodes to add to the [accepted visual](https://github.com/changxlu/nychackathon/blob/005ee1f61af5ace7f665e88eb42f02e9efda2db1/assets/instruments/grasper/grasper_closed.glb). Positions are metres; orientation is a unit quaternion `[x,y,z,w]` that maps frame-local vectors into the authored, right-handed root basis. A point transforms as `p_root = p_frame_origin + R(q) p_local`. Let the importer handle handedness **once**; do not add the 0.330 m hinge translation a second time ([instrument contract](https://github.com/changxlu/nychackathon/commit/1122879cd850a1900951158c5926c84d1d949bde)).

[Open the annotated full tool, handle and jaw views](frame_overlay.png). The four records with `source_node_path` bind existing nodes; the two null paths are **new conventions in metadata only**, not historical or calibrated anchors ([accepted node manifest](https://github.com/changxlu/nychackathon/blob/fc1b5d9e0d22ee17271599a5fc1e53ba6f5d0aba/assets/instruments/grasper/companion-v2/grasper_contact_reference.json)).

| Plate | Frame | What to do |
|---|---|---|
| 01 | `tip_ref_closed` | Measure **closed** reach to `(0,0,0.3532)`; do not drive collision from it. |
| 02 | `shaft_axis_origin` | Use `(0,0,0)` and `+Z` for the shaft line; `+Y` is up and `+X` is the transverse axis. |
| 03 / 04 | `grasper_jaw_left` / `grasper_jaw_right` | Rotate the two siblings about their own coincident origins `(0,0,0.330)`. For one command `θ ∈ [0°,25°]`, apply `+θ` about local `+X` to left and `−θ` about local `+X` to right. |
| 05 | `grasper_trocar_pivot` | Start at `(0,0,0.16275)` **only as a neutral default**. Update to the current port station during insertion. |
| 06 | `grasper_vr_grip` | Mount to the geometric centre of the proximal ring `(0,−0.051,−0.076)` at `q = (0.275637355817,0,0,0.961261695938)`; supply your own device offset. |

The first five orientations are identity at rest; the opposite arrows for 03 and 04 encode **opening direction, not two different rest rotations** ([six-frame definitions](../grasper_frames.json)).

### Why these stations?

**Trocar.** Choose the midpoint of the nominal straight tube (`0…0.3255 m`), not the midpoint of the whole instrument or of its shorter distal collision proxy ([shaft measurements](validation.json)). If the root advances by `Δi` along `+Z` through a held scene port, the **root-space** station decreases: `s = 0.16275 − Δi`. An advance of 40 mm gives `s = 0.12275 m` ([oblique-pose round trip](validation.json)). For a scene port `P` that may move, transform it into the *current* tool root: `u = Rᵀ(P−t)`; use `u.z` and test the lateral residual `||u.xy||`. For a closed tip exactly at a distal axial target, `s = 0.3532 − distance(P,target)`. Report out-of-span stations rather than clamping or assuming that the rest point is fixed to anatomy. These formulas do not supply a patient entry or prove an unobstructed path.

**Handle grip.** Choose the more proximal of two real handle openings, with the origin **inside its aperture**, not on metal. The STEP inner ellipse `#7928` resolves through placement `#7929` to its centre, normal and major axis; independent concentric inner and outer edge records agree ([CAD and independent section measurements](validation.json)). Set `+X` to the ring normal toward root `+X`, `+Z` to the major axis toward distal, and `+Y = +Z × +X`; this gives a right-handed `+32°` rotation about root X ([numerical basis checks](validation.json)). Independently fitting the decimated visual's X=0 aperture gives **0.01015 mm centre error** and **0.01063° orientation error** against STEP ([fit residuals and tolerances](validation.json)). Use `T_scene_root = T_scene_grip · inverse(T_root_grip)` after assigning the external controller/profile offset; the sidecar does not provide a hand pose or an OpenXR grip/aim calibration.

**Contact.** The moving distal witnesses are jaw children at local `(0,0,0.0224)`; they coincide when closed, **0.8 mm proximal** to the fixed reach datum, and separate to **18.9333 mm** at 25° per jaw ([triangle and 101-pose checks](validation.json)). A witness is not a trigger or a whole-jaw contact region; use the finite patches in the [accepted contact contract](https://github.com/changxlu/nychackathon/blob/fc1b5d9e0d22ee17271599a5fc1e53ba6f5d0aba/assets/instruments/grasper/companion-v2/grasper_contact_reference.json).

### Reproduce from the unmodified handoff

From the companion root, supply the original `desktop-grasper-handoff.zip` **or** its extracted `assets/instruments/grasper/` directory. The builder reads only the frozen `grasper_closed.glb`, `frames.json`, `parts/grasper_handle.step`, and this companion’s `grasper_contact_reference.json` and `geometry/pose_gaps.csv`; it rejects mismatched input hashes ([all five SHA-256 pins](validation.json)).

```sh
SRC=/path/to/desktop-grasper-handoff.zip
python tool-frames/build_frames.py --source "$SRC"                     # recompute & compare; no writes
python tool-frames/render_overlay.py --source "$SRC" --out /tmp/grasper_frames.png
# To regenerate the two numerical files outside the handoff:
python tool-frames/build_frames.py --source "$SRC" --write --out /tmp/grasper-rebuild
# Optional: compare a local extracted GLB against the original archive's GLB member:
python tool-frames/build_frames.py --source /path/to/extracted/grasper --compare-zip "$SRC"
```

Tested with Python 3.13.5, NumPy 2.5.5, SciPy 1.18.1, trimesh 5.2.2, NetworkX 3.7 and Shapely 2.2.0. For the optional figure: VTK 9.7.2 with offscreen OpenGL, Pillow 13.0.0 and DejaVu Sans / Sans Mono regular and bold (`--font-dir` overrides the Debian font path). The [render script](render_overlay.py) uses the actual indexed visual meshes, poses the jaws in memory only, and compares VTK world-to-pixel projection against the marker projection in each view. The overview retains original base colours; the open inset uses diagnostic jaw colours. Rendering can vary between graphics/font stacks; the delivered PNG reproduced byte-for-byte here from the original ZIP.

**Verified offline:** the 195,484-byte visual matched the handoff ZIP member byte-for-byte; six proper bases, shared pin, 101 distal gaps, ring-fit and sliding-port tests passed ([validation report](validation.json)). **Untested in Unity/OpenXR:** importer handedness, device registration, controller comfort, actual port constraint and runtime contact behaviour. Nothing here certifies a physical tool or a clinical workflow.
