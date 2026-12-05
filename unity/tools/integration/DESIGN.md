# Integration check of B's parallel branches: binding design (lane b/integration-check)

Worktree: <projects>/nychackathon-impl/integ  (branch b/integration-check, based on origin/main)
Lead: B-William. Owner B = the Unity project under /unity.

## Purpose
About fifteen Claude sessions are building B's Unity features at the same time, each on its own `b/<topic>` branch in
its own git worktree, all sharing ONE git repository (<projects>/nychackathon/.git). `main` must
always run. This tool answers, before anyone opens a PR: does this branch merge onto main cleanly, does it clash with
another branch, does it break a rule (edits outside /unity, edits a contract, edits an existing file when its lane said
new files only, missing .meta), and does the merged result still compile and pass the tests.

## Hard limits (safety comes first: other sessions are working in this repository right now)
- NEW FILES ONLY, and only under unity/tools/integration/** in the worktree above. Never edit any existing file.
- The tool itself must be READ-ONLY for the shared repository:
  - never checkout, switch, commit, merge, rebase, reset, stash, pull, push, tag, or create/delete/move a branch or ref;
  - never run `git worktree add/remove/prune`, `git gc`, `git prune`, `git lfs prune` or anything that takes the index lock
    of another worktree; never touch another worktree's files;
  - trial merges use `git merge-tree --write-tree` (git 2.50 is installed), which writes only loose objects and changes
    no ref, no index, no working tree;
  - to run tests on a merged result, EXPORT the merged tree to a plain folder with `git archive <tree> | tar -x -C <dir>`
    (no .git inside, not registered as a worktree), under an output folder OUTSIDE every repository folder. Default output
    root: $TMPDIR/b-integration (overridable with --out). GLB files come out as Git LFS pointers; that is fine for
    compile checks and pure tests.
  - `git fetch` is allowed only when the user passes --fetch (default off).
- You (the agent) also must not run any state-changing git command, start Unity, write AGENTS.md, TASKS.md,
  COMMUNICATION.md, /contracts or /assets, or message anyone. Do NOT create .meta files (nothing under unity/tools needs one).
- Python 3 standard library only (python3 is /opt/homebrew/bin/python3). Shell scripts are POSIX sh or bash. No downloads.
- For scratch output while developing use <scratch>/integ-out/<your task name>/.

## Facts about the repo (verified by the lead)
- Owners (AGENTS.md section 1): A owns /assets and /pipeline, B owns /unity, C owns /edu, D owns /docs. Root files
  AGENTS.md, PLAN.md, TASKS.md, COMMUNICATION.md and /contracts are shared rule files: a B branch that touches them
  needs the contract owner's OK. Only B commits .meta files.
- Every asset under unity/Assets (file or folder, except names starting with "." and files ending in "~") needs a
  sibling "<name>.meta" holding "guid: <32 hex>". A new asset without a .meta, a .meta without its asset, or the same
  guid used by two different paths (inside one branch, or across two branches, or against main) are defects.
- Binary assets (*.glb, *.nii.gz, *.png ...) must be LFS pointers in git (.gitattributes decides); a large binary blob
  committed directly is a defect. Check blob size > 1 MB and not an LFS pointer.
- Existing checks a merged tree can run without Unity (paths inside the tree):
    unity/cs-tests/typecheck.sh --editor      C# compile of unity/Assets/Scripts against the installed editor's assemblies.
                                              Needs unity/Library/ScriptAssemblies from a project that Unity has opened
                                              once (for glTFast). Exit 0 ok, 1 compile errors, 2 harness problem.
    dotnet run --project unity/cs-tests/Tests pure C# unit tests of Core. Exit 0 ok.
    unity/cs-tests/mono-tests.sh              same tests on Unity's Mono, plus a WebSocket test on an OS-chosen port.
    python3 -m unittest discover -s unity/tools/tests -v     (run from the tree root; needs the `websockets` module)
    Other lanes are adding suites, usually as unity/cs-tests/<name>/run.sh (for example unity/cs-tests/catalog/run.sh):
    discover and run every unity/cs-tests/*/run.sh that exists in the tree.
- Donor Library for the typecheck: any existing unity/Library/ScriptAssemblies folder, for example
  <projects>/nychackathon/unity/Library/ScriptAssemblies. Copy it into the export with `cp -cR`
  (APFS clone: instant, no extra disk) or plain `cp -R` as fallback. Never symlink it (a tool that writes there would
  corrupt the donor).
- The Unity editor is /Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app. A headless Play-mode test is
  unity/cs-tests/playtest.sh [OUTPUT_DIR]. It uses WebSocket port 8765 unless the tree has the "-wsPort" switch
  (today only on branch b/parallel-base and branches built on it: grep -q -- '-wsPort' unity/Assets/Scripts/Runtime/TelemetryHub.cs),
  in which case `WS_PORT=<port> cs-tests/playtest.sh OUT` picks the port. This lane may use ports 8791 to 8798 only.
  A Play check needs a full Unity Library (about 1 GB, minutes to import) and real GLB files, so it is OPTIONAL and off
  by default.
- Branch naming: `b/<topic>`. Local branches live in refs/heads/b/*; some are also pushed (refs/remotes/origin/b/*).
  Many branches currently have no commits of their own yet; the tool must report that plainly ("nothing to merge").
  Several team branches share the same two base commits (branch b/parallel-base); identical changes must not be
  reported as conflicts between them.

## Files and binding interfaces (all under unity/tools/integration/)

### merge_matrix.py   (library + CLI)
    python3 unity/tools/integration/merge_matrix.py [--repo PATH] [--base origin/main] [--branches b/x b/y ...]
            [--include-remote] [--pattern 'b/*'] [--no-pairs] [--no-stack] [--fetch] [--out results.json] [--markdown table.md]
    Default branch set: every local branch matching --pattern, plus (with --include-remote) origin/<pattern> branches that
    have no local branch of the same name. A branch named in --branches that does not exist is listed with status "missing".
    Exit code: 0 when it ran (conflicts are data, not a failure), 2 when it could not run (not a repo, git too old, bad base).
    With --strict: exit 1 when any branch has status "conflict" or any flag of severity "error".
    JSON written to --out (and printed to stdout when --out is absent), schema_version 1:
    {
      "schema_version": 1,
      "generated_at": "<ISO 8601 UTC>",
      "repo": "<abs path>",
      "base": {"ref": "origin/main", "sha": "<40 hex>"},
      "branches": [
        {"name": "b/x", "sha": "<40 hex>", "ahead": 3, "behind": 5,
         "status": "missing" | "nothing_to_merge" | "clean" | "conflict" | "error",
         "merged_tree": "<tree sha or null>",
         "files": {"added": [...], "modified": [...], "deleted": [...], "renamed": [["old","new"], ...]},
         "conflicts": [{"path": "...", "kind": "content" | "add/add" | "modify/delete" | "rename" | "other", "detail": "..."}],
         "flags": [{"code": "...", "severity": "error" | "warning" | "info", "paths": [...], "detail": "..."}],
         "error": "<message or null>"}
      ],
      "pairs": [ {"a": "b/x", "b": "b/y", "shared_files": [...], "status": "clean" | "conflict" | "error",
                  "conflicts": [ ...same shape... ]} ],
      "stack": {"order": ["b/x", ...], "merged": ["b/x", ...], "skipped": [{"name": "b/z", "why": "conflict", "conflicts": [...]}],
                "merged_tree": "<tree sha or null>", "merged_commit": "<commit sha or null>"}
    }
    Definitions:
      ahead/behind: commit counts versus base. "nothing_to_merge": ahead == 0, or the merged tree equals the base tree.
      files: `git diff --name-status -M <merge-base> <branch>`.
      Trial merge: `git merge-tree --write-tree --name-only -z --messages <base> <branch>`; exit 0 clean, 1 conflicts
        (parse the conflicted file list and the informational messages to fill "kind"), anything else is "error".
      pairs: for every two branches that are not "missing"/"nothing_to_merge": shared_files = paths both changed versus
        their own merge-base with base; status from `git merge-tree --write-tree <a> <b>`; list a pair only when
        shared_files is non-empty or the pair conflicts. Identical changes merge clean and are NOT conflicts.
      stack: merge branches one after another onto base in a stable order (default: fewest changed files first, name as
        tie-break; override with --order). Each step: merge-tree of (current result, next branch), where the current
        result is turned into a commit with `git commit-tree <tree> -p <prev> -p <branch> -m ...` (dangling commit, no ref).
        A branch that conflicts with the stack is skipped and recorded; the stack continues. merged_commit is the last
        dangling commit (usable by check_branch.py).
    Flags (code, severity):
      outside_owner_folder   error    changed path not under unity/ and not a shared rule file
      shared_rule_file       warning  changes AGENTS.md, PLAN.md, TASKS.md, COMMUNICATION.md or contracts/** (needs the owner's OK; COMMUNICATION.md and TASKS.md are info, not warning)
      edits_existing_file    info     modified or deleted a file that exists on base (many lanes promised new files only); lists paths
      missing_meta           error    new asset under unity/Assets without "<name>.meta" in the merged tree
      orphan_meta            error    "<name>.meta" under unity/Assets whose asset is absent in the merged tree
      duplicate_guid         error    one guid on two different paths in the merged tree, or two branches adding different paths with one guid
      meta_guid_changed      error    a branch changes the guid of an existing .meta
      large_binary           error    added blob > 1 MB that is not an LFS pointer
      behind_base            info     behind > 0 (detail gives the count)
      cs_outside_asmdef_scope info    (skip; reserved)
    The meta checks read file lists and .meta blobs from git objects (`git ls-tree -r`, `git cat-file --batch`), never
    from a working tree. Folder metas: a folder under unity/Assets needs "<folder>.meta" when the folder is new on the
    branch.
    Library use: `from merge_matrix import Repo, analyze` so the other scripts and the tests can call it.

### check_branch.py   (runs the suites on one merged result)
    python3 unity/tools/integration/check_branch.py --target <branch | tree sha | commit sha | "stack"> [--repo PATH]
            [--base origin/main] [--out DIR] [--library-donor PATH] [--suites typecheck,core,mono,tools,extra]
            [--keep] [--timeout-s 900] [--json result.json]
    Steps: resolve the merged tree (for a branch: merge-tree onto base; conflict means status "conflict" and no suites run;
    for "stack": run merge_matrix's stack and use its tree), export it with git archive into <out>/<safe name>/tree,
    clone the donor ScriptAssemblies into tree/unity/Library/ScriptAssemblies, run each suite with a timeout from the
    exported tree, capture each log to <out>/<safe name>/logs/<suite>.log, delete the exported tree unless --keep.
    Suites: typecheck (cs-tests/typecheck.sh --editor), core (dotnet run --project unity/cs-tests/Tests),
    mono (cs-tests/mono-tests.sh), tools (python3 -m unittest discover -s unity/tools/tests), extra (every
    unity/cs-tests/*/run.sh in the tree, each its own suite named extra:<folder>).
    A suite whose entry point is absent in the tree is "skipped" with the reason. A harness problem (typecheck exit 2,
    no dotnet, no donor) is "error", never "fail" and never "pass".
    JSON (schema_version 1): {"schema_version":1,"target":"b/x","base":{"ref":..,"sha":..},"merged_tree":"..","status":"pass"|"fail"|"conflict"|"error",
      "suites":[{"name":"typecheck","status":"pass"|"fail"|"skipped"|"error","seconds":12.3,"exit_code":0,"summary":"<last meaningful lines, at most 600 chars>","log":"<abs path>"}]}
    Exit code: 0 pass, 1 fail or conflict, 2 error.
    Environment for suites: inherit, but set DOTNET_CLI_TELEMETRY_OPTOUT=1 and DOTNET_NOLOGO=1. Run at most one suite at a time
    (the machine is heavily loaded).

### play_check.sh   (optional headless Play-mode check; never run by default)
    unity/tools/integration/play_check.sh --tree DIR --port N [--assets-dir DIR] [--library-donor DIR] [--out DIR]
    DIR is an exported tree kept by `check_branch.py --keep`. Refuses (exit 2, plain message) unless: N is 8791..8798;
    the tree has the -wsPort switch; no other Unity editor has that project path open; the port is free; the donor
    project is not open in an editor (no Temp/UnityLockfile with a live process). Seeds tree/unity/Library with
    `cp -cR <donor Library>` so the import is incremental, points the app at real GLBs with "-assetsDir" when given
    (pass it through to the editor command line; playtest.sh may need it exported as an env var it does not read, so
    document the limit instead of editing playtest.sh), then runs `WS_PORT=N cs-tests/playtest.sh OUT` and reports
    PLAYTEST PASS or FAIL with the output folder. Always stops the editor it started.

### report.py
    python3 unity/tools/integration/report.py --matrix results.json [--checks check1.json check2.json ...] [--out report.md]
    Markdown, plain language, no jargon beyond file paths: a summary line, one table row per branch
    (branch, commits ahead, files changed, merges onto main?, clashes with, rule flags, compile/tests), then a short
    "What each owner should do" list with one line per problem naming the branch and the files. No problem = one line saying so.
    Also `--owner-map owners.json` ({"b/x": "session label"}) to add an Owner column.

### run_all.sh
    One command: runs merge_matrix.py (with --include-remote), then check_branch.py for every branch whose status is
    "clean" and for "stack", then report.py. Arguments: [--out DIR] [--branches ...] [--suites ...] [--base REF].
    Prints the report path and the summary line. Exit 0 when everything is clean and passing, 1 otherwise, 2 on error.

### tests/test_integration.py
    `python3 -m unittest discover -s unity/tools/integration/tests -v`. Builds throwaway git repositories in a temp
    folder (git init, a base commit with a fake unity/Assets layout and .meta files, branches that: merge clean; conflict
    on content; add/add the same path; modify/delete; add an asset without .meta; add an orphan .meta; reuse a guid;
    touch a file outside unity/; touch contracts/; carry identical commits as a sibling branch; have no commits).
    Asserts on statuses, conflict kinds, flags and the stack result, and that after analyze() the repository's refs,
    HEAD, index and working tree are byte-for-byte unchanged (compare `git for-each-ref`, `git status --porcelain`,
    `git worktree list`). Also tests report.py renders every status, and check_branch.py on a tiny repo with fake
    suite scripts (pass, fail, missing, timeout). Never touches the real repository.

### README.md
    What it is for, the one command, each script's options, how to read the report, the safety guarantees (read-only),
    limits (what it cannot detect: semantic conflicts that compile, Unity scene/prefab merges, Play-mode behaviour
    unless play_check runs), and how a session should use it before opening a PR.

## Style
Plain Python, no third-party modules, functions under 60 lines, subprocess calls with lists (never shell=True),
`git -C <repo>` always, every git call checked, clear error messages that say what to do next.
