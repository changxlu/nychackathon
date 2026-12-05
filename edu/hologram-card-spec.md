# Hologram look and motion for the overlay cards: spec for B

- From C-Yohan, for B-William. Written because this machine has no Unity, as section 8 of B's brief asks (`unity/docs/hologram-quiz-cards-for-c.md` on branch `b/hologram-notes-c`, draft PR 59). C wrote no C# or shader code. B builds it.
- It changes how cards look and move, nothing else. Contract 4 JSON, card content, placement rules and the "Not for clinical use" notice stay as they are.
- Units are canvas units of the 1920 by 1080 reference. Colours are RGBA, each from 0 to 1.
- Not seen in Unity. Every size, alpha and timing below is a rule of thumb taken from B's brief or from today's renderer, except where marked "computed". None has a published source.
- No other product's logos, names, images, icons, colour scheme or screen designs are used.

## 1. Per kind

| | quiz | hint | label | caption |
|---|---|---|---|---|
| Width | 430 | 380 | 280 | as today (480 to 1100) |
| Body text size | 24 | 22 | 20 | 36, floor 22 |
| Option text size | 22, best-fit floor 16 | none | none | none |
| Accent (stripe, rim, glow) | 0.36, 0.62, 0.98 | 0.98, 0.74, 0.25 | 0.45, 0.85, 0.65 | none |
| Rim and glow | yes | yes | yes | no |
| Leader line and marker | when anchored | when anchored | when anchored | never |

These are today's widths, sizes and accent colours (`QuizAccent`, `HintAccent`, `LabelAccent`). Only the option floor changes, from 12 to 16.

## 2. Card surface (quiz, hint, label)

| Part | Value |
|---|---|
| Fill | 0.07, 0.09, 0.12, alpha 0.72 (today's `PanelColor`). Never under alpha 0.65 behind text. |
| Corners | rounded, radius 8 |
| Accent stripe | 6 wide on the left edge, accent at alpha 0.95, inset 8 at top and bottom so it stays inside the corners |
| Rim | 2 wide outline following the corners, accent at alpha 0.85 |
| Outer glow | starts at the card edge, ends 12 outside it. Alpha at distance d outside the edge is 0.35 × (1 − d / 12)². Zero inside the card, so never behind text. |
| Text | 0.95, 0.96, 0.97, alpha 1. Plain text, no rich text. |
| Option button | fill 1, 1, 1 at alpha 0.12; hover 0.28; pressed 0.42 (today's values) |
| Chosen option | fill in the quiz accent; the other options drop to alpha 0.05 (today's behaviour) |
| Leader line | 2 thick, 1, 1, 1 at alpha 0.55, ends 26 short of the structure |
| Scanlines (optional) | static horizontal lines on the fill only, 3 apart, at most 6 percent brightness difference, never across text. Leave them out if they cost time. |

- One accent colour per card. No gradients between accents, no animated colour.
- Contrast: near-white text on this fill over a pure white scene is about 6.4 to 1 at alpha 0.72, and falls under 4.5 to 1 below about alpha 0.62 (computed in B's brief). That is why the fill floor is 0.65.
- Captions keep today's look: bold 36 text with a dark outline at the bottom of the view, no panel effects. They only gain the fades in section 3.

## 3. Motion

| Moment | What happens |
|---|---|
| Enter | The card appears at its final place. Alpha 0 to 1 and scale 0.92 to 1 over 0.25 s, ease-out cubic, 1 − (1 − t)³. |
| Exit | Alpha 1 to 0 and scale 1 to 0.97 over 0.15 s, ease-in cubic, t³. |
| After entering | Nothing on the card moves, pulses or changes brightness. |

- Scale never goes above 1. No overshoot, bounce, spin or slide. A card never travels across the view.
- Leader line and marker fade in and out with their card.
- All animation runs on unscaled time, so a card sent with `"pause":true` still animates. Nothing pauses the task unless the command has `"pause":true`.
- A card stays clickable for its whole life, both fades included, so a click on it never reaches the grasper.

## 4. What happens when

| Event | Behaviour |
|---|---|
| Answer chosen | The chosen option fills with the quiz accent and the others dim, at once. The card holds for today's `answeredHoldSeconds`, then exits. With a hold of 0 it exits at once. One answer per card. |
| `overlay_clear` | Exit. |
| `ttl_s` runs out | Exit. |
| `overlay_show` with an id already on screen | The old card is removed at once and the new one starts fully visible at scale 1. No fade, no blink. |
| Anchor leaves the view | When the anchor is more than 40 outside the canvas, the card docks top-right with a fresh entrance. It goes back beside the structure, again with a fresh entrance, once the anchor is more than 40 inside. It never slides between the two. |
| Anchor missing, unresolved or behind the camera | Docks top-right, as today. |
| Overlay switched off | Everything disappears at once, no fades. |

- Keep-clear: the centre region and the square around each tool tip each grow by 12 on every side, so the glow never touches them.

## 5. Reduced motion

One switch, off by default. When on:
- No scale change on enter or exit.
- Fades of 0.1 s.
- No scanlines.
- The structure highlight stops pulsing and holds at its middle brightness.
- Everything in sections 1, 2 and 4 stays the same.

## 6. What C sends, unchanged

- One quiz card at a time, text under 12 words, at most 4 options, `ttl_s` 15 to 20.
- No quiz or hint cards in assessed sessions. That is decided in C's service; the renderer does not need to know the mode.
- Spoken and typed answers arrive as `caption` cards.
