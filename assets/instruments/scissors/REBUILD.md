# Rebuild and verify the full scissors

**Source only:** the existing [project-owned finish archive on main](https://github.com/changxlu/nychackathon/blob/459f0895a377e6a042e22318d7dc1ab4e6e5bc86/assets/instruments/optional-visuals/laparoscopic-instrument-finishes-v1.zip) is a read-only geometry input, **not a new binary transport**. The builder checks its SHA-256 and that of its scissors member, retains the baseline grip and blade topology, strips old materials/images/rest pose, generates the matching shaft and clevis, reshapes only the distal blades, and creates new visual, proxy and pose datums. There is no encoded model in the code, no external model license, no dependency on another task’s directory, and no need for unpublished geometry. Numerical libraries and optional validator/compiler are dependencies, not vendored source. The inherited small mesh/test helpers are project code from [#139](https://github.com/changxlu/nychackathon/pull/139).

From the instrument directory inside a complete project checkout (or supply explicit archive and `--out` paths):

```sh
python -B source/build.py   # writes real scissors.glb and companion/proxy_reference.glb + proxy_spec.json
python -B source/build.py --archive ../../../assets/instruments/optional-visuals/laparoscopic-instrument-finishes-v1.zip --out /tmp/scissors-repeat
cmp scissors.glb /tmp/scissors-repeat/scissors.glb
cmp companion/proxy_reference.glb /tmp/scissors-repeat/companion/proxy_reference.glb
```

Tested CPython 3.13; versions in `source/requirements.txt`. For the measurement script the accepted grasper must be a real materialized LFS file, not its pointer; it refuses a different SHA. An installed `gltf-validator@2.0.0-dev.3.10` module is required for the Khronos command (`NODE_PATH` may point to its installation).

```sh
python -B qa/measure_tool.py --grasper ../grasper/grasper_closed.glb
node qa/khronos.cjs
sha256sum -c SHA256SUMS.txt
```

Optional full case replay, from the same directory: .NET 8 is only used for a verbatim **offline** C# method with the project’s test shim. Git reads immutable commits, downloads only real LFS objects via publicly readable project URLs if absent, matches each pointer SHA/size, and writes them to the supplied scratch cache. No writes to anatomy, Unity, or GitHub. The analysis never drops secondary cross-section contours. Current case revision is the recorded input pin, not an automatically moving target.

```sh
R=$(git rev-parse --show-toplevel)
Q=/tmp/scissors-case-inputs
# If the historical review commit is not already present, obtain its read-only ref in this disposable checkout:
git fetch origin refs/pull/139/head
python -B qa/case_replay.py --repo "$R" --revision ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8 --cache "$Q" --dotnet dotnet --output qa/historical-cases.json
python -B qa/case_replay.py --repo "$R" --revision 459f0895a377e6a042e22318d7dc1ab4e6e5bc86 --cache "$Q" --dotnet dotnet --output qa/current-cases.json
python -B qa/join_fixtures.py --repo "$R" --cache "$Q"   # checks archived margins and runs fixed-pose FCL tests
```

Only the source, sidecars and textual evidence can go in a draft when authenticated Git LFS is not available. Exclude both `.glb` files and any substitute blobs/pointers/ZIPs from such a draft; explicitly say **source and metadata only; not Unity-ready**. The GLB binaries in this local handoff can be reconstructed and checked before a normal, authenticated Git LFS push by the branch owner. Compare OID/size and independent fresh-checkout SHA for both assets afterward.
