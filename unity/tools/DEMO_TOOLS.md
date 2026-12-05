# Demo tools (owner B)

Training only, not for clinical use.

Run from the repo root.

- `python3 unity/tools/preflight.py`: checks the machine before a demo (Unity editor and build modules, Python and websockets, GLBs are real and not LFS pointers, manifests vs Contract 1 and `contracts/ids.json`, port 8765, sessions folder, disk, sample sessions, git). Prints a PASS/WARN/FAIL table and one fix command per problem. Changes nothing.
- `python3 unity/tools/preflight.py --only port websockets`, `--skip git disk`, `--json` (machine-readable). `--port N`, `--min-free-gb N`, `--repo PATH`.
- Preflight exit: 0 no FAIL (WARN allowed), 1 any FAIL, 2 usage error.
- `UNITY_APP` overrides the editor path, as in `cs-tests/playtest.sh`.

- Windows builds need the `windows-mono` module in Unity Hub; preflight's `build_modules` row prints the install command.
