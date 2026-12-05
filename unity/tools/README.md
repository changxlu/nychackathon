# unity/tools: telemetry test tools (owner B)

Stand-ins for the Unity side of Contract 2 (telemetry) and Contract 4 (overlay commands), so C can build against a recorded session without a headset. Python 3.12 or 3.13, `websockets` 16.0, standard library otherwise.

```
pip install -r unity/tools/requirements.txt
```

All commands below run from the repo root.

## Validate a session

```
python3 unity/tools/validate_session.py unity/tools/samples/s_sample_peg.jsonl
```

```
python3 unity/tools/validate_session.py sessions/<session_id>.jsonl --manifest assets/<case_id>/manifest.json --strict
```

Exit 0 = valid, 1 = violations (each printed as `file:line: error: ...`), 2 = a file cannot be read or used (session, manifest, `ids.json`, task file).

One validator for every task: `fls_peg_transfer` and `fls_pattern_cut` on `case_000`, `chole_cvs` on a real case with `hook`, `clip_applier`, `scissors`, `critical_contact:<id>`, `clip_placed:<id>`, `cut:<id>`. The allowed IDs are read from the repo, not hard-coded:

- Unknown tools, structure IDs, events, tasks, steps and extra keys are errors.
- `case_id` must look like `case_001`. Box-trainer tasks (`fls_peg_transfer`, `fls_pattern_cut`) must carry `"case_000"` (no anatomy, no manifest); `chole_cvs` must not. `null` is an error.
- Structure IDs, first that applies: `--manifest FILE` (Contract 1: they must be in that manifest, and the header `case_id` must equal the manifest's); else the `structures` list of `contracts/ids.json`; else the `STRUCTURE_IDS` constant at the top of the script, with a NOTE. `ids.json` is the register of every ID, so it accepts a structure the session's case does not have: pass `--manifest` for the per-case check that C's scorer applies. `--ids extra.json` adds more in every case (a JSON list of strings, or an object with a `structures` / `structure_ids` / `ids` list). IDs and step names must be lowercase letters, digits and underscores even when listed.
- Tool IDs: the five of AGENTS.md 2.3, plus an optional `tools` list in `contracts/ids.json` (the key C's scorer also reads; absent today).
- Step names, first that applies: `--task-file FILE` for the session's task; else `contracts/tasks/<task_id>.json` (Contract 3); else, for `fls_peg_transfer` only, the built-in `transfer_out`, `transfer_back` (the defaults in `PegTransferTask.cs`), with a NOTE. A task with none of these (today `chole_cvs`, until C publishes its task file) passes with any lowercase_underscore step name and one NOTE line naming the missing file.
- `NOTE:` lines say that a built-in list or a form-only check was used. They are not warnings: `--strict` does not make them errors.
- `--contracts DIR` reads `ids.json` and `tasks/` from another folder; `--no-contracts` reads none (built-in lists only).
- `task_start` is the first event, at `t=0`; `t` never decreases; pose lines exist only between `task_start` and `task_end`; nothing after `task_end`.
- `jaw` is 0 (closed) to 1 (open). `contact` and `force` may be `null`; `force` is otherwise a number >= 0. Our build always writes `null`.
- `--allow-incomplete`: missing `task_end` / open `talk_start` become warnings (live or crashed session).
- `--strict-rate`: pose rate off 30 Hz (median interval per tool, 20% tolerance) is an error instead of a warning.
- `--strict`: every warning is an error (pose rate, no trailing newline, positions that look like millimeters, `overlay_answer` in an assessed session, and what `--allow-incomplete` downgraded).
- From Python: `from validate_session import validate_file, validate_lines`; both return an object with `.errors` and `.warnings` as `(line, message)` lists and `.notes` as a list of strings. Options: `manifest=`, `task_files=`, `ids=`, `contracts=` (a folder, or `False` for none), `strict=`, `strict_rate=`, `allow_incomplete=`.

What the validator cannot see: whether a `drop` line was justified, and whether `task_start` was a grasp. Those two rules are applied by the Unity build (next section) and checked by `cs-tests/playtest.sh`.

## Start and drop rules of the peg transfer task

- **Start.** `task_start` is written at the first successful grasp, with `t = 0` at that instant, and before the first pose line. Nothing else starts the task: there is no start key.
- **Drop.** A `drop` line is written only when a released object leaves the field the tips can reach: it comes to rest more than 0.095 m left or right, or more than 0.065 m in front of or behind, the board centre, or it falls off the table. The build then puts the object back at the front edge of the board. `tool` is the grasper that let go.
- **Not a drop.** Opening the jaw in mid-air over the board. The object lands, stays where it is, and can be picked up again. Nothing is written for it.
- The task ends when the last object is seated on its starting side: `step_complete:transfer_back` and `task_end` carry the same `t`.

## Generate a sample session

```
python3 unity/tools/gen_peg_session.py --out unity/tools/samples/s_sample_peg.jsonl
python3 unity/tools/gen_peg_session.py --out /tmp/assessed.jsonl --seed 7 --mode assessed
```

Deterministic: same `--seed` and `--mode` give the same bytes. About 57 s of `fls_peg_transfer`: header, 30 Hz poses for `grasper_L` and `grasper_R`, `task_start`, one `drop`, `talk_start`/`talk_end`, `step_complete:transfer_out`, `step_complete:transfer_back`, `task_end`. Practice mode adds one `overlay_answer`; assessed mode has none.

It follows the start and drop rules above:

- At `t = 0` `grasper_L` is already on the first object with its jaw open, and closes from there. There is no approach before `task_start`.
- One release beyond the reachable field (`grasper_R` carries an object to x = 0.12 m and opens): `drop` follows about half a second later, and `grasper_R` picks the object up again at the front edge of the board.
- One mid-air release over the board (`grasper_R` opens at the hand-off point): no event; `grasper_R` picks the object up from the board.

The generator prints the times of both releases. `build_marked(seed, mode)` returns them with the rows.

The motion is synthetic, not recorded from Unity. Positions are the Unity scene's (pegs at x = ±0.02 and ±0.04 m, z = -0.02, 0, 0.02 m). Hand sway is smooth and well under a millimeter, so path length is not inflated by jitter (about 1.5 to 2 m per tool). `contact` and `force` are always `null`. `case_id` is `"case_000"`, meaning the peg board (no anatomy).

`samples/s_sample_peg.jsonl` is the output of the first command (seed 1, practice). The tests fail if the two drift apart.

`samples/s_20261205_040314.jsonl` is different: it was recorded by the Unity build in Play mode (real scene, real physics, 30 Hz poses), with the two graspers moved by a script instead of a person. About 41 s, practice mode: 12 transfers with a hand-off each, one `drop`, one `talk_start`/`talk_end`, one `overlay_answer`. It is not a human attempt, so do not present its metrics as anyone's performance.

**That recording was made before the drop rule above.** Its one `drop` line (t = 8.342, `grasper_R`) is a mid-air release over the board at about (0, 0.05, 0.01): the object landed inside the reachable field, which the current build does not write as a drop. Its start already follows the start rule. It still passes the validator, but a scorer reads `drops = 1` from it where the current build would write none for the same motion. It is to be re-recorded with the current `cs-tests/playtest.sh`.

## Replay a session over WebSocket

```
python3 unity/tools/replay_server.py unity/tools/samples/s_sample_peg.jsonl
python3 unity/tools/replay_server.py unity/tools/samples/s_sample_peg.jsonl --speed 4 --loop --auto-answer
```

Serves `ws://localhost:8765` (`--port`, `--host` to change; `--port 0` picks a free port and prints it). One JSON line per text frame, sent verbatim at the recorded timing divided by `--speed` (`--speed 1000` is as fast as possible). Ctrl-C or SIGTERM stops it cleanly.

- Playback starts when the first client connects (`--no-wait` starts at once). A client joining later gets the header line, then the stream from the current point. Unity does not do that: a client that connects mid-session gets no header (`TelemetryHub.cs`). `--no-late-header` makes the replay behave like Unity; do not rely on the late header.
- `--loop` replays forever with a 1 s gap; each pass starts with the header again and `t` restarts.
- Without `--loop` the server stays up after the last line and keeps accepting commands; `--exit-on-end` makes it quit.
- Incoming `overlay_show` / `overlay_clear` are logged as `[cmd] ...`. Unknown `cmd`, unknown `kind`, non-JSON and binary frames are logged as ignored and never stop the server.
- `--auto-answer`: 0.5 s after an `overlay_show` with `kind: "quiz"` and non-empty `options`, sends `{"t":<playback t>,"event":"overlay_answer","id":<id>,"choice":0}` to all clients. These lines are not in the file. `t` is the `t` of the last line sent, so an answer after the end of playback arrives after `task_end` with `task_end`'s `t`. An `overlay_clear` for the same id within the 0.5 s cancels the answer.

## Test client

```
python3 unity/tools/ws_client.py --events-only
python3 unity/tools/ws_client.py --events-only --send-quiz --send-caption --send-clear q_014 --send-unknown
python3 unity/tools/ws_client.py --url ws://localhost:8791 --max-lines 5
```

```
python3 unity/tools/ws_client.py --events-only -i
python3 unity/tools/ws_client.py --events-only --send '{"cmd":"overlay_show","id":"c_1","kind":"caption","text":"Hello","ttl_s":6}'
python3 unity/tools/ws_client.py --duration 70 --out sessions/capture.jsonl
```

Prints received lines and a count by type (lines starting with `#` are the client's own notes). `--send-*` send Contract 4 test commands 0.5 s after connecting (`--send-after`); `--send TEXT` (same as `--send-raw`, repeatable) sends anything. `-i` sends every line typed on stdin: this is how to hand-type overlay commands at the Unity scene. `--out FILE` writes the received lines only, so the capture can go straight into `validate_session.py`. `--duration S` or `--max-lines N` to stop early.

## Tests

```
python3 -m unittest discover -s unity/tools/tests -v
```

Covers: the sample is what the generator writes; every file in `samples/` passes validation; the generated session follows the start and drop rules (several seeds, both modes); a table of corrupted sessions, each failing with its own message and line number; a `chole_cvs` session with every tool, structure and event kind, with and without a task file; IDs and steps read from a contracts folder, the NOTE lines, unusable contract files; `--manifest`, `--task-file`, `--ids`, `--contracts`, `--no-contracts`, `--strict`; the replay server end to end on a free port (full stream, unknown `cmd`, malformed and binary frames, quiz auto-answer, late joiner, `--loop`, Ctrl-C); the client. The validator tests use their own temporary contracts folders, so they do not change when `/contracts` does. If `contracts/telemetry.schema.json` exists the ID lists are compared with it, and if the `jsonschema` package is installed every sample line is checked against it.
