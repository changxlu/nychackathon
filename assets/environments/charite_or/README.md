# Operating-room environment: Charité (Berlin)

`environment.glb` is a reduced copy of a photogrammetric reconstruction of a real operating room.

**Credit (required):** This work is based on "Charité University Hospital - Operating Room"
(https://sketchfab.com/3d-models/charite-university-hospital-operating-room-fa63aa330e1048a7ab7e63a54845c6c3)
by Digital Surgery (https://sketchfab.com/digitalsurgery) licensed under CC-BY-NC-4.0
(http://creativecommons.org/licenses/by-nc/4.0/).

**Licence limit:** non-commercial use only. Fine for the hackathon demo; replace before any commercial use.
Show the credit line wherever the room is shown.

## Format
- glTF 2.0 binary, meters, right-handed, +Y up. Import with no extra flip or scale.
- Origin: on the floor at the operating-table column (floor is y = 0 within about 5 cm).
- Size about 6.7 x 3.1 x 7.3 m. 34,554 triangles in 5 meshes, four 2048 px JPEG textures, 2.9 MB.
- Materials use `KHR_materials_unlit` (lighting is baked into the photos). POSITION, NORMAL and TEXCOORD_0 are present.
- The table has only its base column; there is no table top or patient. The room is not aligned to any case: B places the case relative to the table.

## Changes from the source
- Scaled uniformly by 0.55. The download measured 12.1 x 5.6 x 13.2 m with a door about 4 m high, so it is not in real meters.
  0.55 is an estimate from door and ceiling height, not a surveyed value.
- Transforms baked, vertices welded, triangles reduced from 334,808, textures resized from the originals.
- The committed file was reduced a second time, from 38,423 triangles, directly from the previous committed GLB (`gltf-transform simplify --ratio 0.90 --error 0.01`). Sampled vertices of the previous mesh lie within 4 mm of the new surface for 99% of points, 50 mm at worst. The rebuild script has the same second pass, but it was not re-run from the Sketchfab download.

Rebuild: `pipeline/build_environment.sh SOURCE_DIR assets/environments/charite_or/environment.glb`
where `SOURCE_DIR` is the unzipped glTF download from the Sketchfab page. Untested in Unity.

`manifest.json` follows `contracts/environment.md`. For other rooms, including phone scans, use `pipeline/build_site.py`.
