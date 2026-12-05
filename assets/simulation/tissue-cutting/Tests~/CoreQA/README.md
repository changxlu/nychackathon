# Portable QA (developer-only)

Requires .NET 8 SDK with local .NET Standard 2.1 targeting pack; no packages, Unity assemblies or compiler packages are fetched. From this directory run `sh run.sh [package_root [upstream_reference_dir [results_output_dir]]]`. In the prescribed stream layout it autodetects the adjacent production package and sibling reference contribution. Most tests use ONLY `TissueSurface`'s public facade: input safety, contact gates, genuine index topology, connected components, mass, paired hold/release and tuning. One deliberately isolated friend-assembly test calls the exact production projection and checks every row of the compiled C++ oracle, including nonzero lambda/degenerate cases. The friend attribute exists solely in the temporary check assembly, not the product. No generated bin/obj files in source trees.

`sh run-lands.sh [core_package [adapter_package]]` checks tube severing using the separate adapter's actual finite-land kernel and a deterministic synthetic closing-pose tape. This optional test has no Unity runtime references; it is NOT an assertion that a Unity editor loaded the GLB.

Reference run: `results/core-qa.txt` (assertions and machine-specific warm timing); `results/tuning-bench.csv` (fixed-input pull/rebound/cut); `results/oracle-comparison.csv` (all 13 double oracle rows); `results/finite-land-tube.txt` (integrated production landmark replay). The results directory is written only if supplied as the third argument to run.sh. See installed package `Documentation~/TissueCoreBench.md` for the controlled tape, units and limitations. `DOTNET=/path/to/dotnet` overrides the executable. Example on a merged tree:

```sh
sh path/to/core-qa/run.sh "$PWD" "$PWD/Tests~/UpstreamReference" /tmp/tissue-bench
sh path/to/core-qa/run-lands.sh "$PWD"
```
