# Site environment manifest (A to B), schema_version 1

One folder per operating room ("site"): `environment.glb` and `manifest.json`.
- Shared rooms that may be committed: `assets/environments/<site_id>/`.
- A trainee's own room scan: `sites/<site_id>/` at the repo root. That folder is git-ignored; private scans are never committed.

```json
{"schema_version":1,"site_id":"charite_or","mesh":"environment.glb",
 "source":"who scanned which room, with what","license":"CC-BY-NC-4.0","credit":"line to show, or null",
 "kind":"scan","scale_verified":false,"size_m":[6.665,3.091,7.263],"triangles":29722}
```

- `environment.glb`: meters, right-handed, +Y up, no extra flip or scale on import. Floor at y = 0.
- Origin: on the floor where the operating table stands (room centre if the scanner did not mark the table). B places the table and case relative to the origin.
- `kind`: `scan` (captured from a real room) or `modeled`.
- `scale_verified`: false means the size is an estimate or straight from the scanner and nobody measured it.
- `credit`: if not null, show it wherever the room is shown.
- At most 30,000 triangles, so a room, the operating table, one case with its body surface and two instruments stay under the 100k scene limit.
- `site_id` uses only `a-z`, `0-9` and `_`. B rejects anything else, and `build_site.py` refuses to write it.
- Scans show an empty room only: no people and no patient information.

Built by `pipeline/build_site.py` from a phone scan export (.glb, .gltf, .obj, .ply, .usdz, or a .zip of one).
