using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Laparoscopic knot pusher (open, notched tip). Emulates the rigid steel rod (about 5 mm x 33 cm)
    /// with a blunt nose and a slotted guide used in extracorporeal knot tying: each throw is tied
    /// outside the body, one suture limb (the post) rides in the notch, and the pusher slides the throw
    /// down the post, through the trocar, onto the tissue.
    ///
    /// Tasks and steps: FLS Task 4, suture with extracorporeal knot (no task ID in the contracts yet; C
    /// would need to define one with sourced targets). Not used by fls_peg_transfer, fls_pattern_cut or
    /// chole_cvs. Keep it out of chole_cvs until C defines what seating a knot on a structure means.
    ///
    /// Tool ID: "knot_pusher" (LibraryIds.KnotPusher). PROPOSED, needs owner approval (a contract change
    /// to AGENTS.md 2.3, the validator and C's scorer). Until then TelemetryHub.RegisterTool refuses it,
    /// so it writes no pose lines.
    ///
    /// Action input (hold LMB or Space, or the VR trigger): push. There is no suture model yet. While the
    /// input is held the knot counts as engaged; PushDistance is how far the tip has advanced along the
    /// shaft since the push began, as a ratchet of the deepest insertion (pulling back never lowers it,
    /// and hand or tracking jitter cannot add to it). Moving with the input released is repositioning.
    /// PushDistance is live practice feedback only: it is not a Contract 2 field and never a score.
    ///
    /// Events: none written here. No cut, clip_placed, drop or step_complete. critical_contact:&lt;id&gt; is
    /// written by InstrumentBase alone, once per contact entry with a critical structure while a task runs.
    /// Jaw is always 0 (no jaws). The tool has no collider and moves nothing.
    ///
    /// Sources:
    ///   https://www.flsprogram.org/wp-content/uploads/2014/02/Proficiency-Based-Curriculum-updated-May-2019-v24-.pdf
    ///   https://pmc.ncbi.nlm.nih.gov/articles/PMC10844269/
    ///   https://accessgudid.nlm.nih.gov/devices/00842102112423
    ///
    /// Training only, not for clinical use.
    /// </summary>
    public class KnotPusher : InstrumentBase
    {
        // Working end, meters. Notch width and depth are design choices (no drawing was found); the
        // 1.0 mm notch is drawn wider than 2-0 silk so it stays visible at desktop and VR distance.
        const float WorkingEnd = 0.008f;
        // A depth change larger than this in one frame is a reset, equip or pivot move, not a push.
        const float JumpGuard = 0.05f;

        static readonly Color Steel = new Color(0.75f, 0.76f, 0.78f);
        static readonly Color Dark = new Color(0.12f, 0.12f, 0.13f);
        static readonly Color PushTint = new Color(0.55f, 0.85f, 1.0f);

        public override string ToolId { get { return LibraryIds.KnotPusher; } }
        public override string DisplayName { get { return "knot pusher"; } }
        public override string ActionHelp { get { return "hold LMB or Space: push knot down the shaft"; } }
        protected override float TipLength { get { return WorkingEnd; } }
        // Covers the blunt nose and reaches about 1.1 mm past the tip face.
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -0.0015f); } }
        protected override float ProbeRadius { get { return 0.0026f; } }

        /// <summary>The action input is held: the knot is being advanced.</summary>
        public bool Pushing { get; private set; }

        /// <summary>
        /// Tip travel along the shaft toward the tip during the current (or last) push, meters, >= 0.
        /// Kept after release until the next push or a reset. Display and coaching only, never a score.
        /// </summary>
        public float PushDistance { get; private set; }

        float _startDepth;
        float _lastDepth;

        protected override void BuildTip(Transform parent, Color color)
        {
            // Unity cylinder: 2 units tall, 1 wide, along local Y; Euler(90,0,0) lays it along Z.
            // Parts overlap by 0.2 to 0.5 mm so no faces are coplanar.

            // Neck: z -0.008 to -0.0058, 4.4 mm.
            GameObject neck = MakePart(PrimitiveType.Cylinder, "Neck", parent, Steel);
            neck.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            neck.transform.localScale = new Vector3(0.0044f, 0.0011f, 0.0044f);
            neck.transform.localPosition = new Vector3(0f, 0f, -0.0069f);

            // Head: z -0.006 to -0.0025, 4.8 mm, fits a 5 mm port.
            GameObject head = MakeTipPart(PrimitiveType.Cylinder, "Head", parent, color);
            head.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            head.transform.localScale = new Vector3(0.0048f, 0.00175f, 0.0048f);
            head.transform.localPosition = new Vector3(0f, 0f, -0.00425f);

            // Two prongs, z -0.003 to 0, with a 1.0 mm notch between them in X. The notch runs the full
            // height in Y, so it shows from above (local +Y stays near world up).
            GameObject prongL = MakeTipPart(PrimitiveType.Cube, "ProngL", parent, color);
            prongL.transform.localScale = new Vector3(0.0019f, 0.0042f, 0.0030f);
            prongL.transform.localPosition = new Vector3(-0.00145f, 0f, -0.0015f);

            GameObject prongR = MakeTipPart(PrimitiveType.Cube, "ProngR", parent, color);
            prongR.transform.localScale = new Vector3(0.0019f, 0.0042f, 0.0030f);
            prongR.transform.localPosition = new Vector3(0.00145f, 0f, -0.0015f);

            // Notch floor, where the post rides. Dark, not tinted, hidden in the head except at the notch.
            GameObject floor = MakePart(PrimitiveType.Cylinder, "NotchFloor", parent, Dark);
            floor.transform.localScale = new Vector3(0.0012f, 0.0020f, 0.0012f);
            floor.transform.localPosition = new Vector3(0f, 0f, -0.0030f);
        }

        // Runs in the base LateUpdate after the pose and contacts are current. The shaft always passes
        // through Pivot, so the distance to Pivot is exact insertion depth: sideways pivoting at the
        // same depth adds nothing. No allocations here.
        protected override void Tick()
        {
            float depth = Vector3.Distance(transform.position, Pivot);

            if (ActionHeld && !Pushing)
            {
                // Rising edge starts a new push. Started here only, never in Press(), which fires the
                // same frame and would double-trigger.
                Pushing = true;
                PushDistance = 0f;
                _startDepth = depth;
                _lastDepth = depth;
            }
            else if (!ActionHeld && Pushing)
            {
                Pushing = false; // PushDistance keeps the last push's result
            }

            if (!Pushing) return;

            if (Mathf.Abs(depth - _lastDepth) > JumpGuard)
                _startDepth = depth - PushDistance; // teleport or pivot change: rebase, do not count it

            float gained = depth - _startDepth;
            if (gained > PushDistance) PushDistance = gained;
            _lastDepth = depth;
        }

        protected override Color Tint(Color normal)
        {
            // The base's yellow (contact) and red (critical) warnings always win over the push colour.
            if (Contact != null) return normal;
            return Pushing ? PushTint : normal;
        }

        protected override void OnReset()
        {
            Clear();
        }

        // SetVisible(false) deactivates the object and Tick stops; clear here so Pushing cannot stick.
        // The base has no OnDisable. Do not declare LateUpdate or OnDestroy here: they would hide the
        // base's private ones.
        void OnDisable()
        {
            Clear();
        }

        void Clear()
        {
            Pushing = false;
            PushDistance = 0f;
            _startDepth = 0f;
            _lastDepth = 0f;
        }
    }
}
