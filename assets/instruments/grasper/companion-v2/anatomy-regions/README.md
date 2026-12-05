# Gallbladder thirds: native classifier and finite-jaw limits

**geometric estimate, not anatomically verified**

@B-William: use [`gallbladder_regions.json`](../gallbladder_regions.json) to label a point **already known to belong to the gallbladder**, not to authorize a grasp. @A-Chang: a reviewed same-frame cystic-duct junction and regional annotations could confirm or overturn the end assignment. Both [case 001's labels][M1] and [case 002's labels][M2] contain just the liver and gallbladder; neither identifies a hilum, neck, fundus boundary or Hartmann pouch.

## Verified offline — six segment results

**Neither tool opening nor one usable cap describes a whole third.** The table gives the largest **sampled full-contour minimum Feret width** in each third, not a continuum maximum or a wall thickness. All six peaks exceed the **19.242 mm** maximum eligible opposed span at ±25°; the **18.933 mm** distal marker is slightly proximal to that maximum. The two angles beside each peak are *mathematical equivalents*, marker first / farthest eligible second. **Every pair exceeds the 25° per-jaw limit; none is a realizable full-section fit.** Even extrapolating the ideal wedge cannot fit these peak contours: each is thicker in its thinnest direction than the maximum possible usable projected jaw length, 19.965 mm. [Section data](stations.csv) · [jaw geometry](../anatomy/METHODS.md) · [six numeric rows](segments.csv).

A **whole** result brackets one transverse contour; a **local** result brackets a chord at its margin. “Entry” includes a clear static endpoint **and** a continuously clear 100 mm straight approach for all five rigid parts against both registered organs. Angles in the last two columns are the *lowest successful angles actually replayed* for each listed placement on a 0.25° grid, not globally necessary minima. “None” means no success in this search. [Original 25° pose search](../anatomy/pose_search.csv) · [opening replays](pose_openings.json).

| Case · geometric third | Largest sampled minimum width @ station | Equivalent per jaw: marker / eligible | Whole section: static vs entry | Local margin: static vs entry |
|---|---:|---:|---|---|
| [001][G1] · fundus | 27.64 mm @ S33 | 38.09° / 37.37° | **Entry:** S1/S2 21.25°, S3 24°. **Static only:** S4 24.75°; liver blocks entry. S5 at 25°: jaws clear GB only. | **Entry:** S10 20°, S25 21.25°. [Replay](pose_openings.json) |
| [001][G1] · body | 30.97 mm @ S56 | 43.72° / 42.85° | None; every sampled body contour exceeds the widest eligible span. | **Entry:** S50 24.5°. [Replay](pose_openings.json) |
| [001][G1] · neck-side | 30.26 mm @ S67 | 42.49° / 41.66° | None; S98/S99 fit the ideal 2-D gap but not the sampled 3-D jaws. | **Entry:** S75 23.5°, S90 23.25°. [Replay](pose_openings.json) |
| [002][G2] · fundus | 25.71 mm @ S31 | 35.03° / 34.39° | None; S1 and S2 fit the ideal projection, but no finite whole bracket was found. | **Entry:** S10 20.5°, S25 24.75°. [Replay](pose_openings.json) |
| [002][G2] · body | 32.27 mm @ S64 | 46.08° / 45.13° | None; every sampled body contour exceeds the widest eligible span. | S50: GB-only from 17.5°; **no** two-organ static fit or entry found. [Replay](pose_openings.json) |
| [002][G2] · neck-side | 32.31 mm @ S71 | 46.16° / 45.21° | S99: GB-only at 25°; **no** two-organ static fit or entry found. | GB-only S75 21.25°, S90 20.5°; **no** two-organ static fit or entry found. [Replay](pose_openings.json) |

At [001][G1] S4, the retained 24.75° and 25° endpoints clear, but the left and right jaws intersect the [registered liver][L1] at 50 and 12.5 mm retraction respectively; this is a measured blocked path, not merely an untested entry. At [002][G2] S1 a 6.26 × 13.13 mm contour passes the ideal projection: **all 102** witnessed two-jaw candidates tested at 25° nevertheless overlap the gallbladder. At S99 the retained 25° whole bracket clears the GB but overlaps the [liver][L2] by **77.01 mm³ per jaw**; at S50 the 25° local bracket overlaps it by **7.51 / 23.00 mm³**. [Original solid tests](../anatomy/case_fit.json) · [angle tests](pose_openings.json).

## Why label the low end “fundus”?

The generic [anatomy reference][ANAT] describes a rounded fundus projecting beyond the liver margin and a neck tapering toward the cystic duct. Here, these are **competing geometric cues**, not a landmark detector. Distances below are measured to the actual same-case liver **triangles**; a negative signed distance means inside the unrepaired liver solid. “Exposed” means outside and more than 2 mm from that surface. It is **not** an attachment or histological classification. [Native measurements and endpoint pairs](../gallbladder_regions.json).

| Equal windows, low end → high end | Width / taper evidence | Liver evidence | Interpretation |
|---|---|---|---|
| [001 GB][G1] + [liver][L1] | First 20% inward: mean minimum width **14.36 / 18.85 mm**, mean section area **188 / 345 mm²**, width growth **0.78 / 0.94 mm per inward percentage point**. | 20% contour samples: **95.3% / 83.4% exposed**; median signed distances **+10.02 / +5.95 mm**. Native 20%-cap liver overlap **0 / 1.28 mm³**. Actual tips reverse the distance ranking (**+10.31 / +11.36 mm**). | **Weak, mixed.** Lower pole is anterior/inferior and its neighborhood is more exposed, but both ends are mostly outside and the higher end is bulkier. Lower is an operational candidate, not a confirmed fundus. |
| [002 GB][G2] + [liver][L2] | S1 vs S99: **6.26 / 5.58 mm** and **63.6 / 27.5 mm²**. But over the first 20% the means are **17.10 / 22.85 mm**, growth rates **0.80 / 1.31 mm per inward percentage point**: the upper end flares faster and is bulkier on average. | 20% contours: **66.4% / 0% exposed**, **33.6% / 100% within 2 mm** of liver. Actual tips **+5.90 / −0.23 mm**. Native 20%-cap overlap **13.07 / 69.69 mm³** (0.34% / 1.33% of cap volume). | **Strong exposure difference; moderate geometric hypothesis only.** Low projects inferiorly and is freer; very near-tip width favors low, neighborhood width favors high. The upper surface hugs the registered liver, but this is not an observed hilum or a duct junction. |

Check against a narrower window: the mean low/high widths at the first 10% are **10.59 / 14.13 mm** for [001][G1] and **13.15 / 16.42 mm** for [002][G2]; matching arc-length sample medians to their respective [001 liver][L1] and [002 liver][L2] are **+9.79 / +7.16 mm** and **+5.67 / −0.04 mm**. Each 10%/20% result uses 960/1,920 samples per end: 96 equally spaced perimeter midpoints on each matched station, equally weighted by station, not a 3-D area fraction. Cap volumes use closed-solid clipping/Boolean intersection instead. Whole-organ GB/liver overlap is **22.44 / 186.06 mm³**; all native components were retained, including three in case 002's liver. Small signed distances near zero are segmentation-sensitive. [Evidence by window](../gallbladder_regions.json).

## Place a known gallbladder point into a third

Use native **right-handed glTF scene metres**, `(right, superior, −anterior)`; keep GB and liver in their original shared **within-case** frame. Do not apply a new per-organ origin or a second engine reflection. Each region origin `O` is the low supporting plane's intersection with the principal line through the solid centroid, **not necessarily a surface point**. Each exact extreme surface vertex and its actual nearest liver point are recorded separately under `orientation_evidence.ends`. [Source case builder][BUILD] · [native frame and planes](../gallbladder_regions.json).

| Case | `O` (native m, rounded) | Unit long axis `a` (increasing S) | Offsets from O: first cut / second cut / end (m) |
|---|---|---|---|
| [001][G1] | (0.014613, −0.010681, −0.027361) | (−0.445446, 0.325686, 0.833970) | 0.0204822 / 0.0409644 / 0.0614466 |
| [002][G2] | (0.005817, −0.028748, −0.000016) | (−0.197290, 0.980344, 0.001281) | 0.0182521 / 0.0365042 / 0.0547563 |

Calculate `t = dot(p − O, a)` in metres; use the full-precision cut offsets from the [classifier](../gallbladder_regions.json). Snap to a cut if within `1e-12 m` solely for numerical roundoff. Then `[0, L/3)` is **fundus**, `[L/3, 2L/3)` is **body**, `[2L/3, L]` is **neck-side**. Outside `[0,L]` gives `outside_axial_extent`, not a clamped end label. Equalities at the first/second interior cuts go to body/neck-side respectively. The supporting planes are `dot(a,p) = d`; `point_m`, `unit_normal`, and `dot_normal_point_m` specify each plane independently. `S = 100 t / L`. Plane classification does **not** itself check that a point is on/in the organ. See the executable [`classify_axial`](build_regions.py).

## How the opening was estimated and tested

1. **Sampled width screen.** Slice at S1…S99, the 1–99% integer stations of each longitudinal extent (33 stations per third). All yield one closed contour. Width is the exact minimum projection width of that polygon's convex hull (edge normals), not its maximum chord. Maxima in the table are exact **among those 33 measurements**, not at all possible locations between stations or on oblique planes. For a width `w`, the equivalent per-jaw angle is `asin(w/(2d))` in degrees; `d = 22.4 mm` at the marker or `22.765 mm` at the furthest eligible point. Passing this distal-width screen is **not** sufficient for a real fit. [Native width records](stations.csv) · [source method](../anatomy/METHODS.md).
2. **Ideal tapered wedge, independent of actual surfaces.** With tool X normal to the section, solve for all in-plane bearings and translations inside `|Y| ≤ Z tan θ` with `2.8 cos θ ≤ Z ≤ 22.765 cos θ` (mm). Use the most generous allowed seating by placing the furthest contour point at the distal plane; eliminate lateral translation by intersecting all vertex offset intervals. For fixed θ, convex-hull support vertices change only at edge-normal events; solve continuous yaw between events. Bound the first feasible θ by interval subdivision using an *enlarged* wedge that covers all θ in each interval; **do not** assume monotonicity because useful depth contracts. Since end width ≤`2 × 22.765 sin θ` and depth ≤`19.965 cos θ`, the minimum caliper supplies immediate angular bounds; otherwise check the relaxed envelope. `ideal_lower_deg` and `ideal_witness_deg` bracket the ideal onset; `null`/`impossible_any_angle_*` is not zero degrees. Extrapolated angles are diagnostic only, never usable above 25°. Full precision and proof method are in [stations.csv](stations.csv) and [wedge.py](wedge.py).
3. **Actual finite jaws.** The original [frozen 25° search](../anatomy/pose_search.csv) covered 46 case/station/scope combinations and 11,454 witnessed two-jaw solid tests. This addendum separately replayed its **16 retained** 3-D placements at `0°, 0.25°, …, 25°` (1,616 angle trials). For whole sections, hold the hinge/bearing fixed and recheck the entire contour; for local margins, hold bearing and the 22.1 mm nose-line midpoint fixed so the target chord does not slide along the organ. Require ≥2 gold patch-pair IDs with positive entry/exit clearances and a chord ≥1 mm; local replays must include that anchored nose witness. Test actual jaw solids, then the other three complete tool parts and a separate 100 mm open straight sweep against both organs, with the [prior solid tolerances and entry certificates](../anatomy/METHODS.md). No broader pose search at sub-25° was performed. In the CSV `gb_only` means *ignoring liver*, not necessarily exclusive of a two-organ pass. Empty cells mean no qualifying result was demonstrated; not a zero-degree requirement. [Per-angle states and example certificates](pose_openings.json).
4. **Four bounds and outcomes for one section.** [001][G1] S3: **8.35 mm** gives **10.57°** at the farthest eligible point; the best ideal transverse wedge requires **13.377–13.381°**; the retained orientation/hinge alone imposes **15.54°** before testing either finite jaw; the first demonstrated five-part clear entry in that family is **24°**. For [002][G2] S1 the ideal onset is **11.293–11.301°** yet no finite whole bracket appeared in the original 25° search. Per-pose `necessary_target_lower_bound_deg` is only a necessary 2-D or anchored-chord bound. A grid's first successful angle is a **demonstrated upper bound on the true minimum for that family**, not a surgical setting or proof smaller untargeted poses fail. [Station bounds](stations.csv) · [pose bounds and replays](pose_openings.json).

## Untested in Unity / clinical limits

No Unity scene was opened or modified. Import reflections, cooked shapes, collision margins, contact callbacks, continuous collision detection and grasp/closure behavior remain untested. A positive tissue chord has clearance at both ends: it is **not bilateral contact, compression, retention, or an operative grasp recommendation**. Tests use rigid segmentations of two organs and one straight approach; no model of the abdominal wall, port, other adjacent tissue, wall layer, fold or forces was tested. The labels are not reviewed anatomical regions, a diagnosis or evidence for presence/absence of Hartmann's pouch. [Scope of the source segmentation][PIPE] · [finite-test limitations](../anatomy/METHODS.md).

## Reproduce and verify

Use Python and the versions in the [root JSON](../gallbladder_regions.json). Provide both pinned manifests and all four native GLB payloads, not LFS pointers; also supply the accepted `grasper_closed.glb` separately. The root JSON includes expected `SHA-256` for every source file **before and after**, including [001 GB][G1], [001 liver][L1], [001 manifest][M1], [002 GB][G2], [002 liver][L2], [002 manifest][M2] and the read-only original pose/section inputs. No source organ, manifest or accepted tool is distributed here. Attribution: derived numerical analysis of the [TotalSegmentator v2 dataset][DATA] ([CC BY 4.0][CC]); original meshes unchanged.

```sh
# Run from companion-v2. CASE_ASSET_ROOT contains case_001/ and case_002/.
# RESULTS_DIR must be a new or empty folder OUTSIDE companion-v2 and the case inputs.
OPENBLAS_NUM_THREADS=1 python -B anatomy-regions/build_regions.py \
  --assets "$CASE_ASSET_ROOT" --visual "$ACCEPTED_GLB" --out "$RESULTS_DIR"
OPENBLAS_NUM_THREADS=1 python -B anatomy-regions/validate_regions.py \
  --assets "$CASE_ASSET_ROOT" --visual "$ACCEPTED_GLB" --results "$RESULTS_DIR"
```

**Validation run:** two independent builds yielded byte-identical root JSON, station CSV, six-row segment CSV and pose sweep JSON. The independent [validator](validate_regions.py) checked all 12 pinned inputs, four extreme/closest-liver point pairs, both axes by signed tetrahedral integration, endpoint/tie classification, all 198 section widths and all 1,616 replay records. A 0.25° independent yaw grid differed from the calculated minimum caliper by at most **0.026410 mm** and from the event-based 25° wedge slack by at most **0.026478 mm**. All 18 finite extrapolated-or-valid ideal onset witnesses fit; the widest lower/upper bracket was **0.024662°**. [Numerical outputs](stations.csv) · [opening replays](pose_openings.json).

[G1]: https://media.githubusercontent.com/media/changxlu/nychackathon/685fc948f9b03047f36ff7ca0f9298aaa194be36/assets/case_001/gallbladder.glb
[L1]: https://media.githubusercontent.com/media/changxlu/nychackathon/685fc948f9b03047f36ff7ca0f9298aaa194be36/assets/case_001/liver.glb
[M1]: https://github.com/changxlu/nychackathon/blob/685fc948f9b03047f36ff7ca0f9298aaa194be36/assets/case_001/manifest.json
[G2]: https://media.githubusercontent.com/media/changxlu/nychackathon/685fc948f9b03047f36ff7ca0f9298aaa194be36/assets/case_002/gallbladder.glb
[L2]: https://media.githubusercontent.com/media/changxlu/nychackathon/685fc948f9b03047f36ff7ca0f9298aaa194be36/assets/case_002/liver.glb
[M2]: https://github.com/changxlu/nychackathon/blob/685fc948f9b03047f36ff7ca0f9298aaa194be36/assets/case_002/manifest.json
[BUILD]: https://github.com/changxlu/nychackathon/blob/685fc948f9b03047f36ff7ca0f9298aaa194be36/pipeline/build_case.py
[PIPE]: https://github.com/changxlu/nychackathon/blob/685fc948f9b03047f36ff7ca0f9298aaa194be36/pipeline/README.md
[ANAT]: https://pmc.ncbi.nlm.nih.gov/articles/PMC11229944/
[DATA]: https://zenodo.org/records/10047292
[CC]: https://creativecommons.org/licenses/by/4.0/
