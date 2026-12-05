# Demo office as the operating room (`site_office`)

`environment.glb` is a modeled room made from four team phone photos of the demo office. It is not a scan.

- **From the photos:** the glass doors to the terrace, the skyline windows, the wood wall with the mountain picture, and the walnut floor tone.
- **Inferred:** the fourth wall, the ceiling and its lights, the floor board pattern, and the room size (9.0 x 2.8 x 8.0 m, `scale_verified` false). Furniture is left out.
- **Use:** hackathon demo only. The textures are photos of a private office; do not reuse them elsewhere.

## Format
- glTF 2.0 binary, meters, right-handed, +Y up. Import with no extra flip or scale.
- Origin: on the floor at the operating spot, the open floor in front of the glass doors. Floor is y = 0.
- 274 triangles, embedded textures. The ceiling lights are emissive discs; they do not light the scene.
- `preview.png`: four views from inside the room.

`manifest.json` follows `contracts/environment.md`. Untested in Unity.
