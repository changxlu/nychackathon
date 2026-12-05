# Demo tools (owner B)

Training only, not for clinical use.

Run from the repo root.

- `python3 unity/tools/preflight.py`: checks the machine before a demo (Unity editor and build modules, Python and websockets, GLBs are real and not LFS pointers, manifests vs Contract 1 and `contracts/ids.json`, port 8765, sessions folder, disk, sample sessions, git). Prints a PASS/WARN/FAIL table and one fix command per problem. Changes nothing.
- `python3 unity/tools/preflight.py --only port websockets`, `--skip git disk`, `--json` (machine-readable). `--port N`, `--min-free-gb N`, `--repo PATH`.
- Preflight exit: 0 no FAIL (WARN allowed), 1 any FAIL, 2 usage error.
- `unity/tools/build_demo.sh --list-targets`: which standalone players this editor can build.
- `unity/tools/build_demo.sh --target mac`: headless build of the build-settings scene into `unity/Builds/demo_mac/SurgSimDemo.app` (win64: `SurgSimDemo.exe`). `--out DIR`, `--log FILE`, `--dev`, `--dry-run` (print the command, start nothing).
- Build exit: 0 only if Unity exited 0, the log has `[BuildDemo] RESULT Succeeded` and the player exists; 1 build failed (last error lines printed); 2 usage error, editor missing, or project open in another editor.
- Direct editor call: `Unity -batchmode -quit -projectPath unity -logFile LOG -executeMethod SurgSim.EditorTools.BuildDemo.Build -buildOut DIR [-buildTarget mac|win64|auto] [-buildDev]`.
- `UNITY_APP` overrides the editor path, as in `cs-tests/playtest.sh`.

Running the player:

- Keep the built player inside the repo (default `unity/Builds/`, ignored by git). It finds the repo by walking up to `AGENTS.md`, so `assets/` and `sessions/` resolve. Moved elsewhere, sessions go to the player's persistent data folder.
- It takes the same switches as the editor: `-wsPort N` (default 8765) and `-sessionsDir DIR`.
- Windows builds need the `windows-mono` module in Unity Hub; preflight's `build_modules` row prints the install command.
