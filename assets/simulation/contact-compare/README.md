# Finite-contact comparison — case_001

Use this branch for comparison only. Do not merge. The tracked `unity/` remains the unmodified #188 project. The command below opts into a newly staged copy of its **actual** PegTransfer scene, loader, case, tools, room and scripted five-part Home demo. The baseline is pinned to `085ad4827a785312d4a93ff40032489aef0cbb1d`; this is not a standalone viewer, a patient planning tool, a score change or a WebGL build.

## What this comparison shows

**Original-layout task result: 0/6 clips, 0/2 cuts; specimen retained at every tested schedule.** Finite contact keeps the measured shaft out of the liver on accepted poses, but does not finish the operation. It is not a general smoothness win. The original port, tools, goals and anatomy are unchanged. The finite arm does not add a clip/cut illustration at an unreached mark. The final view says *specimen retained* if the conditions for removal were not met. This is an unscored rigid-body visualization, not simulated tissue mechanics or a surgical decision aid.

| Identical input, managed case replay | Stock tip blocker model | Finite presentation | Interpretation |
|---|---:|---:|---|
| Two cut marks, original port · 30 Hz: peak unintended overlap / marks within 2.5 mm | 12.30 mm / 2 of 2 | 0 measured / 0 of 2 | Safe stopping is not a successful cut. Finite peak tip miss: **66.83 mm**. |
| Six clip marks, original port · 60 Hz: peak unintended overlap / marks within 2.5 mm | 12.35 mm / 4 of 6 | 0 measured / 0 of 6 | The stock illustration is not evidence of shaft clearance. |
| Local liver slide · 60 Hz: tangent travel / residual velocity-jump RMS | 104.7% / 17.92 mm/s | 106.1% / 52.28 mm/s | Both advanced past the intended tangent distance and released; the finite arm was **less smooth here**, despite clearing the surface. |
| 14 Hz input noise · 60 Hz: tip RMS / peak velocity jump | 0.711 mm / 1,066 mm/s | 0.414 mm / 572 mm/s | Reduced free-motion chatter costs lag: 11.98 mm finite peak error during the rapid step. |
| Moving gallbladder into held tool · spiked schedule: observed overlap / no safe pose | 10.29 mm / 0 of 53 | 0 on accepted poses / **24 of 53 refused** | A refusal is not a displayed collision-free frame. |

These results come from an independent full-triangle observation of **matched reconstructed inputs**, not native PhysX or interactive frame times. Inspect all schedules (30/60/90 Hz and 115 ms spike), 23 trials, unfiltered ablation and temporal uncertainty in [metrics.csv](Evidence/metrics.csv), the [case receipt](Evidence/case-receipt.json) and [sampled poses](Evidence/pose-samples.csv). The stock reference reconstructs #188’s 1 mm tip sphere; the finite comparison calls the production `DemoPoseDriver.Evaluate` and reads its actual slide legs. At 60 Hz the first divide constraint is the barrel of the scissors, 92.7 mm behind the tip, not a jaw or shaft cap; the accepted barrel exterior sits 0.338 mm from the liver. See [first binding](Evidence/first-binding.csv), [per-mark reach](Evidence/mark-reach.csv), and [jaw engagement](Evidence/jaw-engagement.csv). The neutral native probe below is a distinct experiment. The two-hand five-phase [managed replay](Evidence/phase-replay.json) is separate from those fixed-input right-hand tapes; **all 18 authored instrument interactions failed the final action gate in every tested schedule** (fundus, nine patches, six clip stops, two cut stops): no visual clips, cuts or removal. A nearby open grasper is not a grasp. Paired actions require two opposed, local land-to-surface witnesses plus confirmation that two distinct rendered jaw-material meshes actually occupy those contact points; a conservative proxy covering a jaw opening cannot trigger an illustration; a hook must contact the authored trigger. No post-solve pose interpolation, inferred holding force, or automatic port rescue.

[Independent liver witness](Evidence/REACH.md): under this reconstructed fixed port, the rigid 4 mm shaft cannot reach **any of the eight** original clip/cut marks even within 2.5 mm without intersecting the unchanged liver. The estimated *minimum* tip displacement just to clear the tested interior witness is **25.83–27.83 mm**; that is not a recommendation to move a port. At the artery cut on divide frame 139, the actual shaft centerline lies 10.041 mm inside liver: a 23.107 mm necessary miss even at zero radius, 27.709 mm for the nominal 4 mm shaft before skin; **not all 66.827 mm of measured miss is unavoidable**. See the [exact frame and units](Evidence/divide-target-witness.json). No alternative port is selected in the demo. Target-only, different-approach cut/grasp jigs in the QA suite are labelled **supplemental** and cannot establish a repaired full-case route.

## Start it

On an authorized computer with Python 3, Git, network access to Unity's locked packages, and an activated **Unity 6000.3.30f1** Editor:

```sh
GIT_LFS_SKIP_SMUDGE=1 git clone --single-branch --branch a/contact-smoothness-compare https://github.com/changxlu/nychackathon.git nyc-contact
cd nyc-contact
export UNITY_EDITOR='/path/to/6000.3.30f1/Editor/Unity'   # actual executable, not Hub or a directory
python3 assets/simulation/contact-compare/launch.py --mode finite --fetch-lfs --out ../nyc-finite
```

On macOS the executable is typically `/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity`; on Windows pass the full `Unity.exe` path to `--editor`. In the Editor open `Assets/Scenes/PegTransfer.unity` if it is not already selected, press **Play → Simulate**, wait for the operating-room fly-in, then press **Space once for each of five parts**. Esc returns Home. No `-task`, `-case` or `-noHome`; those skip the home screen. No headset needed. At a pause in finite mode, `J` enables a small right-tool nudge (arrows / Page Up / Page Down; `J` exits); it does not perform an operation or enable scoring. The Home contact switch also selects stock. Exact output roots must be new and outside the clone; avoid truncated GitHub source ZIPs or shallow checkouts that lack the pinned Git object.

**Stock/rollback:** repeat with `--mode stock --out ../nyc-stock` (same data, `-stockDemoContact`); for a bit-for-bit unmodified baseline open the original `nyc-contact/unity` or discard the two disposable output directories. No merge, change to the source project or action on another branch is needed. Using two interactively paced native runs does not guarantee identical frame inputs; use the named, matched replay test for quantitative A/B.

**Data and terms:** `--fetch-lfs` reads only the immutable public LFS objects for case_001, the Charité room, table and installed grasper into the new output; SHA-256 and byte length must match the Git pointer. Alternatively install Git LFS, run `git lfs pull` and omit the flag. No raw DICOM, private site, new LFS object, third-party binary or visual ZIP extraction is needed. [Wasserthal et al. case source](https://doi.org/10.5281/zenodo.10047292): CC BY 4.0 for derived scan surfaces; keep attribution. The [Charité room](https://sketchfab.com/3d-models/charite-university-hospital-operating-room-fa63aa330e1048a7ab7e63a54845c6c3) by Digital Surgery is [CC BY-NC 4.0](http://creativecommons.org/licenses/by-nc/4.0/): noncommercial only; preserve its visible credit. The original [table manifest](https://raw.githubusercontent.com/changxlu/nychackathon/085ad4827a785312d4a93ff40032489aef0cbb1d/assets/props/operating_table/manifest.json) identifies its CC0-1.0 terms. This overlay grants no extra underlying data/software rights. No downloaded mesh, Unity binaries or license file is included here.

## Native acceptance (not run in the cloud)

For a practice-only launch smoke in native Unity, use **fresh** output directories:

```sh
python3 assets/simulation/contact-compare/launch.py --batch --mode stock  --fetch-lfs --out ../native-stock
python3 assets/simulation/contact-compare/launch.py --batch --mode finite --fetch-lfs --out ../native-finite
```

Both commands load the real scene; `DemoFlow.Simulate()` is also callable when batch startup skips Home. The gate invokes the same `Run(Play(part))` as the Space handler, and checks case ID, visible room placement, structure count, five phase completions, errors, task inactivity and absence of a scoring session. See `native-smoke.json` and `editor.log` in each output. A smoke pass is not proof that every clip, cut or camera view reached its target. For a **strict reach gate**, add `--require-reach` to the finite five-part batch command. This returns failure if any authored landmark or prerequisite was missed (expected on this pin); a completed coroutine alone cannot pass it. Manually check room credit/framing, actual jaws, allowed touches, stuck/refused markers, return home and Free Practice. Use a graphical editor with GPU for visual acceptance, not `-nographics`. `--prepare-only` stages without starting or licensing Unity and never counts as a native pass.

**Native cleanup/ownership gate:** use `--batch --mode finite --lifecycle --fetch-lfs --out ../native-lifecycle` with the launcher to exercise camera isolation, single-writer ownership, missing-collider refusal, cancellation, stock reentry and restoration of Home. Inspect `native-lifecycle.json`. This is a separate, compiled but unexecuted native probe, not a simulated success.

**Exact native inputs:** append `--matched-tape` to both `--batch` commands with two new outputs, e.g. `../tape-stock` and `../tape-finite`, then run `python3 assets/simulation/contact-compare/compare_native.py ../tape-stock ../tape-finite`. This makes a separate *neutral, pre-retraction* case_001 diagnostic, through Home/Simulate and the real rack's open clip applier at the same original port. It does **not** clip tissue, move the gallbladder or award a score. Both lanes first receive the same 120 home requests through their production writers; if either cannot physically establish that shared initial pose, the probe refuses the comparison. Each arm then receives the same hash-stamped 474-frame raw desired tape from a frozen post-nudge home through the six original clip marks; the finite host uses a fixed 1/60 s solver tick only in this explicitly selected diagnostic. The reader rejects different goals, case transforms/port, jaw, missing rows, or unplaced tools before comparing drawn poses. An absent capture or a refused frame is a failed gate, never counted as a clear contact. This native path is provided, not claimed executed here.


## Reproduce the off-engine evidence

At the repository root, with .NET 8 SDK on PATH (`DOTNET=/path/to/dotnet` also works for the micro suite) and Python 3.12+ with the listed wheels:

```sh
P=assets/simulation/contact-compare
bash "$P/test_engine.sh"
python3 -m pip install -r "$P/QA/requirements.txt"
python3 "$P/QA/run.py" --cache ../contact-case-cache --out ../contact-case-metrics --jobs 3
python3 "$P/launch.py" --prepare-only --fetch-lfs --out ../contact-staged
python3 "$P/phase_replay.py" --stage ../contact-staged --out ../contact-phase-metrics.json
```

`QA/run.py` may fetch the named pin’s existing case and grasper LFS data into its cache. It verifies hashes before use. The bundled [measured tool vertices/corners](Evidence/tool-enclosure.csv) compare the *actual pinned grasper* or procedural jaws against capsule enclosures at closed, half-open and fully open; use the actual render in native Play for final acceptance. Caps/diagonal widths are conservative (a flat 4 mm shaft end can be overstated by 2 mm). A cylindrical proxy is not the exact tooth/fenestration shape. The permitted shell is ≤0.6 mm, on two opposed distal lands wholly inside a named 6 mm target patch only; the shaft is never exempt. The organ surface model is rigid; visible anatomy and its own stock collider must exist. Display-only skin, hidden context, room, triggers, and tool-to-tool contact are outside this scope. Neither physics nor QA changes task scoring.

[Engine test receipt](Evidence/engine-micro.txt): **40/40** on the released revision, superseding preliminary counts (the managed benchmark is not a Unity frame budget). The [raw, pre-filter engine profile](Evidence/engine-raw-diagnostics.csv) has a 66.827 mm peak 30 Hz divide error even with zero query/iteration overflows. Its 17 earlier tapes are not the final 23-trial A/B. `phase_replay.py` uses a two-hand schedule reconstructed from the pin and the actual driver, not native presentation callbacks. QA’s independent distance observer uses original visible meshes, FCL segment/triangle proximity, libigl signed interior checks and temporal interval bounds. The reconstructed moving-fundus tape and interactive host use the original neck pivot during retraction, not just a chord between displaced endpoints. In the paired simulation the anatomy can roll back; this is not a recovery of blocked task reach. No broad-phase/all-body or stock-vs-native equivalence claim is implied.

For the full real-source managed typecheck, use `python3 "$P/typecheck.py" --project ../contact-staged/unity --managed <Unity-6000.3.30f1-managed-modules> --packages <matching-real-package-DLLs> --out ../contact-compile`. In an imported Editor project, package assembly DLLs normally come from `Library/ScriptAssemblies`. The cloud check used actual Unity modules, rebuilt glTFast, Burst, Collections, Mathematics and uGUI package sources. No stubbed Unity API. `stage.json`, case/compile evidence, and both native receipts, if generated, are deliberately separate. **Native import, render/framing, draw ordering and Play Mode require a licensed Editor; none are claimed here.** No WebGL/player build or deployment.

`QA/run.py` also produces the first-binding, mark-reach, and jaw-engagement CSVs. From the same environment run `python3 "$P/QA/regress.py" --out ../contact-case-metrics --cache ../contact-case-cache` for the [28 independent regression checks](Evidence/regression.json), including controlled in-between-frame crossing, true bilateral shallow contact and mutations that would falsely count a frozen or hidden tool. Green checks confirm the measurement and expected failure conditions; they **do not** turn failed authored actions into successes. See the [independent interpretation](Evidence/INDEPENDENT.md) and [second winding-number witness](Evidence/artery-witness.json).

Separate upstream status (not comparator acceptance): [#188](https://github.com/changxlu/nychackathon/pull/188) remains the pinned Home/Simulate baseline. [The upstream runbook at its immutable report commit](https://github.com/changxlu/nychackathon/blob/91f5a9a57c0aa9b3b167f1dc6afd17576604ed94/unity%2Fdocs%2Freview%2Fdemo-runbook.md) reports a headless `-taskLaunch` dry run on main `786f22ea6bee61e21793747753d5b696eb6045c8`; that is a different entry point. [Exact watch receipt](Evidence/upstream-watch.json).

[Static launch gates](Evidence/launch-regression.json) check both original and staged demo entry points, scoring isolation, stock fallback and stop conditions. [Host wiring audit](Evidence/host-wiring.json) and [source fingerprints](Evidence/host-receipt.json) accompany the [full compile receipt](Evidence/compile.json). These checks did not run the Editor.
