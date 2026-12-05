using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Laparoscopic knot pusher, open (side-slotted) type. Training only, not for clinical use.
    ///
    /// Real instrument: a rigid stainless rod, typically 5 mm across and 29 to 45 cm long, with a blunt
    /// nose and a slot at the distal end. In extracorporeal tying the throw is formed outside the body,
    /// one suture limb (the post) is loaded into the slot, the other hand keeps light tension on the
    /// post, and the pusher slides the throw down the post, through the trocar, onto the tissue. Each
    /// throw is pushed down on its own. The stroke is long, smooth and axial through the fixed port.
    ///
    /// Tasks and steps: FLS Task 4 (suture with extracorporeal knot) needs a knot pusher, open or
    /// closed. No task in the current contracts uses it (fls_peg_transfer, fls_pattern_cut,
    /// chole_cvs have no knotting step); Task 4 needs a task ID, steps and sourced targets from C.
    ///
    /// Tool ID: LibraryIds.KnotPusher ("knot_pusher"), PROPOSED, not on the AGENTS.md 2.3 list. Using
    /// it in telemetry is a contract change that needs the owner's approval. Until then
    /// TelemetryHub.RegisterTool refuses it (no pose lines). The base class can still pass
    /// critical_contact:&lt;id&gt; to hub.LogEvent with this ID, which TelemetryHub writes without a
    /// tool field and logs an error for, so keep this tool out of task scenes until the ID is approved.
    ///
    /// Action input (LMB or Space held; VR trigger held): hold to push. Holding means the knot is
    /// engaged and being advanced; moving with the input released is free repositioning. Jaw is always
    /// 0 (no jaws).
    ///
    /// Events: KnotPusher writes none (no cut, clip_placed, drop or step_complete). InstrumentBase
    /// writes critical_contact:&lt;structure_id&gt; once per contact entry with a critical structure
    /// while a task runs. The tool has no collider, passes through tissue and never moves, cuts or
    /// clips anything.
    ///
    /// PushDistance is live practice feedback only. It is not a Contract 2 field, never reaches C and
    /// must never be shown as a score or pass line (AGENTS.md 2.6). C can recompute axial travel from
    /// pose lines (pos projected on rot's forward axis) if it ever needs it.
    ///
    /// Sources:
    ///   https://www.flsprogram.org/wp-content/uploads/2014/02/Proficiency-Based-Curriculum-updated-May-2019-v24-.pdf
    ///   https://pmc.ncbi.nlm.nih.gov/articles/PMC10844269/
    ///   https://patents.google.com/patent/US5324298
    ///
    /// Training only, not for clinical use.
    /// </summary>
    public class KnotPusher : InstrumentBase
    {
        // ---- working end, meters (origin = tip face, +Z toward the tip) ----
        // Real pushers are 3.5 to 5 mm across. The base shaft is 4 mm x 0.30 m and cannot be changed,
        // which matches 3.5 to 4 mm pushers; the nose is drawn at 4.8 mm so it would still pass a 5 mm port.
        const float WorkingEnd = 0.008f;
        const float NeckDiameter = 0.0044f;
        const float NeckBack = -0.0082f;      // 0.2 mm into the shaft end so the faces do not butt
        const float NeckFront = -0.0058f;
        const float HeadDiameter = 0.0048f;
        const float HeadBack = -0.006f;
        const float HeadFront = -0.0025f;
        const float NotchWidth = 0.0010f;     // design choice: no manufacturer drawing found; 2-0 silk is ~0.3 mm
        const float NotchDepth = 0.0030f;     // prongs run from z = -NotchDepth to the tip face
        // Each prong is a box whose outer corners stay inside the 4.8 mm head circle
        // (outer x 1.8 mm, half height 1.5 mm: corner radius 2.34 mm < 2.4 mm). Full-height 4.2 mm
        // prongs would have a 6.4 mm diagonal, wider than the head and a 5 mm port.
        const float ProngOuterX = 0.0018f;
        const float ProngHalfHeight = 0.0015f;
        const float SeatDiameter = 0.0012f;
        const float SeatZ = -0.0028f;         // pokes ~0.3 mm out of the head face, filling the notch bottom

        static readonly Color Steel = new Color(0.75f, 0.76f, 0.78f);
        static readonly Color SeatDark = new Color(0.12f, 0.12f, 0.13f);
        static readonly Color PushTint = new Color(0.55f, 0.85f, 1.0f);

        // ---- push tracking ----
        // A real stroke at 30 to 90 Hz moves far less than 5 cm per frame. A bigger depth change in one
        // frame is a teleport (ResetTool, Equip, a pivot change) and is rebased, never counted.
        const float MaxDepthStepPerFrame = 0.05f;
        const float PivotMovedSq = 1e-6f;     // 1 mm: the port moved, depth from the old port is meaningless

        public override string ToolId { get { return LibraryIds.KnotPusher; } }
        public override string DisplayName { get { return "knot pusher"; } }
        public override string ActionHelp { get { return "hold LMB or Space: push knot down the shaft"; } }
        protected override float TipLength { get { return WorkingEnd; } }
        // Covers the blunt 4.8 mm nose and reaches about 1.1 mm past the tip face.
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -0.0015f); } }
        protected override float ProbeRadius { get { return 0.0026f; } }
        // Jaw: inherited, always 0 (no jaws).

        /// <summary>The action input is held: the knot is engaged and being advanced.</summary>
        public bool Pushing { get; private set; }

        /// <summary>
        /// Furthest forward travel along the shaft since the current (or last) push started, meters, >= 0.
        /// A ratchet on insertion depth (distance from tip to port pivot): pulling back does not reduce it,
        /// because a pusher cannot pull a knot back up, and hand or tracking jitter cannot inflate it.
        /// Pivoting sideways at constant depth adds nothing. Kept after release until the next push or a
        /// reset. Display only (round to 1 mm); never a score.
        /// </summary>
        public float PushDistance { get; private set; }

        float _startDepth;
        float _lastDepth;
        Vector3 _lastPivot;

        protected override void BuildTip(Transform parent, Color color)
        {
            // Neck: plain steel step from the shaft up to the head. Not tinted.
            GameObject neck = MakePart(PrimitiveType.Cylinder, "Neck", parent, Steel);
            float neckLen = NeckFront - NeckBack;
            neck.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            neck.transform.localScale = new Vector3(NeckDiameter, neckLen * 0.5f, NeckDiameter); // cylinder is 2 units tall
            neck.transform.localPosition = new Vector3(0f, 0f, (NeckBack + NeckFront) * 0.5f);

            // Head: the blunt nose that bears on the knot (overlaps the neck by 0.2 mm).
            GameObject head = MakeTipPart(PrimitiveType.Cylinder, "Head", parent, color);
            float headLen = HeadFront - HeadBack;
            head.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            head.transform.localScale = new Vector3(HeadDiameter, headLen * 0.5f, HeadDiameter);
            head.transform.localPosition = new Vector3(0f, 0f, (HeadBack + HeadFront) * 0.5f);

            // Prongs: the two sides of the open slot. The notch runs the full height in local Y, which
            // stays near world up (LookRotation with Vector3.up), so the slot shows from above.
            // They start 0.5 mm inside the head to avoid coplanar faces.
            float inner = NotchWidth * 0.5f;
            float width = ProngOuterX - inner;
            float centreX = (ProngOuterX + inner) * 0.5f;
            Vector3 prongScale = new Vector3(width, ProngHalfHeight * 2f, NotchDepth); // cube is 1 unit
            GameObject prongL = MakeTipPart(PrimitiveType.Cube, "ProngL", parent, color);
            prongL.transform.localScale = prongScale;
            prongL.transform.localPosition = new Vector3(-centreX, 0f, -NotchDepth * 0.5f);
            GameObject prongR = MakeTipPart(PrimitiveType.Cube, "ProngR", parent, color);
            prongR.transform.localScale = prongScale;
            prongR.transform.localPosition = new Vector3(centreX, 0f, -NotchDepth * 0.5f);

            // Seat at the bottom of the notch where the post rides. Default cylinder axis (local Y),
            // across the notch height; mostly hidden in the head. Not tinted.
            GameObject seat = MakePart(PrimitiveType.Cylinder, "NotchFloor", parent, SeatDark);
            seat.transform.localScale = new Vector3(SeatDiameter, ProngHalfHeight, SeatDiameter);
            seat.transform.localPosition = new Vector3(0f, 0f, SeatZ);
        }

        // Runs in the base LateUpdate after ApplyPose and UpdateContacts. Positional, so it does not
        // depend on frame rate and needs no delta time. No allocations.
        protected override void Tick()
        {
            // ApplyPose aims the shaft through Pivot, so this is exactly travel along the shaft.
            float depth = Vector3.Distance(transform.position, Pivot);
            bool pivotMoved = (Pivot - _lastPivot).sqrMagnitude > PivotMovedSq;

            // Start pushes only here from ActionHeld. Press() fires on the same frame, so starting a
            // push there too would double-trigger.
            if (ActionHeld && !Pushing)
            {
                Pushing = true;
                _startDepth = depth;
                PushDistance = 0f;
            }
            else if (!ActionHeld && Pushing)
            {
                Pushing = false; // PushDistance keeps the last push's result
            }
            else if (Pushing)
            {
                if (pivotMoved || Mathf.Abs(depth - _lastDepth) > MaxDepthStepPerFrame)
                    _startDepth = depth - PushDistance; // teleport or new port: rebase, do not count
                float travel = depth - _startDepth;
                if (travel > PushDistance) PushDistance = travel;
            }

            _lastDepth = depth;
            _lastPivot = Pivot;
        }

        protected override Color Tint(Color normal)
        {
            // The base's yellow (contact) and red (critical) warnings always win over the push colour.
            if (Contact != null) return normal;
            return Pushing ? PushTint : normal;
        }

        protected override void OnReset()
        {
            ClearPush();
        }

        // SetVisible(false) deactivates the GameObject, so Tick stops and Pushing could stick.
        // Safe to declare: InstrumentBase has no OnDisable. (Never declare LateUpdate or OnDestroy here:
        // they would hide the base's private ones.)
        void OnDisable()
        {
            ClearPush();
        }

        void ClearPush()
        {
            Pushing = false;
            PushDistance = 0f;
            _startDepth = 0f;
            _lastDepth = 0f;
        }
    }
}
