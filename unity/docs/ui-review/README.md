# UI review (work in progress, b/ui-review)

Screenshots of the app as of origin/main 39a1522, taken for a persona review (product designer, resident, instructor, student). Remove this folder before the PR to main if the images are not wanted in the repo.

- `shots/01_idle.png` peg transfer before start
- `shots/02_midtask_quiz.png` task running with quiz, hint and caption cards
- `shots/03_anatomy.png`, `04_anatomy_quiz.png` anatomy view of case_001, with an anchored quiz card and label
- `shots/05_playback.png` replay (F9)
- `shots/10_d_wireframe_rehearse.png` owner D's Rehearse wireframe (docs/ui-screens/01-rehearse.html)
- `shots/2h_c_web_home.png`, `2c_c_web_courses.png`, `2a_c_web_attempt.png` owner C's web app (PR 26)

Retake them with the headless editor (own worktree, `-wsPort 8799`): `unity command editor.playmode start`, then `unity command script run --file AgentScripts/States.cs --entry States.Resize --args '[1600, 900]'`, then `States.MidTask`, `States.Anatomy` (`'["case_001"]'`), `States.AnatomyCards`, `States.Playback`, each followed by `unity command capture game_view --width 1600 --height 900 --output-path <png>`.

The persona review and the UI spec are written to `unity/docs/ui-shell-spec.md` when the review run finishes.
