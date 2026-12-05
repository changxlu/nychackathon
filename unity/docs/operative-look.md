# Operative view look

Three optional, default-off effects that make the anatomy view look more like a scope view: a soft circular vignette, moist-looking tissue shading and a light that follows the camera.

Stylised for orientation, not a validated tissue appearance.

Not for clinical use. Training only.

## Switches

| Switch | Component (`SurgSim.Visual`) | What it does |
|---|---|---|
| `-scopeView` | `ScopeView` | Soft circular vignette over the camera image. The centre and the full vertical span stay untouched. |
| `-tissueLook` | `TissueLook` | Swaps each case material for the `SurgSim/MoistTissue` shader with per-tissue settings. Hand-modeled structures get a flat, striped teaching tint and an on-screen legend. |
| `-scopeLight` | `ScopeLight` | Adds a spot light at the camera, pointing where the camera points. Dims the directional lights and the ambient light while on. |

- All three are off by default. No switch means no GameObject and no change.
- They combine freely. Any subset can be on at once.
- Switch names are case-insensitive (`RepoPaths.HasFlag`).
- Each component starts itself (`RuntimeInitializeOnLoadMethod`, after scene load). No Bootstrap edit.
- From code: `X.Ensure()` creates the host without turning it on, then `On()`, `Off()`, `IsOn`, `X.Instance`.

## Before and after

Reproduce both views on the same case:

- Before: launch with `-case case_001` and no look switch.
- After: add any of the switches, for example:

```
"/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity" -projectPath <repo>/unity -case case_001 -tissueLook -scopeView -scopeLight
```

Then press Play.

- `RepoPaths` reads `Environment.GetCommandLineArgs`, so in the editor the switches go on the editor's own command line, not in a Play mode setting. A built player takes them the same way.
- Restart the editor to change switches, or toggle from code with `Ensure().On()` and `Off()`.
- Screenshots for review come from the Unity check stage (headless editor plus script eval), not from this doc.

## What each piece does

### ScopeView

- Camera image effect for the built-in pipeline (`OnRenderImage` on a `ScopeViewBlit` added to the camera). Shader `Hidden/SurgSim/ScopeVignette`.
- Geometry: coordinates centred on screen, in units of half the screen height, aspect-corrected. `r` is the distance from the centre.
- Darkness `d(r) = MaxDarkness * smoothstep(InnerRadius, OuterRadius, r)`, output `colour * (1 - d)`.
- Defaults: `InnerRadius` 1.15, `OuterRadius` 1.70, `MaxDarkness` 0.85, tint black.
- `r <= 1.15` is untouched, so the whole vertical span and the centre stay clear and instrument tips are never hidden.
- Darkness never reaches 1, so a tip near a corner stays visible.
- `ScopeView.Darkness(uv, aspect, inner, outer, maxDark)` mirrors the shader for tests.
- `OnRenderImage` runs before `OnGUI` and screen-space UI, so the "Not for clinical use" label is never darkened.

### TissueLook

- After a case loads, finds `AnatomyStructure` components and gives each material slot a `SurgSim/MoistTissue` material: broad specular, soft wrap lighting, slight fresnel.
- Base colours stay the ones `CaseLoader` chose. The new material copies `_Color` from the original.
- Wrap lighting: `diffuse = saturate((NdotL + Wrap) / (1 + Wrap))`.
- Polls every 0.5 s, so a case shown later (V key, `CaseView.Show`) is dressed automatically. `Refresh()` dresses at once.

Per-tissue settings (art choices, not measured):

| Tissue | Gloss | Spec | Wrap | Fresnel | Fresnel power | Hatch |
|---|---|---|---|---|---|---|
| soft | 24 | 0.35 | 0.5 | 0.25 | 4 | 0 |
| duct | 40 | 0.45 | 0.4 | 0.30 | 4 | 0 |
| vessel | 48 | 0.50 | 0.35 | 0.30 | 4 | 0 |
| bone | 12 | 0.15 | 0.2 | 0.10 | 5 | 0 |
| rigid | 64 | 0.60 | 0.1 | 0.05 | 5 | 0 |
| unknown | as soft | | | | | |

- `origin: hand_modeled` overrides any tissue: Spec 0, Fresnel 0, Wrap 1, Hatch 0.18, HatchPeriod 0.004 m. Gloss keeps the tissue value but has no effect with Spec 0.
- Result: flat matte with fine diagonal world-space stripes, plus an on-screen legend while any hand-modeled structure is shown. Nobody should mistake a hand-modeled duct or artery for scan data.
- In case_001 that is `cystic_duct`, `cystic_artery` and `common_bile_duct`. `liver` and `gallbladder` are auto-segmented and shaded by tissue.
- Parameters live in `TissueLook.ParamsFor(tissue, origin)`.

### ScopeLight

- One spot light that follows the camera every `LateUpdate`, same position and direction.
- Spot angle 70 degrees (inner 60% of that), range 4 m, intensity 1.4, warm white `(1, 0.97, 0.92)`, no shadows.
- While on: enabled directional lights drop to 35% (`KeyLightScale` 0.35) and the ambient colour to 60% (`AmbientScale` 0.6).
- Off restores the exact saved intensities and ambient colour and destroys the spot light.

### Camera

- None of the three assumes the camera exists at start. Each resolves `Camera.main`, else the first camera, lazily each frame.

## Highlights

- `OverlayHighlighter` (Contract 4 `highlight`) keeps working on top of TissueLook, whether the highlight starts before or after `On()`.
- The swap keeps the material count and index order per renderer, so the highlighter's per-material property blocks still land on the right slot.
- MoistTissue declares `_Color` (and not `_BaseColor`, `baseColorFactor`, `_BaseColorFactor`), so the colour pulse finds it.
- TissueLook never touches property blocks. Removing a highlight restores the blocks as the highlighter saved them.
- `Off()` puts back the exact original material references and destroys every material it created.

## Fallbacks

- Shader lookup: `Resources.Load`, then `Shader.Find`, then reject if missing or unsupported.
- On rejection: one `Debug.Log`, nothing changes, `IsOn` stays false, `ShaderAvailable` is false.
- A material whose shader failed is never assigned, so the view never turns magenta.
- No error logs on any normal path.

## Performance

- ScopeView: one fullscreen blit per frame.
- ScopeLight: one extra per-pixel spot light, so one extra ForwardAdd pass per lit object.
- TissueLook: one new material per original material (case_001 has 5). Polls every 0.5 s with `FindObjectsByType<AnatomyStructure>` over about 5 structures.
- Verified on desktop only. VR is untested. How `OnRenderImage` behaves under XR stereo rendering is unconfirmed.

## Test

```
cd unity
unity command script eval --file cs-tests/playmode/OperativeLook.cs
```

Run in Play mode. Returns `{"pass":bool,"checks":{...},"errors":n,"first_errors":[...],"notes":[...]}`. It checks:

- case_001 loads through `CaseView`, and no property blocks exist before the test.
- TissueLook: `Ensure()` does not turn it on, the parameter table above matches the code, every `_Color` slot becomes MoistTissue with the same base colour and slot count, hand-modeled structures are striped and matte, auto ones glossy and plain, no error shader.
- Highlight added after `On()` pulses and is fully removed. Highlight added before `On()` keeps pulsing after the swap and is fully removed.
- `Off()` restores reference-equal materials, `DressedRendererCount` is 0, and no MoistTissue material is left alive.
- A case shown while TissueLook is on (case_002 if present) is dressed within 1.2 s and restored by `Off()`.
- ScopeView: `Darkness` is 0 at the centre and up to r = 1.15 and between 0.5 and 0.85 in a corner. Rendered at 320x180, the centre and pixel (160, 170) match the off render within 2/255, the corner is not brighter. `Off()` removes the blit and its material.
- ScopeLight: spot light within 1 mm of the camera and aligned with it, ambient and directional lights scaled, then restored exactly by `Off()`.
- All three on together, then all off: materials, property blocks and lights back to the start.
- No error, exception or assert logs during the run. On, Off and idempotence are exercised for each component.

## Honesty

- Every parameter here is an art choice for orientation. None is a measured optical or tissue property.
- No claim is made that this matches real laparoscopic images or real tissue.
- The scan-derived anatomy keeps "Not for clinical use" on screen (drawn by `CaseView`, never covered by these effects).
