# Student demo with the four full instrument models

**Two paths, neither a native acceptance test.** At [ce91cd7](https://github.com/changxlu/nychackathon/commit/ce91cd7d2b351ec4d2d10ca260368fc5197706d5) William [asked A for three absent LFS GLBs or removal of their descriptors](https://github.com/changxlu/nychackathon/blob/ce91cd7d2b351ec4d2d10ca260368fc5197706d5/COMMUNICATION.md#L91). We preserve the accepted descriptors. [#225](https://github.com/changxlu/nychackathon/pull/225) passed its *earlier* host; [#227](https://github.com/changxlu/nychackathon/pull/227) later changed the loader hash by downgrading only missing-file messages to warnings. On ce91cd7 the merged wrapper stops before staging. This version qualifies that exact logging-only revision as well; unknown loader changes still stop.

## Stock catalog in an explicitly designated local checkout

A **fresh stock checkout is still missing all three paths**. This PR contains no new LFS pointers or binary upload. At verification the repository LFS batch reported 404 for all three new full objects; the uploading client lacked Git LFS write authentication. The existing frozen grasper **is** available from remote LFS. Local materialization does not publish anything, fix other checkouts, or replace the long-term [LFS policy](https://github.com/changxlu/nychackathon/blob/ce91cd7d2b351ec4d2d10ca260368fc5197706d5/assets/.gitattributes).

Use the **root of a designated disposable checkout of this change**, not a running demo, to compare the default scanner before/after. No ZIP extraction over the repository, Editor, global config, automatic checkout hook, or `-instrumentsDir` override:

```sh
python3 -B pipeline/student-demo/materialize_stock.py           # dry run, nothing written
# If needed: normal Git LFS hydration for ONLY the already tracked grasper (full checkout)
git lfs pull --include='assets/instruments/grasper/grasper_closed.glb' --exclude='' origin
python3 -B pipeline/student-demo/verify_stock.py                # incomplete stock: exits 3
python3 -B pipeline/student-demo/materialize_stock.py --apply   # explicit local writes, 3 missing full GLBs only
python3 -B pipeline/student-demo/materialize_stock.py --verify # 0 only if all four exact full files match
python3 -B pipeline/student-demo/verify_stock.py                # independent stock C# discovery + file check + hashes
```

`materialize_stock.py` reads only the committed [pinned release and full-member hashes](https://github.com/changxlu/nychackathon/blob/ce91cd7d2b351ec4d2d10ca260368fc5197706d5/assets/simulation/portable-physics/model-pins.json), not a user-supplied model. It creates only `clip_applier/clip_applier_loader.glb`, `hook/hook.glb`, and `scissors/scissors.glb` under `assets/instruments`, **never replaces** an existing file, and refuses conflicts, unexpected host revisions, or different/missing descriptors. It never writes the frozen grasper, LODs, frames, adapters, or another stock asset, and does not run Git. Disk-full/collision errors roll back links created in that invocation; a repeated successful run makes no changes. Roll back with the disposable checkout, or remove **only** the new paths listed as `CREATED`, after verifying their hashes. Do not stage these local files for publication without a verified remote LFS upload and clean pull.

`verify_stock.py` needs a .NET 8 SDK (`DOTNET` can point to it); it compiles the checkout’s actual [`ToolSpec.Discover`](https://github.com/changxlu/nychackathon/blob/ce91cd7d2b351ec4d2d10ca260368fc5197706d5/unity/Assets/Scripts/Runtime/Instruments/ToolSpec.cs) and exact [`ToolModelLoader.CheckFile`](https://github.com/changxlu/nychackathon/blob/ce91cd7d2b351ec4d2d10ca260368fc5197706d5/unity/Assets/Scripts/Runtime/Instruments/ToolModelLoader.cs#L544-L563) body without Unity. It reports the default root’s discovery, file state and full SHA-256 for each selected path. Tested stock binding counts: pointer checkout **0/5**, only grasper hydrated **2/5**, three files materialized with grasper still a pointer **3/5**, three materialized plus hydrated grasper **5/5**. None establishes glTFast import, renderer, host attachment, cases, scoring or permission to present.

## Private launcher overlay (different from stock), without Unity

From the repo root on the **fix revision**, use the [archive now on main](https://github.com/changxlu/nychackathon/pull/178); no download, case, web server or Editor is needed:

```sh
python3 -B pipeline/student-demo/launch.py --check-only --zip assets/simulation/portable-physics/Dextra-Unity-Physics.zip
```

For a checkout still on the inspected main, fetch the **fix commit** from this PR and pipe just its entrypoint (set `PIN` to the fix SHA, not #204). This checks the catalog in the current directory without changing branches:

```sh
git fetch --no-tags origin "$PIN" && ( set -o pipefail; git show "$PIN:pipeline/student-demo/launch.py" | python3 -B - --check-only --zip assets/simulation/portable-physics/Dextra-Unity-Physics.zip )
```

`--zip` supplies the immutable release locally; without it the wrapper requests the same [pinned archive](https://raw.githubusercontent.com/changxlu/nychackathon/14e1ffecb1cdffa916d29f19c845028757800767/assets/simulation/portable-physics/Dextra-Unity-Physics.zip) by HTTPS. The output is a byte and binding check, not a native rendering result.

## Native owner check — deferred until William releases an Editor slot

For B’s future review only: on the qualified fix checkout with the editor closed, use the normal [demo prerequisites](https://github.com/changxlu/nychackathon/pull/201) and the same local-archive command without `--check-only`. Roll back by closing the demo and using William’s ordinary launcher. Nothing is installed in the checkout.

**Wait for `5/5 stock host mounts reported` in the terminal, then check the two *visible* hands below.** `FILES VERIFIED` alone is not permission to present. If the loader reports a conflicting visual, missing mount, primitive fallback or proxies, do not present. If the terminal is still waiting, enter practice, check the rack and Console locally; a clean editor exit without all five proofs returns status 3. The wrapper warns while waiting but never kills an active session. The full editor log is private, unique per launch and deleted with the temporary catalog on normal exit; the wrapper prints relative tool paths only. Do not send raw editor/session logs.

## What actually changes

- [B's launcher (unchanged from `e9bee742`)](https://github.com/changxlu/nychackathon/blob/e9bee742a1295b375bc18bb6fe5916abeacd81d6/unity/tools/demo.sh#L95-L100) forwards extra arguments. We call it with **one** `-instrumentsDir <private absolute directory>` and `-logFile <fresh private file>`. Its web app, voice window, home, cases/room, normal `-autoPlay -taskLaunch`, input, scoring and dock are untouched. No `-assetsDir`, `-noBootstrap`, `-skipHome`, `-noTipBlock`, proxy switches or alternate renderer. No arbitrary passthrough switches.
- The [stock loader](https://github.com/changxlu/nychackathon/blob/e9bee742a1295b375bc18bb6fe5916abeacd81d6/unity/Assets/Scripts/Runtime/Instruments/ToolModelLoader.cs#L126-L169) **replaces** its discovery directory. Hence we copy the normal `assets/instruments` tree to a new private directory rather than pointing at a four-folder replacement. Only the 16 [pinned `full` members](https://github.com/changxlu/nychackathon/blob/14e1ffecb1cdffa916d29f19c845028757800767/assets/simulation/portable-physics/model-pins.json) are read from `DextraPractice/PracticeData/instruments/` inside the verified ZIP (SHA-256 `053d0c1d865d28b5ab5535753def926250b2784b99ec0eed69fd7cea8e45abb5`). Four full GLBs, four `tool.json`, four root frames, four adapters; no scene, C# or binaries from the bench are installed. Each staged file is re-hashed.
- On [plain main at `69e064f`](https://github.com/changxlu/nychackathon/commit/69e064fd2a35f057c18652b8a8742abb8c47d467), [#147](https://github.com/changxlu/nychackathon/pull/147) supplies the four exact specs, frames and adapters. Stock discovery names five explicit slots, **not five loadable models**: in a Git pointer checkout both grasper slots resolve to the same LFS pointer, while the clip loader, hook and scissors full `.glb` paths are absent. Hydrating the exact grasper can supply its two slots, not the other three. The second loose `.glb`, `grasper/companion-v2/proxy_reference.glb`, is a nested authoring pointer and is not selected. Archived unmarked clip/LODs and [#216’s separate role-based support package](https://github.com/changxlu/nychackathon/pull/216) are not substitutes or extra hosts. The private overlay accepts only exact target bytes or the approved full OID/size pointer (plus the two historical frame hashes); conflicts, extra discoverable providers, symlinks and unreviewed B source still stop the launch. Non-target files remain unchanged.
- The [five slots and bindings](https://github.com/changxlu/nychackathon/blob/45492e3028fa0ebf521ce94ba20833dd250c7af7/assets/instruments/PICKUP_STATUS.md) are: `grasper_L`, `grasper_R` → `grasper/grasper_closed.glb`; `hook` → `hook/hook.glb`; `scissors` → `scissors/scissors.glb`; `clip_applier` → `clip_applier/clip_applier_loader.glb`. The hook is rigid. The original physics profiles and the rest of main’s catalog remain in place. The adapters are copied metadata, **not activated colliders**. No LOD, unmarked clip, baked alternative, #168 sidecar or Studio skin is selected. [Studio v2.1](https://github.com/changxlu/nychackathon/pull/183) was a separate grasper/clip test with a material patch and a hand-colour tradeoff, not approval for this default.

## B’s native check: mounted is not the same as held

1. Use the normal Home → Lap chole → Practice flow. In the dock select the left and right graspers; then keep the left grasper and use the **right** selector and normal G/H/X/C or dock buttons to try grasper, rigid hook, scissors and clip applier. Check both hand badges and visible meshes; look for primitive overlap, a doubled/mirrored shaft, scale or tint regressions. Observe actual grasper open/close, scissors blade travel, clip jaw closure/reopening on fire, and rigid hook; repeat after a hand swap. Do **not** disable normal contact/physics to obtain a pass. Ordinary source attachment does not certify clip morph/release, contact, scoring or performance.
2. Optional read-only snapshot in a second terminal, after the stock mount messages. With the feature in the checkout, use `PROBE="$PWD/pipeline/student-demo/ReadLiveHands.cs"`; otherwise materialize just the probe from the same fetched commit as below. It inspects current hosts, actual renderers, primitive visibility, source hashes and jaw transforms. It does **not** mutate input, rescan or substitute a test fixture. Repeat after input settles for the right-hand loadouts. Evaluate the full result, including the final PASS/FAIL, not just the existence of a `Model_` object.

   ```sh
   # On main after the pinned fetch above, with PIN set in this terminal:
   D=$(mktemp -d) && git show "$PIN:pipeline/student-demo/ReadLiveHands.cs" > "$D/ReadLiveHands.cs"
   PROBE="$D/ReadLiveHands.cs"
   unity command script eval --timeout 30 --project-path "$PWD/unity" -- --file "$PROBE" --timeout 20
   # Repeat the last line as needed in the same session, then: rm -r "$D"
   ```

3. Reply on the student integration thread with the host + launcher pins, Unity version, five relative `ATTACHED`/`SLOT` rows and equipped L/R states, what moved, and whether primitives/proxies remained off. Optional: one cropped **tool-only** neutral-background image/clip; no anatomy, patient content, absolute paths, personal identifiers or full logs. A mismatch is useful: name the ID/step and stop. B owns acceptance; Devin owns canonical publication. [#203’s scripted procedure gates](https://github.com/changxlu/nychackathon/pull/203) and [#178’s synthetic bench](https://github.com/changxlu/nychackathon/pull/178) do not replace this check.

## Reproduce the data tests

From the fix checkout: `python3 -B pipeline/student-demo/test_launch.py /path/to/the/pinned.zip`. It compares the entire effective file inventory against `original catalog + 16 specified bytes`; checks the five bindings, pre-hydrated and pointer paths, competing providers/different frames, symlinks, incompatible launcher and corrupt ZIP rejection, and the distinction between discovery logs and host attachment logs. The runtime pass remains unclaimed until the owner runs the real Editor and checks the hands.
