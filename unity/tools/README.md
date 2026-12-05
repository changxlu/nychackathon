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
python3 unity/tools/validate_session.py sessions/<session_id>.jsonl --manifest assets/<case_id>/manifest.json --task-file contracts/tasks/<task_id>.json --strict
```

Exit 0 = valid, 1 = violations (each printed as `file:line: error: ...`), 2 = cannot read file.

- Unknown tools, structure IDs, events, tasks, steps and extra keys are errors.
- `case_id` must look like `case_001`. Box-trainer tasks (`fls_peg_transfer`, `fls_pattern_cut`) must carry `"case_000"` (no anatomy, no manifest); `chole_cvs` must not. `null` is an error.
- Structure IDs: with `--manifest FILE` (Contract 1) they must be in that manifest and the header `case_id` must equal the manifest's. Without it they are the `STRUCTURE_IDS` constant at the top of the script (`liver`, `gallbladder`, `cystic_duct`, `cystic_artery`). `--ids extra.json` adds more in both cases (a JSON list of strings, or an object with a `structures` / `structure_ids` / `ids` list). IDs and step names must be lowercase letters, digits and underscores even when listed.
- Step names are known for `fls_peg_transfer` only. For other tasks pass `--task-file contracts/tasks/<task_id>.json`.
- `task_start` is the first event, at `t=0`; `t` never decreases; pose lines exist only between `task_start` and `task_end`; nothing after `task_end`.
- `jaw` is 0 (closed) to 1 (open). `contact` and `force` may be `null`; `force` is otherwise a number >= 0. Our build always writes `null`.
- `--allow-incomplete`: missing `task_end` / open `talk_start` become warnings (live or crashed session).
- `--strict-rate`: pose rate off 30 Hz (median interval per tool, 20% tolerance) is an error instead of a warning.
- `--strict`: every warning is an error (pose rate, no trailing newline, positions that look like millimeters, `overlay_answer` in an assessed session, and what `--allow-incomplete` downgraded).
- From Python: `from validate_session import validate_file, validate_lines`; both return an object with `.errors` and `.warnings` as `(line, message)` lists.

## Generate a sample session

```
python3 unity/tools/gen_peg_session.py --out unity/tools/samples/s_sample_peg.jsonl
python3 unity/tools/gen_peg_session.py --out /tmp/assessed.jsonl --seed 7 --mode assessed
```

Deterministic: same `--seed` and `--mode` give the same bytes. About 60 s of `fls_peg_transfer`: header, 30 Hz poses for `grasper_L` and `grasper_R`, `task_start`, one `drop`, `talk_start`/`talk_end`, `step_complete:transfer_out`, `step_complete:transfer_back`, `task_end`. Practice mode adds one `overlay_answer`; assessed mode has none.

The motion is synthetic, not recorded from Unity. Hand sway is smooth and well under a millimeter, so path length is not inflated by jitter (about 2.8 m per tool). `contact` and `force` are always `null`. `case_id` is `"case_000"`, meaning the peg board (no anatomy).

`samples/s_sample_peg.jsonl` is the output of the first command (seed 1, practice). The tests fail if the two drift apart.

`samples/s_20261205_040314.jsonl` is different: it was recorded by the Unity build in Play mode (real scene, real physics, 30 Hz poses), with the two graspers moved by a script instead of a person. About 41 s, practice mode: 12 transfers with a hand-off each, one deliberate `drop`, one `talk_start`/`talk_end`, one `overlay_answer`. Use it to test a scorer against what Unity really writes. It is not a human attempt, so do not present its metrics as anyone's performance.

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

Covers: the sample is what the generator writes and passes validation; a table of corrupted sessions, each failing with its own message and line number; `--manifest`, `--task-file`, `--ids`, `--strict`; the replay server end to end on a free port (full stream, unknown `cmd`, malformed and binary frames, quiz auto-answer, late joiner, `--loop`, Ctrl-C); the client. If `contracts/telemetry.schema.json` exists the ID lists are compared with it, and if the `jsonschema` package is installed every sample line is checked against it.
