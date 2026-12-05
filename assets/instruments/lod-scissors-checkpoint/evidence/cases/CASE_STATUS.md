# Case checkpoint — immediate release handoff

`case-inputs.json` is the final case-side record (all four real meshes, full segment), `finished-margins.json` is the finished full-/LOD-bound geometry record. A substantial distinction for release wording: **four of four authored-transverse tube envelopes fit; not all four pass if the blade is constrained normal to the reconstructed simulator helper line at every possible cut position.** The task names the structures but does not prescribe that orientation or an anatomical station; clips in the design are session-dependent ([task definition](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/unity/docs/chole-cvs-design.md#L51-L73), [actual contact logic](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/unity/Assets/Scripts/Runtime/Instruments/Scissors.cs#L64-L88)).

| Scope, in order 001 duct / 001 artery / 004 duct / 004 artery | Margins in mm |
|---|---|
| Authored transverse; total +Y over the entire 10.5–14.5 mm active blade band | **+4.069 / +5.572 / +4.061 / +5.570** |
| Authored transverse; guaranteed per-side finite-disk reserve at 12.5 mm from hinge | **+1.244 / +1.998 / +1.233 / +1.996** |
| Add all fitted-normal planes; total +Y over same band | **+4.022 / +5.563 / +2.270 / −4.018** |
| Add all fitted-normal planes; same centered finite-disk reserve | **+1.100 / +1.943 / −0.760 / −6.993** |

Default conservative release gate: **hold an unconditional four-case fit claim**; do not silently accept the narrower authored-only result. No case/edit, cut or publication action was performed.

The primary band gap is **8.072856 mm**; the interior center station has **9.771875 mm** of +Y clearance. A positive band width alone need not fit a finite section. The radial result also respects both finite active bevel ends; no circumference arc length is reported. Offline virtual geometry, not an approach, cut test or Unity result ([modeled tube construction](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/pipeline/model_cystic.py#L26-L71), [runtime fitting method](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/unity/Assets/Scripts/Runtime/Chole/TubeModel.cs#L135-L195)).

Case bases **77,832 / 79,702**. LODs **2 × 2,498 + 2,498 + 2,490 = 9,984**; scene totals **87,816 / 89,686**, headroom to 100,000 **12,184 / 10,314**. With frozen full graspers, case_004 is **97,718** now; [the exact table revision](https://github.com/changxlu/nychackathon/commit/e018c7f107bb1e3e76ec159002f3dc57a00d4aa5) is the **only change across all 25 checked binary pointers**, with both case manifests unchanged. The former **2,800** table vs current **880** exactly explains old **99,638** ([old table](https://github.com/changxlu/nychackathon/blob/61ba379a85444324388821fa0144615c15867406/assets/props/operating_table/manifest.json), [pinned budget](https://github.com/changxlu/nychackathon/blob/ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8/pipeline/README.md#L183-L190)).
