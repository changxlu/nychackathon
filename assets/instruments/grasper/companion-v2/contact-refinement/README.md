# Grasper contact offsets: what reaches the slab?

**@B-William — Keep 0.30 mm (0.00030 m) on each participating collider**, including the tissue slab. That is a **0.60 mm pair threshold**, not a 0.30 mm gap or a change to either solid. In all four finite-slab closures, only the two nose labels enter that threshold. Increasing each offset to 0.50 mm adds four rail labels to the distance band, but no additional rigid touch or strict rail-face closest witness. These are geometric predictions, not Unity contacts. [Per-patch evidence](patch_stops.csv)

## Closing on fixed tissue

Start at 25° per jaw and close to the distal-marker stop. The rigid, centered box is 6 mm wide × 3 mm deep, **fixed in world space at its final seating**. Each pair of entries below is **0.30 / 0.50 mm per collider**. These are opening angles *per jaw*: the larger angle happens first during closure. [Feature onsets, signed brackets and witnesses](slab_features.csv)

| Slab | Stop | First: nose gold + rim/bevel | Later: nose sidewall | Later: window lip / distal rail edge |
|---:|---:|---:|---:|---:|
| 1 mm | 1.27903° | 2.81392° / 3.83773° | 2.25106° / 3.27455° | never / 2.84195° |
| 2 mm | 2.55870° | 4.09359° / 5.11740° | 3.53073° / 4.55422° | never / 4.12162° |
| 3 mm | 3.83964° | 5.37454° / 6.39834° | 4.81167° / 5.83517° | never / 5.40257° |
| 4 mm | 5.12252° | 6.65741° / 7.68121° | 6.09454° / 7.11804° | never / 6.68544° |

- **First on closure:** no incidental feature precedes the noses. Each closest transverse chord contains strict gold-face interior, with separation along the inward face normal. Its two endpoints also belong to the non-gripping front bevel of the **same nose collider**. Thus the first feature is neither “incidental first” nor “exclusively gold.” A positive-depth bevel-interior point does not attain that first equality; such points enter immediately afterward.
- **At 0.30 mm:** the only in-band patches at **every stop** are `inner_left_nose` and `inner_right_nose`. Each nose sidewall and its distal crest enter later. Neither window lip, any rail, either heel, either neck nor the shaft enters. The dorsal back and rear bevel never enter at either offset.
- **At 0.50 mm:** both noses **plus** `inner_left_rail_xneg`, `inner_left_rail_xpos`, `inner_right_rail_xneg`, `inner_right_rail_xpos` are in-band at every stop; neither heel is. The rail minimum is **0.796805–0.799801 mm**, on its distal **edge**, not the strict face. The rail ends, their front-bevel edges, the exposed central nose/window lip, and the coincident nose/rail end-face seams arrive together later. The rail sidewalls arrive later still. Small strips of strict rail interior then lie *inside the distance band*, but are not the closest face points: the rail separation-normal dot with the gold normal is about **0.611 at first entry** and **0.022–0.089 at the stop**. Do not promote these candidates to gripping contacts. [All 64 patch/stop rows](patch_stops.csv)
- **Actual rigid touch at either offset:** only the two nose faces touch, on opposite leading slab edges. Each contact is a **2.095001 mm line**; rigid patch contact area is **0 mm² on all eight labels**. All 40 moving-solid/box intersections at the four stops had zero volume. Later feature entries are individual face-to-box distance tests, **not** additional manifold points on the nose. [Seating and volume checks](results.json)

**Insertion is a different motion.** Hold the jaws at the stop and translate the box axially from 6 mm distal to the same final seating. Here an incidental feature **does** arrive first in all eight cases: the two nose tips at local `(0, ∓0.220, 23.100)` mm, shared by distal crest, front bevel and sidewall. The first *closed* gold polygon follows **0.245–0.302 mm of insertion later** at its distal apex `(0, 0, 22.765)` mm—still an edge/vertex, not a strict face. Do not use that sequence for fixed-slab closure. [Insertion witnesses](insertion_first.csv)

## Ignored opposing jaws: diagnostic only

Ignoring the 25 opposite-jaw pairs **within the same instrument** means no mutual solver contacts or response, including below the envelope crossing. There is **no resulting motion limit or action for William**. Tissue and other instruments are not ignored. Keep zero-gap closure; do not add a stop or inflate a mesh. [All 25 pair distances at each evaluation](opposing_pairs.csv)

| Offset each | Per-jaw crossing | Minimum physical pair gap / distal-marker gap at crossing | Responsible pair |
|---:|---:|---:|---|
| 0.30 mm | **6.150640°** | **0.600000 / 4.800000 mm** | `px_left_heel` ↔ `px_right_heel` |
| 0.50 mm | 18.400744° | 1.000000 / 14.141629 mm | `px_left_neck` ↔ `px_right_neck` |

For 0.30 mm, `min gap − 0.600 mm` is **−0.000062197 mm at 6.15°**, **+0.000909553 mm at 6.16°**. Thus **6.15° is the rounded crossing; 6.16° is the first *strictly clear* hundredth**. The old 6.25° was just the first clear quarter-degree sample. The [JSON](results.json) also records signed evaluations exactly 0.01° below/above each estimated crossing and the tighter sign bracket.

## Reproduce / untested

From the companion-v2 root, use normal Python (not `-O`) and an empty output directory:

```sh
out=$(mktemp -d)
python -B contact-refinement/refine.py --out "$out"
python -B contact-refinement/audit.py --out "$out"
```

Tested: Python 3.13.5, NumPy 2.5.5, SciPy 1.18.1, Shapely 2.2.0, manifold3d 3.5.5. `audit.py` needs only Python’s standard library. See [method, optional historical hashes and file map](METHOD.md). **Not tested in Unity:** cooking, actual contact counts/selection and normals, callbacks, dynamics, deformation, force, or grasp success. Gold labels and face groups are metadata, never additional colliders.
