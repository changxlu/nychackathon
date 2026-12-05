// LaparoscopeCamera: rigid rod-lens laparoscope (telescope) with a forward-oblique or 0 degree lens.
//
// Real instrument: rigid rod-lens telescope, 10 mm diameter (5 mm variant), about 31 cm working
// length, direction of view 0, 30 or 45 degrees (30 is the usual choice for cholecystectomy). A
// fibre-optic light post sits near the proximal end; a video camera head clamps onto the eyepiece.
// The camera assistant holds the head "buttons up" so the image horizon stays level, and turns the
// light post (the cable) to swing the oblique view on a cone around the shaft. The view points away
// from the light post: cord at 6 o'clock means looking up; turning the cord clockwise swings the view
// clockwise on the far side. With a 0 degree lens, turning the post changes nothing.
//
// Model: the tip follows the InstrumentBase pivot rule (origin = lens centre, +Z from the port to the
// tip, meters). The optical axis is the shaft axis tilted by LensAngleDeg (clamped to 0..45, never
// written back) toward the side opposite the light post. RollDeg is the light-post clock angle:
// 0 = 12 o'clock toward HorizonUp, positive = clockwise as seen by the surgeon looking down the shaft,
// 30 = one clock hour. KeepHorizon = true models a well-held camera head (image up = HorizonUp
// projected onto the image); false models a head that turns with the post, so the image rotates.
// For case_001 (world +Y superior, -Z anterior) the integrator should set HorizonUp = (0, 0, -1).
//
// Camera: if ViewCamera is set, it is placed at the lens looking along the optical axis every frame
// from Tick (inside the base LateUpdate, after the pose is applied, so no one-frame lag). Use a
// dedicated camera (picture-in-picture, or a RenderTexture on a world-space monitor in VR), never
// Camera.main and never a child of the scope. Its near plane is lowered once to NearClip; FOV, culling
// mask and clear flags are left to the caller (about 48-52 degrees vertical matches an 85-89 degree
// diagonal scope image at 16:9). While the scope is hidden, Tick does not run and the camera keeps
// its last pose.
//
// Tasks and steps: chole_cvs, as an optional scope view next to or in place of the fixed task camera
// (any step; it completes no step). The CVS visibility check stays on the fixed camera unless B and C
// decide otherwise. Not used in fls_peg_transfer or fls_pattern_cut (fixed box-trainer camera).
//
// Tool ID: LibraryIds.Scope ("scope"). PROPOSED, needs owner approval (contract change in AGENTS.md
// 2.3, the validator and C's scorer). Until then TelemetryHub.RegisterTool refuses it, so the scope
// writes no pose lines, and InstrumentRack skips it; the main B session integrates it by hand.
// Roll and lens angle never reach telemetry: ApplyPose owns the root rotation (no roll), and the
// contract has no field for them. Jaw is always 0, Force null.
//
// Action input (LMB or Space; VR trigger via the rack): a press turns the light post one clock hour
// (RollStepDeg = 30, clockwise); holding past HoldDelayS keeps turning at RollSpeedDegPerS until
// release. Every hold starts with the one-step press (intended). Only one direction exists with one
// input. Position, depth (zoom) and aim come from the normal pivot input. Every rack equip resets
// the roll to the configured default (InstrumentRack.Equip calls ResetTool).
//
// Events: none written by this class (no LogEvent, no LogCut). InstrumentBase still writes
// critical_contact:<structure_id> once per lens entry into a critical structure while a task runs.
// FLAG FOR OWNER: while "scope" is unapproved TelemetryHub writes that line without a tool field and
// logs an error on each entry; whether scope-lens contact should count as a critical contact is an
// owner and C decision. The probe sphere (centre 2 mm behind the lens, radius 5.5 mm) covers the lens
// face and rim but also reports contact up to about 3.5 mm ahead of the lens. Not suppressed on purpose.
//
// Sources:
//   https://aos.amegroups.org/article/view/4895/html  (buttons up, cord opposite the view, zoom by depth)
//   https://mpatkin.org/surg_lap/lap_helping1.htm      (angled scope post up for dissection; 0 degree)
//   https://map.amegroups.org/article/view/4691/html   (clock face for the light-post position)
//
// Training only, not for clinical use.

using System.Globalization;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Laparoscope with a 0 to 45 degree lens and a turnable light post (proposed tool ID "scope").
    /// Optics are computed from transform.rotation, HorizonUp, RollDeg and LensAngleDeg only, so they
    /// keep working before the first Tick, without a camera, and after SetVisual replaces the primitives.
    /// </summary>
    public class LaparoscopeCamera : InstrumentBase
    {
        // ---- dimensions, meters (10 mm telescope; post and head sizes are estimates) ----
        const float DistalLength = 0.012f;        // tinted distal ring = TipLength
        const float BarrelDiameter = 0.010f;
        const float BarrelRadius = BarrelDiameter * 0.5f;
        const float LensDiameter = 0.0098f;
        const float LensThickness = 0.0003f;
        const float PostDiameter = 0.006f;
        const float PostLength = 0.018f;
        const float PostFromProximalEnd = 0.04f;
        const float PostCapDiameter = 0.009f;
        const float PostCapHeight = 0.004f;
        const float HeadDiameter = 0.032f;
        const float HeadLength = 0.05f;
        static readonly Vector3 ButtonSize = new Vector3(0.008f, 0.004f, 0.012f);

        const float MaxLensAngleDeg = 45f;
        const float ClockHourDeg = 30f;
        const float MaxFrameStepS = 0.1f;          // a long hitch does not spin the post by a big jump
        const float DegenerateSqr = 1e-6f;

        static readonly Color Steel = new Color(0.75f, 0.76f, 0.78f);
        static readonly Color LensGlass = new Color(0.04f, 0.06f, 0.10f);
        static readonly Color PostMetal = new Color(0.6f, 0.6f, 0.62f);
        static readonly Color HeadBlack = new Color(0.12f, 0.12f, 0.13f);
        static readonly Color ButtonGrey = new Color(0.32f, 0.32f, 0.34f);

        const string ChildCameraWarning =
            "[scope] ViewCamera is the scope or a child of it. Hiding the scope would disable the camera, " +
            "and the scope root carries no roll. Use a separate camera; its world pose is set every frame.";
        const string MainCameraWarning =
            "[scope] ViewCamera is tagged MainCamera. Bootstrap, CaseView and XR tracking also move that " +
            "camera, and overlay anchors use it. Use a dedicated second camera or a RenderTexture.";

        // ---- configuration ----
        /// <summary>Direction of view, degrees from the shaft axis. 0 allowed; the optics clamp to 0..45.</summary>
        public float LensAngleDeg = 30f;
        /// <summary>
        /// Light-post clock angle, degrees: 0 = 12 o'clock toward HorizonUp, positive = clockwise from the
        /// surgeon's side, 30 = one clock hour. The value at Init is the default every reset restores.
        /// </summary>
        public float RollDeg = 0f;
        /// <summary>Roll per press, degrees (30 = one clock hour).</summary>
        public float RollStepDeg = 30f;
        /// <summary>Roll speed while the action input is held past HoldDelayS, degrees per second.</summary>
        public float RollSpeedDegPerS = 60f;
        /// <summary>Hold time before continuous turning starts, seconds.</summary>
        public float HoldDelayS = 0.35f;
        /// <summary>Optional dedicated camera placed at the lens every frame. Never a child of the scope.</summary>
        public Camera ViewCamera;
        /// <summary>True: camera head held buttons up, image horizon level. False: the image turns with the post.</summary>
        public bool KeepHorizon = true;
        /// <summary>The operating-room "ceiling" in world space. case_001: (0, 0, -1).</summary>
        public Vector3 HorizonUp = Vector3.up;
        /// <summary>Near clip applied once to each new ViewCamera whose near plane is farther, meters.</summary>
        public float NearClip = 0.003f;

        // ---- InstrumentBase ----
        public override string ToolId { get { return LibraryIds.Scope; } }

        public override string DisplayName
        {
            get
            {
                // Cached so a per-frame HUD does not allocate; shows the angle the optics actually use.
                float a = ClampedLensAngle;
                if (_displayName == null || a != _displayNameAngle)
                {
                    _displayNameAngle = a;
                    _displayName = a < 0.5f
                        ? "0° scope"
                        : a.ToString("0", CultureInfo.InvariantCulture) + "° scope";
                }
                return _displayName;
            }
        }

        public override string ActionHelp
        {
            get
            {
                // Cached; rebuilt only when RollStepDeg changes (default gives the spec string).
                if (_actionHelp == null || RollStepDeg != _actionHelpStep)
                {
                    _actionHelpStep = RollStepDeg;
                    _actionHelp = "LMB or Space: turn light post "
                                + RollStepDeg.ToString("0", CultureInfo.InvariantCulture)
                                + "°, hold: keep turning";
                }
                return _actionHelp;
            }
        }

        protected override float TipLength { get { return DistalLength; } }
        // Lens face plus rim (rim at about 5.4 mm from the centre). Reaches about 3.5 mm ahead of the
        // lens, so contact is slightly over-reported; see the header about critical_contact.
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -0.002f); } }
        protected override float ProbeRadius { get { return 0.0055f; } }

        // ---- read-only optics ----
        /// <summary>World direction of the optical axis (unit). Valid before Init and without a camera.</summary>
        public Vector3 ViewDirection
        {
            get
            {
                Quaternion shaftFrame, roll, tilt;
                Optics(out shaftFrame, out roll, out tilt);
                return shaftFrame * roll * tilt * Vector3.forward;
            }
        }

        /// <summary>World direction the light post points (unit, perpendicular to the shaft).</summary>
        public Vector3 LightPostDirection
        {
            get
            {
                Quaternion shaftFrame, roll, tilt;
                Optics(out shaftFrame, out roll, out tilt);
                return shaftFrame * roll * Vector3.up;
            }
        }

        /// <summary>World rotation a view camera gets: at the lens, looking along ViewDirection.</summary>
        public Quaternion ViewRotation
        {
            get
            {
                Quaternion shaftFrame, roll, tilt;
                Optics(out shaftFrame, out roll, out tilt);
                return CameraRotation(shaftFrame, roll, tilt);
            }
        }

        /// <summary>Light-post position on the clock face, 1..12 (12 = toward HorizonUp).</summary>
        public int LightPostClock
        {
            get { return ((Mathf.RoundToInt(WrappedRoll / ClockHourDeg) + 11) % 12) + 1; }
        }

        /// <summary>The lens is on tissue (for a future smear or red-out effect).</summary>
        public bool LensTouching { get { return Contact != null; } }

        // ---- state ----
        // Visual parts. SetVisual destroys them, so every use is null-checked.
        Transform _rotor;   // light post and lens face; turns with RollDeg about the shaft
        Transform _bevel;   // oblique lens face, normal along the optical axis
        Transform _head;    // camera head; level while KeepHorizon
        Camera _seenCamera;
        float _heldFor;
        float _defaultRoll;
        bool _defaultSaved;
        string _displayName;
        float _displayNameAngle;
        string _actionHelp;
        float _actionHelpStep;

        float ClampedLensAngle
        {
            get
            {
                float a = LensAngleDeg;
                if (float.IsNaN(a)) return 0f;
                return Mathf.Clamp(a, 0f, MaxLensAngleDeg);
            }
        }

        float WrappedRoll { get { return Wrap(RollDeg); } }

        /// <summary>Wraps to [0, 360); a non-finite value (inspector typo, NaN speed) becomes 0.</summary>
        static float Wrap(float deg)
        {
            if (float.IsNaN(deg) || float.IsInfinity(deg)) return 0f;
            return Mathf.Repeat(deg, 360f);
        }

        /// <summary>
        /// Shaft frame (+Z along the shaft, +Y toward HorizonUp, i.e. the level camera head), the
        /// light-post roll in that frame, and the lens tilt in the rolled frame (tips +Z toward -Y,
        /// away from the post). Unity is left-handed: a positive angle about +Z turns +Y toward -X,
        /// so -RollDeg gives the clockwise clock convention (RollDeg 90 puts the post at local +X and
        /// the view toward -X; RollDeg 0 with a 30 degree lens looks toward -Y: post up, looking down).
        /// </summary>
        void Optics(out Quaternion shaftFrame, out Quaternion roll, out Quaternion tilt)
        {
            Quaternion rot = transform.rotation;
            Vector3 fwd = rot * Vector3.forward;
            Vector3 up = Vector3.ProjectOnPlane(HorizonUp.normalized, fwd);
            // Shaft along HorizonUp, HorizonUp zero, or NaN (written as !(>=) so NaN also falls back):
            // use the root's up, which is always perpendicular to the shaft.
            if (!(up.sqrMagnitude >= DegenerateSqr)) up = Vector3.ProjectOnPlane(rot * Vector3.up, fwd);
            shaftFrame = Quaternion.LookRotation(fwd, up.normalized);
            roll = Quaternion.AngleAxis(-WrappedRoll, Vector3.forward);
            tilt = Quaternion.Euler(ClampedLensAngle, 0f, 0f);
        }

        Quaternion CameraRotation(Quaternion shaftFrame, Quaternion roll, Quaternion tilt)
        {
            Quaternion optic = shaftFrame * roll * tilt;
            if (!KeepHorizon) return optic; // head turns with the post: image up follows the post side
            Vector3 view = optic * Vector3.forward;
            Vector3 up = Vector3.ProjectOnPlane(HorizonUp.normalized, view);
            // Looking straight at the ceiling or floor: keep the level camera head's up (shaft frame +Y),
            // so turning the post never spins the image. It is never parallel to the view for a lens up to
            // 45 degrees (angle 90 +- lens).
            if (!(up.sqrMagnitude >= DegenerateSqr)) up = Vector3.ProjectOnPlane(shaftFrame * Vector3.up, view);
            if (!(up.sqrMagnitude >= DegenerateSqr)) return optic;
            return Quaternion.LookRotation(view, up.normalized);
        }

        protected override void BuildTip(Transform parent, Color color)
        {
            _defaultRoll = WrappedRoll;
            _defaultSaved = true;

            float proximal = -(DistalLength + ShaftLength); // proximal end of the barrel (eyepiece)

            // Barrel: covers the base's thin shaft over exactly its span.
            GameObject barrel = MakePart(PrimitiveType.Cylinder, "Barrel", parent, Steel);
            barrel.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            barrel.transform.localScale = new Vector3(BarrelDiameter, ShaftLength * 0.5f, BarrelDiameter);
            barrel.transform.localPosition = new Vector3(0f, 0f, -DistalLength - ShaftLength * 0.5f);

            // Distal ring: the working end, tinted per frame (yellow on tissue, red on a critical structure).
            GameObject ring = MakeTipPart(PrimitiveType.Cylinder, "DistalRing", parent, color);
            ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ring.transform.localScale = new Vector3(BarrelDiameter, DistalLength * 0.5f, BarrelDiameter);
            ring.transform.localPosition = new Vector3(0f, 0f, -DistalLength * 0.5f);

            // Rotor: the telescope's rotating parts (lens face and light post) about the shaft axis.
            // Roll cannot live on the root: ApplyPose rewrites transform.rotation every frame.
            var rotor = new GameObject("Rotor");
            rotor.transform.SetParent(parent, false);
            _rotor = rotor.transform;

            // Oblique lens face: thin dark disc whose normal is the optical axis. At 30 degrees it stands
            // proud on the post side and sinks into the ring on the view side, like the bevelled tip.
            GameObject lens = MakePart(PrimitiveType.Cylinder, "BevelFace", _rotor, LensGlass);
            lens.transform.localScale = new Vector3(LensDiameter, LensThickness * 0.5f, LensDiameter);
            lens.transform.localPosition = Vector3.zero;
            _bevel = lens.transform;

            // Light post (cable connector) along the rotor's +Y, near the proximal end, capped at its outer end.
            float postZ = proximal + PostFromProximalEnd;
            GameObject post = MakePart(PrimitiveType.Cylinder, "LightPost", _rotor, PostMetal);
            post.transform.localScale = new Vector3(PostDiameter, PostLength * 0.5f, PostDiameter);
            post.transform.localPosition = new Vector3(0f, BarrelRadius + PostLength * 0.5f, postZ);

            GameObject cap = MakePart(PrimitiveType.Cylinder, "PostCap", _rotor, PostMetal);
            cap.transform.localScale = new Vector3(PostCapDiameter, PostCapHeight * 0.5f, PostCapDiameter);
            cap.transform.localPosition = new Vector3(0f, BarrelRadius + PostLength + PostCapHeight * 0.5f, postZ);

            // Camera head on the eyepiece, buttons on its +Y ("buttons up" = level horizon).
            var head = new GameObject("CameraHead");
            head.transform.SetParent(parent, false);
            head.transform.localPosition = new Vector3(0f, 0f, proximal);
            _head = head.transform;

            GameObject body = MakePart(PrimitiveType.Cylinder, "HeadBody", _head, HeadBlack);
            body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            body.transform.localScale = new Vector3(HeadDiameter, HeadLength * 0.5f, HeadDiameter);
            body.transform.localPosition = new Vector3(0f, 0f, -HeadLength * 0.5f);

            GameObject buttons = MakePart(PrimitiveType.Cube, "ButtonBump", _head, ButtonGrey);
            buttons.transform.localScale = ButtonSize;
            buttons.transform.localPosition = new Vector3(0f, HeadDiameter * 0.5f + ButtonSize.y * 0.5f, -HeadLength * 0.5f);

            // Orient the parts now so the first frame already shows the configured roll and lens.
            Quaternion shaftFrame, roll, tilt;
            Optics(out shaftFrame, out roll, out tilt);
            ApplyVisual(shaftFrame, roll, tilt);
        }

        public override void Press()
        {
            // One clock hour clockwise. Resetting the hold timer here (Press runs in Update, before this
            // frame's Tick, where ActionHeld is already true) keeps the first held frame from counting twice.
            RollDeg = Wrap(WrappedRoll + RollStepDeg);
            _heldFor = 0f;
        }

        protected override void Tick()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, MaxFrameStepS);
            if (ActionHeld)
            {
                // Turn only for the part of the hold past HoldDelayS, so the result does not depend on
                // the frame rate at the moment the delay runs out.
                float delay = Mathf.Max(0f, HoldDelayS);
                float turning = dt;
                if (_heldFor < delay)
                {
                    turning = _heldFor + dt - delay;
                    _heldFor = Mathf.Min(_heldFor + dt, delay);
                }
                if (turning > 0f) RollDeg = WrappedRoll + RollSpeedDegPerS * turning;
            }
            else
            {
                _heldFor = 0f;
            }
            RollDeg = WrappedRoll;

            Quaternion shaftFrame, roll, tilt;
            Optics(out shaftFrame, out roll, out tilt);
            ApplyVisual(shaftFrame, roll, tilt);
            PlaceCamera(shaftFrame, roll, tilt);
        }

        protected override void OnReset()
        {
            // InstrumentRack.Equip calls ResetTool, so every equip restores the configured roll.
            if (_defaultSaved) RollDeg = _defaultRoll;
            _heldFor = 0f;
        }

        /// <summary>Primitive parts only; every reference may be gone after SetVisual.</summary>
        void ApplyVisual(Quaternion shaftFrame, Quaternion roll, Quaternion tilt)
        {
            if (_rotor == null && _bevel == null && _head == null) return;
            // The shaft frame relative to the root: a pure turn about the shaft axis, because both share
            // the same forward (the root's up comes from world +Y in ApplyPose, the frame's from HorizonUp).
            Quaternion localFrame = Quaternion.Inverse(transform.rotation) * shaftFrame;
            if (_rotor != null) _rotor.localRotation = localFrame * roll;
            if (_bevel != null) _bevel.localRotation = Quaternion.FromToRotation(Vector3.up, tilt * Vector3.forward);
            if (_head != null) _head.localRotation = KeepHorizon ? localFrame : localFrame * roll;
        }

        void PlaceCamera(Quaternion shaftFrame, Quaternion roll, Quaternion tilt)
        {
            Camera cam = ViewCamera;
            if (cam == null) return;
            if (cam != _seenCamera)
            {
                // Once per assigned camera: Unity's default near plane (0.3 m) and the main camera's
                // (0.02 m) would clip tissue at the 1-3 cm working distance. Never raised.
                _seenCamera = cam;
                if (NearClip > 0f && cam.nearClipPlane > NearClip) cam.nearClipPlane = NearClip;
                if (cam.transform.IsChildOf(transform)) Debug.LogWarning(ChildCameraWarning);
                if (cam.CompareTag("MainCamera")) Debug.LogWarning(MainCameraWarning);
            }
            // World pose only; FOV, culling mask and clear flags stay the caller's.
            cam.transform.SetPositionAndRotation(transform.position, CameraRotation(shaftFrame, roll, tilt));
        }
    }
}
