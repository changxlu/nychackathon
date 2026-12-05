# @B-William — first-contact probes

**The strict gold rule agreed with the physical reference on 286 scored shots (102 eligible, 184 incidental). It is not a whole-visual-flat detector:** on 282 comparable shots it omitted 88 real flat first contacts outside the authored patches. The spheres have radii of 1, 2 and 4 mm, not diameters. A single eligible contact is not a grasp.

## Reproduce from the extracted companion

Keep `probes/` immediately below the companion root. Supply the accepted visual independently; it is neither distributed here nor modified. From that root:

```sh
python -m venv .venv
# Activate the venv; POSIX: . .venv/bin/activate
# Windows PowerShell: .\.venv\Scripts\Activate.ps1
python -m pip install -r probes/requirements.txt
python -B probes/probe_contacts.py --visual /path/to/grasper_closed.glb --out my_probe_run
```

The test itself never accesses the network. To prepare a fully offline installation, first run `python -m pip download -r probes/requirements.txt -d wheelhouse` on a connected machine with the same Python, OS and architecture; transfer the wheelhouse and install with `python -m pip install --no-index --find-links wheelhouse -r probes/requirements.txt`. Run under normal Python, not `-O`. Tested on CPython 3.13.5 with the direct versions in `requirements.txt`. No physics engine, GPU, SciPy, R-tree or raycasting backend is needed. `--no-plot` skips Matplotlib.

`--visual` is required; `--manifest`, `--spec` and `--proxy` default relative to the script, **not** the current directory: `../grasper_contact_reference.json`, `../proxy_spec.json`, `../proxy_reference.glb`. `--out` defaults to `probes/results/` and overwrites those three reports. Use another directory to preserve the shipped baseline. The program checks the frozen visual SHA-256, the manifest's proxy/spec fingerprints and the ordered jaw mesh fingerprint. It emits results before returning a nonzero exit on unexpected scored gold errors.

| File (relative to this directory) | Purpose |
|---|---|
| `probe_contacts.py` · `ccd.py` | Shot definitions, V2 classifier, independent oracles, exact-feature sweep and self-tests |
| `plot_contacts.py` · `requirements.txt` | Headless figure and tested dependencies |
| `results/shots.jsonl` | One record per shot; occurrence, witnesses, normals, truth basis, votes, class/exclusion per target |
| `results/confusion.json` | Matrices, exclusions, status counts and hashes, overall and by mode, radius × jaw and mode × radius × jaw |
| `results/first_contact_overlay.png` | Actual GLB projections and cuts: all four patches, missed visual strips, a two-rim first hit, and an opposing jaw block |

## What was fired

**354 straight sweeps**, each replayed separately against the visual and proxy. One shot is one planned path, not one primitive, triangle or witness. Each jaw/radius has 29 isolated and 30 fully-open shots. `isolated` includes **all five pieces** of the target jaw and the full accepted target jaw mesh in its local rest frame; it does not disable neighbors within that jaw. `full_open` tests the complete instrument: both moving jaws at +25° left / −25° right about authored +X at the hinge, all fixed visual parts, all ten jaw hulls and the native analytic shaft capsule. The capsule's display tessellation is never used for contact. No intermediate or closed bilateral pose is claimed by these probes.

The four inner stations per jaw are positive/negative-X mid-rails, central heel and central nose. Other paths come from the back of a rail and the nose, both outer sidewalls, axially at the nose, down the window center and off axis, just inside/on/outside the rim, across the rim at tangent height and ±0.02 mm, and obliquely into a flat. There are deliberately omitted visual strips at both sides of both rails, the heel and the nose; competing nose/rail targets, a through-opposing-jaw shot and deliberate start overlaps are included. All fixture endpoints and actual first witnesses are in the JSONL.

Both jaws reached **all four individual gold patches at all three radii in isolation**. At full open both jaws reached both rails and the nose at every radius, and the heel at 1 mm. The 2/4 mm center-heel approaches already overlapped the other jaw at the chosen start; those are not failed classifications or a universal reachability statement.

## How first contact and labels are determined

1. **Geometry, not center rays.** Inputs are loaded unprocessed with trimesh, then rigidly transformed from authored glTF metres into millimetres. A swept-segment AABB expanded by the sphere radius discards only impossible triangles. For the rest, `ccd.py` intersects the center segment with each triangle's two radius-offset planes restricted to their projected face interiors, three finite edge cylinders and three vertex spheres. It takes the earliest admissible nonnegative feature time, then computes surface witnesses by closest point on the original triangles. The face *planes* and rounded features together describe the swept triangle; there is no step size. A closed-shell winding check plus distance detects an already embedded or touching start, even when the center is inside a solid. The shaft uses centerline-to-centerline contact with summed radii. No inflation, solver skin or contactOffset.
2. **Classifier under test.** A proxy witness is eligible only on the named owner and inside its finite V2 gold loop at the prescribed local plane. Both its triangle's outward normal and its normalized surface-to-sphere-center vector must agree with the patch's **owning jaw-local into-gap normal**: +Y left, −Y right. The selected strict numeric dot cutoff is `1 − 1e−8` (about 0.0081°); the plane and polygon-edge tolerance is `2e−6 mm`. These are reproducibility tolerances, not engine settings. A `pred_any` shot needs one qualifying incident facet; `pred_all` is logged to expose dependence on that choice. As a separate classifier on the **visual**, we test local plane and both normals without a gold polygon. None of these tests uses the query sphere center as a surface point or GLB shading normals as collision normals.
3. **Independent physical reference.** Before applying any predicate, zero-based physical triangles were labeled on the frozen, unprocessed mesh. The accepted flat paddle is faces **468–527** on each jaw (27.4060 mm²). Gold contains the two inset rail caps, heel cap and nose cap (22.4855 mm²/jaw). On both jaws: heel **68–75**, nose **61–67**; left +X / right −X rail **29–31**, left −X / right +X rail **14–16**. All other faces are incidental. These fixed ranges are in `CAPS`; the oracle does **not** read the V2 polygon, metadata triangle lists, classifier normals or predicted vote. Panel A renders these physical faces over the actual triangles. The accepted GLB SHA-256 is `742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e`. The common V1/V2 jaw-proxy fingerprint is `759a0e571457090e87598ea3287e5df1f266128c6588e6c8d8dbe4e74701be81`: name-sorted UTF-8 node name + NUL, little-endian float32 local vertex triples, uint32 face indices and float64 scene placement matrix. The submitted results were rerun on **V2**, not just checked for matching jaws.
4. **Edges are an explicit convention.** An unambiguous hit inherits its physical triangle label. For selected seams, rims and narrow strips, independent analytic fixtures distinguish a perpendicular cap contact from a tilted first contact on a shared edge. A normal shot offset by transverse distance `d` from a known top edge first meets that edge when the center height is `sqrt(r²−d²)`; the analytic audit checks both travel and physical witness against the loaded mesh within `4e−6 mm`. At the central window, the audit maximizes contact height over the independent 2-D rail bevel from `(abs(X),Y_into_gap)=(1.17,−0.22)` to `(1.50,0)` mm, including endpoints. Horizontal skims use the reciprocal radius/height relation. **214 proxy hits** received one of these closed-form checks; unit fixtures also cover isolated face, edge, vertex, tangency, true miss, start overlap, containment and capsule contacts. The exact-height lateral tangent has mixed physical labels and no unique binary oracle under this protocol: all 12 such shots are kept but not scored.
5. **Manifold bookkeeping.** Facets within `2e−8 mm` of earliest center travel are retained, first per body then across bodies. One physical witness can have a flat cap and an incidental side facet; two different bodies can also contribute distinct points. `distinct_points` merges separations below `2e−5 mm` only for counting, not voting. `witnesses[]` retains every contributing primitive face and its body-local point, separation/facet normals, into-gap dot and vote. `center_hinge_mm` uses the authored root axes but hinge origin; `sweep_fraction` is dimensionless, `travel_mm` is not time in seconds.

## Confusion and exclusions

| Prediction → reference | TP | FP | FN | TN | Scored / planned |
|---|---:|---:|---:|---:|---:|
| Strict proxy → physical gold | 102 | 0 | 0 | 184 | 286 / 354 |
| Strict proxy → complete accepted visual flat | 102 | 0 | 88 | 92 | 282 / 354 |
| Visual-plane classifier → complete accepted visual flat | 190 | 0 | 0 | 92 | 282 / 354 |
| Counterfactual proxy without separation-normal check → physical gold | 102 | **116** | 0 | 68 | 286 / 354 |

The counterfactual keeps the same first times, points, polygons and physical labels; removing only the sphere's separation-normal check creates 116 false positives. The 88 visual-flat false negatives comprise 24 outer rail strip, 24 window-side rail strip, 12 nose/window strip, 12 distal tip strip, 12 just outside the rail gold rim and 4 heel strip shots. Each is a true negative **against the intended gold target**. These are deliberately concentrated fixtures, not a surface-area estimate or a measured failure probability in use.

| Jaw | Radius (mm) | Planned | Gold TP / FP / FN / TN | Proxy vs visual TP / FP / FN / TN |
|---|---:|---:|---|---|
| Left | 1 | 59 | 18 / 0 / 0 / 30 | 18 / 0 / 16 / 14 |
| Left | 2 | 59 | 17 / 0 / 0 / 31 | 17 / 0 / 14 / 16 |
| Left | 4 | 59 | 16 / 0 / 0 / 31 | 16 / 0 / 14 / 16 |
| Right | 1 | 59 | 18 / 0 / 0 / 30 | 18 / 0 / 16 / 14 |
| Right | 2 | 59 | 17 / 0 / 0 / 31 | 17 / 0 / 14 / 16 |
| Right | 4 | 59 | 16 / 0 / 0 / 31 | 16 / 0 / 14 / 16 |

**Denominators:** On the proxy, 298 sweeps had a target first hit; 16 missed, 18 were occluded (12 by a same-jaw neighbor, 6 by the opposing jaw), and 22 began touching/overlapping. Removing the 12 mixed-label exact tangencies leaves 286 scored. On the visual, 294 had target hits, 16 missed, 20 were occluded and 24 started overlapped. Paired proxy-to-visual scoring requires an admissible first hit on *both*: 2 additional visual heel/cheek occlusions and 2 visual start overlaps are excluded. If several exclusion reasons apply, the prediction status has precedence in the summary; the two raw statuses are retained. An occluded shot reports **what it hit first**, not the hidden target or a true negative. For the named axial through-neighbor shot the continuous visual nose precedes the target positive-X mid-rail; for the intended heel strip a cheek witness below the paddle's proximal extent is a blocker.

## Read these boundary cases before choosing an engine policy

- **Window center:** a 1 mm sphere passes without contact. At R=2 mm the left proxy has two simultaneous distinct rim witnesses at `(±1.170,−0.220,13.4)` mm, each 0.811033 aligned into the gap; both are incidental. Their transverse normal components have opposite signs. Averaging them could point straight into the gap even though neither contact is gold. At R=4 mm the first witnesses move to the two top edges; the normals remain tilted. Panel C shows a section at the tested station.
- **Heel/rail seam:** `isolated/left/r2/seam_heel_rail` has one sphere separation direction (+Y), two coincident owners and four incident facets: both caps qualify, both end walls do not. `pred_any` and `pred_all` therefore disagree. A shared faceted boundary does not have a universally prescribed game-engine normal or manifold.
- **Outer rail rim:** the R=2 mm orthogonal shots at X = 1.855 / 1.865 / 1.875 mm give sphere-normal dots 1 / 1 / 0.9999875. The on-rim event has both cap and bevel facet normals; the outside event has a tilted separation even though its surface point is on the cap's perimeter. A lateral skim 0.02 mm lower gives dot 0.99; a skim 0.02 mm higher misses. Panel B shows the corresponding 20 μm omitted flat strip case at X = 1.885 mm. Relaxing the normal tolerance or using only a returned facet normal changes such labels.
- **Opposing jaw:** `full_open/left/r2/opposite_first` meets `px_right_nose` after 13.050736 mm of center travel, not the intended left rail. The accepted visual independently hits the right jaw first. Panel D projects this obstructed path; the distal part of the shaft and handle are outside the displayed crop, not excluded from the full-open collision bank.

**Limits:** stationary rigid triangles/analytic capsule and linearly moving *one* sphere; no jaw motion during a shot, sweep over all possible directions, deformation, friction, import/cooking, contact offset, physics solver, grasp or clinical test. Mirror symmetry yields matching strata; they are not independent trials. Different tolerances, cooking, manifold reduction or start conditions may change edge answers. Use the per-contact evidence; do not treat zero sampled gold errors as a general physics or gameplay guarantee.
