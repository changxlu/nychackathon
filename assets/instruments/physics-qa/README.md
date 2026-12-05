# Physics adapter v1 — replay and engine acceptance

**@B-William / Devin.** These are offline data tests for the two reviewed virtual instruments, not a new runtime or a clinical validation. Nothing is installed, downloaded or written by the ordinary replay. Reject a mismatch; do not compensate by scaling a model.

## Replay locally (Python 3.9+, standard library)

1. Extract each companion ZIP into its own empty `companion-v2/` (grasper) or `companion/` (clip) folder; the ZIP root contains `SHA256SUMS.txt` and a real `proxy_reference.glb`.
2. Put the relevant visual(s) one level **above** that folder. The grasper test checks both the [frozen GLB](https://media.githubusercontent.com/media/changxlu/nychackathon/005ee1f61af5ace7f665e88eb42f02e9efda2db1/assets/instruments/grasper/grasper_closed.glb) and `grasper_animated.glb[.zip]`. The clip test needs `clip_applier.glb[.zip]`. A Git LFS pointer does not count. Runtime needs the extracted `.glb`, not the ZIP.
3. Get loose `frames.json` and `physics_profile.json` from the selected tool’s repository directory, or copy both from its companion root. Keep them next to the extracted visual. The grasper’s loose frames are the original [merged #50 schema and bytes](https://github.com/changxlu/nychackathon/blob/80cb1f76f6e1b373ff907911be30b268953b1b83/assets/instruments/grasper/frames.json#L1-L34); the richer in-companion datums supplement but do not replace them.

```sh
# Run inside each newly extracted companion
sha256sum -c SHA256SUMS.txt
python -B physics-qa/check_alignment.py . --visual-dir ..
# Optional: additionally verify read-only, immutable GitHub and UPM source bytes
python -B physics-qa/check_alignment.py . --visual-dir .. --check-sources
# Offline equivalent (Git objects for all pinned refs must already be present):
python -B physics-qa/check_alignment.py . --visual-dir .. --check-sources \
  --repo /path/to/nychackathon --vendor-tgz /path/to/com.unity.cloud.gltfast-6.21.0.tgz
```

In a checkout the *shared* scripts live in `assets/instruments/physics-qa/`; pass the **extracted** companion directory and real visual directory explicitly. `--frozen /path/to/grasper_closed.glb` selects a separate frozen file. `rebuild_companions.py` is a checkout-only packaging tool: it overlays the changed files onto the hash-locked PR #51 archives, retaining all other bytes. `--check` rebuilds in memory and compares without changing the working tree.

| Offline tests | What B must still verify in Play Mode |
|---|---|
| Hashes, named hierarchy, tip and hinge on both oblique peg poses, unit scale, grip transforms, one-time mirror-X and actual jaw ± sign/gaps at `J=0, 0.5, 1`. | Import once per active tool; toggle both grasper IDs. Show the marked upper/lower jaws, registered fixed tip and port. Check animation/manual drive are mutually exclusive and peg mode still runs. See the [runtime tip driver](https://github.com/changxlu/nychackathon/blob/abc5cee72777a89f287eaa29eaac6747214c2062/unity/Assets/Scripts/Runtime/Grasper.cs#L163-L190). |
| Per-side finite grasper labels; valid opposing pair versus same side, other tool/target, hole, backface and gross-hull negatives. Two **sampled** offset bands, not contact thresholds. | Inspect cooked proxy carriers, same-instance ignored pairs, and a real bilateral tissue hit. Compare local 0.30 mm with inherited 0.50 mm; **do not change the project global**. [Asset policy](https://github.com/changxlu/nychackathon/blob/8fcb827f38f6fd930948f30734a6c4ea7c76ab54/assets/instruments/grasper/companion-v2/START_HERE_B-William.md#L27-L41) · [bootstrap default](https://github.com/changxlu/nychackathon/blob/abc5cee72777a89f287eaa29eaac6747214c2062/unity/Assets/Scripts/Runtime/Bootstrap.cs#L23-L29). |
| Actual clip POSITION morph endpoints, signed seat travel, residual opening, named finite seat pairs and loaded/empty policy fixture. Wrong ID, one or reversed pair, asymmetry, nonterminal state, repeated request, reopening and explicit reload. | Verify runtime `Formed` lookup/frame weight, ownership, world-pose preservation on moving target, proper one-shot event, reset/reload and `force=null`. Default allowlist empty. A synthetic gate replay does **not** test a live Unity placement driver. [Asset release contract](https://github.com/changxlu/nychackathon/blob/8fcb827f38f6fd930948f30734a6c4ea7c76ab54/assets/instruments/clip_applier/companion/START_HERE_B-William.md#L7-L16) · [glTFast full frame](https://github.com/needle-mirror/com.unity.cloud.gltfast/blob/049f834773768da9069e5b7a9148b4c3082fa14c/Runtime/Scripts/MorphTargetsGenerator.cs#L442-L446). |

For XR, measure the per-device/per-hand grip transform and confirm direction, override hysteresis, roll and trocar limits with the actual device. The [reference input sketch](https://github.com/changxlu/nychackathon/blob/abc5cee72777a89f287eaa29eaac6747214c2062/unity/docs/vr-input.md#L96-L106) is not a shipped controller binding. Preserve the [asset-review stop before hook work](https://github.com/changxlu/nychackathon/blob/8fcb827f38f6fd930948f30734a6c4ea7c76ab54/assets/instruments/TOOL_REVIEW.md#L19-L25).
