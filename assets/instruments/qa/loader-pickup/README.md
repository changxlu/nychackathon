# Four-tool pickup: cold verification

The maintained scissors review is [#147](https://github.com/changxlu/nychackathon/pull/147). The ZIP supplies the actual visuals. A plain Git checkout deliberately does not: four metadata records alone do not make five loaded models. Devin owns LFS promotion; Chang supplies the verified transfer, not an LFS upload. This ZIP **never writes to GitHub** and neither needs nor invokes Git LFS. Do not unpack owner, companion or rollback archives over any working tree.

**Case data is pinned, not current-main.** [#151](https://github.com/changxlu/nychackathon/pull/151) and [#152](https://github.com/changxlu/nychackathon/pull/152) changed the modeled anatomy. Use the four captured poses as records for acceptance pin `e21b5d95a5b56d4ba3bc5237fa20c300ad6312ea`, not as current-main acceptance. Retest both cases including their new obstacles.

## Verify a fresh local #147 fixture

Start at `PICKUP_STATUS.md` in the ZIP root or `assets/instruments/PICKUP_STATUS.md` in Git. Set `PKG` to the extracted ZIP, `REPO` to a local Git repository containing original #147, and `DEST` to a path that does not yet exist **outside both**. Compare the ZIP's SHA-256 with Chang's independent checksum first. Python 3.9+ and Git are required. These commands' repository operations use a temporary index, no branch movement and no network.

```sh
set -eu
PKG=/absolute/path/to/extracted-zip
REPO=/absolute/path/to/local-git-repository
DEST=/absolute/path/to/new-local-fixture
BASE=b27de44ca0d016393e5ab42699399162446a753b
(cd "$PKG" && sha256sum -c ARCHIVE_SHA256SUMS.txt)
git -C "$REPO" cat-file -e "$BASE^{commit}"
TREE=$(python3 "$PKG/review_tree.py" --repo "$REPO" --base "$BASE" --overlay "$PKG/review-overlay")
mkdir "$DEST"
git -C "$REPO" archive -o "$DEST/source.tar" "$TREE" assets/instruments assets/.gitattributes
(cd "$DEST" && tar -xf source.tar && rm source.tar)
python3 "$PKG/stage_pickup.py" "$DEST" --audit-raw
python3 "$PKG/stage_pickup.py" "$DEST"
python3 "$PKG/stage_pickup.py" "$DEST" --verify-only
python3 "$PKG/tools/check_tools.py" "$DEST/assets/instruments"
python3 "$PKG/tools/test_check_tools.py" "$DEST/assets/instruments"
(cd "$DEST/assets/instruments/hook" && sha256sum -c SHA256SUMS.txt)
(cd "$DEST/assets/instruments/scissors" && sha256sum -c SHA256SUMS.txt)
```

For a *published* review checkout at a later commit, copy/archive its actual source into a new `DEST` instead of constructing the original #147-based review tree, then run the same audit/materialization gates. Additional archive-only files under `assets/instruments/qa/loader-pickup/historical-139/` are outside the frozen allowlist used by `--verify-only`; this avoids imposing never-measured future Git tree OIDs on pickup. Do not replace any sealed reviewed file. Known old loose visuals can only be removed after their nested destinations verify. Unknown bytes or competing suppliers fail closed.

## Deeper readback

```sh
# .NET 8, no NuGet packages. --repo also requires the acceptance pin in local Git.
python3 "$PKG/tools/run_stock.py" "$DEST/assets/instruments" --repo "$REPO" --output "$DEST/stock.json"
python3 "$PKG/tools/run_low_tier.py" "$DEST" "$PKG"
# Requires NumPy and SciPy:
python3 "$PKG/tools/check_poses.py" "$DEST/assets/instruments"
# Full owner replays use the supplied pinned data, not fetched/current cases.
mkdir "$DEST/owner-test" && cd "$DEST/owner-test"
unzip -q "$PKG/owner-bundles/action-handoff.zip" && (cd actions && sha256sum -c SHA256SUMS && OPENBLAS_NUM_THREADS=1 python3 -B verify_actions.py --full)
mkdir blades && (cd blades && unzip -q "$PKG/owner-bundles/scissors_147_verified_pickup.zip" && sha256sum -c SHA256SUMS.txt)
mkdir cases
for c in case_001 case_004; do mkdir "cases/$c"; cp actions/inputs/media/assets/"$c"/*.glb "cases/$c/"; cp actions/inputs/main/assets/"$c"/centerlines.json "cases/$c/"; done
# Use the owner's Python requirements and locally installed gltf-validator@2.0.0-dev.3.10 (NODE_PATH).
OPENBLAS_NUM_THREADS=1 python3 -B blades/tools/replay.py --tool "$PWD/blades/model" --assets "$PWD/cases" --out "$PWD/blade-output"
```

The last command checks the **pre-action** immutable blade frame/profile in the standalone owner bundle. The integrated roots retain every blade key and add the action envelope; the corresponding `physics_profile.json` hash necessarily differs. Do not overwrite either integrated root to run an owner-only replay. `evidence/action-frame-merge.json` traces every input, patch, full visual and final frame digest. `evidence/` has the replay receipts, spec/action/blade records, validators, raw and hydrated diagnostics. `owner-bundles/` holds intact original owner archives, including *offline test-only* pinned case meshes and source snapshots inside the action ZIP; no case or Unity files are staged into a repository by this pickup. `review-overlay/` is the reviewed Git delta; `payload/` is raw transfer data; neither is an extra active runtime supplier.

**Rollback:** retain [#139](https://github.com/changxlu/nychackathon/pull/139) until independent durable retrieval is verified. The designated review-history directory is `assets/instruments/qa/loader-pickup/historical-139/original/` (verbatim #139 `lod-scissors-checkpoint` tree); Chang controls that Git-only addition and sibling original scissors/spec archives. The separately signed historical ZIP in `rollback/` is not a second runtime model. [#144](https://github.com/changxlu/nychackathon/pull/144) is the hook donor and [#110](https://github.com/changxlu/nychackathon/pull/110) is inactive Studio. No Unity import, Play Mode, glTFast execution, PhysX or gameplay scoring is asserted.
