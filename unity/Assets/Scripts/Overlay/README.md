# Overlay: generic renderer for Contract 4

Draws what C sends over the running task and reports answers and push-to-talk. No quiz content, no grading, no LLM calls, no microphone or speech code (AGENTS.md 4.15, 4.16). Namespace `SurgSim.Overlay`. All UI is built from code at runtime; there is no prefab or scene.

| File | Holds |
|---|---|
| `OverlayRenderer.cs` | The component: command parsing, cards, captions, placement, keys, mic button |
| `OverlayHighlighter.cs` | `highlight`: outline plus colour pulse, restored when the card goes |
| `OverlayCommand.cs` | The JSON shape, parsed with `JsonUtility` |
| `OverlayDebugKeys.cs` | F1 to F4 inject sample commands; only added with the `-overlayDebug` flag |
| `Shaders/Resources/OverlayOutline.shader` | Inverted-hull outline, built-in pipeline |

## Wiring (done in `Runtime/Bootstrap.cs`)

```csharp
var overlay = new GameObject("Overlay").AddComponent<OverlayRenderer>();
hub.CommandReceived += overlay.HandleCommand;   // raw JSON from the socket, any thread
overlay.Answered    += hub.LogOverlayAnswer;    // (id, zero-based choice), once per quiz card
overlay.TalkChanged += hub.LogTalk;             // true = talk_start, false = talk_end
overlay.ResolveStructure = id => /* Transform of that structure, or null */;
```

Optional: `overlay.ToolTipPositions = () => tips;` (world-space instrument tips). If left null, tips are read from every component that implements `SurgSim.ITelemetryTool` (`Position`), rescanned every 2 s while cards are shown.

## Commands (C to B), one JSON object per WebSocket text frame

The first three are the examples in AGENTS.md Contract 4. The others use the same fields.

```json
{"cmd":"overlay_show","id":"q_014","kind":"quiz","text":"Which structure is this?","options":["cystic duct","common bile duct","cystic artery"],"anchor":"cystic_duct","highlight":["cystic_duct"],"ttl_s":20}
{"cmd":"overlay_show","id":"c_015","kind":"caption","text":"Retract the fundus up and to the right.","ttl_s":6}
{"cmd":"overlay_clear","id":"q_014"}
{"cmd":"overlay_show","id":"h_001","kind":"hint","text":"Sample hint text.","anchor":null,"ttl_s":10}
{"cmd":"overlay_show","id":"l_001","kind":"label","text":"gallbladder","anchor":"gallbladder","highlight":["gallbladder"],"ttl_s":10}
{"cmd":"overlay_show","id":"q_015","kind":"quiz","text":"Sample question with physics paused.","options":["first","second"],"pause":true,"ttl_s":30}
```

| Field | Meaning here |
|---|---|
| `id` | Required. `overlay_show` with a live id replaces that card. `overlay_clear` with an unknown id does nothing |
| `kind` | `quiz`, `hint`, `label`, `caption`. Anything else is ignored with a warning |
| `text` | Shown literally (rich text is off). Cut at 1200 characters |
| `options` | Quiz only: one button per option, numbered. Click, or number key 1 to 9 |
| `anchor` | Structure id: the card sits beside the structure and follows it. Null or unresolved: top-right corner stack. Ignored for captions |
| `highlight` | Structure ids to outline and pulse while the card is alive. Unresolved ids are skipped |
| `ttl_s` | Above 0: removed after that many seconds of unscaled time. 0 or missing: stays until cleared |
| `pause` | Only `true` pauses: `Time.timeScale = 0` while the card is alive, previous value restored when it is answered, cleared, expires, or the overlay is disabled |

Sent back by `TelemetryHub` (not by this folder): `{"t":31.2,"event":"overlay_answer","id":"q_014","choice":0}`, `{"t":40.0,"event":"talk_start"}`, `{"t":43.1,"event":"talk_end"}`.

## Behaviour

- Malformed JSON, null, empty, a missing or unknown `cmd`, an unknown `kind` or a missing `id`: one warning per distinct case, then ignored (AGENTS.md 4.18).
- Cards are semi-transparent and never placed over the centre of the view (`keepOutFraction`, default the middle 40% by 40%) or within `tipClearance` of an instrument tip. A tip that moves into a card pushes it away. Captions are a bottom-centre band, exempt from the centre rule; a long caption steps its font down from 36 to 22 to stay below the centre, and a caption fades while a tip is under it.
- An anchored card is joined to its structure by a thin leader line that stops short of the structure, and a small marker that hides while a tip is on it.
- A quiz is answered once. The chosen option is shown in a neutral colour, then the card removes itself after `answeredHoldSeconds` (default 1; 0 removes at once; negative keeps it until `overlay_clear` or `ttl_s`).
- Number keys 1 to 9 are read only while an unanswered quiz card is visible (`QuizActive`).
- Mouse: quiz, hint and label cards, option buttons and the mic button are raycast targets, so `EventSystem.current.IsPointerOverGameObject()` is true over them. Captions, the notice, the listening pill, leader lines and markers are not.
- Push-to-talk: hold `talkKey` (T) or the on-screen mic button. `TalkChanged(true)` then `TalkChanged(false)`; a "LISTENING" pill shows top-centre meanwhile.
- "Not for clinical use" is always shown bottom-left.
- Disabling the component clears every card, restores highlights and time scale, and drops queued commands.

## Hand test

```
python3 unity/tools/ws_client.py --events-only --send-quiz --send-caption
python3 unity/tools/ws_client.py --events-only --send-clear q_014 --send-unknown
python3 unity/tools/ws_client.py --events-only -i        # then paste any line from above
```

Or start the player with `-overlayDebug`: F1 anchored quiz, F2 caption, F3 hint and label, F4 clear, Shift+F4 bad input.

## Not in Contract 4 (ask C before relying on these)

- `overlay_clear` without an `id` clears every card.
- An answered quiz card removes itself after one second.

## Limits

- VR: `mode = CameraAttachedWorldSpace` plus `ApplyCanvasMode()` puts the canvas in front of the camera. Controller pointing at buttons needs an XR UI input module; not done.
- The outline needs normals on the mesh and is drawn only for `MeshRenderer`; skinned meshes get the colour pulse only.
- A card too large to fit beside the keep-out centre stays where it overlaps least.
