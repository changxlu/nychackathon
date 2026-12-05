# Dextra in-Unity shell: build spec for tonight (B, /unity only)

Read-only facts I checked in `/Users/williamshiu/Projects/nychackathon-demo/unity` before writing this:
- Dex PNGs **already exist**: `Assets/Resources/Ui/dex_idle.png` and `dex_talking.png` (520x560 RGBA). Load them with `Resources.Load<Sprite>("Ui/dex_idle")`. Only re-rasterize if they are missing or wrong (see section 9).
- OverlayRenderer's UI helpers (`NewPanel`, `NewText`, `Stretch`, `Corner`) are `private static`/instance, so they can't be called from outside. The new `UiKit` copies the same pattern (layer, `raycastTarget` opt-in, `supportRichText=false`, LegacyRuntime font) and does not edit them.
- `DesktopInput.PointerOverUi()` exists but only gates clicks. **Mouse movement still moves the tip while the cursor is over UI.** That is the main "passes through" bug in the UI (fixed in WP5).
- Escape is not bound anywhere. F1 is Chole `LeaveSceneKey`, F2 is `EnterSceneKey`, Return is `EndTaskKey`, V is `ExploreKey`. OverlayDebugKeys also uses F1-F4 (debug only).
- `CholeCvsTask.Update` calls `ToggleMode()` on M even while the session is open.
- chole_cvs steps: `retract_gallbladder, clear_triangle, expose_cystic_plate, critical_view, clip_duct, clip_artery, divide_duct, divide_artery`. Peg: `transfer_out, transfer_back`. chole_cvs has no sourced targets.
- C's server has `GET /api/attempts/<id>/score`. There is no confirmed per-attempt HTML route; `/` is the index.

## 0. Decisions (merged from the 3 design teams + tech + physics audit)
| Topic | Decision | Why |
|---|---|---|
| App model | **Tech option A**: Unity is the only app the student sees. Web runs in the background (voice window, teacher/insurer pages). One launcher. | Safe: no change to WsServer/CaseLoader/contracts. |
| Flags | `-taskLaunch` and `-site charite_or` are passed by the launcher. They are **not** defaulted in code. Default-ON for task_launch waits for Yohan's OK (Contract 4). | Contract 4 flag rule; playtest.sh and CaseImport stay unchanged. |
| Where Dex's words go | hint and caption text go in **Dex's speech bubble** (bottom-left). quiz and label cards stay in OverlayRenderer's existing anchored/docked placement, restyled to glass. | One reading place for speech, without rewriting the quiz/answer path the day of the demo. |
| Hint button | **Cut.** There is no closed-list event to request a hint (AGENTS 2.3). "Hold to ask" (talk_start/talk_end) covers it. | No contract change. |
| Typed questions in Unity | **Cut.** | No Contract 4 message carries typed text from Unity. |
| Pause | The Esc menu **does not** pause physics or the clock. The menu says "Clock still running." | A real pause would change telemetry `t` and the score (2.6). |
| Entrustment on Unity debrief | **Cut.** It stays in C's web debrief. | Avoids certification-like wording in the headset. |
| Per-kind card colours (blue/amber/green) | Replaced by a **peach kind tag** plus one glass style (teal = clickable only). Timings, the 0.65 alpha floor, the keep-clear +12 margin and docking from `edu/hologram-card-spec.md` are kept. | Brand. Needs C's OK (request 4). |
| Confirm dialogs | Buttons confirm inline. Keys keep today's direct behaviour. | Keys stay accelerators. No edits to task logic. |
| Score | Unity shows only C's numbers from `GET http://localhost:3000/api/attempts/<session_id>/score`. Steps reached come from the task's own step_complete state (facts, not scores). | Rule 2.6. |

## 1. Canvas, layers and "nothing passes through"
- All new UI is uGUI built in code. `CanvasScaler` is `ScaleWithScreenSize` at 1920x1080, match 0.5. Every coordinate below is in that reference space. y is measured from the top unless it says "bottom".
- Canvases (all ScreenSpaceOverlay, layer = OverlayRenderer's UiLayer):
  - `Dextra.Hud`, sortingOrder 10: top bar, bottom dock, step rail, toasts, corner notice.
  - OverlayRenderer canvas: unchanged order (cards draw above the HUD).
  - `Dextra.Dex`, sortingOrder 25: Dex, the Ask button and the bubble.
  - `Dextra.Modal`, sortingOrder 30: Home, Esc menu, Debrief, Controls sheet, confirms.
  - `Dextra.Notice`, sortingOrder 40: the "Not for clinical use" pill, which is never covered.
- One EventSystem. `UiKit.EnsureEventSystem()` reuses `EventSystem.current` and creates one with StandaloneInputModule only if none exists.
- Every glass base Image has `raycastTarget = true`. Text has `raycastTarget = false`. A modal adds a full-screen scrim Image with raycastTarget true.
- World input gate (WP5):
  - `DesktopInput` zeroes mouse delta and ignores click/Space when `ShellState.BlockWorldInput || PointerOverUi()`.
  - `InstrumentRack` ignores tool hotkeys and Act when `ShellState.BlockWorldInput`.
  - `CholeCvsTask` key handling (F1/F2/V/M/Return/R) is skipped when `ShellState.BlockWorldInput`.
  - `BlockWorldInput` is true while Home, the Esc menu, Debrief, the Controls sheet or a confirm is open.
- Panels never overlap: fixed regions (section 3). `OverlayRenderer.topInsetPixels = 96`, `bottomInsetPixels = 112`, and a new `ReservedRects` list (Dex column + bubble, bottom dock, notice pill) that cards must avoid.
- Keep-clear: nothing is drawn in the centre box x 576-1344, y 324-756, or within OverlayRenderer's `tipClearance` (70) + 12 of any tip. When a tip is inside the Dex bubble rect or a dock rect, that element fades to alpha 0.35 and stays clickable.

## 2. Glass style (DextraTheme + UiKit)
Tokens (Color32):
- `Bg` #0C1728, `BgDeep` #08101D, `Glow` #13294B
- `Ink` #EEF2F8, `Muted` #A3AFC2
- `Peach` #F3B79A: labels, kind tags, current step
- `Teal` #6BD0B8: clickable things only

No real blur (built-in pipeline). Each glass element is 4 stacked Images, all from procedural sprites built once at startup in `UiKit`. The rounded-rect sprite is a 64x64 Texture2D with an antialiased edge, `Sprite.Create` with a 9-slice border = radius, one per radius. The shadow sprite is 128x128 with a 32 px falloff.
1. **Shadow**: black, alpha 0.35, offset (0,-8), 24 px larger on each side.
2. **Fill**: Bg at alpha 0.72 for bars, cards and the bubble; 0.82 for modal panels. Never under 0.65 behind text.
3. **Sheen**: a 1x64 vertical gradient, white alpha 0.07 at the top fading to 0 at 45% height.
4. **Rim**: outline-only rounded sprite, 1 px, white alpha 0.14, plus a 1 px top line at alpha 0.24.

Radii: modal panels 24, cards and bubble 16, buttons 12, chips and pills height/2.

Buttons:
- Rest: white fill alpha 0.06. Hover 0.12 plus teal rim alpha 0.6. Pressed 0.20 and scale 0.98 for 80 ms.
- Primary: solid Teal fill, BgDeep text. Used only for Start, Retry and Resume.
- Secondary: 2 px Teal outline, Teal text.
- Selected or held tool: 2 px Teal ring plus white 0.16 fill.
- Disabled: alpha 0.35, no hover.
- Keyboard focus: 2 px Teal ring offset 2. Hit target at least 44x44.
- Keycap: 14 px bold text in a 1 px Muted outline box (radius 4), right side of the button, Muted colour.

Type:
- Sans: `Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")`, as OverlayRenderer uses.
- Serif (screen titles only): `Font.CreateDynamicFontFromOSFont(new[]{"Iowan Old Style","Palatino","Georgia","Times New Roman"}, 40)`, falling back to sans.
- Sizes: body 20-22, secondary 16-18 Muted, tags 14 Peach. Nothing under 14, and nothing under 16 in-task except keycaps.

Motion (from the hologram card spec): enter 0.25 s, alpha 0→1 and scale 0.96→1, ease-out cubic. Exit 0.15 s. Nothing pulses after it enters. Everything runs on unscaled time.
- Reduce motion: `PlayerPrefs "dextra.reduceMotion"` removes scale and the Dex bob, and fades take 0.1 s.

## 3. Screens (exact words, layout anchors, button → call)
All labels are 1-3 words. No exclamation marks, no praise, no certification words ("certified", "competent", "cleared", "passed").

### 3.0 Always-present items
- **Notice pill**, `Dextra.Notice`, bottom-right (right 24, bottom 24), 260x40, glass, Peach text.
  - Text: "Not for clinical use".
  - For a non-CT case: "Not for clinical use · MRI, low confidence". Read `modality` from the case manifest.
  - Shown on every screen where `CaseView.Showing` or `CholeCvsTask.Active` is true. On Home it is shown when a case preview is visible. On Debrief it is always shown.
- **Dex**: bottom-left on every screen (section 4).

### 3.1 Home (boot screen; replaces boot onto the bare peg board)
- Background: the live scene (peg board) under a full-screen BgDeep scrim at alpha 0.80.
- Top-left (48, 40): "Dextra", serif 32, Ink.
- Centre glass panel 880x620, centred (x 520-1400, y 230-850), radius 24, padding 48, vertical stack with 24 gaps:
  1. Title (serif 44, Ink): "Rehearse the operation".
  2. **Procedure**: two tiles, 380x150 each, gap 24.
     - Tile 1 (default selected): title "Lap chole", subline "Critical view of safety · 8 steps", keycap F2.
     - Tile 2: title "Peg transfer", subline "Warm-up · 2 steps", keycap F1.
     - Selected tile: 2 px Teal ring plus a Peach tag "Selected".
  3. **Case** row (chole only; hidden for peg). Peach label "Case", then chips "case_001 · CT" (default) and "case_004 · CT", keycap V cycles.
     - If the chosen manifest's modality is not CT, a Peach line appears under the row: "MRI case: lower confidence anatomy".
  4. **Room** row: Peach label "Operating room", toggle "On | Off" (default On).
     - Calls `SiteRoomStage.SetVisible(bool)` (new, WP5).
     - The row is hidden when `SiteRoomStage.Instance == null || !Instance.enabled || Instance.Room == null` (no `-site`).
  5. **Mode** row: Peach label "Mode", segmented "Practice | Assessed", keycap M.
     - Helper line, 16 Muted. Practice: "Dex gives hints and quizzes. Help is counted." Assessed: "No hints. Dex answers controls and safety only."
  6. **Start** (primary, full width 784x64), keycap Enter.
     - Chole: `chole.SetMode(mode)` then `await chole.Enter(caseId)`. While it loads, the button reads "Loading…" and is disabled.
     - Peg: `peg.SetMode(mode)` then `peg.Restart()`.
     - Then hide Home and show the HUD.
- Text buttons under the panel, centred, Muted text with Teal on hover:
  - "Watch last run" (F9) → `SessionPlayback.PlayLatest()`. Disabled with the tooltip "No runs yet" when it refuses.
  - "Controls" (F10) → Controls sheet.
  - "Browse anatomy" (V) → `CaseView.Next()`. This is a secondary aid.
  - "Quit" → inline confirm "Quit Dextra? Quit / Cancel" → `Application.Quit()`. Does nothing in the editor.
- First-run Dex bubble: "Warm up on pegs, or go straight to the gallbladder." Button "Got it" sets `PlayerPrefs "dextra.seenTip"`.
- Keys on Home:
  - F1/F2 select a tile only. They do not load: the shell intercepts F1/F2 while Home is open, through BlockWorldInput.
  - V cycles case, M toggles mode, Enter starts, F9 replay, F10 Controls.

### 3.2 In-task HUD (`Dextra.Hud`)
**Top bar**: full width, y 0-64, glass strip (BgDeep alpha 0.70, no radius, bottom rim only).
- Left (x 24, width 760):
  - Line 1, Peach 14: "Step 3 of 8".
  - Line 2, Ink 22: the step one-liner.
  - Before task_start: chole shows "Begin when ready"; peg shows "Grasp a peg to begin".
  - After the last step: "All steps done. End task when ready."
- **Step rail** under the top bar, at x 24, y 72: 8 dots (peg: 2), 10 px each with 8 px gaps.
  - Done = Peach fill. Current = Peach ring. To do = Muted at alpha 0.3.
  - A 0.25 s check pulse on step_complete (no pulse under reduce motion).
  - Not clickable.
- Centre (x 880-1040): clock "mm:ss" from `hub.TaskTime`, Ink 22. It shows "--:--" while `!hub.TaskRunning`.
  - A small red-free REC dot (Peach) while running.
  - No target and no colour change.
- Right (right-aligned at x 1896, gap 12):
  - Mode chip, Peach outline, not clickable: "Practice" or "Assessed".
  - "Keys" button (44 high, keycap F10).
  - "Menu" button (keycap Esc).
- Offline line, 14 Muted next to the clock, when `hub.ClientCount == 0`: "Dex offline · still recording".

**Step one-liners**:
| Step | One-liner |
|---|---|
| retract_gallbladder | "Retract the fundus up and over the liver" |
| clear_triangle | "Clear fat from the hepatocystic triangle" |
| expose_cystic_plate | "Expose the lower cystic plate" |
| critical_view | "Show two structures entering the gallbladder" |
| clip_duct | "Clip the cystic duct" |
| clip_artery | "Clip the cystic artery" |
| divide_duct | "Divide the duct between clips" |
| divide_artery | "Divide the artery between clips" |
| transfer_out | "Move all six pegs across" |
| transfer_back | "Move them back" |

- Current step index for chole = first step in `chole.Steps` with `!chole.IsComplete(step)`. Peg uses `peg.Current` (TransferOut = 1, TransferBack = 2).

**Bottom dock**: glass, radius 16, x 704-1520, y-bottom 24, height 80 (y 976-1056). Contents left to right, buttons 72 high:
- Tools, 88 wide each, gap 8: "Grasper" G, "Hook" H, "Scissors" X, "Clip" C.
  - Calls `InstrumentRack.Instance.Equip(activeGrasper, toolId)`, with toolId null for Grasper.
  - Hook, Scissors and Clip are disabled on the peg board (`!chole.Active`) with the tooltip "Chole only".
  - The held tool on the active hand gets the Teal ring. A 14 px "L" or "R" badge in the top-right corner of a button shows which hand holds it.
- 1 px divider.
- Hand switch, segmented, 160 wide: "Left Q | Right E", keycap Tab. The active side is Teal-filled.
  - Calls `DesktopInput.Select(grasper)` (WP5 exposes `public Grasper Active` and makes `Select` public if it is not).
- 1 px divider.
- "Restart" (R): if `hub.TaskRunning`, the button turns inline into "Restart? Yes / No". Yes → `chole.Restart()` or `peg.Restart()`.
- "End task" (Enter), secondary teal outline. Chole: `chole.EndTask()`. Peg: inline confirm "End now? Yes / No" → `peg.Restart()` then Home. The peg ends on its own after transfer_back.
- Dock layout widths: 4x88 + 3x8 + divider 16 + 160 + 16 + 88 + 8 + 120 + 32 padding = 816.

**Toasts**: top-centre under the bar, y 84, max 520 wide, glass with a Peach rim, 2.5 s, at most one at a time (a new one replaces the old).
- Driven by subscribing to `hub.EventLogged` (new event, WP2):
  - `critical_contact:<id>` → "Critical structure: <id with spaces>"
  - `clip_placed:<id>` → "Clip placed: <id>"
  - `cut:<id>` → "Divided: <id>"
  - `drop` → "Peg dropped"
  - `step_complete:<s>` → no toast; the rail pulses instead.
- Facts only, no numbers.

**Esc** opens the Esc menu.

### 3.3 Esc menu (`Dextra.Modal`)
- Scrim BgDeep alpha 0.55. Glass panel 520 wide, auto height (about 560), centred, padding 40.
- Rows are full width, 56 high, gap 12:
  - Title (serif 32): "Menu".
  - Note, Muted 16: "Clock still running."
  - "Resume" (primary, Esc).
  - "Restart" (R): inline confirm.
  - "End task" (Enter): chole `EndTask()`.
  - "Controls" (F10).
  - Toggle "Reduce motion".
  - Toggle "Show tips again": clears `dextra.seenTip`.
  - "Leave to Home" (muted): inline confirm "Leave? Run saved as unfinished. Leave / Stay" → `chole.Leave()` (or `peg.Restart()`) → Home.

### 3.4 Controls sheet (`Dextra.Modal`, non-blocking for the task)
- Glass card 560x440, docked bottom-centre above the dock (x 680-1240, y 520-960). It is the same card from Home, HUD and Menu.
- Two columns, one row per action: "Move tool · mouse / arrows, W S depth", "Open/close jaws · click / Space", "Pan camera · right-drag", "Zoom · right + scroll", "Tools · G H X C", "Hands · Tab Q E", "Ask Dex · hold T", "Answer quiz · 1-9", "Restart · R", "End task · Enter", "Menu · Esc", "Replay · F9".
- Close with "Close" or F10. While it is open, BlockWorldInput is true.

### 3.5 Debrief (`Dextra.Modal`)
- Trigger: `hub.TaskEnded(sessionId)` (new, fired only from `TelemetryHub.EndTask`, never from Abort).
- Scrim BgDeep alpha 0.60. Glass panel 1120x720 centred (x 400-1520, y 180-900), padding 48.
- Header:
  - Serif 36: "Rehearsal complete" if every step is complete, else "Ended early".
  - Muted subline: "Lap chole · case_001 · Practice · Simulated", built from the session header line `hub.HeaderLine`: task_id, case_id, mode.
- **Left column**, 480 wide, Peach label "Your run":
  - Step checklist: the one-liners with a Teal tick for reached or a Muted circle for not reached. Facts from step_complete.
  - Under it, if any: "Touched: cystic duct, …" (critical_contact ids, names only, deduplicated, collected by the toast listener).
- **Right column**, 480 wide, Peach label "Score · Simulated":
  - Loading: skeleton rows with "Scoring…". `ScoreClient` GETs `/api/attempts/<hub.SessionId>/score` every 1 s for up to 15 s (404 or connection error → retry).
  - Metric rows: Muted label on the left, Ink value on the right. Only keys present in `metrics`, formatted only:
    - time_s → "Time" m:ss
    - critical_contacts → "Critical contacts" integer
    - path_m → "Instrument path" 2 decimals + " m"
    - drops → "Drops"
  - Next to the metrics, same size, never hidden:
    - "Help used <assists>"
    - "Quiz <correct>/<asked>" (row hidden in assessed)
    - In assessed mode: "Assessed · no help".
  - Pass row:
    - `pass == true` → "Target met (simulated)"
    - `pass == false` → "Target not met (simulated)"
    - `pass == null`, or the task has no sourced target → "No published target". This is chole_cvs today.
  - Error after 15 s: "Score not ready. Your run is saved." with a Teal text button "Try again". Never compute a fallback number.
- Dex bubble: `feedback[0]` from the score JSON, verbatim, if present.
- Footer, Muted 14: "Simulated training record. Not for clinical use. Not a certification."
- Buttons, right-aligned, 56 high, gap 16:
  - "Watch replay" (F9) → `SessionPlayback.PlayLatest()`.
  - "Full report" → `Application.OpenURL("http://localhost:3000/")` (per-attempt route pending C). Disabled with the tooltip "Web app not running" when the score fetch got a connection error.
  - "Home" (Esc) → `chole.Leave()` or `peg.Restart()` → Home.
  - "Retry" (primary, R) → same task, case and mode: `chole.Restart()` or `peg.Restart()`.

## 4. Dex (mascot)
- Sprites: `Resources/Ui/dex_idle.png` and `dex_talking.png`. Import as Sprite (Default import settings are fine; set Texture Type Sprite in the .meta, or load with `Resources.Load<Texture2D>` and `Sprite.Create`, which needs no .meta change).
- Position (`Dextra.Dex`), on every screen:
  - Sprite 160x172 at x 24-184, bottom 76 (y 832-1004).
  - **"Hold to ask" button** 160x44 under him at x 24-184, bottom 24, keycap T, Teal outline. It replaces OverlayRenderer's MIC box.
- **Bubble**: glass radius 16, left x 200, bottom 24, width 480 (right edge 680, left of the dock at 704), height grows upward to a maximum of 300 (top stays below y 756). The tail is a 16 px rotated square pointing at Dex's mouth, with the same layers.
  - Inside: padding 24, Peach 14 kind tag ("Hint", "Dex", "Quick question"), body Ink 22 wrapped.
  - Close "×" 44x44 at the top-right: hides it locally and sends nothing.
  - Text longer than 300 px tall is clipped with "…" (C caps text length anyway).
- Talk states:
  - **Idle**: idle sprite, bob scale-y 1→0.975 and x 1→1.02 on a 3.6 s sine. Still under reduce motion.
  - **Listening**: while T or the button is held. 3 px Teal ring behind Dex, pulsing at 1 Hz (steady under reduce motion). Bubble: "Listening… release to send".
    - Calls the same path as today's MIC: `overlay.SetTalk(true/false)` (WP4 exposes it), which calls `hub.LogTalk` and keeps `TalkChanged` firing.
    - T is handled once, by OverlayRenderer's `talkKey`. Dex does not read T again.
  - **Thinking**: from talk_end until the next caption. The bubble shows 3 animated dots. After 12 s: "No answer yet. Keep going."
  - **Talking**: when a hint or caption arrives, swap idle/talking sprites every 0.18 s for `clamp(0.06 s × chars, 1.5, 6)` s, then back to idle. Unity plays no audio; C speaks (4.16).
  - **Dimmed**: when any tool tip (`overlay.ToolTipPositions`) is inside the Dex or bubble rect, alpha 0.35, restored 0.5 s after the tip leaves.
- What he shows:
  - `overlay_show kind=hint` → bubble with tag "Hint", plus the Muted line "Counts as help" in practice.
  - `kind=caption` → tag "Dex".
  - `kind=quiz` → the bubble shows the fixed string "Quick question." while the quiz card renders anchored/docked as today.
  - `overlay_clear` or ttl expiry → the bubble hides.
  - Only one bubble at a time; a new one replaces the old instantly.
- Fixed Unity strings (no quiz content, no LLM): "Quick question.", "Listening… release to send", "No answer yet. Keep going.", the Home first-run tip, and in assessed mode on the first hold: "Assessed: I can help with controls and safety only."
- He never shows a number, pass/fail, or praise.

## 5. Overlay changes (OverlayRenderer.cs, WP4 only)
- New: `public event Action<string id, string kind, string text, float ttl> SpeechShown;` and `public event Action<string id> SpeechCleared;`.
- New: `public bool ExternalSpeech` (set by Dex). When true, hint and caption cards are not drawn by the renderer: it raises SpeechShown, still tracks expiry and clears, and raises SpeechCleared. Quiz `pause:true` handling is unchanged.
- New: `public bool HideMicButton` (Dex replaces it). `public void SetTalk(bool down)` is the same code path the MIC button and T use today.
- New: `public float topInsetPixels = 96`. `public readonly List<Rect> ReservedRects` (screen-space reference px) that card placement avoids, in the same way it avoids the keep-out. Set `bottomInsetPixels = 112` from the shell.
- Restyle quiz and label cards to the glass of section 2:
  - Peach kind tag "Quick question" or "Label".
  - Option buttons: full width, 48+ high, Teal outline, keycap 1-9 on the left. Chosen = Teal fill with BgDeep text; others alpha 0.35. Hold `answeredHoldSeconds`, then exit.
  - Add a "Skip" Muted text button that clears locally and emits nothing.
  - Leader line 2 px Ink alpha 0.55 (kept, since it is the existing keep-clear placement).
- Answer event, `overlay_answer`, assessed refusal and highlight (OverlayHighlighter): behaviour unchanged.

## 6. Shell state machine (AppShell)
- States: `Home → Task → Debrief → (Retry → Task | Home)`, plus the overlays Menu and Controls.
- Created by Bootstrap after OverlayRenderer exists, unless `-legacyHud` is on the command line.
- `ShellState.Active = true` turns off the IMGUI text in DesktopInput, CaseView, CholeHud, InstrumentRack, PlaybackHud and SiteRoomStage (each `OnGUI` returns early when `ShellState.Active`). FeedbackFlash, ScopeViewBlit and TissueLook stay: they are visuals.
- Boot goes to Home, except with `-taskLaunch` or `CholeCvsTask.RequestedOnCommandLine`: then the shell starts in Task the moment `hub.TaskRunning` or `chole.Active` turns true. If a `task_launch` arrives while Home is open, the shell switches to Task: watch `chole.Active` or the peg TaskStarted edge.
- Replay: while `SessionPlayback` is playing, hide the dock, show a Peach chip "Replay" in the top bar, and keep its own PlaybackHud hidden. If the HUD there must show replay controls, this goes to the PlaybackHud line: P pause, O restart, [ ] speed, J L seek. Those stay keys only in v1; buttons are a stretch goal (cut list).
- Mode is chosen only on Home. During a task the chip is read-only, and WP5 makes M a no-op while `hub.TaskRunning`.

## 7. Physics fixes (none touch TipBlocker.cs, Grasper.cs, InstrumentBase.cs)
1. **Peg colliders**: `PegTransferSceneBuilder.cs:82-84`, change `keepCollider:false` to `true` for pegs (static CapsuleCollider, r 2 mm, h 25 mm). Seating is a zone test and FindCandidate only picks PegObjects, so neither is affected.
2. **Held ring push-out**: `PegObject.cs`, add `LateUpdate`. While `Holder != null`:
   - For each of its BoxColliders, run `Physics.OverlapBox`, then `Physics.ComputePenetration` against every non-trigger collider that is not its own and not under Holder.
   - Sum the push-out vectors, move `transform.position`, then `Physics.SyncTransforms()`.
3. **Recover overlap**: in `PegObject.Recover`, if an `OverlapBox` at the slot hits another PegObject, raise the drop point by one ring height (6 mm) per hit, up to 3 times.
4. **Tip floor**: `DesktopInput.DefaultMin.y` goes from -0.004 to 0.001. InstrumentRack reads this constant, so it follows.
5. **Gallbladder vs liver** (`Chole/GallbladderRetraction.cs`):
   - At Build, store each `scene.GallbladderCapsules[i]`'s rest depth against each enabled liver collider (ComputePenetration).
   - Before committing a swing step (around line 213) or a neck-shift step (around line 264): apply the candidate pose, `SyncTransforms`, and recompute. If any depth goes more than 0.5 mm past its rest depth, halve the step, up to 6 times, else keep the previous pose.
   - Also reject a step that brings any capsule within `TipBlocker.TipRadius + 0.001` of the other active tool's tip. This only reads public constants and the hub's registered tools.
6. **Neck vs tubes**: `MaxNeckShiftM` goes from 0.012 to 0.004 in GallbladderRetraction.
7. **Camera**: `ScopeCamera.Apply` after Clamp. `SphereCast` from `_home` toward the wanted position, radius `nearClipPlane*1.2`, ignoring triggers and ITelemetryTool colliders (same filter as MeasureFocus). Shorten to the hit distance minus 2 mm. Then, if `OverlapSphere(pos, nearClip)` hits a non-tool collider, keep the last good position. With `-site` the room has no colliders, so this is a no-op there.
8. Out of scope, handed to the solid-instruments session: shaft inside-liver test, jaw/shaft vs rings, cosmetic port clipping. Also gallbladder capsule count/convex collider: it touches CholeScene.cs and CholeConfig.cs, which b/solid-instruments also edits. **Do not touch CholeScene.cs or CholeConfig.cs tonight.**
- Test: `unity/cs-tests/playmode/PassThroughCheck.cs` per the audit test plan (peg 1-4, chole 2, camera), plus the full `cs-tests/playtest.sh` regression. It must still see exactly one drop line.

## 8. Launcher
- `unity/tools/demo.sh`, plus `unity/tools/demo.command` (double-click, which just `exec`s demo.sh):
  - `set -euo pipefail`; `REPO=$(cd "$(dirname "$0")/../.." && pwd)`; `UNITY=${UNITY_APP:-/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app}`.
  - Preflight, each failing with a one-line reason:
    - `lsof -iTCP:8765 -sTCP:LISTEN` is empty (stop replay_server);
    - `unity/Temp/UnityLockfile` is absent;
    - `assets/case_001/*.glb` files do not start with `version https://git-lfs` (run `git lfs pull`).
  - `(cd "$REPO" && python3 -m edu.demo --no-open) & PY=$!; trap 'kill $PY 2>/dev/null' EXIT`. **Never pass `--no-headset`**: it binds 8765.
  - Wait: `until curl -sf http://localhost:3000/api/live >/dev/null; do sleep 0.5; done`, with a 60 s timeout.
  - Voice window: `open -na "Google Chrome" --args --user-data-dir="$HOME/.dextra-voice" --app=http://localhost:3000/voice --window-size=420,320 --disable-background-timer-throttling --disable-renderer-backgrounding --disable-backgrounding-occluded-windows`.
  - Unity: `"$UNITY/Contents/MacOS/Unity" -projectPath "$REPO/unity" -autoPlay -taskLaunch -site charite_or -userId u_01 "$@"`.
- `unity/Assets/Editor/DemoAutoPlay.cs`: `[InitializeOnLoad]`. If `Environment.GetCommandLineArgs()` contains `-autoPlay` and the editor is not playing, open `Assets/Scenes/PegTransfer.unity` (EditorSceneManager) and set `EditorApplication.isPlaying = true` on `EditorApplication.delayCall`, once per session (SessionState flag).
- README run line in `unity/README.md`: `unity/tools/demo.sh`. First run: click "Allow microphone" once in the small voice window; venue needs internet (Chrome speech).
- The lead updates B's AGENTS 2.11 line. Subagents do not.

## 9. Mascot PNGs
They already exist (`Assets/Resources/Ui/dex_idle.png`, `dex_talking.png`, 520x560). Re-rasterize only if missing or stale.
- `rsvg-convert` and `cairosvg` are **not installed** on this Mac. ImageMagick and Inkscape are absent too.
- Use the built-in macOS tools:
  - `qlmanage -t -s 560 -o /tmp/dex website/media/teddy.svg`
  - `qlmanage -t -s 560 -o /tmp/dex website/media/teddy-talking.svg`
  - Then `sips -s format png /tmp/dex/teddy.svg.png --out unity/Assets/Resources/Ui/dex_idle.png`, and the same for talking.
- Caveat: qlmanage may flatten transparency onto white. Check alpha with `sips -g hasAlpha`. If it is lost, `pip install cairosvg` (needs `brew install cairo`) and run `cairosvg teddy.svg -o dex_idle.png -W 520 -H 560`.
- The CSS animations in the SVGs do not survive; Unity recreates the bob and swap (section 4).

## 10. Keyboard shortcuts kept
| Key | Action |
|---|---|
| F1 | Peg (Home tile); chole leave, unchanged in legacy |
| F2 | Chole |
| V | Cases / Browse anatomy |
| F9 | Replay |
| R | Restart, direct |
| M | Mode: Home only while the shell is active |
| Enter | Start on Home; End chole in task |
| G H X C | Tools |
| Tab Q E | Hands |
| T | Talk (hold) |
| 1-9 | Quiz answers |
| Esc | Menu, Resume, Debrief Home (new) |
| F10 | Controls (new) |
| Mouse, arrows, W S, Space, right-drag, scroll | Unchanged |
| Playback P O [ ] J L | Unchanged |

Every key above has a visible button somewhere, except the playback keys (cut list) and the movement inputs, which are listed in the Controls sheet.

## 11. Out of scope tonight
- Real backdrop blur and GrabPass shaders.
- Scanlines, glow pulses, confetti, streaks, XP, leaderboards.
- Any live in-task score or metric.
- Entrustment on the Unity debrief. A Hint button. A typed question box.
- A tool tray beyond the 4 contract tools. Anatomy layer toggles in the main flow.
- Coach-mark tour (one Dex tip plus Controls instead). Settings beyond reduce motion and tips.
- Playback control buttons. A case_003/MR chip for chole (the MR notice logic stays generic).
- Mid-task mode change. A true pause.
- task_launch default-ON (waits for Yohan). A WebGL build or web view.
- Shaft/jaw physics and port clipping (solid-instruments session). Anything in CholeScene.cs or CholeConfig.cs.
- Any edit to TipBlocker.cs, Grasper.cs or InstrumentBase.cs. Any `/contracts` or `/edu` edit.

## 12. Cross-package API (code against this; WP1 lands first, about 30 min)
```csharp
namespace SurgSim.Shell {
  public static class ShellState { public static bool Active; public static bool BlockWorldInput; public static bool ReduceMotion { get; set; } /*PlayerPrefs*/ }
  public static class DextraTheme { public static readonly Color Bg, BgDeep, Glow, Ink, Muted, Peach, Teal; public static Font Sans { get; } public static Font Serif { get; } }
  public static class UiKit {
    public static void EnsureEventSystem();
    public static Canvas NewCanvas(string name, int sortingOrder);           // ScaleWithScreenSize 1920x1080, match .5, GraphicRaycaster
    public static RectTransform Glass(Transform parent, string name, float radius, float alpha = .72f, bool shadow = true); // 4 layers, base raycastTarget=true
    public static Text Label(Transform parent, string text, int size, Color color, TextAnchor align = TextAnchor.MiddleLeft, bool serif = false);
    public enum Style { Primary, Secondary, Ghost, Text }
    public static Button Button(Transform parent, string label, string keycap, Style style, Action onClick);
    public static Button HoldButton(Transform parent, string label, string keycap, Action<bool> onHold); // pointer down/up/exit
    public static void SetSelected(Button b, bool on); public static void SetDisabled(Button b, bool off, string tooltip = null);
    public static RectTransform Segmented(Transform parent, string[] options, int selected, Action<int> onPick);
    public static RectTransform Toggle(Transform parent, string label, bool on, Action<bool> onChange);
    public static void InlineConfirm(Button b, string question, string yes, string no, Action onYes);
    public static void Place(RectTransform rt, Vector2 anchorPivot, Vector2 offset, Vector2 size); // like OverlayRenderer.Corner
    public static void Stretch(RectTransform rt);
    public static IEnumerator Fade(CanvasGroup g, float to, float dur);      // unscaled, respects ReduceMotion
  }
}
// WP2 adds: TelemetryHub: public event Action<string> EventLogged; public event Action<string> TaskEnded (session id; from EndTask only)
// WP4 adds: OverlayRenderer.SpeechShown/SpeechCleared/ExternalSpeech/HideMicButton/SetTalk/topInsetPixels/ReservedRects; DexMascot.Install(OverlayRenderer, Canvas) returns DexMascot { void SayFixed(string tag, string text, float s); void SetMode(string mode); Rect ScreenRect }
// WP3 exposes: TaskHud.Show(bool), TaskHud.DockRect; DebriefScreen.Open(string sessionId, string headerLine, Action retry, Action home)
// WP5 adds: SiteRoomStage.SetVisible(bool), bool Visible; DesktopInput: public Grasper Active, public void Select(Grasper)
```
Integration order: WP1 → (WP2, WP3, WP4, WP5, WP6 in parallel) → the lead wires and runs. A verifier subagent runs PassThroughCheck and playtest.sh and checks section 3's words against this spec before the PR.