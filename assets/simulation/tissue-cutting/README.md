# Tissue tuning bench

A practice-only Unity package for comparing how a **synthetic sheet or tube** moves under a grasp and separates at a registered cut. Start with [William’s tuning guide](TUNING.md). The playable sample is an unsaved scene created by a menu; no scene, task, patient/case mesh, slot, scorer or native event is patched. Only `grasper_L`, `grasper_R` and scissors interact. Clip and hook are passive here.

## Install and launch

**Shortest route:** extract the package ZIP into a writable directory outside your project's `Assets` or `Packages` folders. In a fresh Unity **6000.3.30f1 built-in 3D** project using the legacy Input Manager (or Both; the optional new-input-only code path was also type-checked), select **Window → Package Management → Package Manager → + → Install package from disk**, choose `tissue-cutting/package.json`, then **Tools → NYCH Tissue → Open tuning bench (locators)**. Press **Play**, focus Game and press **P**. This is the explicitly labelled locator exercise; it does not need the model transfer or pretend to have imported tools.

**Starting from the source PR instead of the ZIP:** with Python 3.9+ and Git, use a fresh checkout of the immutable commit from the PR. From the repo root:

```sh
cd assets/simulation/tissue-cutting
python3 'Tools~/meta.py' --write
python3 'Tools~/meta.py' --check
```

Install that folder's `package.json` from disk. The generated GUID used by `WilliamBalanced.asset` is stable. No file under `unity/` is generated or committed by this package. [Repository ownership §2.7](https://github.com/changxlu/nychackathon/blob/8908c1848858d41fa436b76d3595bb3a0c66a932/AGENTS.md) reserves `.meta` commits for B; the portable ZIP includes them, the source-only PR does not. A raw source-only immutable [Git package cache cannot generate missing metadata](https://discussions.unity.com/t/package-from-git-package-json-has-no-meta-file-but-its-in-an-immutable-folder/876171). **Do not use a raw Git dependency for this source-only commit.** If William later elects to check in the generated package metadata, the [Git subfolder syntax](https://docs.unity3d.com/6000.3/Documentation/Manual/upm-git.html) is `https://github.com/changxlu/nychackathon.git?path=/assets/simulation/tissue-cutting#<that-full-commit-SHA>`.

## Bind the real tools

No GLB, LFS payload or anatomical geometry is included. The [#147 pickup ledger](https://github.com/changxlu/nychackathon/blob/759708f4aec2a2b7e97b97acbeb28f33fddf5df2/assets/instruments/PICKUP_STATUS.md) maps the materialized files. @A-devin: obtain Chang's sealed `four-tool-loader-pickup-final.zip` (SHA-256 `58af2921b907f70292c828037074c72dece68d819091cbe41429de6e26ed2138`), follow its README to stage **all** files into a disposable offline fixture, and use its `stage_pickup.py --verify-only`. Do not unpack over main or use a pointer/low-detail substitute. In the tissue package, independently verify the fixture and then launch the host:

```sh
# UNITY is the Unity binary, PROJECT is the absolute path to the repository's unity folder,
# and MODELS is the ABSOLUTE path to the hydrated fixture's assets/instruments directory.
python3 'Tools~/verify_hydrated.py' "$MODELS" --compare 'Tests~/Ship/model_projection.json'
"$UNITY" -projectPath "$PROJECT" -noBootstrap -instrumentsDir "$MODELS"
```

Choose **Tools → NYCH Tissue → Open hydrated stock bench** and Play. The menu creates isolated stock holders and uses William's actual loader; it does **not** install the optional sample in a running chole task. Wait for all three tools to bind, then select `1`/`2` (graspers) or `3` (scissors). Use `[ ]` to snap to a registered slot and **Space** to close/open. The HUD differentiates missing tool, held vertex, paired edges and accepted split. A failed binding stays missing; there is no silent locator fallback. Full grasper SHA `742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e`; full scissors SHA `cb07db253de5092560ab8da08990a166f0a64d0ca382c1f09224e939a725f6c1` ([#147 manifest](https://github.com/changxlu/nychackathon/blob/759708f4aec2a2b7e97b97acbeb28f33fddf5df2/assets/instruments/PICKUP_STATUS.md)). `Tests~/Ship/model_projection.json` contains only the measured local transforms/finite roles, not meshes. The [#147 addendum](https://github.com/changxlu/nychackathon/blob/45492e3028fa0ebf521ce94ba20833dd250c7af7/assets/instruments/qa/loader-pickup/cases-1a3191f2/README.md#full-scene-and-event-limits) adds historical case QA, not current-case acceptance; no poses from it are used.

## Reproduce the verification

```sh
# From this package, dotnet SDK 8+ and Python 3.9+ on PATH; no external NuGet packages.
python3 'Tools~/replay.py' --out /tmp/nych-tissue-replay
# Stronger: rehash real files and exercise LoadedRackPort on their parsed scenegraphs.
python3 'Tools~/replay.py' --out /tmp/nych-tissue-hydrated --instruments "$MODELS"
```

For original C++ oracle reproduction, see [fork provenance and license](Documentation~/UpstreamReference.md). The [machine-readable receipt](Tests~/receipt.json) distinguishes native oracle, managed logic, a recording mesh API and actual engine tests. Runtime & editor sources were compiled against the [exact official Unity release assemblies](https://download.unity3d.com/download_unity/2fdaaa454674/LinuxEditorInstaller/Unity-6000.3.30f1.tar.xz) using the shipped managed-compile helper. These checks are **not** a native engine or clinical validation.

The included [`WilliamBench`](Documentation~/WilliamBench.md), [exact instrument mount contract](Documentation~/Mounts.md) and [solver notes](Documentation~/TissueCore.md) cover the sample and integration in detail.

**William's actual Play Mode gate** (local only, no repo edits requested): make the test framework available; if package tests are hidden, add `"testables": ["com.nych.tissue-cutting"]` to the **root** of your disposable project's `Packages/manifest.json` next to `dependencies`. Under **Window → General → Test Runner**, run the package EditMode and PlayMode suites. For strict hydrated coverage launch the **repo** editor with `-noBootstrap -instrumentsDir "$MODELS" -tissueHydratedTest`. Or with that project closed:

```sh
"$UNITY" -projectPath "$PROJECT" -batchmode -nographics -noBootstrap \
  -instrumentsDir "$MODELS" -tissueHydratedTest -runTests -testPlatform PlayMode \
  -testFilter Nych.Tissue -testResults /tmp/tissue-play.xml -logFile /tmp/tissue-play.log
```

Require the `HydratedHostFollowsHoldsCutsAndRefusesNearMiss` test to **pass, not skip**, and check materials, manual input, view, presence of all three mounted visuals and performance in interactive Play Mode. No Unity executable/license or paired Editor was available here. The synthetic mesh has a known cleavable seam: this is not arbitrary freehand cutting, tissue calibration, haptics, clip/thermal simulation or an assessed action. Native scoring remains solely with William's [scissors and chole division](https://github.com/changxlu/nychackathon/pull/125).
