// LaparoscopeCamera: rigid rod-lens laparoscope (forward-oblique 30 degrees, or 0 degrees), 10 mm
// diameter, about 31 cm working length, with a fiber-optic light post near the proximal end and a
// video camera head clamped on the eyepiece. Training only, not for clinical use.
//
// Tasks and steps: optional scope view for chole_cvs (any step; it does not complete steps). The CVS
// visibility check stays on the fixed task camera unless C and B decide otherwise. Not used by
// fls_peg_transfer or fls_pattern_cut (fixed box-trainer camera).
//
// Tool ID: LibraryIds.Scope ("scope"). PROPOSED, needs owner approval (contract change to AGENTS.md
// 2.3, the validator and C's scorer). Until then TelemetryHub.RegisterTool refuses it, so the scope
// writes no pose lines, and the main B session integrates it by hand. Jaw is always 0, force null.
//
// Action input (LMB or Space; VR trigger mapped to Press / ActionHeld): each press turns the light
// post one clock hour (RollDeg += 30, clockwise as seen from the surgeon looking down the shaft).
// Holding past HoldDelayS keeps turning at RollSpeedDegPerS until release. The oblique view swings on
// a cone around the shaft, always on the side opposite the post. Position, depth (zoom) and aim come
// from the normal TargetPosition input through the port pivot.
//
// Events: none written by this class (no LogEvent, no LogCut). InstrumentBase still writes
// critical_contact:<structure_id> automatically when the lens enters a critical structure while a
// task runs; while "scope" is unapproved, TelemetryHub writes that line without a tool field and logs
// an error. Whether lens contact should count for scoring is an owner / C decision (flagged, not
// worked around here).
//
// Camera: if ViewCamera is set, it is placed at the lens looking along ViewDirection every frame from
// Tick (inside the base LateUpdate, after the pose is applied, so no one-frame lag). KeepHorizon keeps
// image-up on HorizonUp (a well-held camera head, buttons to the ceiling). Use a dedicated camera
// (picture-in-picture or a RenderTexture on a world-space monitor in VR), never a child of the scope.
// While the scope is hidden, Tick does not run and the camera keeps its last pose.
//
// Sources:
//   https://aos.amegroups.org/article/view/4895/html  (buttons up keeps horizon; cord moves opposite to the view)
//   https://mpatkin.org/surg_lap/lap_helping1.htm      (angled scope post up for most dissection)
//   https://map.amegroups.org/article/view/4691/html   (clock face for the light post position)
//
// Training only, not for clinical use.

using System.Globalization;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Laparoscope with a 0 or 30 degree lens and a light post. Pose rule as InstrumentBase: origin at
    /// the lens (tip), local +Z from the port pivot toward the tip, meters. The optics are computed from
    /// the fields and transform.rotation only, never from the visual parts, so they keep working after
    /// SetVisual replaces the primitives.
    /// </summary>
    public class LaparoscopeCamera : InstrumentBase
    {
        // ---- configuration (inspector or integrator, before or after Init) ----

        /// <summary>Direction of view, degrees off the shaft axis. 0 allowed; optics clamp to [0, 45].</summary>
        public float LensAngleDeg = 30f;
        /// <summary>
        /// Light-post clock angle, degrees. 0 = 12 o'clock (toward HorizonUp), positive = clockwise as
        /// seen from the surgeon looking down the shaft, 30 = one clock hour. Wrapped to [0, 360).
        /// The value at Init is the default that every reset (and every rack equip) restores.
        /// </summary>
        public float RollDeg = 0f;
        /// <summary>Roll added by one press of the action input, degrees.</summary>
        public float RollStepDeg = 30f;
        /// <summary>Roll speed while the action input is held past HoldDelayS, degrees per second.</summary>
        public float RollSpeedDegPerS = 60f;
        /// <summary>Hold time before continuous turning starts, seconds.</summary>
        public float HoldDelayS = 0.35f;
        /// <summary>Optional dedicated camera that shows the scope view. Never parent it under the scope.</summary>
        public Camera ViewCamera;
        /// <summary>True: image-up stays on HorizonUp (head held level). False: the image turns with the post.</summary>
        public bool KeepHorizon = true;
        /// <summary>The operating-room "ceiling" in world space. For case_001 (+Y superior, -Z anterior) use (0, 0, -1).</summary>
        public Vector3 HorizonUp = Vector3.up;
        /// <summary>Near clip applied once to each new ViewCamera whose near plane is farther, meters.</summary>
        public float NearClip = 0.003f;

        // ---- geometry, meters ----
        const float BarrelDiameter = 0.010f;
        const float BarrelRadius = BarrelDiameter * 0.5f;
        const float MaxLensAngleDeg = 45f;
        const float ClockHourDeg = 30f;
        const float PostLength = 0.018f;
        const float PostDiameter = 0.006f;
        const float PostFromProximal = 0.04f;
        const float CapDiameter = 0.009f;
        const float CapHeight = 0.004f;
        const float HeadDiameter = 0.032f;
        const float HeadLength = 0.05f;
        // A hitch while the input is held must not spin the view by a large jump.
        const float MaxStepDt = 0.1f;
        const float MinSqr = 1e-6f;

        static readonly Color Steel = new Color(0.75f, 0.76f, 0.78f);
        static readonly Color Glass = new Color(0.04f, 0.06f, 0.10f);
        static readonly Color PostGrey = new Color(0.6f, 0.6f, 0.62f);
        static readonly Color HeadBlack = new Color(0.12f, 0.12f, 0.13f);
        static readonly Color ButtonGrey = new Color(0.30f, 0.30f, 0.32f);

        // Visual parts. SetVisual destroys them, so every use is null-checked.
        Transform _rotor, _bevel, _head;

        float _heldFor;
        float _defaultRoll;
        bool _defaultSaved;
        Camera _seenCamera;
        string _displayName;
        float _displayAngle = -1f;

        // ---- InstrumentBase ----

        public override string ToolId { get { return LibraryIds.Scope; } }

        public override string DisplayName
        {
            get
            {
                // Cached so a per-frame HUD does not allocate; shows the angle the optics actually use.
                float a = EffectiveLensAngle;
                if (_displayName == null || a != _displayAngle)
                {
                    _displayAngle = a;
                    _displayName = a < 0.5f ? "0° scope" : a.ToString("0", CultureInfo.InvariantCulture) + "° scope";
                }
                return _displayName;
            }
        }

        public override string ActionHelp { get { return "LMB or Space: turn light post 30°, hold: keep turning"; } }

        // Lens face plus rim (rim at about 5.4 mm from the centre). Reaches about 3.5 mm ahead of the
        // lens, so contact is slightly over-reported; see the header about critical_contact.
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -0.002f); } }
        protected override float ProbeRadius { get { return 0.0055f; } }

        // ---- read-only optics (valid before Init, before Tick, and with no camera) ----

        /// <summary>Optical axis in world space, unit length.</summary>
        public Vector3 ViewDirection
        {
            get
            {
                Quaternion frame, roll, tilt;
                ComputeOptics(out frame, out roll, out tilt);
                return frame * roll * tilt * Vector3.forward;
            }
        }

        /// <summary>Direction the light post points, world space, unit, perpendicular to the shaft.</summary>
        public Vector3 LightPostDirection
        {
            get
            {
                Quaternion frame, roll, tilt;
                ComputeOptics(out frame, out roll, out tilt);
                return frame * roll * Vector3.up;
            }
        }

        /// <summary>Light post position on the clock face, 1..12 (12 = toward HorizonUp).</summary>
        public int LightPostClock
        {
            get { return ((Mathf.RoundToInt(EffectiveRoll / ClockHourDeg) + 11) % 12) + 1; }
        }

        /// <summary>The lens is on tissue (for a future smear or red-out effect).</summary>
        public bool LensTouching { get { return Contact != null; } }

        // ---- input ----

        public override void Press()
        {
            RollDeg = Wrap(RollDeg + RollStepDeg);
            // Reset here, not in Tick: ActionHeld is already true in this frame's Tick.
            _heldFor = 0f;
        }

        protected override void Tick()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, MaxStepDt);
            if (ActionHeld)
            {
                _heldFor += dt;
                if (_heldFor >= HoldDelayS) RollDeg += RollSpeedDegPerS * dt;
            }
            else
            {
                _heldFor = 0f;
            }
            RollDeg = Wrap(RollDeg);

            Quaternion frame, roll, tilt;
            ComputeOptics(out frame, out roll, out tilt);

            if (_rotor != null || _bevel != null || _head != null)
            {
                // A pure turn about the shaft axis: frame and transform.rotation share the same forward.
                Quaternion localFrame = Quaternion.Inverse(transform.rotation) * frame;
                if (_rotor != null) _rotor.localRotation = localFrame * roll;
                if (_bevel != null) _bevel.localRotation = Quaternion.FromToRotation(Vector3.up, tilt * Vector3.forward);
                if (_head != null) _head.localRotation = KeepHorizon ? localFrame : localFrame * roll;
            }

            PlaceCamera(frame, roll, tilt);
        }

        protected override void OnReset()
        {
            if (_defaultSaved) RollDeg = _defaultRoll;
            _heldFor = 0f;
        }

        // ---- visuals (primitives, under 1k triangles; the optics never read them) ----

        protected override void BuildTip(Transform parent, Color color)
        {
            _defaultRoll = Wrap(RollDeg);
            _defaultSaved = true;

            float tip = TipLength;
            float proximalZ = -(tip + ShaftLength);

            // Barrel over exactly the base shaft's span (hides the thinner base shaft inside it).
            GameObject barrel = MakePart(PrimitiveType.Cylinder, "Barrel", parent, Steel);
            barrel.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            barrel.transform.localScale = new Vector3(BarrelDiameter, ShaftLength * 0.5f, BarrelDiameter);
            barrel.transform.localPosition = new Vector3(0f, 0f, -tip - ShaftLength * 0.5f);

            // Distal ring: the tinted working end (yellow on tissue, red on a critical structure).
            GameObject ring = MakeTipPart(PrimitiveType.Cylinder, "DistalRing", parent, color);
            ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ring.transform.localScale = new Vector3(BarrelDiameter, tip * 0.5f, BarrelDiameter);
            ring.transform.localPosition = new Vector3(0f, 0f, -tip * 0.5f);

            // Rotor: turns with the light post about the shaft axis (the root carries no roll).
            _rotor = new GameObject("Rotor").transform;
            _rotor.SetParent(parent, false);

            // Oblique lens face: a thin dark disc whose normal is the view direction in rotor space.
            GameObject bevel = MakePart(PrimitiveType.Cylinder, "BevelFace", _rotor, Glass);
            bevel.transform.localScale = new Vector3(BarrelDiameter * 0.98f, 0.00015f, BarrelDiameter * 0.98f);
            _bevel = bevel.transform;
            _bevel.localRotation = Quaternion.FromToRotation(Vector3.up, Quaternion.Euler(EffectiveLensAngle, 0f, 0f) * Vector3.forward);

            // Light post along rotor +Y (the view tilts toward rotor -Y, away from it).
            float postZ = proximalZ + PostFromProximal;
            GameObject post = MakePart(PrimitiveType.Cylinder, "LightPost", _rotor, PostGrey);
            post.transform.localScale = new Vector3(PostDiameter, PostLength * 0.5f, PostDiameter);
            post.transform.localPosition = new Vector3(0f, BarrelRadius + PostLength * 0.5f, postZ);

            GameObject cap = MakePart(PrimitiveType.Cylinder, "PostCap", _rotor, PostGrey);
            cap.transform.localScale = new Vector3(CapDiameter, CapHeight * 0.5f, CapDiameter);
            cap.transform.localPosition = new Vector3(0f, BarrelRadius + PostLength + CapHeight * 0.5f, postZ);

            // Camera head on the eyepiece, with a button bump on its +Y ("buttons up" = level horizon).
            _head = new GameObject("CameraHead").transform;
            _head.SetParent(parent, false);
            _head.localPosition = new Vector3(0f, 0f, proximalZ);

            GameObject body = MakePart(PrimitiveType.Cylinder, "HeadBody", _head, HeadBlack);
            body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            body.transform.localScale = new Vector3(HeadDiameter, HeadLength * 0.5f, HeadDiameter);
            body.transform.localPosition = new Vector3(0f, 0f, -HeadLength * 0.5f);

            GameObject bump = MakePart(PrimitiveType.Cube, "ButtonBump", _head, ButtonGrey);
            bump.transform.localScale = new Vector3(0.008f, 0.004f, 0.012f);
            bump.transform.localPosition = new Vector3(0f, HeadDiameter * 0.5f + 0.002f, -HeadLength * 0.5f);
        }

        // ---- optics ----

        /// <summary>
        /// shaftFrame: +Z along the shaft, +Y toward HorizonUp projected (fallback: the base frame's up).
        /// roll: light post clockwise from 12 o'clock as seen from behind (minus sign: Unity is left-handed).
        /// tilt: tips +Z toward -Y, away from the post. RollDeg 90 puts the post at local +X and the view
        /// toward -X; RollDeg 0 with a 30 degree lens looks toward -Y (post up, looking down).
        /// </summary>
        void ComputeOptics(out Quaternion shaftFrame, out Quaternion roll, out Quaternion tilt)
        {
            Vector3 fwd = transform.forward;
            Vector3 up = Vector3.ProjectOnPlane(HorizonUp, fwd);
            // Written as !(>=) so a NaN HorizonUp also takes the fallback.
            if (!(up.sqrMagnitude >= MinSqr)) up = Vector3.ProjectOnPlane(transform.up, fwd);
            shaftFrame = Quaternion.LookRotation(fwd, up.normalized);
            roll = Quaternion.AngleAxis(-EffectiveRoll, Vector3.forward);
            tilt = Quaternion.Euler(EffectiveLensAngle, 0f, 0f);
        }

        void PlaceCamera(Quaternion frame, Quaternion roll, Quaternion tilt)
        {
            Camera cam = ViewCamera;
            if (cam == null) return;
            if (cam != _seenCamera)
            {
                _seenCamera = cam;
                ConfigureCamera(cam);
            }

            Quaternion optic = frame * roll * tilt;
            Quaternion rot = optic;
            if (KeepHorizon)
            {
                Vector3 view = optic * Vector3.forward;
                Vector3 up = Vector3.ProjectOnPlane(HorizonUp, view);
                if (!(up.sqrMagnitude >= MinSqr)) up = Vector3.ProjectOnPlane(frame * roll * Vector3.up, view);
                if (up.sqrMagnitude >= MinSqr) rot = Quaternion.LookRotation(view, up);
            }
            // World pose only; FOV, culling mask and clear flags stay the caller's.
            cam.transform.SetPositionAndRotation(transform.position, rot);
        }

        /// <summary>Once per newly assigned camera: lower the near plane and warn about bad setups.</summary>
        void ConfigureCamera(Camera cam)
        {
            if (NearClip > 0f && cam.nearClipPlane > NearClip) cam.nearClipPlane = NearClip;
            if (cam.transform.IsChildOf(transform))
                Debug.LogWarning("[scope] ViewCamera is a child of the scope; hiding the scope disables it. Use a separate camera.");
            if (cam.CompareTag("MainCamera"))
                Debug.LogWarning("[scope] ViewCamera is the main camera; other scripts and XR tracking also move it. Use a dedicated camera.");
        }

        float EffectiveRoll { get { return Wrap(RollDeg); } }

        float EffectiveLensAngle
        {
            get
            {
                float a = LensAngleDeg;
                if (float.IsNaN(a)) return 0f;
                return Mathf.Clamp(a, 0f, MaxLensAngleDeg);
            }
        }

        /// <summary>Wraps to [0, 360); a non-finite value (inspector typo, NaN speed) becomes 0.</summary>
        static float Wrap(float deg)
        {
            if (float.IsNaN(deg) || float.IsInfinity(deg)) return 0f;
            return Mathf.Repeat(deg, 360f);
        }
    }
}
