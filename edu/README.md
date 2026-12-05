# /edu: scoring engine (owner C)

Scores a recorded session from telemetry alone. Python 3.9 or later, standard library only, tested on 3.13.

## Run

From the repo root:

```bash
# Score a session (prints the score output from AGENTS.md section 3)
python -m edu.scorer sessions/fake_peg.jsonl --overlay-log edu/fixtures/fake_peg.overlay.jsonl
python -m edu.scorer sessions/fake_peg_assessed.jsonl --history sessions --out scores/fake_peg_assessed.json

# Tests
python -m unittest discover -s edu/tests -t .

# Regenerate the fake sessions and the placeholder case (output is byte-identical)
python edu/tools/make_fake_session.py
python edu/tools/make_placeholder_case.py
```

Exit code 0 means scored (pass or fail). Exit code 2 means the input broke a contract; the message names the file and line.

## What is here

| Path | What |
|---|---|
| `contracts/tasks/fls_peg_transfer.json` | Contract 3 task file. Every target names its published source. |
| `sessions/fake_peg.jsonl` | Fake practice attempt: 52.1 s, 0 drops, 2 spoken questions, 3 quiz answers. Fails on time. |
| `sessions/fake_peg_assessed.jsonl` | Fake assessed attempt: 44.6 s, 0 drops. Passes. |
| `edu/fixtures/fake_peg.overlay.jsonl` | C's log of the overlay commands sent during `fake_peg`. |
| `edu/fixtures/assets/case_000/` | Placeholder case: four spheres (liver, gallbladder, cystic duct, cystic artery) and a Contract 1 manifest. Not scan-derived. Use it with `--assets edu/fixtures/assets`. |
| `edu/scorer/` | The scorer. `SessionScorer` takes lines one at a time, so the WebSocket path can reuse it. |
| `edu/tools/` | Generators for the fake sessions and the placeholder case. |
| `edu/tests/` | 30 tests covering the rules in AGENTS.md 2.6 and section 4. |

## How a score is produced

- `time_s`: `task_end` minus `task_start`.
- `drops`: number of `drop` events.
- `path_m`: distance travelled by each tool tip between `task_start` and `task_end`, summed over tools. Raw positions, no smoothing.
- `critical_contacts`: number of `critical_contact:<structure>` events.
- `pass`: true only if the attempt has `task_start`, `task_end` and every step, and every sourced `target` and `max` is met. Values are rounded first and then compared, so the number shown is the number judged.
- `feedback`: plain sentences built in code from the numbers. The LLM judge can add coaching text later; it never changes numbers.

Unknown tool, structure, step or event IDs stop the run. Structure IDs are read from `assets/<case_id>/manifest.json` and from `contracts/ids.json` once that file exists.

## Sources for the peg-transfer targets

- **48 s target and "no drops":** FLS Technical Skills Proficiency-Based Training Curriculum, Scott and Ritter for the SAGES FLS committee, updated May 2019. Task 1 proficiency is 48 seconds with no objects dropped outside the field of view. https://www.flsprogram.org/wp-content/uploads/2014/02/Proficiency-Based-Curriculum-updated-May-2019-v24-.pdf
- **300 s maximum:** FLS Manual Skills Written Instructions and Performance Guidelines, revised February 2014. https://www.flsprogram.org/wp-content/uploads/2014/03/Revised-Manual-Skills-Guidelines-February-2014.pdf

`path_m` and `critical_contacts` have no published target for this task, so they are shown without a pass line.

## Decisions made here that C can change

1. **Simulated entrustment level.** Pass rate over one learner's attempts at one task in one mode: no passes is 1, under 50% is 2, under 80% or fewer than three attempts is 3, otherwise 4. A placeholder for the demo, in `entrustment_level()`.
2. **What counts as an assist.** In practice mode: each `hint` card plus each completed push-to-talk exchange (`talk_end`). `label` and `caption` cards are not counted. In assessed mode spoken questions are not assists, and any hint or quiz card raises the flag `hint_or_quiz_in_assessed_mode`.
3. **Overlay log.** Quiz results need to know what C sent, which is not in B's telemetry. The scorer reads a `.jsonl` of the `overlay_show` commands C sent, with one private field on quiz lines, `answer` (index of the correct option). Without that log, `quiz.correct` is `null` and the score carries the flag `quiz_unscored_no_overlay_log`.
4. **No sourced targets.** If a task file has no sourced target at all, `pass` and `entrustment_level` are `null`.
5. **No limit on `critical_contacts` for peg transfer.** The Contract 3 example in AGENTS.md shows `{"max":0}` with no source. Under 2.6 that gets no pass line, so the task file leaves it as a raw metric.

## Open questions for the other owners

- **B, `drop` meaning.** The published criterion is no objects dropped *outside the field of view*; an object dropped in view and picked up again is not penalized. Either `drop` is emitted only for objects that leave the view or cannot be retrieved, or our pass line is stricter than the source it cites.
- **B, timing.** FLS times the task from first touch of the first object to release of the last. `task_start` and `task_end` should be emitted at those moments for the 48 s comparison to be fair.
- **B, peg object IDs.** There is no ID for the peg objects, so the fake sessions carry `contact: null`. If the real build reports contact with an ID that is not in `contracts/ids.json`, the scorer stops with an error.

Nothing here touches another owner's folder. The placeholder case sits under `/edu` because `/assets` is A's and its GLBs go through Git LFS. A's real cases (`case_001`, `case_002`, on unmerged `a/` branches when this was written) follow Contract 1, so sessions that name them will validate against the real manifests with no change here.

## Lines to paste into shared files

`AGENTS.md` 2.11:

```
- C, scorer on a recorded session: `python -m edu.scorer sessions/fake_peg.jsonl --overlay-log edu/fixtures/fake_peg.overlay.jsonl`
```

`TASKS.md` roster:

```
| C-Yohan | C | Claude cloud session |
```

`COMMUNICATION.md` Messages:

```
- [time] [C-Yohan] @B-William: Emit drop only for objects lost from view or unretrievable; put task_start at first touch, task_end at last release. FLS targets assume both.
- [time] [C-Yohan] @B-William: Which ID will contact carry for peg objects? Scorer rejects IDs missing from contracts/ids.json.
```
