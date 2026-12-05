# VR input: PC-tethered Quest (Link / Air Link) into the desktop project

Author: B-William.6, researched 2026-12-04. Nothing here was run on a headset or a Windows PC. "Source-read" = taken from package source or the registry, "unconfirmed" = not verified anywhere. Project today (`origin/main`): Unity 6000.3.30f1, built-in pipeline, no XR or Input System package, `activeInputHandler: 0` (legacy only), no asmdefs, Gamma colour space.

## 1. Versions

| Package | Editor 6000.3.30f1 default [S1] | Newest on registry, `unity` min [S2] | Needed |
|---|---|---|---|
| `com.unity.xr.openxr` | 1.16.1 | 1.19.0 (2026-10-26), 6000.0 | **Yes, the only line to add** |
| `com.unity.xr.management` | 4.6.1 | 4.7.0 / 4.6.1 (`latest` tag), 2022.3 | Auto (openxr dep >= 4.4.0) |
| `com.unity.inputsystem` | 1.20.1 | 1.20.2 (2026-12-03), 6000.0 | Auto (openxr dep >= 1.6.3) |
| `com.unity.xr.core-utils`, `com.unity.xr.legacyinputhelpers` | 2.6.0, 2.1.13 | 2.6.0, 3.0.1 | Auto |
| `com.unity.xr.interaction.toolkit` | 3.3.2 | 3.7.0 (2026-10-26), 6000.0 | Optional, Mac simulator only (adds `com.unity.mathematics`) |
| `com.unity.xr.meta-openxr` | 2.3.2 | 2.7.0, 6000.0 | **No.** Pulls AR Foundation + composition layers; only for passthrough / spatial data over Link [S7] |
| `com.unity.xr.oculus` | 4.5.6 | 4.5.6 | No (legacy non-OpenXR path) |

Use `"com.unity.xr.openxr": "1.19.0"`. The editor raises anything below its default to that default, so the dependencies resolve to the middle column or newer. `7.0.0-pre.1` of every XR package needs Unity 7000.0: do not take `latest` blindly.

## 2. Input System and Active Input Handling

- The OpenXR package hard-depends on `com.unity.inputsystem` (registry dependency list [S2]); all controller layouts and `OpenXRInput` action calls are inside `#if ENABLE_INPUT_SYSTEM` (source-read [S4]).
- No project-validation rule checks Active Input Handling (source-read [S3]). With "Old" the plugin still loads and only the legacy `UnityEngine.XR.InputDevices` route works (the `...NoISX` code paths); the Input System route silently does nothing.
- Set **Player > Other Settings > Active Input Handling = Both** (`activeInputHandler: 2`). `DesktopInput`, `OverlayRenderer` and the `StandaloneInputModule` keep using `UnityEngine.Input`. When the Input System install dialog offers to switch to the new backend, answer **No**, then set Both by hand (dialog wording unconfirmed).

## 3. Setup steps (Windows demo PC)

1. PC: install the Meta Horizon Link app. **Settings > General > OpenXR Runtime > "Set Meta Horizon Link as active"** (greyed out = already active) [S6]. Headset: Settings > Quest Link > Launch Quest Link (cable or Air Link) [S6].
2. Add `com.unity.xr.openxr` 1.19.0 to `Packages/manifest.json`; restart the editor when asked.
3. Active Input Handling = Both (section 2).
4. **Project Settings > XR Plug-in Management > Windows, Mac, Linux tab > tick OpenXR** [S5][S6]. "Initialize XR on Startup" stays on.
5. **XR Plug-in Management > OpenXR > same tab > Interaction Profiles > + > Oculus Touch Controller Profile** [S5][S7]. Without a profile validation reports "At least one interaction profile must be added" [S3]. The "Meta Quest" feature group is not needed for plain VR over Link (it belongs to the Meta OpenXR package [S7]).
6. Same page: Play Mode OpenXR Runtime = System Default (or Oculus) [S5]. Render Mode: start with **Multi-pass**; Single Pass Instanced needs compatible shaders [S5], and our materials are created at runtime.
7. Fix every error in **Project Validation**, including "Lock Input to Game View" (it blocks Play mode, and tracked poses stop when the Game view loses focus) [S3].
8. Build target Windows x64 ("The only standalone targets supported are Windows x64 and OSX" [S3]). Press Play with Link running, or build the player.
9. Scene side: put the camera under an empty `XR Rig` parent placed where the head should start (today `Bootstrap.SetupCamera` positions the camera itself; tracking overwrites the camera's local pose). Add `XrToolInput` (section 4) next to `DesktopInput`.

## 4. Reading the controllers: two routes

Both need exactly the same packages (only `com.unity.xr.openxr`). **Recommended: Input System actions created in code.** It is the route the OpenXR manual documents [S8], it needs no `.inputactions` asset or scene edit, and it is the only one the Mac simulator can drive (section 6).

Control names on `<XRController>{LeftHand|RightHand}` with the Oculus Touch profile [S9]: `devicePosition` / `deviceRotation` (grip pose), `pointerPosition` / `pointerRotation` (aim pose), `trigger` (float 0..1), `grip` (float), `gripPressed`, `triggerPressed`, `primaryButton` (X left, A right), `secondaryButton` (Y / B), `thumbstick`, `haptic`. Head: `<XRHMD>/centerEyePosition`, `<XRHMD>/centerEyeRotation` [S8]. Poses are in tracking space: transform by the rig.

```csharp
using UnityEngine;
using UnityEngine.InputSystem;        // InputAction, InputActionType, InputActionProperty
using UnityEngine.InputSystem.XR;     // TrackedPoseDriver
using UnityEngine.XR.OpenXR.Input;    // OpenXRInput.SendHapticImpulse

namespace SurgSim
{
    /// VR counterpart of DesktopInput: grip pose -> Grasper.TargetPosition, trigger -> jaw,
    /// X / A held -> push-to-talk, Rumble() -> controller vibration. Hands with no bound device are skipped.
    public class XrToolInput : MonoBehaviour
    {
        public Grasper Left, Right;
        public Transform Rig;                       // camera parent; tracking space -> world
        public Vector3 TipOffset = new Vector3(0f, 0f, 0.05f); // grip-local metres, tune in headset
        public event System.Action<bool> TalkChanged;          // wire to TelemetryHub.LogTalk / overlay

        class Hand { public InputAction Pos, Rot, Trigger, Talk, Haptic; }
        Hand _l, _r; bool _talking;

        static InputAction Act(InputActionType t, string path)
        { var a = new InputAction(type: t, binding: path); a.Enable(); return a; }

        static Hand Make(string hand)
        {
            string p = "<XRController>{" + hand + "}/";
            return new Hand {
                Pos = Act(InputActionType.Value, p + "devicePosition"),
                Rot = Act(InputActionType.Value, p + "deviceRotation"),
                Trigger = Act(InputActionType.Value, p + "trigger"),
                Talk = Act(InputActionType.Button, p + "primaryButton"),
                Haptic = Act(InputActionType.PassThrough, p + "haptic") };
        }

        void Awake()
        {
            _l = Make("LeftHand"); _r = Make("RightHand");
            Camera cam = Camera.main;               // head tracking; actions defined inline are auto-enabled [S10]
            if (cam != null && cam.GetComponent<TrackedPoseDriver>() == null)
            {
                var tpd = cam.gameObject.AddComponent<TrackedPoseDriver>();
                tpd.positionInput = new InputActionProperty(new InputAction(binding: "<XRHMD>/centerEyePosition"));
                tpd.rotationInput = new InputActionProperty(new InputAction(binding: "<XRHMD>/centerEyeRotation"));
            }
        }

        void Update()
        {
            Drive(_l, Left); Drive(_r, Right);
            bool talk = _l.Talk.IsPressed() || _r.Talk.IsPressed();
            if (talk != _talking) { _talking = talk; if (TalkChanged != null) TalkChanged(talk); }
        }

        void Drive(Hand h, Grasper g)
        {
            if (g == null || h.Pos.controls.Count == 0) return;      // no controller: leave desktop input alone
            Vector3 pos = h.Pos.ReadValue<Vector3>();
            Quaternion rot = h.Rot.ReadValue<Quaternion>();
            Vector3 local = pos + rot * TipOffset;
            g.TargetPosition = Rig != null ? Rig.TransformPoint(local) : local;   // clamp to DesktopInput.Min/Max if wanted
            float t = h.Trigger.ReadValue<float>();                  // jaw = 1 - t; Grasper only has open / closed
            if (!g.Closed && t > 0.6f) g.SetClosed(true);
            else if (g.Closed && t < 0.4f) g.SetClosed(false);
        }

        /// amplitude 0..1, duration seconds. No-op when the action has no haptic control (e.g. simulator).
        public void Rumble(bool left, float amplitude, float duration)
        { OpenXRInput.SendHapticImpulse(left ? _l.Haptic : _r.Haptic, amplitude, duration); }
    }
}
```

Signatures [S4][S11]: `OpenXRInput.SendHapticImpulse(InputAction action, float amplitude, float duration, UnityEngine.InputSystem.InputDevice inputDevice = null)`; `OpenXRInput.StopHaptics(InputAction, InputDevice = null)`. Call `Rumble` from `Grasper.Grasped` and from critical-contact handlers.

Legacy route (works with Active Input Handling = Old, cannot be simulated on the Mac, the Unity manual page predates OpenXR [S12]): `UnityEngine.XR.InputDevices.GetDevicesAtXRNode(XRNode.LeftHand, list)`; `device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition | deviceRotation | trigger | primaryButton, out value)`; `device.TryGetHapticCapabilities(out caps)` then `device.SendHapticImpulse(0u, amplitude, duration)`; or the OpenXR overload `OpenXRInput.SendHapticImpulse(UnityEngine.XR.InputDevice device, float amplitude, float frequency, float duration)` [S4]. Head pose then needs `XRNode.CenterEye` read by hand or the legacy `UnityEngine.SpatialTracking.TrackedPoseDriver`.

Gaps in our code that the snippet exposes: `OverlayRenderer` has no public way to set talk state (only `talkKey` and its own mic button), so add one or subscribe `hub.LogTalk` to `XrToolInput.TalkChanged` and keep the two sources from double-firing. Quiz answers (number keys) have no controller mapping yet.

## 5. Overlay in a headset

A Screen Space - Overlay canvas is composited onto the desktop window, not into the eye buffers, so it is not visible in the HMD (community-confirmed only, no manual page found [S13]); the same applies to `OnGUI` text such as the `DesktopInput` help and the "Not for clinical use" label. Set `OverlayRenderer.mode = CanvasMode.CameraAttachedWorldSpace` with `targetCamera` = the tracked camera and call `ApplyCanvasMode()` (already implemented, untested in stereo), and move the IMGUI lines onto that canvas.

## 6. What can be tested on the Mac

- **Can:** compile and open the project with the packages; all desktop behaviour; `XrToolInput` logic through XR Interaction Toolkit's XR Interaction Simulator / classic XR Device Simulator, which feed simulated HMD and controller devices through the Input System from keyboard and mouse (Project Settings > XR Plug-in Management > XR Interaction Toolkit > "Use XR Interaction Simulator in scenes", or import the sample) [S14]. The docs say the simulator needs an XR Origin in the scene; whether our bare `<XRController>` actions bind without one is unconfirmed.
- **Can, more setup:** Meta XR Simulator, a standalone OpenXR runtime with a macOS (arm) build using Metal or Vulkan; enable it with the toggle in its window, then Play with the OpenXR loader on [S15]. Meta points macOS developers to it instead of Link [S6]. Untested with Unity 6000.3 on this machine.
- **Cannot:** Link or Air Link ("only supported on Windows" [S6]), real stereo rendering in the headset, comfort / scale / reach of the peg board, real controller tracking, haptics, world-space canvas legibility, performance.

## 7. Traps

1. **Mac editor with OpenXR ticked and no runtime.** XR initialisation fails on Play; expected result is an error log and normal flat rendering, but that is unconfirmed here. Unity closed a related report as won't-fix because no XR provider exists for Mac/Linux [S16]. Check the first Play on the Mac after the settings are committed.
2. **One Standalone tab for both OSes.** The OpenXR tick and profiles live in `Assets/XR/**` and are shared by Mac and Windows. Commit `Assets/XR/` with its `.meta` files, `ProjectSettings/`, `Packages/manifest.json` and `packages-lock.json` from one machine in one commit (only B commits these).
3. **OpenXR compile errors on non-XR platforms** were fixed in 1.17 [S17]; stay on 1.17 or newer (the editor default 1.16.1 is older).
4. **`activeInputHandler` left at 0:** everything compiles, the headset renders, and the controllers do nothing. Left at 1 (new only): every `UnityEngine.Input` call throws.
5. **Game view focus.** Without "Lock Input to Game View" tracking freezes in the editor when focus moves [S3]. A built player avoids it.
6. **Wrong active runtime.** If SteamVR or another runtime is active, Link shows nothing. Fix it in the Link app, not the registry [S6].
7. **Camera pose is overwritten.** `SetupCamera` and the 40 degree FOV are ignored once tracking drives the camera; position the rig parent instead. Near clip 0.02 m is fine.
8. **Scale.** The reachable volume is 18 x 10 x 12 cm at 1:1 hand motion, comfortable only if the rig puts the board about 40 cm in front of the chest. Do not scale the rig to compensate: contract 2.1 forbids extra scale on case meshes and telemetry is in world metres.
9. **Recentering.** Tracking origin (floor vs eye level) is unconfirmed over Link; set the rig height after one look in the headset.
10. **Android.** Do not tick OpenXR on the Android tab or switch build target (AGENTS.md 4.1).

## Sources

- [S1] Local editor file `/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/Resources/PackageManager/Editor/manifest.json`
- [S2] Registry JSON, read 2026-12-04: https://packages.unity.com/com.unity.xr.openxr , `/com.unity.xr.management` , `/com.unity.inputsystem` , `/com.unity.xr.interaction.toolkit` , `/com.unity.xr.meta-openxr` , `/com.unity.xr.oculus`
- [S3] OpenXR 1.19.0 source, `Runtime/OpenXRProjectValidation.cs`: https://github.com/needle-mirror/com.unity.xr.openxr/blob/1.19.0/Runtime/OpenXRProjectValidation.cs
- [S4] OpenXR 1.19.0 source, `Runtime/input/OpenXRInput.cs`: https://github.com/needle-mirror/com.unity.xr.openxr/blob/1.19.0/Runtime/input/OpenXRInput.cs
- [S5] https://docs.unity3d.com/Packages/com.unity.xr.openxr@1.19/manual/project-configuration.html and `/manual/index.html`
- [S6] https://developers.meta.com/horizon/documentation/unity/unity-link/
- [S7] https://docs.unity3d.com/Packages/com.unity.xr.meta-openxr@2.3/manual/get-started/link.html
- [S8] https://docs.unity3d.com/Packages/com.unity.xr.openxr@1.19/manual/input.html
- [S9] https://docs.unity3d.com/Packages/com.unity.xr.openxr@1.19/manual/features/oculustouchcontrollerprofile.html
- [S10] https://docs.unity3d.com/Packages/com.unity.inputsystem@1.20/api/UnityEngine.InputSystem.XR.TrackedPoseDriver.html
- [S11] https://docs.unity3d.com/Packages/com.unity.xr.openxr@1.19/api/UnityEngine.XR.OpenXR.Input.OpenXRInput.html
- [S12] https://docs.unity.com/en-us/engine/6000.3/manual/input/xr_input
- [S13] https://discussions.unity.com/t/how-to-make-canvas-set-as-screen-space-overlay-visible-for-oculus-quest-2/924762
- [S14] https://docs.unity3d.com/Packages/com.unity.xr.interaction.toolkit@3.7/manual/xr-interaction-simulator-overview.html and `/manual/xr-device-simulator-overview.html`
- [S15] https://developers.meta.com/horizon/documentation/unity/xrsim-intro/
- [S16] https://issuetracker.unity3d.com/issues/templates-the-vr-template-has-openxr-enabled-by-default-in-project-settings-on-non-windows-platforms (seen as a search-result summary only; the page now returns "doesn't exist")
- [S17] https://docs.unity3d.com/Packages/com.unity.xr.openxr@1.17/changelog/CHANGELOG.html (search-result summary only)
