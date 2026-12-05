# Thin-slab contact at the distal-marker stop

**@B-William — The rigid first-contact area is exactly 0 mm² on each of the eight gold patches for both slab thicknesses.** Only the two nose labels touch: each carries a transverse **2.095001 mm line**, not an area. Those are contacts on opposite faces of the slab, not two measures of the same contacting surface. A positive tissue contact area following deformation cannot be calculated from thickness and angle alone.

![Two nose sections touch the finite slab at its leading corners. On each nose label the physical contact is a line; colored regions distal to it are geometric distance bands only.](slab_stop_overlay.png)

## Per-patch result

All values below are **area on the actual jaw patch** in mm², not area projected onto the slab. The two band columns per thickness are illustrative, nested area measurements; do not add them. “Whole label” is a geometric upper bound for any subset of that label, **not** a maximum achievable tissue contact area. One jaw has 22.485477 mm² of labels in total.

| Exact patch ID | Whole label | Rigid, 2 mm | Rigid, 4 mm | 0.10 mm band, 2 mm | 0.10 mm band, 4 mm | 0.01 mm band, 2 mm | 0.01 mm band, 4 mm |
|---|---:|---:|---:|---:|---:|---:|---:|
| `inner_left_heel` | 7.800240 | 0 | 0 | 0 | 0 | 0 | 0 |
| `inner_left_rail_xneg` | 5.937266 | 0 | 0 | 0 | 0 | 0 | 0 |
| `inner_left_rail_xpos` | 5.937266 | 0 | 0 | 0 | 0 | 0 | 0 |
| `inner_left_nose` | 2.810703 | 0 | 0 | 0.494132 | 0.494132 | 0.394183 | 0.215867 |
| `inner_right_heel` | 7.800240 | 0 | 0 | 0 | 0 | 0 | 0 |
| `inner_right_rail_xneg` | 5.937266 | 0 | 0 | 0 | 0 | 0 | 0 |
| `inner_right_rail_xpos` | 5.937266 | 0 | 0 | 0 | 0 | 0 | 0 |
| `inner_right_nose` | 2.810703 | 0 | 0 | 0.494132 | 0.494132 | 0.394183 | 0.215867 |

The [16-row CSV](slab_areas_by_patch.csv) includes line endpoints, signed distances, overlapping/projected areas and full-precision results; the [JSON](slab_results.json) also records the poses, inputs and per-solid checks. The nominal gold polygons—not a filled jaw silhouette, a bounding box, an entire nose hull, or a colored material—come from [proxy_spec.json](../proxy_spec.json).

## 1. Define a physically admissible rigid seating

Use the authored right-handed glTF axes. Lowercase `(x,y,z)` are jaw-local; uppercase `(X,Y,Z)` are world axes **relative to the hinge**, i.e. subtract the root-space hinge location `(0,0,330)` mm. +Z points distally; X is transverse. Every gold polygon lies on its own jaw's `y=0` face. The distal markers are at `r = z = 22.4 mm`, not at the farthest physical tip. With positive half-angle θ, the left jaw rotates +θ about X toward −Y; the right rotates −θ toward +Y. For `j = −1` (left) or `+1` (right), a gold point maps to `(X,Y,Z)=(x, j z sinθ, z cosθ)`.

Match the distal marker’s *pair gap*, `2r sinθ = t`. Center a single six-millimetre-wide, three-millimetre-deep rigid slab on the opening: `−3 ≤ X ≤ 3`, `−t/2 ≤ Y ≤ t/2`, `Z0 ≤ Z ≤ Z0 + 3`, with `Z0 = r cosθ`. **No tissue exists at Z < Z0.** This distal-only insertion is the chosen example, not a claim about other insertions. For each closure test, fix the slab in world coordinates at that pose’s stated position and rotate the jaws down from a larger angle.

| Thickness t | Left/right rotations | Included angle | Slab Z interval from hinge |
|---|---|---:|---|
| 2 mm | +2.558697688° / −2.558697688° | 5.117395375° | [22.377667439, 25.377667439] mm |
| 4 mm | +5.122516100° / −5.122516100° | 10.245032200° | [22.310535628, 25.310535628] mm |

For any jaw point at its posed `Z`, the outward distance coordinate is `jY = jy / cosθ + Z tanθ`. The full proxy jaw solids satisfy `jy ≥ 0` in rest coordinates. Thus, within the finite slab footprint, `jY ≥ Z0 tanθ = t/2`: no volume penetrates the slab. At larger openings up to 25°, `Z tanθ` is strictly larger there. At the stop, equality requires **both** `y=0` and `Z=Z0`. The slab touches along its sharp leading corners; the tilted jaw planes do **not** become coplanar with the slab faces. The accepted visual was checked separately below.

## 2. Which finite labels touch, and which lie in a geometric capture band?

On a gold face, the signed outward clearance to its corresponding slab plane, measured **normal to that slab face (world ±Y)**, is `d(z) = jY − t/2 = (z − r) sinθ`. At finite rigid touch, `d=0` and `z=r`. The heel spans `2.8 ≤ z ≤ 5.2 mm`; both rails span `5.2 ≤ z ≤ 21.6 mm`; they cannot meet `z=22.4`. The nose spans `21.6 ≤ z ≤ 22.765 mm` on both jaws. Interpolating its **actual polygon edges** at 22.4 gives `−1.047500475 ≤ x ≤ +1.047500475 mm`, strictly inside the slab's width. Its length is 2.095000949 mm; its two-dimensional area is exactly zero. The gold-line width is not a measure of the entire visual jaw's touch width.

For a slab-normal band `δ ≥ 0`, measure only a patch point whose projection falls **inside the finite slab footprint** and whose clearance meets `0 ≤ d ≤ δ`. On a gold polygon this clips to `|x| ≤ 3` and

`r ≤ z ≤ min(r + 3/cosθ, r + δ/sinθ)`.

Use the projected *distal* side of the leading edge, inside the admissible slab footprint; including nearby points on the proximal side would count absent tissue. This definition is neither the shortest distance to the whole slab box nor a distance along the tilted jaw normal. The area is the intrinsic area of the retained gold polygon. It is not an effective material area, solver margin, force estimate, pressure patch or grasp success threshold.

* **0.10 mm band:** the untruncated upper bounds are `24.640` and `23.520 mm` for 2 and 4 mm slabs. Both exceed the nose's `22.765 mm` endpoint. The farthest included nose point is only `0.016295` or `0.032589 mm` from the slab plane. Thus both results saturate at the same **0.494131762 mm²** finite distal cap per nose. As a quick independent integral, its transverse widths at z = 22.4, 22.6230353 and 22.765 mm are 2.095000949, 1.4274092 and 0 mm: integrate the two linear-width trapezoids.
* **0.01 mm band:** the upper bounds shrink to `22.624` and `22.512 mm`, exposing the angle dependence inside that same cap. The retained areas are **0.394183245** and **0.215866686 mm²** per nose. The exact physical contact stays zero when the measurement band changes.
* **Projection alone:** the entire finite cap's footprint on the horizontal slab face is its jaw-plane area times `cosθ`: **0.493639118** and **0.492158226 mm²** per nose. Its projection is nonzero while its actual rigid touch area is zero.

## 3. Rejected comparator: flat slab extending proximally to infinity

Keep the same parallel `Y=±t/2` planes and the same stop; remove the finite X/Z boundaries. All gold points with `z<22.4` now lie **in the slab interior**. Negative `d` means geometric penetration into the near horizontal face, not preload or a bilateral grasp. The table is grouped only for brevity; each named patch is individually tabulated at each thickness in the CSV. Conflict area is the intrinsic area of label **inside the prism**, not an intersection volume and not physical contact area.

| Repeated patch on each jaw | Inside invalid slab, each patch (mm²; either t) | Signed d range, 2 mm slab (mm) | Signed d range, 4 mm slab (mm) |
|---|---:|---:|---:|
| Heel | 7.800240 | −0.875000 to −0.767857 | −1.750000 to −1.535714 |
| Rail X− | 5.937266 | −0.767857 to −0.035714 | −1.535714 to −0.071429 |
| Rail X+ | 5.937266 | −0.767857 to −0.035714 | −1.535714 to −0.071429 |
| Nose | 2.316571 | −0.035714 to +0.016295 | −0.071429 to +0.032589 |

The worst penetration **on any gold label** is 0.875 mm or 1.750 mm per jaw, at the heel’s proximal edge. The pair gap minus thickness is −1.633929 / −3.267857 mm at the `z=4.10 mm` heel station and −0.803571 / −1.607143 mm at the `z=13.4 mm` mid-rail stations (2 mm / 4 mm respectively); it is exactly zero at the distal marker in both cases. This is why “distal gap equals thickness” cannot justify full-face seating.

## 4. Reproduce and audit

From the extracted **companion root**, pass the accepted visual as an external input for full validation. No accepted visual, v1 archive or second proxy model is embedded here. Use a clean output directory to avoid replacing the published baseline.

```sh
python -m pip install numpy trimesh shapely matplotlib scipy
python -B slabs/slab_contact.py --visual path/to/grasper_closed.glb --out slab-check
# No visual available? Omit --visual: the exact gold, bands and proxy tests still run.
# Sensitivity example; set an additional --fine-band-mm smaller than --band-mm:
python -B slabs/slab_contact.py --band-mm 0.02 --fine-band-mm 0.005 --out slab-sensitivity --no-plot
```

`--spec` and `--proxy` default to the companion's sibling files, independently of the current directory. [slab_contact.py](slab_contact.py) runs the clipping/verification; [slab_overlay.py](slab_overlay.py) is its plotting helper, not a separate experiment. The included results used default bands, the packaged v2 proxy and the hash-verified external visual. Tested with Python 3, NumPy 2.5.5, trimesh 5.2.2, Shapely 2.2.0, Matplotlib 3.11.2 and SciPy 1.18.1.

**Checks run:**

1. Clip the eight immutable millimetre-converted JSON perimeters against each half-space and integrate the retained area by shoelace. Independently intersect the actual, exact `y=0` GLB face triangles on each associated convex piece using GEOS, and sum their areas. The largest area difference across all tested cases was **0.000001634 mm²**; the largest touch-line length difference was **0.000001788 mm**. These reflect mesh/metadata precision, not tissue thickness or physical contact tolerance.
2. Rotate all ten actual proxy jaw meshes and both full accepted visual jaw meshes. Clip their triangles to the slab's **finite X/Z footprint**, evaluate the signed distance extrema on each clipped polygon, and check that fixed components lie proximally outside the box. Minimum signed distance across the touching solids was within **2.3 × 10⁻¹⁶ mm** of zero at both stops. The finite slab here does not require solid interpenetration. Visual triangles with any rest vertex on the wrong side of a jaw's local `y=0` plane are confined to radius **≤1.836 mm** about the hinge and cannot reach either slab at any angle. These are checks on the actual surfaces, not a claim about individual simulation contacts.
3. Compare the moving proxy node names and local vertex/index arrays in v1 and v2. The checksum below is SHA-256 over the ten lexicographically sorted jaw node names (UTF-8 plus NUL), concatenating after each name its vertex array as little-endian float32 XYZ then its local triangle index array as little-endian uint32, both in original C order. The reduced v2 shaft display is not used for contact areas.

| Input or identity check | SHA-256 |
|---|---|
| Accepted `grasper_closed.glb` (external visual) | `742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e` |
| Immutable v1 / packaged `proxy_spec.json` | `f7b817fd1e6a50afe4c1491ca745aa86903bd6cda23797a3f9ad4570fd984687` |
| Frozen v1 `proxy_reference.glb` | `ccad231e768c9da0b2e1dba2c6d625375395a2e9e831d692ade29e8f4dd8eb7e` |
| Packaged v2 `proxy_reference.glb` used for the shipped output | `f0a0b3f3de877d22a7aa417237e643739b467171c2af7b3741c6a3a12602ce0d` |
| Moving proxy jaw arrays, both GLBs | `5eb8be4f43dc68729f5edb4aa01e4bd0cd9ed3191a6c97bf0ff2bdcc656ee279` |

**Not verified or inferred:** real tissue shape, loaded seating depth, compliance, compression, friction, force, contact pressure, an effective grasping area, or Unity/PhysX behavior. Predicting deformed contact would need a specified unloaded geometry, pose and boundary/loading conditions plus measured or otherwise justified material/contact properties. None were supplied or assumed as tissue data.
