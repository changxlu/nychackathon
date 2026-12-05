# Dextra · first practice

**This is an isolated, synthetic training fixture, not the scored surgery.** The instruments are real model files; the red sheet is invented. No patient data, score, network service, existing checkout or headset is needed.

1. Extract the **entire** `Dextra-Unity-Physics.zip` to a writable local folder. Do not run files inside the ZIP.
2. In **Unity Hub → Installs**, install **6000.3.30f1** (`2fdaaa454674`) if needed. Then **Projects → Add → Add project from disk** (called **Open** in some Hub versions). Pick **`DextraPractice`** — the folder containing `Assets`, `Packages`, `ProjectSettings` **and** `PracticeData`. Open it with that exact editor. First import needs access to Unity's package registry; no Python, Git/LFS, copied DLLs, manual edits or platform build modules needed.
3. In the Editor choose **Tools → Dextra → Open synthetic practice**, press **Play ▶**, select **Game**, and click in the Game view. Wait for **FULL MODELS**. If you see **NOT ARMED**, stop and re-extract the complete ZIP; do not substitute files. This is an Editor project, not a prebuilt player.

| Try | Expected visible result |
|---|---|
| **G**, then **O** | Right grasper closes on the intact sheet and tugs it. `grips 1/2`, `split 0/9`; O opens the jaws and lets the sheet recoil. |
| **P**, wait for the sequence, then **O** | Scissors make nine closing bites. Two graspers retract opposite banks: `split 9/9`, `grips 2/2`, a visible gap. O releases both; the split stays 9/9. |
| **R** | Reset to `grips 0/2`, `split 0/9`. |
| **1/2/3**, arrows, **W/S**, **Space** | Select left/right/scissors; move across the sheet and in depth; toggle jaws. **[ / ]** snaps the selected tool to an adjacent seam site. |
| **F1/F2/F3**, **H**, **V** | Firm/balanced/soft (resets fixture); live working outlines on/off; inspect the real hook and clip applier (visual only), V to return. |

**Local acceptance:** Stop Play. **Window → General → Test Runner → PlayMode → Run All**. `HydratedPracticeTests.FullModelsHoldReleaseCutAndReset` must pass (not skip); check the interactive sequence above separately. Never treat a static byte check or CPU replay as a render/Play Mode result.
