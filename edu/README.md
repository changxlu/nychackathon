# /edu: scoring engine and web app (owner C)

Scores a recorded session from telemetry alone, and serves the learner-facing web app. Python 3.9 or later, standard library only, tested on 3.13.

## Run

From the repo root:

```bash
# Score a session (prints the score output from AGENTS.md section 3)
python -m edu.scorer sessions/fake_peg.jsonl --overlay-log edu/fixtures/fake_peg.overlay.jsonl
python -m edu.scorer sessions/fake_peg_assessed.jsonl --overlay-log edu/fixtures/fake_peg_assessed.overlay.jsonl --history sessions --out /tmp/fake_peg_assessed.score.json

# Web app on http://localhost:3000 (Practice, Courses, score page with replay)
python -m edu.app

# Tests
python -m unittest discover -s edu/tests -t .

# Regenerate the fake sessions and the placeholder case (output is byte-identical)
python edu/tools/make_fake_session.py
python edu/tools/make_placeholder_case.py
```

Exit code 0 means scored (pass or fail). Exit code 2 means an input broke a contract or could not be read; the message names the file, and the line where there is one.

## What is here

| Path | What |
|---|---|
| `contracts/tasks/fls_peg_transfer.json` | Contract 3 task file. Every target names its published source. |
| `sessions/fake_peg.jsonl` | Fake practice attempt: 52.1 s, 0 drops, 2 spoken questions, 3 quiz answers. Fails on time. |
| `sessions/fake_peg_assessed.jsonl` | Fake assessed attempt: 44.6 s, 0 drops. Passes. |
| `edu/fixtures/fake_peg.overlay.jsonl`, `fake_peg_assessed.overlay.jsonl` | C's logs of the overlay commands sent during each fake session. The assessed one holds no cards. |
| `edu/fixtures/assets/case_999/manifest.json` | Placeholder case manifest (liver, gallbladder, cystic duct, cystic artery). Not scan-derived. Use it with `--assets edu/fixtures/assets`. Its four sphere GLBs are not committed, because GLBs go through Git LFS (AGENTS.md 2.7); `python edu/tools/make_placeholder_case.py` writes them. |
| `edu/scorer/` | The scorer. `SessionScorer` takes lines one at a time, so the WebSocket path can reuse it. |
| `edu/tools/` | Generators for the fake sessions and the placeholder case. |
| `edu/app/` | The web app: a standard-library server plus static pages, no build step and no network needed. |
| `edu/tests/` | 65 tests covering the rules in AGENTS.md 2.6 and section 4, unreadable inputs, and the web app. |

## Web app

`python -m edu.app` serves three screens. There is no quiz tab: quizzes live in the task overlay (AGENTS.md 4.15).

- **Practice:** what is ready to practice, and every recorded attempt found in `sessions/` and `unity/tools/samples/`, scored on request. Add folders with `--sessions DIR`.
- **Courses:** all tracks, most marked "Coming soon". Edit `edu/app/catalog.json` to change them, the product name, or the note shown on a recording.
- **Attempt:** the verdict and feedback from the scorer, each measure beside its target and published source, and a replay of the tool-tip paths with every recorded event to jump to.

The pages never compute a score. Each request runs the scorer on the raw session file, so the screen, `/api/attempts/<id>/score` and the command line always agree. A recording that cannot be scored is listed with the reason. The replay draws only what the telemetry holds (tool-tip positions and jaw state) with a scale bar; it does not draw the board or pegs.

## How a score is produced

- `time_s`: `task_end` minus `task_start`.
- `drops`: number of `drop` events.
- `path_m`: distance travelled by each tool tip between `task_start` and `task_end`, summed over tools. Raw positions, no smoothing.
- `critical_contacts`: number of `critical_contact:<structure>` events.
- `pass`: true only if the attempt has `task_start`, `task_end` and every step, and every sourced `target` and `max` is met. Values are rounded first and then compared, so the number shown is the number judged.
- `feedback`: plain sentences built in code from the numbers. The LLM judge can add coaching text later; it never changes numbers.

Unknown tool, structure, step or event IDs stop the run, and so does a `case_id` with no manifest. The one exception is `case_000`, B's ID for box-trainer tasks with no anatomy; `null` is not accepted. A structure ID is valid only if the session's own case manifest (`assets/<case_id>/manifest.json`) lists it; `contracts/ids.json` is the register of names and does not add structures to a case.

## Sources for the peg-transfer targets

- **48 s target and "no drops":** FLS Technical Skills Proficiency-Based Training Curriculum, Scott and Ritter for the SAGES FLS committee, updated May 2019. Task 1 proficiency is 48 seconds with no objects dropped outside the field of view. https://www.flsprogram.org/wp-content/uploads/2014/02/Proficiency-Based-Curriculum-updated-May-2019-v24-.pdf
- **300 s maximum:** FLS Manual Skills Written Instructions and Performance Guidelines, revised February 2014. https://www.flsprogram.org/wp-content/uploads/2014/03/Revised-Manual-Skills-Guidelines-February-2014.pdf

`path_m` and `critical_contacts` have no published target for this task, so they are shown without a pass line.

## Decisions made here that C can change

1. **Simulated entrustment level.** Pass rate over one learner's attempts at one task in one mode: no passes is 1, under 50% is 2, under 80% or fewer than three attempts is 3, otherwise 4. A placeholder for the demo, in `entrustment_level()`.
2. **What counts as an assist.** In practice mode: each `hint` card plus each push-to-talk question (`talk_start`), counted when asked even if the task ends before the answer. `label` and `caption` cards are not counted. In assessed mode spoken questions are not assists, and any hint or quiz card raises the flag `hint_or_quiz_in_assessed_mode`.
3. **Overlay log.** Quiz results need to know what C sent, which is not in B's telemetry. The scorer reads a `.jsonl` whose first line names the session (`{"schema_version":1,"session_id":"..."}`), followed by the `overlay_show` commands C sent, each with a private `t` and, on quiz lines, a private `answer` (index of the correct option). A log for a different session is rejected, and cards outside the task window are not counted. Without a log, hints cannot be counted: the score carries `hints_uncounted_no_overlay_log`, and if answers exist `quiz.correct` is `null` with `quiz_unscored_no_overlay_log`.
4. **No sourced targets.** If a task file has no sourced target at all, `pass` and `entrustment_level` are `null`.
5. **No limit on `critical_contacts` for peg transfer.** The Contract 3 example in AGENTS.md shows `{"max":0}` with no source. Under 2.6 that gets no pass line, so the task file leaves it as a raw metric.

## Open questions for the other owners

- **B, `drop` meaning.** The published criterion is no objects dropped *outside the field of view*; an object dropped in view and picked up again is not penalized. Either `drop` is emitted only for objects that leave the view or cannot be retrieved, or our pass line is stricter than the source it cites.
- **B, timing.** FLS times the task from first touch of the first object to release of the last. `task_start` and `task_end` should be emitted at those moments for the 48 s comparison to be fair.
- **B, peg object IDs.** There is no ID for the peg objects, so the fake sessions carry `contact: null`. If the real build reports contact with an ID that is not in `contracts/ids.json`, the scorer stops with an error.

Nothing here touches another owner's folder. The placeholder case sits under `/edu` because `/assets` is A's and its GLBs go through Git LFS. A's real cases (`case_001`, `case_002`, on unmerged `a/` branches when this was written) follow Contract 1, so sessions that name them will validate against the real manifests with no change here.
