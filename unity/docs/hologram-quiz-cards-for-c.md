# Hologram quiz cards: build brief for C

- Answer: C builds the hologram look and motion of the existing overlay cards, only inside `unity/Assets/Scripts/Overlay/`, on branch `c/hologram-cards`. Contract 4 JSON and the renderer's public members do not change. B-William reviews; merge only after B's thumbs-up.
- From B-William, for C's coding agent. Training only, Not for clinical use: the card may sit beside scan-derived anatomy, so the "Not for clinical use" notice stays.
- Checked against commit 005ee1f. Code is named by class and method, never by line number. If a named method or field is missing after you pull `main`, stop and ask B-William in COMMUNICATION.md.
- Read first: AGENTS.md 2.6, Contract 4 and section 4 items 13 to 18; `unity/Assets/Scripts/Overlay/README.md`; the "Hard rule" in `unity/docs/ui-reference.md`.
- A name marked (new) at its first mention does not exist yet; you create it. Every other backticked name exists today in the repo or in the Unity 6000.3.30f1 API.

## 1. Scope and permission
- Cut branch `c/hologram-cards` from a fresh `main` (`git pull` first).
- You may change only `unity/Assets/Scripts/Overlay/`, including `Shaders/` and that folder's `README.md`.
- This is a one-folder exception to AGENTS.md section 1, granted by William as owner B, for this task only.
- Everything else under `/unity` stays B's: `Assets/Scripts/Runtime`, `Assets/Scripts/Core`, `cs-tests`, `tools`, `docs`, `Packages`, `ProjectSettings`, scenes. No edits to `/contracts` or AGENTS.md.
- A new file needs the `.meta` that Unity 6000.3.30f1 writes when it imports the file, committed with it. Never hand-write a `.meta`; never edit an existing one. This is the only `.meta` exception to AGENTS.md 2.7.
- Prefer changing existing files. Procedural sprites made in code need no asset file and no `.meta`.
- Pull request: name B-William in the title or body; attach the screenshot from section 6, the ticked checklist from section 9 and a "For B" list from section 7.
- You do not merge it. It merges only after B-William's thumbs-up.
- When it opens, add one COMMUNICATION.md line: `[time] [your agent name] @B-William: hologram cards PR open, <link>`.

## 2. Must not change
- Names, signatures and behaviour of `HandleCommand`, `Answered`, `TalkChanged`, `ResolveStructure`, `ToolTipPositions`, `QuizActive`, `IsPausing`, `ClearAll`, `CanvasMode`, `mode`, `ApplyCanvasMode`, and the public settings (`targetCamera`, `worldDistance`, `worldWidth`, `keepOutFraction`, `tipClearance`, `autoFindToolTips`, `bottomInsetPixels`, `answeredHoldSeconds`, `talkKey`).
- The `overlay_show` and `overlay_clear` JSON of Contract 4 and the three lines B sends back (`overlay_answer`, `talk_start`, `talk_end`). No new event, ID, field, `cmd` or `kind`.
- `HandleCommand` stays safe from any thread and never throws. Bad input stays ignored with one `WarnOnce` warning.
- Text stays literal (`supportRichText = false`) with the `MaxTextChars` 1200 and `MaxOptionChars` 200 clips.
- `OnDisable` still clears everything at once, drops queued commands and restores `Time.timeScale`. Pause only when the command has `"pause":true`.
- Options stay a `UnityEngine.UI.Button` with a child `UnityEngine.UI.Text`: `cs-tests/playmode/Autopilot.cs` finds the option by that text and calls `onClick.Invoke()`. No TextMeshPro.
- Object names stay `Card_<kind>_<id>`, `Leader_<id>`, `Marker_<id>`.
- No quiz content, grading, LLM, microphone or speech code anywhere in `/unity`. The strings in `OverlayDebugKeys` are test fixtures only.
- The renderer does not know the session mode. Your own service keeps quiz and hint cards out of assessed sessions.
- No copying of any other product's logos, names, text, images, icons, colour scheme or screen designs.

## 3. What to build
- Seamless, testable (decision 3): the card is at its final place in the frame it is created (`Show` already calls `LayoutCards`). It must never slide across the view.
- Enter: alpha 0 to 1 and scale `EnterScale` (new) 0.92 to 1 over `EnterSeconds` (new) 0.25 s, ease-out cubic `1 - (1 - t)^3`. Scale never above 1. No overshoot, bounce, spin or slide.
- Exit: alpha to 0 and scale to `ExitScale` (new) 0.97 over `ExitSeconds` (new) 0.15 s, ease-in cubic `t^3`, on answer hold end, `overlay_clear`, `ttl_s` expiry, and `answeredHoldSeconds` 0.
- Same-id replace: `overlay_show` with a live id must not blink. Destroy the old card at once; the new card starts at alpha 1 and scale 1 (field `skipEnter`, new).
- All animation must use `Time.unscaledTime`, so a `"pause":true` card still animates. Never pause without `"pause":true`.
- Nothing may be allocated per show beyond the card's own objects. Sprites and any material are made once per renderer.
- A card must be answerable from its first visible frame, including during the entrance.
- Look for quiz, hint and label cards (decision 4): keep the `PanelColor` fill (alpha 0.72; never under 0.65 behind text) and the 6-unit `Accent` stripe.
- Add a 2-unit rim line and a soft outer glow in the kind's accent (`QuizAccent`, `HintAccent`, `LabelAccent`), and rounded corners of radius 8 units.
- The glow is transparent inside the card, brightest at the card edge, zero at `GlowPad` (new) 12 units outside. Glow alpha at most 0.35. Never behind text.
- Text stays legacy `Text` with `supportRichText` false. Option best-fit floor `resizeTextMinSize` goes from 12 to 16.
- Leader stays 2 units thick; leader and marker fade with their card.
- Keep-clear (decision 6): the centre rect in `LayoutCards` and the tip square in `AddTip` must each grow by `GlowPad` on every side. No other placement change.
- Off-screen fallback (decision 7): an anchor in front of the camera but more than `OffscreenMargin` (new) 40 units outside the canvas rect must dock top-right; it returns only when more than 40 units inside. Restart the entrance at the new place when it flips.
- Missing, unresolved and behind-camera anchors already dock top-right; keep that.
- Input (decision 8): mouse click and number keys 1 to 9 still answer, once per card. A click on a card must not reach the grasper jaw, and number keys must not switch tools.
- Both hold today through B's `IsPointerOverGameObject` checks in `DesktopInput` and `InstrumentRack` and because no Runtime script reads number keys. They stay true only if quiz, hint and label roots stay raycast targets with `blocksRaycasts` true for their whole life, both fades included.
- Captions stay bottom subtitles with their current look; they only gain the fade. The "Not for clinical use" notice stays visible and is never covered.
- One switch (decision 9): `mode` plus `ApplyCanvasMode()` stays the only switch between screen space and world space. Card code uses canvas units only: no `Screen.width`, no `Input.mousePosition`.
- Reduced motion (decision 10): `reducedMotion` (new) means no scale, fades of `ReducedFadeSeconds` (new) 0.1 s, no scanlines, highlight pulse held steady.

## 4. Where to change the code
Current map of `OverlayRenderer` (read it before you edit):
- `Update`: drains the inbox through `Process` (calls `Show`, `Remove(id)` or `ClearAll`), removes expired cards by `RemoveAt`, then `ReadKeys`, then `highlighter.Tick()`.
- `Show`: `Remove(c.id)`, `ResolveAnchor`, `BuildCard` in try/catch (`DestroyObjects` on failure), `cards.Add`, `highlighter.Add`, pause count, then `LayoutCards` at once.
- `RemoveAt`: `cards.RemoveAt`, `highlighter.Remove`, `ReleasePause`, `DestroyObjects` (SetActive false plus `Destroy` for `rt`, `leader`, `dot`).
- `Choose`: sets `answered`, `ReleasePause`, then by `answeredHoldSeconds` either `RemoveAt` (0) or `MarkChosen` plus a shorter `expiry`, then raises `Answered`.
- `BuildCard`: root from `NewPanel` (flat `Image`, no sprite), widths quiz 430, hint 380, label 280; fonts 24, 22, 20; `VerticalLayoutGroup` plus `ContentSizeFitter`; `Accent` stripe; options from `BuildOption`.
- `Leader_<id>` and `Marker_<id>` are siblings under `canvasRt`, not children of the card, so a `CanvasGroup` on the card does not fade them. Captions already have a `CanvasGroup` (`group`).
- `LateUpdate` calls `LayoutCards`: hard blockers first (centre rect from `keepOutFraction`, then one square per tip from `CollectTips` and `AddTip`), counted in `hardBlockers`; then soft blockers; then captions from the bottom, then other cards via `TryAnchorPoint`, `ClampInto`, `PushClear`, `SetPosition`, `UpdateLeader`.
- `TryAnchorPoint` returns false for no anchor id, no camera, unresolved (retried once a second) or behind the camera (`WorldToCanvas`). An anchor outside the view is not treated as missing today: the card clamps to the edge.
- `OverlayHighlighter.Tick` pulses at `pulseHz` 1.5 on unscaled time; `EnsureOutlineMaterial` is the load-with-fallback pattern.
Steps, in this order. Run `./typecheck.sh` after each one:
1. In `BuildCard`, add a `CanvasGroup` to every card root (captions keep theirs in `group`; store it in `group` for all kinds). Add Card fields `bornAt`, `leaveAt`, `tipAlpha`, `skipEnter`, `docked` (all new). Add `AnimateCards()` (new), called at the end of `LateUpdate` after `LayoutCards` and at the end of `Show`.
2. `AnimateCards` is the only writer of `CanvasGroup.alpha`, card `localScale`, and leader and marker `Image.color` alpha. Group alpha = fade times `tipAlpha`. In `LayoutCards`, store the caption tip fade (0.3 or 1) in `tipAlpha` instead of writing `group.alpha`. Set group alpha 0 in `BuildCard` unless `skipEnter`.
3. Add list `leaving` (new) and `BeginLeave(Card)` (new). In `RemoveAt`, call `BeginLeave` where it calls `DestroyObjects` today; `cards.RemoveAt`, `highlighter.Remove` and `ReleasePause` stay immediate. `BeginLeave` sets `leaveAt`, sets `group.interactable` false, keeps the root a raycast target, adds to `leaving`. `AnimateCards` destroys a leaving card with `DestroyObjects` after the exit time. Leaving cards are not blockers.
4. Destroy at once, never via `leaving`: when `disabled` is true (`BeginLeave` checks it), when `Show` replaces a live id (new private `RemoveNow(string id)` instead of `Remove(c.id)`; it also destroys a leaving card with that id; set `skipEnter` when it removed a live card), and when `BuildCard` throws. `OnDisable` must also destroy everything in `leaving` and clear the list.
5. Sprites: add `EnsureSprites()` (new), called once from `Awake`. Make three `Texture2D` with `TextureFormat.RGBA32`, `wrapMode` Clamp, then `Sprite.Create(tex, rect, new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border)`: fill (white rounded rect, radius 8), rim (2-pixel white rounded outline, radius 8), glow (alpha 0 inside the card edge, `(1 - d / GlowPad)^2` at distance d outside, 0 at `GlowPad`). Border = the corner size so the middle stretches. Destroy textures and sprites in `OnDestroy`.
6. In `BuildCard`, for quiz, hint and label: root `Image.sprite` = fill, `Image.type = Image.Type.Sliced`. Add children `Glow` and `Rim` (new names), each with `LayoutElement.ignoreLayout` true, `raycastTarget` false, stretched to the card; `Glow` offsets minus and plus `GlowPad`. Inset `Accent` 8 units at top and bottom so it stays inside the corners. Colour each via `Image.color` (accent, glow alpha at most 0.35).
7. Grow the centre rect in `LayoutCards` and the square in `AddTip` by `GlowPad` on every side.
8. In `TryAnchorPoint`, after `WorldToCanvas` succeeds, measure how far the point is outside `canvasRt.rect`; apply the 40-unit hysteresis on `docked`; return false while docked. When `docked` flips, set `bornAt` to now and `skipEnter` false.
9. Add `public bool reducedMotion` (new) on `OverlayRenderer`, default false; in `Awake` set it true when `System.Environment.GetCommandLineArgs()` contains `-overlayReducedMotion` (new), compared case-insensitively. Overlay must not reference Runtime types such as `RepoPaths`. Add `public bool steady` (new) on `OverlayHighlighter`; in `Tick`, when steady, hold `pulse` at 0.5.
10. In `OverlayDebugKeys.Update`: F5 (new) toggles `overlay.mode` and calls `overlay.ApplyCanvasMode()`; F6 (new) toggles `overlay.reducedMotion`. In `OverlayRenderer.Update`, set `highlighter.steady = reducedMotion` just before `highlighter.Tick()`.
11. Optional: shader `Shaders/Resources/OverlayHologram.shader` (new), name `Hidden/SurgSim/OverlayHologram`, for static faint scanlines on the fill. Load it with `Resources.Load<Shader>("OverlayHologram")`, then `Shader.Find`, then check `isSupported`, exactly like `EnsureOutlineMaterial`; on failure keep the sprite look. One shared `Material` on `Image.material` of the fill only, never on `Text`.
12. Add the constants `EnterSeconds`, `ExitSeconds`, `EnterScale`, `ExitScale`, `ReducedFadeSeconds`, `GlowPad`, `OffscreenMargin` (all new) next to `AnchorGap`. Update `Overlay/README.md` (behaviour, the new switch and keys).
Engine notes (pending check by B's lane; if one proves false, ask B):
- `RectTransform.rect` ignores `localScale`, so scaling a card does not change the layout rect or the blockers (E1).
- A `CanvasGroup` at alpha 0 still blocks raycasts while `blocksRaycasts` is true (E2). The `GraphicRaycaster` in world mode uses `canvas.worldCamera`, else `Camera.main`; `blockingObjects` defaults to None (E3). Mouse works in both modes on desktop; a headset needs an XR UI input module, which is B's.
- With sprite `pixelsPerUnit` 100 and the canvas `referencePixelsPerUnit` 100, one sprite pixel is one canvas unit (E7). uGUI has no per-graphic property block: one shared material, per-card colour through `Image.color` (E8).
- Shader: start from the render state of Unity's default UI shader (E4): `[PerRendererData] _MainTex`, `_Color`, the stencil properties and `Stencil` block, `_ColorMask`, `Queue` Transparent, `Cull Off`, `Lighting Off`, `ZWrite Off`, `ZTest [unity_GUIZTestMode]`, its blend mode, `#include "UnityUI.cginc"`, vertex colour times texture (vertex colour carries `Image.color` and `CanvasGroup` alpha). Keep the instancing and stereo macros shown in `OverlayOutline.shader`. Do not use `_Time`: it follows scaled time and stops under pause (E6).
- TextMeshPro ships inside `com.unity.ugui` 2.0.0, but importing its resources writes outside the Overlay folder (E9). Do not use it.

## 5. Look and comfort rules
- D1 Contrast: text on its panel at 4.5:1 or better; fill stays dark with alpha 0.65 or more behind text (0.72 today); glow on the rim and outside, never behind text. Computed for this project (Gamma colour space): near-white text over the current fill on a pure white scene is about 6.4:1 at alpha 0.72 and under 4.5:1 below about alpha 0.62. (threshold: rule of thumb until sourced; numbers: computed)
- D2 Text size: never below today's sizes (quiz 24, hint 22, label 20, options 22 canvas units of a 1920 by 1080 reference); option best-fit floor 16, not 12. In world mode 1 unit is 0.83 mm at 1.5 m: 24 units is about 0.76 degrees of visual angle, 16 about 0.51, 12 about 0.38. (computed; the floor is a rule of thumb)
- D3 Glow: rim 2 units, outer glow at most 12 units and at most alpha 0.35, one accent colour per card. (rule of thumb)
- D4 Scanlines and flicker: scanlines optional, static, at most 6 percent brightness difference, none across text; no flicker; nothing changes brightness faster than 3 times a second. (rule of thumb)
- D5 Motion: enter 0.25 s ease-out, exit 0.15 s ease-in, no overshoot, bounce, spin or slide. (rule of thumb)
- D6 Time base: unscaled time for all animation, so a pause true card still animates. (from code)
- D7 Reduced motion: reducedMotion means no scale, 0.1 s fades, no scanlines, steady highlight. (rule of thumb)
- D8 Attention: after the entrance nothing on the card moves or pulses; one quiz card at a time, text under 12 words, at most 4 options, ttl 15 to 20 s (agreed with C in COMMUNICATION.md). (rule of thumb)
- D9 Headset distance: leave worldDistance 1.5 m and worldWidth 1.6 m alone; stereo depth and comfort are B's to tune with a headset. (rule of thumb)
- Sources: none opened for this section yet; every rule above is a rule of thumb unless tagged computed or from code.

## 6. Verify
None of this was run in B's lane for this brief (not run here). Run all of it on your machine before the pull request.
- Typecheck: `cd unity/cs-tests && ./typecheck.sh` must end with a line starting `TYPECHECK PASS`. Also `./mono-tests.sh` in the same folder.
- Tools tests, from the repo root: `python3 -m unittest discover -s unity/tools/tests -v` must end with `OK`.
- Play test: `git lfs pull`, close every Unity editor on this project, then `cd unity/cs-tests && ./playtest.sh` must end with `PLAYTEST PASS`. It needs the `unity` CLI, python `websockets` and port 8765. It does not test mouse, keys or layout.
- Editor: start `/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity -projectPath "$PWD/unity"` from the repo root with the flags below, open `Assets/Scenes/PegTransfer.unity`, press Play. Run `ws_client.py` from the repo root.
Hand test A, anchored look (flags `-case case_001`, or press V until case_001 shows; `git lfs pull` first):
- `python3 unity/tools/ws_client.py --events-only --send-quiz --send-caption`.
- Look for: the quiz card beside `cystic_duct`, outside the middle 40 percent; a leader line; 0.25 s fade and scale in; glow and rim; the caption at the bottom; "Not for clinical use" bottom-left.
- Orbit the camera until `cystic_duct` leaves the view: the card docks top-right with a fresh entrance, no slide; it returns when the structure is back.
- `python3 unity/tools/ws_client.py --events-only --send-clear q_014`: 0.15 s fade out. Send `--send-quiz` twice in a row: no blink.
- No `overlay_answer` line is written here: the case view runs no task, and `TelemetryHub.LogOverlayAnswer` writes only while a task runs.
Hand test B, answer line (no flags, peg board):
- Start the task (Enter, or the first grasp). Send `--send-quiz`. The card docks top-right: the peg board has no `cystic_duct`, so this is the missing-anchor fallback.
- Press 2, or click the second option. `ws_client` prints an `overlay_answer` line with `"id":"q_014"` and `"choice":1`. Check the file: `grep overlay_answer "$(ls -t sessions/*.jsonl | head -1)"`.
- The click must not toggle the jaw, and pressing 2 must not change the active tool.
- Send a hint: `python3 unity/tools/ws_client.py --events-only --send '{"cmd":"overlay_show","id":"h_001","kind":"hint","text":"Sample hint text.","anchor":null,"ttl_s":10}'`. Move a grasper tip under it: the card moves away and its glow never overlaps the tip square.
Hand test C, debug keys (flag `-overlayDebug`, add `-case case_001` for anchors):
- F1 quiz, F2 caption, F3 hint plus label, F4 clear. Shift+F4: warnings only, no card, no error.
- With `-overlayDebug` the resolver is `GameObject.Find(id)` from `OverlayDebugKeys.Start`, not `CaseView.Resolve`; anchors still resolve because each structure root is named by its ID.
- F5: world mode, then F1; the card shows and mouse clicks answer; F5 again returns to screen space. F6 (or flag `-overlayReducedMotion`): fades of 0.1 s, no scale, steady highlight.
- Bad input: `--send-unknown` and `--send '{not json'`: one warning each in the Console, no card, no error.
- Screenshot for the pull request: Game view, case_001, anchored quiz card beside `cystic_duct`, "Not for clinical use" visible.

## 7. Write up for B, do not change
- A drag that starts on a card orbits the anatomy camera: `CaseView.Update` reads `Input.GetMouseButton(0)` with no UI check. B's file; report it.
- Headset wiring, controller answering and stereo depth are B's. The world canvas sits 1.5 m ahead; nearer scene geometry may hide cards (pending engine check E5). Report what F5 shows; do not change depth, distance or `ZTest`.
- The placement solver (`PushClear`, `OverlapCost`, `ClampInto`) stays untouched. Report visible jumps when a tip pushes a card; do not smooth them.
- For B's `unity/README.md`: the new switch `-overlayReducedMotion` and keys F5 and F6.
- After pulling `main`, run `grep -rn "Alpha[0-9]\|Keypad[0-9]" unity/Assets/Scripts --include=*.cs | grep -v /Overlay/`. Any Runtime hit that does not check `QuizActive`: report it.
- Anything else that needs a change outside the Overlay folder: write the exact patch in the For B list.
- How: a "For B" list in the pull request body. One COMMUNICATION.md line to @B-William only if you are blocked.

## 8. If you have no Unity
- Do not write C# or shader code for this task.
- Write a one-page look and motion spec in your own folder, for example `edu/hologram-card-spec.md`: per-kind colours as RGBA, sizes in canvas units of 1920 by 1080, rim and glow widths, enter and exit timings and easing.
- Also state what happens on answer, clear, ttl, same-id replace and off-screen, and the reduced-motion variant. Use no other product's assets.
- Post one COMMUNICATION.md line to @B-William with the path. B builds it.

## 9. Acceptance checklist
- [ ] The diff touches only `unity/Assets/Scripts/Overlay/`; every new file has its Unity-written `.meta`.
- [ ] Public members in section 2 unchanged; the three Contract 4 examples still show and clear cards (tests A and B).
- [ ] Cards fade and scale in over 0.25 s and fade out over 0.15 s on answer, clear and ttl (test A).
- [ ] Same-id replace does not blink; no card slides across the view (test A).
- [ ] The task never pauses unless the command has `"pause":true`.
- [ ] Cards and their glow stay clear of the centre 40 percent and of every tip square (tests A and B).
- [ ] Missing and off-screen anchors dock top-right with a fresh entrance (tests A and B).
- [ ] Click and number key each answer once; the jaw does not toggle and the tool does not change (test B).
- [ ] The `overlay_answer` line is in the newest `sessions/*.jsonl` (test B).
- [ ] Unknown, malformed and bad-kind commands are ignored with warnings only (test C).
- [ ] Captions stay bottom subtitles; "Not for clinical use" stays visible and uncovered.
- [ ] F5 works in both modes; F6 and `-overlayReducedMotion` give reduced motion (test C).
- [ ] `TYPECHECK PASS` and `PLAYTEST PASS`; tools tests `OK`.
- [ ] Screenshot attached and For B list written in the pull request.
