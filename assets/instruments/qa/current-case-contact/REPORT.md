# Instrument fit and contact audit

**For William · simulated rigid geometry only. No Unity changes.**

Case and runtime audit: [`69cc63df7d9c3062cb56e4356f3798248b5ec2ac`](https://github.com/changxlu/nychackathon/commit/69cc63df7d9c3062cb56e4356f3798248b5ec2ac); publication parent: `69cc63df7d9c3062cb56e4356f3798248b5ec2ac`. Instrument-only baseline: `30998c5f49e178a15769e6450f820dfae67d45d1`. Pinned selections: [#139](https://github.com/changxlu/nychackathon/pull/139) `d1006894`, [#144](https://github.com/changxlu/nychackathon/pull/144) `e1c85672`, [#147](https://github.com/changxlu/nychackathon/pull/147) `759708f4`. Replays refer to immutable SHAs, not moving PR heads. [#159](https://github.com/changxlu/nychackathon/pull/159) changed the case inputs; the old case clearances must not be applied here.

**Moving main:** [ec7a921d](https://github.com/changxlu/nychackathon/commit/ec7a921d7508d8082020beb5c477033e4f94e505) was observed separately. Neither case asset tree nor the instrument asset tree changed since the freeze. The generated session and scoring changed; the full audit was not rerun there. Do not transfer the frozen session’s findings or timestamps to the newer build.

## What William can use

Individual target placements meeting measured engagement and other-critical clearance: hook **22/24**, clip_applier **12/12**, scissors **4/4**. These are candidates for review, not gameplay or clinical clearances. ([placement evidence](case_fit/README.md))

- `case_001 / clear_triangle / 4 back`: rim-to-authored-wall distance 1.22809 mm exceeds the 0.002 mm registration tolerance; no other-critical hit in the displayed diagnostic pose. No successful approach is claimed. ([placement evidence](case_fit/README.md))
- `case_001 / clear_triangle / 5 back`: rim-to-authored-wall distance 1.92064 mm exceeds the 0.002 mm registration tolerance; no other-critical hit in the displayed diagnostic pose. No successful approach is claimed. ([placement evidence](case_fit/README.md))

**Recommendation.** Keep all four sidecars disabled. All 40 selected paths clear every other critical wall. Use only the 38 qualifying poses as offline starting points. Reseat and recheck the two off-wall hook stations before using them as fat-contact targets. For William’s bite or blocker logic, confirm any broad-phase candidate against the actual moving geometry; neither a missed jaw-box contact nor capsule overlap is a scoring verdict. ([placement evidence](case_fit/README.md))

The tightest qualifying approach is the middle case_004 duct clip (slot 1, s=0.3869), 1.015–1.086 mm to the right hepatic artery. This is a selected rigid-path interval, not a practical operating margin. ([placement evidence](case_fit/README.md))

## Individual targets and nearest clearances

Distances in mm; each interval encloses the minimum along the tested approach and, for jawed tools, closure. Tool +Z is the inward unit vector in right-handed case space; roll is in degrees. A diagnostic direction is **not** a working approach. CD = cystic duct; CA = cystic artery; CBD = common bile duct; CHD = common hepatic duct; RHA = right hepatic artery. “Target” excludes the intended structure from the other-critical comparison. ([full-precision matrix](case_fit/per_structure.csv))

### case_001 · [matrix](case_fit/per_structure.csv)

| Tool / step | Slot / face / s | Outcome | +Z (x, y, z); roll | CD | CA | CBD | CHD | RHA |
|---|---|---|---|---:|---:|---:|---:|---:|
| hook / clear_triangle | 0 / front / 0.1 | candidate | (-0.637, +0.245, +0.731); 0° | 3.485–3.564 | 4.430–4.523 | 27.055–27.122 | 18.260–18.347 | 12.493–12.550 |
| hook / clear_triangle | 0 / back / 0.1 | candidate | (-0.006, -0.853, -0.522); 0° | 5.466–5.526 | 5.299–5.394 | 27.898–27.995 | 8.752–8.849 | 10.147–10.232 |
| hook / clear_triangle | 1 / front / 0.26 | candidate | (+0.003, -0.782, +0.623); 270° | 2.810–2.892 | 4.724–4.806 | 23.550–23.645 | 14.353–14.445 | 4.178–4.275 |
| hook / clear_triangle | 1 / back / 0.26 | candidate | (-0.942, -0.106, -0.317); 90° | 5.329–5.403 | 5.333–5.430 | 25.886–25.932 | 13.526–13.586 | 9.481–9.546 |
| hook / clear_triangle | 2 / front / 0.42 | candidate | (+0.003, -0.782, +0.623); 180° | 4.662–4.702 | 7.451–7.545 | 20.288–20.383 | 12.213–12.309 | 3.747–3.837 |
| hook / clear_triangle | 2 / back / 0.42 | candidate | (-0.649, -0.242, -0.722); 90° | 5.364–5.442 | 6.270–6.347 | 22.014–22.081 | 10.017–10.085 | 5.825–5.898 |
| hook / clear_triangle | 3 / front / 0.58 | candidate | (+0.006, -0.366, +0.930); 90° | 7.561–7.659 | 8.152–8.223 | 13.773–13.860 | 9.215–9.289 | 7.657–7.723 |
| hook / clear_triangle | 3 / back / 0.58 | candidate | (-0.003, +0.782, -0.623); 180° | 4.095–4.189 | 6.564–6.658 | 19.694–19.778 | 7.390–7.459 | 3.302–3.395 |
| hook / clear_triangle | 4 / front / 0.74 | candidate | (+0.006, +0.853, +0.522); 0° | 8.196–8.267 | 8.492–8.586 | 13.389–13.480 | 8.179–8.249 | 7.592–7.658 |
| hook / clear_triangle | 4 / back / 0.74 | **diagnostic only** | (-0.008, -0.318, -0.948); 0° | 5.894–5.961 | 7.962–8.052 | 18.061–18.137 | 5.298–5.385 | 2.552–2.614 |
| hook / clear_triangle | 5 / front / 0.9 | candidate | (-0.637, +0.245, +0.731); 180° | 6.391–6.464 | 9.307–9.408 | 10.375–10.433 | 5.129–5.188 | 7.603–7.686 |
| hook / clear_triangle | 5 / back / 0.9 | **diagnostic only** | (-0.006, -0.853, -0.522); 0° | 7.988–8.042 | 9.780–9.837 | 15.815–15.892 | 3.610–3.689 | 2.460–2.531 |
| clip_applier / clip_duct | 0 / — / 0.1658 | candidate | (+0.261, +0.915, -0.309); 168° | target | 8.095–8.195 | 18.243–18.331 | 12.893–12.987 | 8.067–8.136 |
| clip_applier / clip_duct | 1 / — / 0.3618 | candidate | (+0.415, +0.862, -0.292); 12° | target | 8.638–8.711 | 13.536–13.634 | 8.533–8.614 | 4.424–4.513 |
| clip_applier / clip_duct | 2 / — / 0.5126 | candidate | (+0.366, +0.905, +0.216); 0° | target | 7.703–7.771 | 10.873–10.970 | 5.078–5.162 | 1.682–1.735 |
| clip_applier / clip_artery | 0 / — / 0.2312 | candidate | (-0.816, -0.546, +0.190); 12° | 6.205–6.280 | target | 28.204–28.298 | 16.055–16.150 | 11.729–11.815 |
| clip_applier / clip_artery | 1 / — / 0.5075 | candidate | (-0.592, -0.765, -0.254); 192° | 6.902–6.994 | target | 25.077–25.173 | 9.073–9.167 | 6.827–6.902 |
| clip_applier / clip_artery | 2 / — / 0.7136 | candidate | (-0.426, -0.876, -0.228); 192° | 7.172–7.256 | target | 22.077–22.152 | 3.457–3.557 | 2.888–2.985 |
| scissors / divide_duct | 0 / — / 0.2663 | candidate | (+0.379, +0.159, +0.912); 168° | target | 4.835–4.928 | 12.471–12.566 | 10.640–10.737 | 5.277–5.371 |
| scissors / divide_artery | 0 / — / 0.3719 | candidate | (+0.236, +0.083, +0.968); -12° | 3.552–3.647 | target | 21.314–21.406 | 13.697–13.795 | 8.276–8.371 |

### case_004 · [matrix](case_fit/per_structure.csv)

| Tool / step | Slot / face / s | Outcome | +Z (x, y, z); roll | CD | CA | CBD | CHD | RHA |
|---|---|---|---|---:|---:|---:|---:|---:|
| hook / clear_triangle | 0 / front / 0.1 | candidate | (+0.929, +0.130, +0.345); 270° | 4.559–4.653 | 4.376–4.473 | 6.416–6.512 | 8.736–8.827 | 10.034–10.132 |
| hook / clear_triangle | 0 / back / 0.1 | candidate | (-0.929, -0.130, -0.345); 0° | 3.129–3.144 | 4.997–5.092 | 25.221–25.282 | 16.595–16.692 | 11.046–11.099 |
| hook / clear_triangle | 1 / front / 0.26 | candidate | (-0.022, -0.332, +0.943); 180° | 6.115–6.178 | 5.969–6.041 | 21.724–21.820 | 12.660–12.755 | 8.214–8.308 |
| hook / clear_triangle | 1 / back / 0.26 | candidate | (-0.929, -0.130, -0.345); 180° | 3.115–3.158 | 4.853–4.948 | 24.385–24.389 | 11.596–11.693 | 6.442–6.495 |
| hook / clear_triangle | 2 / front / 0.42 | candidate | (-0.010, +1.000, -0.010); 0° | 5.383–5.477 | 6.967–7.056 | 19.803–19.896 | 10.602–10.662 | 5.821–5.873 |
| hook / clear_triangle | 2 / back / 0.42 | candidate | (-0.929, -0.130, -0.345); 90° | 2.854–2.938 | 6.553–6.647 | 23.142–23.157 | 11.248–11.347 | 6.612–6.669 |
| hook / clear_triangle | 3 / front / 0.58 | candidate | (-0.022, +0.871, +0.491); 270° | 7.520–7.606 | 7.421–7.520 | 17.595–17.690 | 7.755–7.828 | 3.717–3.770 |
| hook / clear_triangle | 3 / back / 0.58 | candidate | (-0.621, -0.276, -0.734); 180° | 2.639–2.706 | 6.840–6.915 | 21.346–21.406 | 7.404–7.468 | 5.152–5.219 |
| hook / clear_triangle | 4 / front / 0.74 | candidate | (-0.029, +0.352, +0.936); 180° | 7.439–7.485 | 10.184–10.262 | 15.082–15.176 | 5.125–5.219 | 2.726–2.732 |
| hook / clear_triangle | 4 / back / 0.74 | candidate | (+0.022, -0.871, -0.491); 270° | 2.632–2.707 | 7.294–7.363 | 19.140–19.231 | 7.137–7.215 | 5.337–5.405 |
| hook / clear_triangle | 5 / front / 0.9 | candidate | (-0.010, +1.000, -0.010); 0° | 6.491–6.581 | 11.924–11.977 | 12.362–12.456 | 3.090–3.161 | 3.264–3.323 |
| hook / clear_triangle | 5 / back / 0.9 | candidate | (+0.010, -1.000, +0.010); 0° | 2.549–2.606 | 10.587–10.685 | 16.744–16.799 | 4.810–4.904 | 5.164–5.256 |
| clip_applier / clip_duct | 0 / — / 0.1759 | candidate | (-0.185, +0.067, -0.980); 192° | target | 5.851–5.946 | 14.228–14.327 | 8.689–8.766 | 3.782–3.882 |
| clip_applier / clip_duct | 1 / — / 0.3869 | candidate | (+0.491, +0.513, -0.704); 12° | target | 8.240–8.314 | 11.852–11.946 | 4.272–4.366 | 1.015–1.086 |
| clip_applier / clip_duct | 2 / — / 0.5427 | candidate | (+0.410, +0.592, -0.694); 180° | target | 11.780–11.853 | 9.667–9.762 | 1.367–1.461 | 2.946–3.034 |
| clip_applier / clip_artery | 0 / — / 0.206 | candidate | (-0.890, +0.145, +0.433); -12° | 4.247–4.315 | target | 23.899–23.992 | 13.783–13.877 | 8.060–8.144 |
| clip_applier / clip_artery | 1 / — / 0.4925 | candidate | (-0.857, -0.053, +0.512); 12° | 5.631–5.718 | target | 23.709–23.794 | 11.224–11.305 | 5.391–5.480 |
| clip_applier / clip_artery | 2 / — / 0.7035 | candidate | (+0.410, +0.039, -0.911); -12° | 2.633–2.728 | target | 22.769–22.868 | 8.503–8.579 | 2.873–2.951 |
| scissors / divide_duct | 0 / — / 0.2814 | candidate | (+0.374, +0.601, +0.706); 168° | target | 3.538–3.638 | 9.448–9.543 | 7.449–7.549 | 1.720–1.817 |
| scissors / divide_artery | 0 / — / 0.3467 | candidate | (+0.474, +0.088, +0.876); -12° | 2.383–2.480 | target | 14.088–14.183 | 7.857–7.957 | 3.271–3.370 |

## Hook: continuous same-face sweeps

These four independent fixed frames are not interpolations of individually selected station orientations. A positive critical-wall clearance does not prove contact with fat, division or energy delivery. Entry is included. ([sweep receipts](case_fit/HOOK_LINKS.md))

| Case / face | Inward +Z; roll | Controlling link and structure | Min bracket (mm) |
|---|---|---|---:|
| case_001 / front | (+0.003, -0.782, +0.623); 180° | same_face_link 0→1, cystic_duct (lowest lower bound) | 2.781–2.806 |
| case_001 / back | (-0.008, -0.318, -0.948); 270° | same_face_link 4→5, right_hepatic_artery (lowest lower bound) | 2.301–2.327 |
| case_004 / front | (-0.029, +0.352, +0.936); 180° | same_face_link 4→5, right_hepatic_artery (lowest lower bound) | 2.706–2.730 |
| case_004 / back | (+0.010, -1.000, +0.010); 0° | same_face_link 4→5, cystic_duct (lowest lower bound) | 2.541–2.567 |

For case_001 back 4→5, the full-hook/artery bracket is 2.301–2.327 mm. A link can clear the critical walls while failing intended tissue contact; 20/20 positive links do not establish resection. ([sweep receipts](case_fit/HOOK_LINKS.md))

## Jaw volumes: both directions matter

All bounds in mm against the full visual; excess is proxy→visual, miss is visual→proxy. Geometry target: both directions ≤0.200 mm. Five or fewer oriented boxes per moving hinge frame. A geometric pass is not permission to score. ([directed-distance bounds](jaw_boxes/README.md))

| Tool / jaw | Boxes | Full motion (°) | Excess max bracket (mm) | Miss max bracket (mm) | Both ≤0.200? |
|---|---:|---|---:|---:|---|
| grasper / `grasper_jaw_left` | 5 | 0→25 | 0.19748–0.19789 | 0.77976–0.78015 | no |
| grasper / `grasper_jaw_right` | 5 | 0→-25 | 0.19748–0.19789 | 0.77976–0.78015 | no |
| clip_applier / `clip_applier_jaw_left` | 5 | 0→7.5 | 0.19708–0.19748 | 0.19806–0.19837 | yes |
| clip_applier / `clip_applier_jaw_right` | 5 | 0→-7.5 | 0.19708–0.19748 | 0.19806–0.19837 | yes |
| scissors / `scissors_jaw_left` | 5 | 0→-22 | 0.19621–0.19662 | 0.30568–0.30608 | no |
| scissors / `scissors_jaw_right` | 5 | 0→22 | 0.19452–0.19493 | 0.25456–0.25490 | no |

Grasper window: grasper_jaw_left: 32.302612 mm² open; 0 mm² blocked; grasper_jaw_right: 32.302612 mm² open; 0 mm² blocked. ([directed-distance bounds](jaw_boxes/README.md))

## Capsule sweep candidates

Each closed-root capsule is tied to its specified rigid part or moving node. Enclosure and slack are separate tests. These are broad-phase candidates only, not standalone blockers. ([enclosure and slack proof](capsules/README.md))

| Tool / part | Motion attachment | Underreach (mm) | Max excess bracket (mm) | Enclosure + ≤0.300 mm slack? |
|---|---|---:|---:|---|
| grasper / shaft | rigid / root | 0.00000 | 1.856–1.924 | no |
| grasper / left_jaw | grasper_jaw_left | 0.00000 | 2.343–2.418 | no |
| grasper / right_jaw | grasper_jaw_right | 0.00000 | 2.343–2.418 | no |
| hook / shaft | rigid / root | 0.00000 | 2.517–2.592 | no |
| hook / bend | rigid / root | 0.00000 | 2.277–2.349 | no |
| clip_applier / shaft | rigid / root | 0.00000 | 2.309–2.383 | no |
| clip_applier / left_jaw | clip_applier_jaw_left | 0.00000 | 1.443–1.517 | no |
| clip_applier / right_jaw | clip_applier_jaw_right | 0.00000 | 1.443–1.517 | no |
| scissors / shaft | rigid / root | 0.00000 | 1.671–1.746 | no |
| scissors / left_blade | scissors_jaw_left | 0.00000 | 1.862–1.938 | no |
| scissors / right_blade | scissors_jaw_right | 0.00000 | 1.414–1.490 | no |

## Verified offline

- 40 individual targets and 184 other-critical rows; 2016 screened orientations. Two distance kernels compared 264 selected-phase witnesses and 312 terminal snapshots. See `case_fit/independent_checks.json` for the scope of the independence check. ([independent checks](case_fit/independent_checks.json))
- 100 hook-link/structure rows plus 20 entry/structure rows. See `case_fit/hook_links.csv`, `case_fit/HOOK_LINKS.md` and `case_fit/PIN_CHANGE.md`. Nonqualifying stations are not relabeled as successful cuts or dissection. ([link bounds](case_fit/hook_links.csv))
- Jaw/capsule evidence, named moving-node bindings and visual locks: `jaw_boxes/{grasper,clip_applier,scissors}.json`, `capsules/{grasper,hook,clip_applier,scissors}.json` and `check_sidecars.py`. Exact boxes, capsule endpoints/radii and movement mappings live in `assets/instruments/{grasper,hook,clip_applier,scissors}/collision_audit.json`; all four are disabled. ([sidecar check](check_sidecars.py))
- Historical per-suite outcomes, non-reproduced or substituted checks and their scope: `legacy/README.md`, `legacy/results.json` and `legacy/REPRODUCE.md`. An owner test without its required immutable input cannot be reported as a pass. ([legacy exclusions](legacy/README.md))

## Historical runs: kept separate

All 43 input files were byte-verified; fourteen numerical family receipts matched a second clean run. The pinned runtime-source checks passed 45 step-checker unit tests and 38 static grasper-host tests (83 total). At the four separate fixed-root legacy scissors examples, both blades crossed their intended targets but the stock probe missed by 0.953–1.704 mm. The twelve current authored clip targets are not the four separate legacy paired-metal examples, which depend on excluding modeled fat. ([historical receipts and exclusions](legacy/README.md))

The 69cc synthetic session passed schema validation but produced two same-frame division errors and a task-end warning in the step checker. Neither those errors nor their timing are asserted for later main. The original #147 action and blade owner ZIPs were unavailable; the tracked action verifier stopped before discovery on missing `evidence` (0/7 original action tests). External historical clip bytes are required for that optional variant. Native CT/mask reach and the case_004 CT-derived port were not assessed. ([historical receipts and exclusions](legacy/README.md))

## Untested in Unity

No Unity/PhysX contact, standalone motion stopping, event scoring, grip/clip/divide success, cautery, deformation, trocars, haptics, clinical accuracy or live procedural clearance has been validated by this audit. No visuals, runtime descriptors or physics were changed. ([disabled-sidecar verifier](check_sidecars.py))

## Reproduce and inspect

All abbreviated paths above start at `assets/instruments/qa/current-case-contact/`, except the four explicitly named tool sidecars. Fetch the named immutable Git commits; verify LFS payload SHA-256/size, not merely the LFS pointer text. Use private scratch space for hydrated anatomy and generated intermediates, never commit them. ([replay instructions](case_fit/README.md))

1. Follow `case_fit/README.md` to hydrate the frozen inputs via `case_fit/hydrate_case_fit.py` and install `case_fit/requirements.txt`. Set `CASE_FIT_REPO`, `CASE_FIT_CACHE` and `PYTHON` as documented. Run `sh case_fit/reproduce.sh` with an empty private output directory; compare the endpoint and continuous-hook outputs and `case_fit/SHA256SUMS`. ([replay instructions](case_fit/README.md))
2. Use `jaw_boxes/README.md` and `capsules/README.md` for the two directed jaw errors, window gate, enclosing/slack bounds and the independent proof/witness checks. From the repository root run `python -B assets/instruments/qa/current-case-contact/check_sidecars.py --grasper <verified-frozen-grasper.glb>` (without `--write`). ([jaw replay](jaw_boxes/README.md))
3. Run the pinned legacy suites in `legacy/REPRODUCE.md` and inspect the tool/step/case ledgers (`case_fit/results.json`, `case_fit/per_structure.csv`) for full-precision frame columns and per-critical intervals. `not run`, `unavailable`, `diagnostic` and `not applicable` do not mean pass. ([legacy replay](legacy/REPRODUCE.md))
