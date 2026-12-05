# Site environment manifest (A to B), schema_version 1

One folder per operating room ("site"): `environment.glb` and `manifest.json`.
- Shared rooms that may be committed: `assets/environments/<site_id>/`.
- A trainee's own room scan: `sites/<site_id>/` at the repo root. That folder is git-ignored; private scans are never committed.

```json
{"schema_version":1,"site_id":"charite_or","mesh":"environment.glb",
 "source":"who scanned which room, with what","license":"CC-BY-NC-4.0","credit":"line to show, or null",
 "kind":"scan","scale_verified":false,"size_m":[6.665,3.091,7.263],"triangles":34554}
```

- `site_id`: lowercase letters, digits and underscores only (`[a-z0-9_]+`), the same as its folder name. `build_site.py` and B both refuse anything else.
- `environment.glb`: meters, right-handed, +Y up, no extra flip or scale on import. Floor at y = 0.
- Origin: on the floor where the operating table stands (room centre if the scanner did not mark the table). B places the table and case relative to the origin.
- `kind`: `scan` (captured from a real room) or `modeled`.
- `scale_verified`: false means the size is an estimate or straight from the scanner and nobody measured it.
- `credit`: if not null, show it wherever the room is shown.
- At most 40,000 triangles; B refuses more. Aim for 35,000 or fewer (the `build_site.py` default): with a case, its body, the table and two graspers, a 40,000-triangle room goes over the 100k scene limit.
- Scans show an empty room only: no people and no patient information.

Built by `pipeline/build_site.py` from a phone scan export (.glb, .gltf, .obj, .ply).
