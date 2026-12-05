# Dextra

<img src="website/media/teddy.svg" alt="Dex, the Dextra teddy-bear guide" width="96" align="right">

**Surgical rehearsal on real anatomy, with an AI attending and scores you can trace back to their source.**

Dextra turns a de-identified CT scan into a 3D patient that a medical student or surgical resident can operate on, at a desktop today and in a headset next. Dex, the guide, coaches during the task. Every score is computed in code from the recorded instrument motion, against published training targets.

Training only. Not for clinical use.

- Story page (live): https://dextra-six.vercel.app/
- Product site source: [`website/`](website/)
- Pitch deck: [`docs/business/pitch-deck.pdf`](docs/business/pitch-deck.pdf)

![Graspers beside the gallbladder of case_001, rendered from the public CT-derived meshes. Not for clinical use.](website/media/operate.jpg)

*Offline render of case_001 (TotalSegmentator CT s0306) with the grasper model. Not a recording of the simulator. Not for clinical use.*

## The problem

- A general surgery resident must log 850 operations to graduate, inside an 80-hour week, and most of that learning happens on patients.
- Existing patient-specific VR is built for attending surgeons planning real cases. Existing training VR uses generic anatomy.
- Programs and malpractice insurers have no reproducible record of how a trainee performs before they operate.

The 850-case and 80-hour figures are from the ACGME program requirements for general surgery, cited on the story page. The business case is in [`docs/business/business-model.md`](docs/business/business-model.md).

## What it does

1. **Scan to 3D.** A public, de-identified CT (or MRI) and its organ labels become one mesh per structure, in real units, with a manifest that names the source.
2. **Operate.** The learner runs a task in Unity: FLS peg transfer, or the first steps of a laparoscopic gallbladder removal up to the critical view of safety, with graspers, hook, scissors and clip applier.
3. **Ask Dex.** Quiz cards, hints and captions appear over the running task, and the learner can hold a button and ask a question. Dex coaches and explains. It does not grade.
4. **See how it went.** The scorer reads the recorded session and reports time, drops, path length, critical contacts and assists as applicable. The report compares a measure with a published target or limit only when the task defines one. In the gallbladder task, instrument path length and the number of critical contacts are shown without a numeric pass line. Practice and assessed attempts are kept apart.

## How it is built

| Part | Folder | What is there |
|---|---|---|
| Scan to 3D pipeline and cases | [`pipeline/`](pipeline/), [`assets/`](assets/) | Mask-to-mesh pipeline, four cases (three CT, one MRI), operating room scan, instrument models, desktop case viewer |
| Simulator | [`unity/`](unity/) | Unity 6000.3.30f1 project: peg transfer, gallbladder task, overlay renderer, telemetry writer and WebSocket |
| Scoring and web app | [`edu/`](edu/) | Scorer, attending logic, filter on AI feedback text, reports, web app and voice page. Python standard library only |
| Shared formats | [`contracts/`](contracts/) | JSON schemas for telemetry and overlay commands, structure IDs, task files with sourced targets |
| Product site and app layouts | [`website/`](website/) | Static public site, the Dex mascot, student and instructor layout handoff |
| Business model | [`docs/`](docs/) | Business model draft, pitch deck, UI screens |

The parts talk through four small contracts ([`AGENTS.md`](AGENTS.md) section 3): an asset manifest, a telemetry stream (JSON Lines to a file and over `ws://localhost:8765`), task definitions, and overlay and voice commands.

Open-source pieces used: Unity and its built-in physics, TotalSegmentator labels, scikit-image and trimesh for meshing, three.js for the viewer.

## Run it

Clone with Git LFS, since meshes are stored there:

```bash
git lfs install
git clone https://github.com/changxlu/nychackathon.git
cd nychackathon
```

**Without Unity or a headset** (recorded sessions, Python 3.9 or later, no packages needed):

```bash
python -m edu.demo --no-headset          # one-command demo on recorded sessions
python -m edu.scorer sessions/fake_peg.jsonl --overlay-log edu/fixtures/fake_peg.overlay.jsonl
python -m edu.app                        # web app on http://localhost:3000
```

**Simulator:** install Unity 6000.3.30f1, open the `unity` folder from Unity Hub, open `Assets/Scenes/PegTransfer.unity` and press Play. Mouse and keyboard. `unity/tools/demo.sh` starts the simulator and the web app together. Details and controls: [`unity/README.md`](unity/README.md).

**Case viewer:** `cd pipeline/viewer && npm ci && npm run dev`.

**Product site:** `python3 -m http.server 8080 --directory website`, then open http://localhost:8080.

**Tests:**

```bash
python -m unittest discover -s edu/tests -t .
python -m unittest discover -s unity/tools/tests
```

## What is real and what is not yet

- The anatomy is real: liver, gallbladder and neighbouring organs come from public CT and MRI labels. The cystic duct, cystic artery and bile duct are not in those labels, so they are modeled tubes, marked `hand_modeled` in each manifest, and have not been reviewed by a clinician.
- Scoring runs on recorded sessions and is reproducible: the same session file and task file give the same numbers.
- The simulator runs at a desktop with mouse and keyboard. Headset input is not on `main` yet.
- Physics is Unity built-in with rigid anatomy. Force is not reported.
- Voice was tested with a stand-in speech recogniser, not yet with a real microphone in a loud room.
- We have not shown that simulator scores predict performance in the operating room. That is the evidence the product still has to build.

## Limits we hold to

- Training only. De-identified public scans only. Nothing here is used to plan a real patient's care.
- No certification, board assessment or clinical clearance is implied. Records say "simulated".
- Numbers come from code, never from the language model. The model writes feedback text from computed metrics and cannot add or change a number.

## Data and credits

| Used for | Source | License |
|---|---|---|
| case_001, case_002, case_004 (CT) | [TotalSegmentator CT v2.0.1](https://doi.org/10.5281/zenodo.10047292), Wasserthal et al. | CC BY 4.0 |
| case_003 (MRI) | [AMOS22](https://doi.org/10.5281/zenodo.7155725), Ji et al. | CC BY 4.0 |
| Operating room | "Charité University Hospital - Operating Room" by Digital Surgery | CC BY-NC 4.0 |
| Tissue textures | Dresden Surgical Anatomy Dataset, Carstens et al. 2023 | CC BY 4.0 |

Per-case attribution is in each `assets/<case_id>/manifest.json`.

## Team

| Who | Part |
|---|---|
| Chang Lu | Scan to 3D pipeline, cases, product site |
| William Shiu | Unity simulator, instruments, telemetry |
| Yohan Kim | Scoring, AI attending, web app |
| Kate D'Orazio | UI screens, business model |

Built with AI coding agents working in parallel under shared rules: [`AGENTS.md`](AGENTS.md) (ownership and contracts), [`PLAN.md`](PLAN.md) (product and build order), [`TASKS.md`](TASKS.md) (status).
