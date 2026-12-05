# Whole-jaw oriented boxes: offline fit result

**@B-William / @A-Chang — only the clip-applier pair met 0.2 mm in both directions.** The grasper and scissors boxes pass the excess limit but miss enough visual material to fail the two-direction gate. Keep them review-only. **None** is production contact or scoring data. Each JSON has `runtime_enabled: false`. The results describe geometry, not whether any actual tissue contact occurs.

## Results in mm, over full rigid jaw travel

Each interval encloses the **maximum** for the actual five-box union. The lower end comes from an attained witness, the upper end from subdivision of the closed solids; neither is a percentile, mean or vertex-only statistic. Table ends are rounded **outward**; JSON has full precision, witnesses, feasibility cross-checks and cell counts. Every missed reach shown here is nonzero.

| Frozen moving node | Box → visual: maximum excess | Visual → box union: maximum miss | Outcome at 0.2 mm each |
|---|---:|---:|---|
| `grasper_jaw_left` | 0.19748–0.19789 | 0.77976–0.78015 | Fail miss; pin lug |
| `grasper_jaw_right` | 0.19748–0.19789 | 0.77976–0.78015 | Fail miss; pin lug |
| `clip_applier_jaw_left` | 0.19708–0.19748 | 0.19806–0.19837 | Geometry-only pass; tang/guide transition still under-reached |
| `clip_applier_jaw_right` | 0.19708–0.19748 | 0.19806–0.19837 | Geometry-only pass; same residual |
| `scissors_jaw_left` | 0.19621–0.19662 | 0.30568–0.30608 | Fail miss; near hinge bore |
| `scissors_jaw_right` | 0.19452–0.19493 | 0.25456–0.25490 | Fail miss; blade at local z ≈ 14.18 mm |

**Grasper opening:** along local Y, the actual projected through-hole is **32.302611921 mm² per jaw**. Projecting all triangles and all five closed OBBs gives one connected residual opening, **0 mm² blocked** (area roundoff threshold 10⁻⁸ mm²). An entire **1.90 × 12.80 mm = 24.32 mm²** rectangle, x ∈ [−0.95, +0.95], z ∈ [7, 19.8] mm, lies strictly inside both openings; its margins to the visual and proxy shadows are respectively 0.12500 and 0.13242 mm. This is an area check, not a center ray or a selected slice. The full 3D distances also include the transverse hinge bore and the whole ring around it. This opening test is for each individual moving jaw, not the aggregate root-space shadow of two jaws in an arbitrary pose.

## Binding and source identity

- Use `jaws[].boxes[]` in [grasper.json](grasper.json), [clip_applier.json](clip_applier.json) and [scissors.json](scissors.json); **all lengths there are metres** (`size_m` = full dimensions, not half-extents). Each XYZW quaternion is an active right-handed rotation from box axes into that exact moving GLB node’s axes. The hinge-node origin already moves with the jaw. Do not add the 330 mm root offset a second time, bake the pose into the vertices, manually mirror axes, scale to mm or use the shaft frame. No contact skin is included.
- The active [four-tool loader reference](https://github.com/changxlu/nychackathon/pull/147) is pinned at `759708f4aec2a2b7e97b97acbeb28f33fddf5df2`. Source resolver also reads pinned main `30998c5f49e178a15769e6450f820dfae67d45d1`. Each fragment records paths, Git object IDs, SHA-256s, source revisions and the full visual size. Raw meshes never enter the output folder.
- Grasper is exactly `grasper_closed.glb`, SHA-256 `742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e` (actual bytes and size checked against the Git LFS pointer). Clip is the canonical `clip_applier_loader.glb`, `6ed9b86e047492de38d3901625a9043c4a4ba42d2048b1a3837dc920f155acfa`: rerun the pinned adapter on the verified original archive member; the only change is one empty root marker and its child-index entry, and the entire BIN chunk is byte-identical. The original archive GLB alone is **not** the selected loader hash. Scissors is the dedicated full `scissors.glb`, `cb07db253de5092560ab8da08990a166f0a64d0ca382c1f09224e939a725f6c1`, rebuilt from the PR's pinned source and checked archived input; the regenerated prior proxy is verified too. Neither historical #139 geometry nor an LOD is used in validation.
- Tested local X angles **from authored rest** (left / right): grasper 0→+25° / 0→−25° (opens), clip 0→+7.5° / 0→−7.5° (closes from open-loaded rest), scissors 0→−22° / 0→+22° (opens). The fitted jaw solids have no skins or morphs; descendant datums have no meshes. The independent loading and checks are in [geometry.py](geometry.py) and [verify.py](verify.py).

## What was optimized and what was verified

Let **V** be the whole bounded solid of the frozen named jaw, including surfaces, end faces, bore, tang, rails/backs and blade bevels. Let **P** be the union of its five closed oriented boxes. `d(p,S)` is Euclidean distance to the *solid* S; points on or inside S have distance zero. Excess = `max_{p∈P} d(p,V)`; miss = `max_{p∈V} d(p,P)`. Empty datums, separate fixed hinges and the mounted clip are not part of either single jaw. Overlap among boxes in the same jaw is intentional and not counted twice.

**Fit search.** Grasper's prior ±X rails, nose, heel and neck seed the longitudinal segmentation. Two long rails and one nose preserve the void; the last two budgets were redistributed across heel/tang/lug rather than copying an undersized neck hull or filling the pin hole. Clip had four moving prior hulls (backing, two guides, tang stub), not five; one box spans the distal group while elongated flanks and a bridge cover more of the tang and lug. Scissors had three hull bands (heel / working / end), not five. Extra slots and overlapping bands were tried on both blade tapers and on the bored heel. Seed IDs and prior bounds where available are in the fragments. Local sequential linear programs first optimize centers/half-lengths/axial tilt, then all 9 rigid OBB parameters with new worst-point witnesses. A voxel field and surface/volume samples accelerate *fitting only*. [candidates.csv](candidates.csv) compares 35 tested initial or refined candidates, selected by smallest enclosed miss after enforcing excess ≤0.2 mm and, on the grasper, zero measurable window blockage. Paired grasper and clip meshes have a proper 180° Z relation; the candidate is transported but the actual right-hand solid is checked independently. The two scissors are not copies. No global optimality or impossibility is asserted.

**Proxy → visual upper bound.** Partition each complete OBB along its longest dimension. For a cell of center c and circumradius r, signed distance `s(c)` to the closed oriented frozen triangle surface gives `max(0, s(c)+r)` by 1-Lipschitz continuity, including cells inside or crossing the visual. Independently choose one actual visual triangle; distance to this convex subset is an upper bound on distance to V. Bound it over the cell by its maximum at the eight cell vertices (valid even if the chosen triangle is not nearest). The min of these upper bounds is used for pruning. Samples from the box interior/boundary and subdivision cells only establish lower bounds; they never certify a pass alone.

**Visual → union upper bound.** Clip every crossing source triangle against each box-shaped subdivision cell; also include all contained cell corners (ambiguous near-surface corners widen the upper bound only). The intersection of a closed triangular solid and a rectangular cell lies in the convex hull of the clipped boundary vertices and interior cell corners: those include all possible polyhedral extreme points. For each individual target box, distance is convex, hence ≤ its maximum over these points. Take the min of those per-box maxima to bound distance to the whole union. Split when loose: this includes seams between nearest boxes, isolated surface extrema, and an entirely interior uncovered pocket. On-surface clipped points and confirmed inside corners give feasible lower witnesses. See [bounds.py](bounds.py).

**Numerical confidence.** Calculations are double precision from the actually exported coordinates, not a CAD-to-mesh approximation claim or interval-arithmetic proof. Stop when the uncovered gap between attained and enclosing maxima is ≤0.0004 mm, with an additional 0.0000002 mm arithmetic guard on each end. Meshes are welded across GLB render seams; positive volume, one closed consistently oriented connected body and no zero-area faces are required. Independent brute-force triangle nearest distances, generalized winding and an explicit per-OBB closest-point clamp cross-check witness values and membership. The grasper projected footprint uses polygonal unions, not rasterization.

**Full travel.** Any common rigid motion T preserves `d(Tp,TV)=d(p,V)` and maps the entire source onto the posed source. Thus both extrema hold throughout each continuous signed hinge interval; this is not inferred from three pose snapshots. As a separate check both distance witnesses were re-evaluated after explicitly transforming the mesh and boxes at five angles per jaw (including the two endpoints). This does **not** certify a rotating sweep against other moving bodies or contacts with anatomy.

## Reproduce

From a checkout of the [project repository](https://github.com/changxlu/nychackathon) with the two exact Git commit objects above and a materialized grasper LFS payload (or set `GRASPER_GLB` to an external verified copy). In a new clone fetch PR 147 read-only if needed; verify the exact commit, never substitute a newer head. The two rebuilds use temporary directories. No Git writes, network calls, raw data export or Unity installation are required by the analysis scripts.

```sh
R=$(git rev-parse --show-toplevel)
J="$R/assets/instruments/qa/current-case-contact/jaw_boxes"
git -C "$R" cat-file -e '30998c5f49e178a15769e6450f820dfae67d45d1^{commit}'
git -C "$R" cat-file -e '759708f4aec2a2b7e97b97acbeb28f33fddf5df2^{commit}'
# In an isolated Python 3.13 environment: python -m pip install -r "$J/requirements.txt"
export OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1
python -B "$J/test_bounds.py"
python -B "$J/verify.py" --repo "$R"                 # all 6 jaws; fail if intervals/status disagree
```

Optional full search (not needed to check the exact published arrays): `Q=$(mktemp -d); sh "$J/search.sh" "$R" "$Q"`. It generates scratch fields, fitted alternatives and a fresh ranking; local optimizer outputs can depend on numerical library versions. Write regenerated fragments to a **scratch output folder**, not over the audit: `python -B "$J/verify.py" --repo "$R" --from-fit "$Q" --directory "$Q/rebuilt" --tool G --variants 2 2`; repeat for `--tool C --variants 2 2` and `--tool S --variants 1 4`. The four analytic regression fixtures include a sealed void inside a box, a visual with all surfaces covered but a missed solid interior, an inter-box seam, and a rotated/translated pair.

**For integration:** copy the geometry evidence if needed, not an activation rule. If zero misses matter for scoring, even the clip pair cannot establish absence of contact. For grasper/scissors and for any action-qualified bite, use the actual moving mesh (or a separately verified narrow phase) for the deciding test. Do not use a negative five-box test as an unconditional rejection: a missed visual surface may never have reached that candidate test. No claims here about tissues, forces, solver settings or clinical suitability. Untested in Unity.
