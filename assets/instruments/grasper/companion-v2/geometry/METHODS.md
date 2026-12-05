# @B-William — grasper geometry and jaw travel

**Use the accepted visual for rendering, one analytic shaft capsule, and five separate convex hulls on each jaw.** Only the eight finite gold polygons can identify a gripping surface. A hit on the rest of a hull, or on a single gold polygon alone, does not establish a bilateral grasp. The numeric integration contract is `../grasper_contact_reference.json`. No visual, anatomy, Unity setting or gameplay code is part of this geometry update.

## Attach without moving a vertex

The following are **authored glTF paths**, from the unnamed active scene. Neither file contains a node named `world`. `grasper_root` is the accepted instrument root; `grasper_proxy_reference` is a different, standalone reference root. Any engine-created wrapper is outside these paths.

| Standalone carrier path | Accepted visual parent path | Standalone local position (m) |
|---|---|---|
| `grasper_proxy_reference/attach_grasper_shaft` | `grasper_root/grasper_shaft` | `(0,0,0)` |
| `grasper_proxy_reference/attach_grasper_jaw_left` | `grasper_root/grasper_jaw_left` | `(0,0,0.330)` |
| `grasper_proxy_reference/attach_grasper_jaw_right` | `grasper_root/grasper_jaw_right` | `(0,0,0.330)` |

For integration, place each carrier under the named visual parent **at identity**. Do not move the visual or its marker children. Body vertices and patch polygons already use the carrier axes and origin; **do not translate by their centers**. The manifest distinguishes actual scene paths from expected attached paths. A patch has no scene node: its `binding_node_path` is its physical owner. Use `normal_into_gap_local` (+Y left, −Y right) and the polygon loop, not smoothed normals, a box or a whole-collider flag.

## Budget, convexity and containment

| Reference | GLB triangles per piece | Physics geometry |
|---|---:|---|
| Shaft | **192** (was 768) | Native Z capsule; no triangles. Radius 0.00247 m, height **including caps** 0.06000 m, center `(0,0,0.29545)` m. |
| Each jaw | 36 per rail; **76 heel**; 68 nose; 20 neck | One convex hull per piece; both heels tie for largest actual mesh collider. |
| Gold patches | **0 added** | Per jaw: two 3-triangle rail fans, 8-triangle heel, 7-triangle nose. All **42** triangles are metadata only. |

The standalone GLB has **664 triangles**: 192 shaft and 472 jaw. All ten jaw POSITION, NORMAL and index arrays are byte-identical to v1; all node objects, parent links, mesh descriptors and materials are unchanged. The shaft display retains both explicit pole vertices and all six original float32 AABB extrema. The analytic tips are 0.26545 and 0.32545 m; position encoding shifts the displayed tips by +0.76 and +3.15 nm respectively. The coarser display has 2.919% less volume than the analytic capsule; prefer the native primitive.

Each closed, consistently oriented mesh was compared with an independent Qhull: all vertices are extreme; volume difference ≤1.56×10⁻¹⁶ m³. All native jaw point-cloud hulls are convex by construction and have fewer than 255 triangles before engine cooking. On the frozen display meshes, nearly coplanar float32 triangles differ from exact supporting planes by up to **0.741 nm** (1 nm gate), not a missing concavity or a reason to alter v1. Mesh, reconstructed hull and nominal jaw hull subtraction against the actual visual solids found no protruding volume above 10⁻⁶ mm³. An analytic support test against every visual shaft plane gave minimum side/end clearances of **0.02633 / 0.04998 mm**. All 55 closed solid pairs passed the overlap test; opposing compounds had no measured positive overlap at any of 101 poses. Coplanar face contact at closure and joins within one jaw is intentional.

## Measured apertures and inverse stop angles

`pose_gaps.csv` measures 101 symmetric poses, from 0° through 25° in 0.25° increments **per jaw** (authored RH X: left positive, right negative). Each row carries separate proxy, visual and formula columns at four jaw-local stations. All have Y=0: distal `(X,Z)=(0,22.4)` mm at the accepted markers; heel `(0,4.10)`; mid-rails `(±1.68,13.4)`. At each pose a root-Y line through the rotated witness was intersected against **all** indexed triangles of each opposing jaw, separately for the proxy assembly and visual. The closest gap-facing intersection, its owning proxy and its winding-derived normal were checked. No gap column uses marker distance in place of a surface measurement.

| Per jaw | Distal physical gap | Heel | X+ / X− mid-rail | Global minimum, jaw proxies |
|---:|---:|---:|---:|---:|
| 0° | 0.000 mm | 0.000 mm | 0.000 / 0.000 mm | 0.000 mm |
| 12.5° | 9.696 mm | 1.775 mm | 5.801 / 5.801 mm | 0.822 mm |
| 25° | **18.933 mm** | 3.465 mm | 11.326 / 11.326 mm | 1.192 mm |

All 1,616 ray solves agreed with `g = 2 z sin(θ)` within 3.5×10⁻¹⁸ m. `inverse_gaps.csv` inverts the **physical** aperture for 0–18 mm in 0.5 mm steps: `θ = asin(g / (2z))`. Unreachable stations are `false` with an empty numeric cell (null), never a clamped angle. Distal 2 and 4 mm stops are **2.558698°** and **5.122516° per jaw**; the bands nearer the pivot are narrower at those same angles. This is a station-based stop, not a force or tissue-compression prescription.

## Offset: physical opening is not solver clearance

`contact_offset_margins.csv` gives two station margins and one whole-jaw margin **on every pose row**. Use `d = 0.0003 m` per collider (total `2d = 0.0006 m`) as a tuning starting point. Do not inflate or move the geometry. Negative means numerical contact envelopes overlap, **not** physical penetration, force, or a measured engine contact.

- **Witness comparison:** `g − 2d`, the physical aperture minus the sum of offsets along the witness direction.
- **Exact parallel-plane offset on the same Y line:** `g − 2d/cos(θ)`. Shifting each face by `d` along its own unit normal changes the intercept by `d/cos(θ)`. The perpendicular foot lies at jaw-local `z − d tan(θ)`; both feet remained inside the finite patches for every row, with at least 0.180 mm to a boundary.
- **Entire opposing jaw sets:** the minimum Euclidean distance of the two independent convex compounds, minus `2d`. This is the isotropic distance-envelope test anywhere on the two jaws, not a marker test or a contact-solver simulation.

| Location | Exact envelope tangency, per jaw | First strictly positive 0.25° sample |
|---|---:|---:|
| Distal plane | 0.767446° | 1.00° |
| Both mid-rail planes | 1.283170° | 1.50° |
| Heel plane | 4.207484° | 4.25° |
| Anywhere on the two proxy jaws | 6.150640° | 6.25° |

These thresholds and the simpler along-witness crossings are in `contact_offset_thresholds.csv`. A positive offset **cannot** leave the envelopes clear at every pose: at 0° the physical gap is 0 but all three margins are −0.600 mm. At 12.5°, the distal offset-plane margin is +9.082 mm while the whole-jaw margin is only +0.222 mm. Keep the frozen zero-clearance interface. Recommended runtime policy for William to test: ignore only the **25 opposite-jaw pairings on the same tool**; do not suppress tissue or cross-tool contacts. Runtime contacts, triggers, cooked indices and tissue response were **not tested**.

## Reproduce and check provenance

From the extracted v2 root with the two frozen inputs stored alongside it (adjust **relative** paths as needed):

```sh
python geometry/rebuild.py --visual ../grasper_closed.glb \
  --v1-zip ../grasper-collision-contact-reference.zip
```

Default mode recomputes and compares without writing; add `--write --out ../rebuilt` for a clean regeneration. Optional `--accepted-zip ../desktop-grasper-handoff.zip` performs a direct byte comparison with the previous visual delivery. This was run: **195,484/195,484 visual bytes identical**. Tested with Python, NumPy 2.5.5, SciPy 1.18.1, Shapely 2.2.0 and manifold3d 3.5.5. No Unity, network or Git is needed. `verification.json` contains per-piece numerical residuals, tolerances, containment and closed-pair results. For a smaller independent check using trimesh + rtree and **no v1 ZIP**, run `python geometry/check_csv_rays.py --visual ../grasper_closed.glb`. That second engine moves the rays into jaw-local space rather than moving the meshes: its 808 measured gaps matched the rounded CSV to 4.95×10⁻¹¹ mm.

Branch: `a/grasper-contact-reference-v2`; base: `685fc948f9b03047f36ff7ca0f9298aaa194be36`; package: `assets/instruments/grasper/companion-v2/`.

| Artifact | SHA-256 |
|---|---|
| Accepted `grasper_closed.glb` (external, unchanged) | `742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e` |
| Original v1 ZIP (external, unchanged) | `72e5c279ee1d9305aa1e1c1fcff994b33aadf253d243d0d221cdba9da003afd6` |
| Original v1 proxy GLB | `ccad231e768c9da0b2e1dba2c6d625375395a2e9e831d692ade29e8f4dd8eb7e` |
| `proxy_spec.json` (byte-identical v1/v2) | `f7b817fd1e6a50afe4c1491ca745aa86903bd6cda23797a3f9ad4570fd984687` |
| v2 `proxy_reference.glb` | `f0a0b3f3de877d22a7aa417237e643739b467171c2af7b3741c6a3a12602ce0d` |
| v2 `grasper_contact_reference.json` | `b3796907859d0dd52921fc3cf91206f06666372d0570c625d446e39e67888a14` |
