# Overlay and voice conformance kit (owner B)

Proves the two-way socket on `ws://localhost:8765` follows AGENTS.md Contract 4, Contract 2, 2.4 and 4.18, with or without Unity. Python 3.12 or 3.13, `websockets` 16.0 (`pip install -r unity/tools/requirements.txt`). All commands run from the repo root. Training only, not for clinical use.

## Run it

Without Unity (in-process replay of `samples/s_sample_peg.jsonl` on a free port, quiz cards auto-answered with choice 0):

```
python3 unity/tools/conformance/run.py --replay
python3 unity/tools/conformance/run.py --replay --like-unity
```

With Unity (scene in Play mode, a task running, since Unity sends nothing before `task_start`):

```
python3 unity/tools/conformance/run.py --url ws://localhost:8765
python3 unity/tools/conformance/run.py --url ws://localhost:8765 --interactive
```

Line for C: `python3 unity/tools/conformance/run.py --replay` tests without Unity; `--url ws://localhost:8765` instead tests Unity with a task running. `overlay_cli.py example quiz` sends one card.

- Output: one row per case (`CASE  GROUP  STATUS  TIME  DETAIL`), then a counts line naming the target and URL.
- Status: `pass`, `fail`, `skip` (cannot run here, for example no telemetry), `manual` (only a person at the screen can tell).
- Exit 0 no failures (skip and manual allowed), 1 a case failed, 2 cannot connect or bad usage or file.
- `--like-unity` (with `--replay`): no header for a client that joins mid-session, as Unity does today. Expected result: `robust_late_joiner_header_first` fails, the rest pass.
- `-k NAME` / `--only NAME` and `--skip NAME` take a case or a group (`overlay`, `robustness`, `events`), repeatable.
- `--list` prints every case with its group and one-line description, no socket needed.
- `--interactive`: cases that need eyes or hands print `ACTION: ... [y/n]` on stderr and read the answer from stdin. Each case gets 150 s extra to wait for you.
- `--json`: stdout is one object `{"url","target","ok","counts","results":[{"name","group","status","seconds","detail"}]}`.
- `--manifest FILE` / `--ids FILE`: structure ids allowed in `anchor` and `highlight` (default: `validate_session.STRUCTURE_IDS` plus `contracts/ids.json`).
- `--speed` (default 10), `--duration` (capture seconds, default 5), `-v` (progress on stderr, full details, replay log tail).
- No Unity: "cannot connect to URL: is Unity in Play mode? Or use --replay", exit 2.

## Send one card

`unity/tools/overlay_cli.py` validates every command against Contract 4 before sending and refuses anything outside it (`--raw` sends it anyway, with a warning).

```
python3 unity/tools/overlay_cli.py example quiz --dry-run
python3 unity/tools/overlay_cli.py example quiz --replay
python3 unity/tools/overlay_cli.py example caption
python3 unity/tools/overlay_cli.py show --kind hint --text "Sample hint text." --anchor null --ttl 10
python3 unity/tools/overlay_cli.py clear q_014
python3 unity/tools/overlay_cli.py scenario unity/tools/conformance/scenarios/quiz_answer.json --replay
python3 unity/tools/overlay_cli.py watch
```

- Output prefixes: `-> ` sent, `<- ` received (events show `t`), `# ` note, `REFUSED: ` validator error, `!! ` a reply that breaks Contract 4.
- `--dry-run` needs nothing running. `--replay` needs no Unity. `--json` puts only received lines on stdout.
- Scenarios in `scenarios/` use only the Contract 4 example text or neutral strings. `quiz_answer.json` waits 30 s for an answer: met by the replay's auto-answer; on Unity a person must answer the card.

## Cases

| Case | Group | Checks | On the wire against Unity |
|---|---|---|---|
| `overlay_show_clear_quiz` | overlay | quiz card shown, then cleared by id | connection alive only; card on screen is visual |
| `overlay_show_clear_hint` | overlay | hint card shown, then cleared by id | connection alive only |
| `overlay_show_clear_label` | overlay | label anchored to `gallbladder` with highlight, then cleared | connection alive only |
| `overlay_show_clear_caption` | overlay | caption shown, then cleared by id | connection alive only |
| `overlay_anchor_null` | overlay | `anchor: null` (screen corner) accepted | position is visual |
| `overlay_anchor_structure` | overlay | anchor to `cystic_duct` accepted | position is visual |
| `overlay_highlight_list` | overlay | highlight list of two structures accepted | outline is visual |
| `overlay_ttl_expiry` | overlay | caption with `ttl_s` 2 expires by itself | expiry is visual; no message on expiry |
| `overlay_pause_true` | overlay | quiz with `pause: true` accepted, then cleared | pause is visual |
| `overlay_contract_examples` | overlay | the three Contract 4 example commands, in order | connection alive only |
| `robust_unknown_cmd_ignored` | robustness | unknown `cmd` ignored, a valid card still works (4.18) | yes: no disconnect |
| `robust_malformed_json_survived` | robustness | malformed, empty, non-object frames survived | yes: no disconnect |
| `robust_binary_frame_ignored` | robustness | binary frame ignored | yes: no disconnect |
| `robust_two_clients` | robustness | two clients get the same stream and can both send | yes, needs a running task |
| `robust_client_drop_isolated` | robustness | one client dropping does not hurt the other | yes |
| `robust_late_joiner_header_first` | robustness | a client joining mid-session gets the header first | yes; fails on Unity today (Known gaps) |
| `event_overlay_answer_shape` | events | `overlay_answer` carries the id, a zero-based `choice` and `t` | yes, with a person answering (`--interactive`), else manual |
| `event_talk_start_end` | events | `talk_start` then `talk_end`, both with `t`, in order | yes, with a person holding the talk button (`--interactive`), else manual |
| `event_stream_contract2` | events | every line in the capture window validates as Contract 2 | yes, needs a running task, else skip |
| `event_header_shape` | events | header has exactly the Contract 2 keys, `schema_version` 1, valid mode | yes, needs a running task, else skip |

Against the replay, the overlay and robustness cases also check that the server received the frames sent.

## Rehearse without C

`unity/tools/fake_c.py` is a test stand-in for C's service, for demo rehearsal only. It is not the AI attending: no LLM, no speech, no scores.

```
python3 unity/tools/fake_c.py --replay
python3 unity/tools/fake_c.py --url ws://localhost:8765 --quiz-step transfer_out
```

- On every `talk_end` it sends one fixed caption.
- On `step_complete:<quiz_step>` it sends the Contract 4 example quiz card, in practice mode only (no quiz cards in assessed mode).
- Prints every `overlay_answer`, `talk_start` and `talk_end` with its `t`.

## What the wire cannot show

Contract 4 has no acknowledgement. Unity sends nothing back for `overlay_show`, `overlay_clear` or a `ttl_s` expiry. So against Unity the kit can only prove the connection stayed alive after each command. Whether the card appeared, where it sits (`anchor`), what is outlined (`highlight`), when it disappears (`ttl_s`, clear) and whether physics paused (`pause`) are visual: those cases report `wire only` or `manual`, or ask you with `--interactive`.

## Known gaps

- Unity sends no header to a client that joins mid-session (`TelemetryHub.cs`, `HeaderLine`). `robust_late_joiner_header_first` fails against Unity and with `--like-unity`. Another lane is building the fix.
- Unity sends nothing until a task starts, and drops `talk_start`, `talk_end` and `overlay_answer` when no task runs. Start a task before running the kit against Unity.
- Unity accepts `overlay_clear` without an `id` and clears every card. That is outside Contract 4, so `overlay_contract.py` and `overlay_cli.py` refuse it (send it with `overlay_cli.py send` or `--raw` if you must).
