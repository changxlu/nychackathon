# Config test fixtures (test-only)

- `tasks/fls_peg_transfer.json`: byte-for-byte copy of C's draft from branch `c/fake-session-scorer`, commit 628852e (branch tip e4abadb).
- `tasks/chole_cvs.json`: byte-for-byte copy of C's draft from branch `c/phase2`, commit 2d12a6a (branch tip 82320a8).
- Owner of the real files is C (Contract 3, `contracts/tasks/`). Refresh these copies when C changes them, then rerun `./config-tests.sh`.
- Used only by `ConfigTests` and `playmode/ConfigLoad.cs`. The game never reads this folder.
