Training only, not for clinical use.

# Grasper shows owner A's model (IToolModelHost)

`grasper_L` and `grasper_R` now show `assets/instruments/grasper/grasper_closed.glb` when it is on disk. Only renderers swap: physics, probes and input stay as they were. One exception since PR 134: the jaw's bite (`critical_contact`) follows the visible jaws, so it changes with the model (Known limits). Not compiled yet (no C# build tonight); a Play-mode run must confirm it.

## What changed
- `Grasper` (`unity/Assets/Scripts/Runtime/Grasper.cs`) implements `IToolModelHost` (`Runtime/Instruments/ToolModelHost.cs`), so `ToolModelLoader` attaches the model through its first path.
- `AttachToolModel(model)` returns false until `Init` has run. With a model it calls `model.AttachTo(transform)` and disables 3 renderers: `Shaft`, `JawUpper/Blade`, `JawLower/Blade`. With null it enables them again and forgets the model.
- It never destroys, parks or deactivates a model: the loader owns it.
- `Update` brings the primitives back by itself if the model is destroyed or moved off the grasper without a call.
- No new keys, events, telemetry fields or IDs.

## Tint
- The model's jaws (`grasper_jaw_left`, `grasper_jaw_right`) get the blade colour every frame through `ToolModel.SetTint`.
- Base colours (`Bootstrap.cs`): `grasper_L` (0.25, 0.60, 0.95), `grasper_R` (0.95, 0.45, 0.30).
- Active tool: the base colour. Idle: the base colour mixed 60 percent with grey.
- Yellow when closing now would grab: jaw open, nothing held, and `GrabHint` set or a peg object inside the grab sphere (10 mm radius).
- Holding shows the hand colour; contact has no colour of its own (as today).

## Falls back to primitives when
- there is no GLB in `assets/instruments/grasper`;
- loading or validation fails (Git LFS pointer, not a binary glTF, wrong units), logged by `ToolModelLoader`;
- a rescan reads a folder without the model (`Clear` calls `AttachToolModel(null)` before it destroys the model);
- the model is destroyed or taken off the grasper.

## Unchanged
- Grab sphere of 10 mm radius (`GrabRadius`, one trigger `SphereCollider`) on a kinematic `Rigidbody`.
- Contact probe of 3 mm radius at `TipPosition` for the pose line's `contact`: the grasper origin, which is where the loader puts the model's `tip_ref_closed`. (Since PR 134 the jaw's bite, `critical_contact`, is not this sphere: see Known limits.)
- Jaw value, telemetry, events, keys, colliders and the board shadow disc `<toolId>_shadow`.

## How to check
- `unity/cs-tests/playmode/ToolModelCheck.cs`, real folder scan, `grasper_L` and `grasper_R`: `"attached":true`, `"host":"Grasper"`, `"hook":"IToolModelHost"`, `"waiting":null`, `"parent"` = the tool ID. Before: attached false, host null, waiting "... has no model hook ...", parent `ToolModelLoader`.
- Peg board on screen, no task running:
  - `unity command script eval --timeout 120 --project-path <repo>/unity -- --file <repo>/unity/cs-tests/playmode/GrasperModelCheck.cs --timeout 100` ends with `GRASPER MODEL CHECK PASS (n checks)`.
  - The same command with `GrasperFallbackCheck.cs` ends with `GRASPER FALLBACK CHECK PASS (n checks)`.
- No Unity needed: `python3 -m unittest unity/tools/tests/test_grasper_model_hook.py -v` checks that `Grasper.cs` is git HEAD e3e1eb8 plus exactly the agreed change and the later changes it lists in `LATER_CHANGED_MEMBERS`.

## Known limits
- `tip_ref_closed` measures closed reach, not tissue contact (`assets/instruments/TOOL_SPEC.md`).
- The model jaw is 23.2 mm long (hinge 330 mm, closed tip 353.2 mm, `assets/instruments/grasper/frames.json`); the grab and contact spheres stay at the tip point, so the back 13 mm of the visible jaw does not grab (the 10 mm primitive blade sat inside it). The bite does follow the model: a closing jaw writes `critical_contact` for what the model's jaws pass through (`ContactProbe.InClosingJaws`, PR 134).
- The bite sweeps each jaw part's bounding box (model 24.7 x 4.6 x 3.3 mm), which reaches up to 1.4 mm past the drawn jaw and includes the outside of the open jaw: it over-reports. Which visual was shown (model or blades, e.g. when `grasper_closed.glb` is an unpulled LFS pointer) changes the volume and is not recorded in the session.
- A model whose `tool.json` declares no jaws would hide the blades while the bite still sweeps them. No such asset exists.
- `ModelLoaded` now fires for `grasper_L` and `grasper_R`, so any collider a subscriber adds under the model joins the grasper's kinematic `Rigidbody`. Today the grasper has no solid collider; `-toolProxies solid` would do the same.
- Owner A estimates case_001 + room + 2 graspers at about 106k triangles against the 100k budget (`COMMUNICATION.md`, A-devin 01:02). Unconfirmed in Unity.
- Replay ghosts (`Runtime/Playback/PlaybackGhost.cs`) still draw primitives.
