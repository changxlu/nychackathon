# /edu: scoring engine and web app (owner C)

Scores a recorded session from telemetry alone, and serves the learner-facing web app. Python 3.9 or later, standard library only, tested on 3.13.

## Run

From the repo root:

```bash
# Score a session (prints the score output from AGENTS.md section 3)
python -m edu.scorer sessions/fake_peg.jsonl --overlay-log edu/fixtures/fake_peg.overlay.jsonl
python -m edu.scorer sessions/fake_peg_assessed.jsonl --overlay-log edu/fixtures/fake_peg_assessed.overlay.jsonl --history sessions --out /tmp/fake_peg_assessed.score.json

# Web app server on http://localhost:3000 (API only for now; the pages were removed for a rebuild)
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
| `edu/attending/` | In-task attending: decides which overlay cards to send and answers questions. See Phase 2 below. |
| `edu/judge/` | Gate for AI feedback text: words only, with no number, verdict or official-sounding wording. |
| `edu/reports/` | Program grid, insurer report and curriculum progress as data and file exports. No pages. |
| `edu/data/` | Swappable data: quiz banks, rubrics and curricula. Adding one needs no code change. |
| `edu/app/` | The web app: a standard-library server plus static pages, no build step and no network needed. |
| `edu/tests/` | 105 tests covering the rules in AGENTS.md 2.6 and section 4, unreadable inputs, the web app, and Phase 2. |

## Web app

**The pages were removed for a rebuild.** `edu/app/static/` holds a placeholder `index.html` plus the first rebuilt page: the voice panel at `/voice` (see "Voice: push-to-talk" below). The server and every `/api/...` route below still work; the page descriptions in this file (Practice, score page, Program, Insurer report, Skill record, Your OR) describe the old pages and say what the new ones must cover.

`python -m edu.app` serves three screens. There is no quiz tab: quizzes live in the task overlay (AGENTS.md 4.15).

- **Practice:** what is ready to practice, and every recorded attempt found in `sessions/` and `unity/tools/samples/`, scored on request. Add folders with `--sessions DIR`.
- **Courses:** all tracks, most marked "Coming soon". Edit `edu/app/catalog.json` to change them, the product name, or the note shown on a recording.
- **Attempt:** the verdict and feedback from the scorer, each measure beside its target and published source, and a replay of the tool-tip paths with every recorded event to jump to.

The pages never compute a score. Each request runs the scorer on the raw session file, so the screen, `/api/attempts/<id>/score` and the command line always agree. A recording that cannot be scored is listed with the reason. The replay draws only what the telemetry holds (tool-tip positions and jaw state) with a scale bar; it does not draw the board or pegs.

## Phase 2: attending, judge, reports (no pages yet)

```bash
pip install -r edu/requirements.txt            # only the attending needs it (websockets, same pin as unity/tools)

# Attending: connect before the task starts. --ask also answers questions typed in this terminal.
python -m edu.attending --ask                   # ws://localhost:8765
# Try it without Unity, against B's replay server:
python unity/tools/replay_server.py unity/tools/samples/s_sample_peg.jsonl --port 8791 --auto-answer --exit-on-end &
python -m edu.attending --url ws://localhost:8791 --once --sessions /tmp/attending

# Reports on a generated mock cohort (invented learners, written outside the repo)
python edu/tools/make_mock_cohort.py /tmp/cohort
python -m edu.reports grid --sessions /tmp/cohort
python -m edu.reports insurer --sessions /tmp/cohort --format md --out /tmp/insurer.md
python -m edu.reports progress --sessions /tmp/cohort --curriculum laparoscopic_fundamentals
```

- **Task file for `chole_cvs`** (`contracts/tasks/chole_cvs.json`): B's eight step names. It has no numeric limits, because none has a published source.
- **Rubrics** (`edu/data/rubrics/<task_id>.json`): sourced rules beyond numeric limits, judged by the scorer like any sourced limit, plus coaching tips. `chole_cvs` has two, both from the SAGES Safe Cholecystectomy Program: confirm the critical view before any clip or cut, and clip and cut only the cystic duct and artery. The "two views" in the coaching text is that program's doublet view (front and back) under strategy 1. A rule with no source is not judged. A program adjusts its rubric here without touching the Contract 3 task file. A rubric that is present but wrong stops the run: unknown event or step names, a duplicate rule ID, another task's `task_id`, or a `--rubrics` folder that does not exist. A rule that saw no clip or cut is reported as "not put to the test", not as followed.
- **Attending** (`edu/attending/`): reads telemetry, sends `overlay_show` and `overlay_clear`, and writes `sessions/<session_id>.overlay.jsonl`. The app and the reports find that file beside the session; the scorer command takes it with `--overlay-log`. Bank cards follow B's card rules: they fire on `step_complete` or `critical_contact` (one caption fires on `drop`), one at a time, quizzes last 15 to 20 s, text under 12 words, at most 4 options, with `anchor` and `highlight` limited to structures in the case manifest. A card that has waited more than 12 s for its turn is dropped, so a question never arrives long after its moment. Assessed attempts get no cards. A line with an unusable `t` is ignored and never ends the session.
- **Questions:** answers come from the quiz bank's own `faq` list by keyword, with no model. An answer shows at once in a screen corner, beside any bank card, and may run longer than 12 words. A typed question that gets help is answered with a `hint` card, which the scorer counts as an assist; "I do not have an answer" is a `caption` and is not counted; a spoken question is already counted through `talk_start`, so its answer is a `caption`. Any mode other than `practice` is treated as assessed: fixed answers about controls and safety only. A model-backed responder can be passed in; it is used in practice mode only, its text goes through the same word filter as the judge, and the fixed answer is used if it fails. Voice is the browser's own speech-to-text and speech synthesis on the `/voice` page (see below); no extra key or package.
- **Judge** (`edu/judge/`): `coaching(score, rows, rubric, provider=None)`. With no provider it returns fixed tips chosen in code from the rubric. A provider is any function that takes the prompt and returns text. Model text is coaching in words only: it is shown only if it holds no numeral, no spelled-out count, no word about the verdict (pass, fail, success and the like) and no wording that implies an official assessment. The page shows the numbers and the verdict from the scorer beside it. This is a strict word filter, not a proof; it errs toward refusing text and using the fixed tips. The word "one" is allowed. No provider is wired in yet.
- **Reports** (`edu/reports/`): the grid keeps practice and assessed apart; the insurer report covers assessed attempts only, lists each limit and rule with its source, and shows any assists or help flags recorded in an assessed attempt instead of hiding them; curriculum progress lists a requirement with no source without a "met" line. A recording counts once: a second file with the same session ID is listed as not scored, and so is a recording with no learner ID. Best and median time use completed attempts only. Attempts are ordered by session ID as text, which is chronological for the simulator's `s_YYYYMMDD_HHMMSS` names; "consecutive passes" is the longest run of passes in that order.
- **Curricula** (`edu/data/curricula/`): one base program per surgery type. A site file with `"extends"` replaces the base's requirement for the same task and mode. `framework_reference` is a free-text label, now the ACGME Surgery Milestones (Yohan's choice; each area of the five-area assessment lists the subcompetencies it relates to, in `relates_to`). A Milestone level is selected by the resident's program, never here; nothing here states that a learner meets an outside body's requirement.

## How a score is produced

- `time_s`: `task_end` minus `task_start`.
- `drops`: number of `drop` events.
- `path_m`: distance travelled by each tool tip between `task_start` and `task_end`, summed over tools. Raw positions, no smoothing.
- `critical_contacts`: number of `critical_contact:<structure>` events.
- Rubric rules: each sourced rule in `edu/data/rubrics/<task_id>.json` is judged from the events and counts toward `pass` like a sourced limit.
- `pass`: true only if the attempt has `task_start`, `task_end` and every step, and every sourced `target` and `max` is met. Values are rounded first and then compared, so the number shown is the number judged.
- `feedback`: plain sentences built in code from the numbers. The LLM judge can add coaching text later; it never changes numbers.

Unknown tool, structure, step or event IDs stop the run, and so does a `case_id` with no manifest. The one exception is `case_000`, B's ID for box-trainer tasks with no anatomy; `null` is not accepted. A structure ID is valid only if the session's own case manifest (`assets/<case_id>/manifest.json`) lists it; `contracts/ids.json` is the register of names and does not add structures to a case.

## Sources for the peg-transfer targets

- **48 s target and "no drops":** FLS Technical Skills Proficiency-Based Training Curriculum, Scott and Ritter for the SAGES FLS committee, updated May 2019. Task 1 proficiency is 48 seconds with no objects dropped outside the field of view. https://www.flsprogram.org/wp-content/uploads/2014/02/Proficiency-Based-Curriculum-updated-May-2019-v24-.pdf
- **300 s maximum:** FLS Manual Skills Written Instructions and Performance Guidelines, revised February 2014. https://www.flsprogram.org/wp-content/uploads/2014/03/Revised-Manual-Skills-Guidelines-February-2014.pdf

`path_m` and `critical_contacts` have no published target for this task, so they are shown without a pass line.

## Decisions made here that C can change

1. **Simulated entrustment level.** Pass rate over one learner's attempts at one task in one mode: fewer than three judged attempts give no level; then no passes is 1, under 50% is 2, under 80% is 3, otherwise 4. The cut points are this project's own, with no published source, and the feedback line says so. A placeholder for the demo, in `entrustment_level()`.
2. **What counts as an assist.** In practice mode: each `hint` card plus each push-to-talk question (`talk_start`), counted when asked even if the task ends before the answer. `label` and `caption` cards are not counted. In assessed mode spoken questions are not assists, and any hint or quiz card raises the flag `hint_or_quiz_in_assessed_mode`.
3. **Overlay log.** Quiz results need to know what C sent, which is not in B's telemetry. The scorer reads a `.jsonl` whose first line names the session (`{"schema_version":1,"session_id":"..."}`), followed by the `overlay_show` commands C sent, each with a private `t` and, on quiz lines, a private `answer` (index of the correct option). A log for a different session is rejected, and cards outside the task window are not counted. Without a log, hints cannot be counted: the score carries `hints_uncounted_no_overlay_log`, and if answers exist `quiz.correct` is `null` with `quiz_unscored_no_overlay_log`.
4. **No sourced targets.** If a task file has no sourced target at all, `pass` and `entrustment_level` are `null`. A broken sourced rubric rule still fails the attempt, but following the rules is not a pass on its own (`chole_cvs` today).
5. **No limit on `critical_contacts` for peg transfer.** The Contract 3 example in AGENTS.md shows `{"max":0}` with no source. Under 2.6 that gets no pass line, so the task file leaves it as a raw metric.

## Open questions for the other owners

- **B, `drop` meaning.** The published criterion is no objects dropped *outside the field of view*; an object dropped in view and picked up again is not penalized. Either `drop` is emitted only for objects that leave the view or cannot be retrieved, or our pass line is stricter than the source it cites.
- **B, timing.** FLS times the task from first touch of the first object to release of the last. `task_start` and `task_end` should be emitted at those moments for the 48 s comparison to be fair.
- **B, peg object IDs.** There is no ID for the peg objects, so the fake sessions carry `contact: null`. If the real build reports contact with an ID that is not in `contracts/ids.json`, the scorer stops with an error.

Nothing here touches another owner's folder. The placeholder case sits under `/edu` because `/assets` is A's and its GLBs go through Git LFS. A's real cases (`case_001`, `case_002`, on unmerged `a/` branches when this was written) follow Contract 1, so sessions that name them will validate against the real manifests with no change here.

## Live link to the simulator

    pip install -r edu/requirements.txt
    python -m edu.app --live            # simulator at ws://localhost:8765; --sim-url to change

Off by default. With `--live` the Practice page shows "Start in the simulator" for each ready task. It sends the Contract 4 `task_launch` command, the attending runs on the incoming telemetry and writes `sessions/<session_id>.overlay.jsonl`, and the score page opens when `task_end` arrives. The score is still computed from the session file the simulator wrote, so the app and the simulator must share the `sessions` folder. With no simulator the button reports "not connected" and recorded attempts work as before. A task that needs anatomy (the catalog's `needs` list, for example the cystic duct and artery for `chole_cvs`) offers only the cases whose manifest holds those structures, and a launch with any other case is refused. A case the simulator's owner has not verified for a task is listed under the task's `untested_cases` in `catalog.json`; the reason is returned as `untested` on that case in `/api/catalog` and on attempts recorded with it, for the pages to show. Tested against a stand-in socket server only (`edu/tests/test_live.py`); not yet run against Unity. The simulator answers each `task_launch` on the socket with `{"reply":"task_launch","accepted":true,...}` or `"accepted":false` and a `reason` from a closed list (`task_running`, `unknown_task`, `unknown_case`, `bad_request`); the shape is in `contracts/commands.schema.json`. `GET /api/live` reports it as `launch_reply`, and `phase` moves from `launched` to `accepted` or `refused`. A simulator that says nothing for 3 s is reported as `no_reply`, and a session that starts anyway is still followed. A launch sent while a task runs leaves `phase` at `running`; `session_from_launch` is true only when the session on screen is the one the app asked for, and `user_id` and `case_id` come from its header. The reply is not telemetry and is never part of a session file.

## Step guide, card switches and decision cards

- **Step guide** (`edu/data/guides/<task_id>.json`): what the attending says on entering each step, which events it corrects, and the decision cards, each with its published source. `edu/attending/guide.py` checks it against the task file.
- **Card switches:** every kind of card is on or off for a session: `announce`, `quiz`, `hints`, `labels`, `captions`, `pause_card`, `bailout_card`, `transcript`. `POST /api/launch` takes `"level": "guided" | "practice"` and `"settings": {"quiz": false, ...}`. They stay on C's side; the command sent to the simulator is unchanged. The switches in force are the first line of the overlay log. In an assessed attempt the help switches cannot be turned on.
- **Guided practice** announces each step as a hint, so every announcement is counted as an assist.
- **Decision cards** are drawn by the simulator as quiz cards and logged with a private `role`: `pause` (before the first clip) and `bailout` (no step completed for the guide's `stall.after_s` during the dissection; that threshold is C's assumption). The scorer does not count them as quiz questions.
- **Spoken answers:** words sent to `POST /api/ask` with `"spoken": true` while a card with options is showing are matched to an option by fixed rules. With `transcript` on, the words and their tags (closed list in `edu/attending/tags.py`; Claude may add tags from that list only) are kept in the overlay log. With it off, only the pick is kept.
- **Follow-ups:** a bank card may fire on `wrong:<card id>` or `tag:<tag>`, so the next card depends on what the learner just answered or said.
- Not yet shown in an assessed attempt: Contract 4 allows no quiz cards there, and decision cards are drawn as quiz cards.

## Five-area assessment, attempt history and the generated recording

- **Instructor view** (`edu/reports/instructor.py`, `GET /api/attempts/<id>/instructor`): the five areas, the rubric rules, the measures and the liability estimate for one attempt as rows of text. The simulator's instructor view draws them; the student view never requests it.
- **Five areas** (`edu/scorer/areas.py`, `GET /api/attempts/<id>/areas`, `python -m edu.scorer.areas SESSION --overlay-log LOG`): technical skill 30, errors and safety 30, decisions 20, communication 10, learning 10. The weights are a product decision, stated in the output.
- **Benchmark file** (`edu/data/benchmarks/<task_id>.json`): the published reference values, each with its source. Scored today: time to dissect the triangle (240 s, SAGES 2026 abstract, real operations), time to clip and cut (168 s, Cholec80, real operations), the sourced safety rules, the pause and bail-out decisions, and the 30 and 90 day re-tests. Everything else (path, smoothness, force, error counts, spoken tags, decision time) is shown with `points: null` and the reason.
- **Index:** `index` is the weighted mean over the areas that could be scored, and `scored_weight` says how much of the hundred that is. It is labeled simulated, is not a pass line, and never changes `pass` or the level in the score output.
- **Clips and cuts** (`edu/scorer/actions.py`, `clips_and_cuts` in the same output): one record per clip and cut, not scored. Where: the acting tool's recorded position at that moment, as a fraction along A's centerline for the structure, and for a cut whether clips lie on both sides of it. With what: the tool on the event beside the tool the step file names. Why: whether the critical view was complete, the pause-card answer, and what the learner said since the action before (30 s at most; words only when the transcript is on). The simulator does not report where a structure was divided, so the position is the tool's; the 30 s and the 10 mm "near the structure" limit are C's assumptions.
- **Attempt history** (`edu/reports/history.py`): attempts needed to first meet the benchmark, and whether it is still met at the first attempt 30 and 90 days later. Dates come from the start time the attending saves in the overlay log (`at`), never from file dates. Practice and assessed histories are separate.
- **Generated recording:** `python edu/tools/make_chole_session.py` rewrites `sessions/generated_chole.jsonl`, a complete eight-step run labeled as generated. `--series DIR` writes a made-up learner's five attempts for trying the history. The step timings are C's, not measurements.

## Claude for coaching and questions

    export ANTHROPIC_API_KEY=...        # never commit it
    python -m edu.app --live

With the key set, the score page asks Claude to word the coaching (`GET /api/attempts/<id>/coaching`) and typed questions in practice mode are answered by Claude (`edu/judge/claude.py`, standard library only). `EDU_MODEL` changes the model. Every reply goes through the judge's word filter first: a reply holding a number, a verdict or official-sounding wording is dropped and the fixed tip or fixed FAQ answer is shown instead. The same happens with no key, no network or a slow reply. Assessed mode never uses the model. Scores, pass and levels are computed before the model is asked and it cannot change them.

## Voice: push-to-talk

With `--live`, the app serves an "Ask the attending" page at `/voice`. Keep that page open in Chrome or Edge on the demo PC and click "Allow microphone" once.

- The learner holds the talk button in the simulator. B sends `talk_start`; the page starts listening. On `talk_end` it stops, sends the words to `POST /api/ask` with `"spoken": true`, speaks the answer and shows it as a caption, and the same text goes to the headset as a `caption` card.
- The page's own Talk button listens too, for the desktop fallback where the learner is not holding a controller.
- The task never waits for the answer.
- Speech to text and text to speech are the browser's own (Web Speech API): no extra key. Chrome sends the audio to its speech service, so the PC needs a network connection. A browser without it, a blocked microphone or no network leaves the typed box, which uses the same path.
- A spoken question is counted as an assist by the scorer from `talk_start`. A typed one is counted when its answer is a `hint`.

Tested with a stand-in simulator and a stand-in speech recogniser. Not yet tested with a real microphone or with Unity.

## Program, insurer report and skill record

Three pages in the web app, all built from `edu/reports` and the same recorded sessions as the Practice page:

- **Program** (`#/program`, `GET /api/program`): each learner by task, with assessed and practice attempts in separate columns, then each curriculum's requirements per learner.
- **Insurer report** (`#/insurer`, `GET /api/insurer`, `GET /api/insurer.md` to download): assessed attempts only, every limit and rule with its published source, and the limits of the record.
- **Skill record** (`#/learner/<user_id>`, `GET /api/learners/<user_id>`): one learner's tasks, requirements and attempts. Each attempt links to its score page, which is the debrief: result, coaching and replay.

The pages add no figures of their own. A requirement or task with no published source is listed without a met or passed line. The level is labeled simulated and appears only after three judged attempts.

## Liability estimate per learner

```bash
python -m edu.reports liability --sessions DIR --format md
```

For each learner with an assessed `chole_cvs` attempt: the estimated complication and malpractice cost per operation and claims per 1,000 operations at their latest simulated performance index, and the change since their first attempt, each with its 90% range. The change is the estimated reduction. Every index point moves the figure; a learner's figure does not depend on the other learners.

The index is read against a reference average and spread in `edu/data/liability_reference.json`. **Those two numbers are placeholders with no source**: replace them with the mean and standard deviation of a named reference group. The rest comes from `edu/research/chole_risk_model`.

**It is an estimate, not a score.** It never feeds `pass`, the level or the index, and it is not an individual's risk or a basis for a premium; the report prints these limits. Code: `edu/reports/liability.py`.

## Your OR: room scan upload

The "Your OR" page (`#/site`) lists the rooms the simulator can load and takes a phone scan of an empty operating room (`.glb`, `.obj` or `.ply` mesh).

- The upload goes to `POST /api/sites`. `edu/app/sites.py` removes free-text metadata in memory (glTF `extras`, copyright and generator; OBJ and PLY comments), then runs A's `pipeline/build_site.py`, which writes `sites/<site_id>/` in the format of `contracts/environment.md`.
- `sites/` is git-ignored. The uploaded file's name is not stored and the temporary copy is deleted.
- The uploader must tick that the scan shows an empty room with no people and no patient information. Nothing checks the picture itself.
- Needs Node (`npx`) and `pip install -r pipeline/requirements.txt` on the computer running the app. Without them the page says what is missing.

The score page shows "Not for clinical use" with the scan's source whenever the attempt used a scanned case, and a low-confidence line when the case comes from MRI (AGENTS.md 4.6).

## Demo

    pip install -r edu/requirements.txt
    export ANTHROPIC_API_KEY=...      # optional
    python -m edu.demo                # with the simulator running
    python -m edu.demo --no-headset   # fallback: a recorded session stands in for the simulator

Both open http://localhost:3000 with the live link on. `--no-headset` loops `unity/tools/samples/s_20261205_052700.jsonl` through B's replay server, so the attending still runs; recorded attempts can be scored and replayed either way. A mock cohort (learner IDs start with `mock_`, generated motion) fills the Program and Insurer report pages; `--no-mock` leaves it out.

Fallback order if something fails on the day: no headset → `--no-headset`; no network or key → fixed coaching and answers, typed questions; no microphone → typed questions; nothing live at all → `python -m edu.app` and open a recorded attempt.

## Smoothness

The score page also shows how smooth each tool's movement was, as spectral arc length (SPARC, Balasubramanian et al. 2015, https://doi.org/10.1186/s12984-015-0090-9), computed by `edu/scorer/smoothness.py` from the positions in the recording with the paper's parameters. Values are negative; closer to zero is smoother.

- It has no pass line and is not in the score file: nothing published sets a target for it on these tasks, so it never affects pass or the simulated level.
- It covers the whole attempt, pauses included, and assumes the steady 30 Hz of Contract 2. A tool with under two seconds of samples, an unsteady rate or no movement is shown as not measured, with the reason.
- It measures whatever point `pos` records. B: say if that is not the tool tip.
