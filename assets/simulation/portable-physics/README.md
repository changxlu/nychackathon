# Dextra portable physics · Unity Hub project

**Download `Dextra-Unity-Physics.zip`, extract, then follow [START-HERE](START-HERE.md).** No existing repository, Python, Git LFS, package copying or manual scene edits are needed to try it. A licensed Unity Editor **6000.3.30f1** and the normal Unity Package Manager registry connection for first import are required. This is not a standalone player or a confirmed native Play Mode result.

## What this actually runs

The included project is a separate synthetic practice host. Two hydrated graspers and scissors interact; a clip applier and hook can be inspected with **V**. Four optional artist LODs are outside the active data directory. No locator substitutes, clinical inputs, score, telemetry service or optional contact proxies are used. All four full GLBs (16 exact runtime files) are selected from the [reviewed model release](https://github.com/changxlu/nychackathon/pull/147); the logo/name of a model is never accepted as its identity. The historic review archive and its unavailable LFS objects are not part of the pickup.

The host imports the verified embedded GLB bytes through glTFast and calls the unmodified stock `ToolSpec.Load`, `ToolModel.Build`, `AttachTo` and `SetJaw` code from [the pinned main tree](https://github.com/changxlu/nychackathon/commit/938376e5f09964e55c729de5fef5f02a759c207d). It is **not** the scored host, nor an installation of the repo's full stock `Grasper`, `Scissors`, `ToolModelLoader` or `Bootstrap`. The native loader owns a bootstrap callback; importing that callback into this scratch project would create a second entry or require command-line exclusions. Here the sole enabled scene entry is `Assets/Dextra/Scenes/Practice.unity`: no `-noBootstrap`, `-instrumentsDir` or score/assessment arguments. `PracticeData/instruments` is resolved as a sibling of `Assets`, avoiding `Assets`/`assets` collisions on Windows and macOS.

The [optional #167 bench](https://github.com/changxlu/nychackathon/pull/167) supplies the unchanged solver, finite contact kernel, sheet renderer, shader, tuning presets and input-cue sequence. The scripted G/P sequences only drive poses and jaw commands; no topology or grip is injected. Stock code aligns each GLB at its fixed tip, each grasper is independently instantiated, and the host samples the actual moving jaw transforms in the sheet frame. Wrong digests, wrong signed jaws, invisible/corrupt working hierarchies or a changed model descriptor stop the exercise. The passive tools are not used for cutting, clipping, tissue contact or scoring. The [disabled case-fit diagnostics](https://github.com/changxlu/nychackathon/pull/168) are excluded.

## Maintainer: reproduce without existing model files or LFS

From **this directory** in a checkout of the feature branch, use the tracked ZIP only as the SHA-verified data seed. **All code, settings, shader, scene, assembler and generated metadata are rebuilt from pinned Git sources and the plain files beside this README**, never copied from the seed. For all-text source changes this supports review without opening a binary diff; to reseed from an independently hydrated model receipt, use `--instruments <16-file tree> --optional-lods <isolated optional instrument root>` instead of `--seed`. Do not put alternate GLBs beside the active tools.

```sh
python3 -B verify_release.py Dextra-Unity-Physics.zip
python3 -B build_release.py --repo ../../.. --fetch --seed Dextra-Unity-Physics.zip --out rebuilt.zip
python3 -B verify_release.py rebuilt.zip
```

`--repo ../../..` is the repository root from `assets/simulation/portable-physics`. The builder only reads approved Git blobs, may fetch missing public pinned objects when `--fetch` is explicit, never checks out or changes the tracked `/unity` project, and refuses an existing output filename. Member metadata, order, names and content are deterministic; exact ZIP digest was reproduced here with CPython/zlib. A different deflate encoder could give different archive bytes; the per-file manifest verifies the contents independently.

The developer-only `tests/replay.py <extracted DextraPractice>` compiles the released C# kernel and reconstructs poses from the supplied GLB nodes. `tests/compile_extracted.py --help` documents source compilation against legitimate local engine and UPM references. Neither is a substitute for the named **PlayMode** test in [START-HERE.md](START-HERE.md). Only the ZIP, SHA sidecar and release source live here; no engine libraries, package cache or .NET SDK are redistributed. See [the checks and remaining local gate](CHECKS.md).
