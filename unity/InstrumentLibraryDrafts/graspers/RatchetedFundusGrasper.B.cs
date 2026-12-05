using System;
using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// 5 mm locking (ratcheted) toothed grasper, about 33 cm working length. In a four-port
    /// laparoscopic cholecystectomy the assistant passes it through a right-side 5 mm port, bites the
    /// gallbladder fundus, locks the ratchet and lifts the fundus cephalad over the liver edge toward
    /// the right shoulder, and leaves it locked for the whole case.
    ///
    /// Task chole_cvs, step retract_gallbladder (and holding through clear_triangle,
    /// expose_cystic_plate and critical_view). This class only grasps and reports state: it never
    /// moves anatomy and never writes step_complete. The main session's retraction script reads
    /// Locked, HeldStructureId and GrabPointLocal, and breaks the grasp only through Slip().
    ///
    /// Tool ID: grasper_L (default, lateral port) or grasper_R, through HandToolId, set before Init.
    /// Both are on the AGENTS.md 2.3 list, so no proposed ID and no contract change. It replaces the
    /// plain grasper for that hand. It does not work for fls_peg_transfer (no PegObject handling).
    ///
    /// Action input (LMB or Space, VR trigger edge), one Press() per press, inherited Toggle:
    ///   press 1 closes and locks the ratchet on whatever is in the probe (possibly nothing);
    ///   press 2 releases. A slip clears the held structure but the ratchet stays locked on nothing,
    ///   as a real pawl does not open itself; the next press releases.
    ///
    /// Events:
    ///   critical_contact:&lt;id&gt; is written by InstrumentBase, once per contact entry, jaws open or
    ///   closed, while a task runs. This class never writes it.
    ///   drop is written only when WriteDropOnSlip is true (default false), once per Slip(), while a
    ///   task runs, tool = ToolId. Never on voluntary release, ResetTool, hiding, or a destroyed
    ///   structure. Default off: whether a retraction slip counts as drop is open with owner C.
    ///   No other events. Pose lines: Jaw 1 open to 0 closed (0 while locked), Contact from the base
    ///   probe, Force null.
    ///
    /// Sim parameters without a published source (not targets): JawLength 20 mm, 25 degrees per jaw,
    /// JawSpeed 6, SlipGraceS 0.25 s, tooth pattern. The ratchet band on the shaft is a visual cue;
    /// the real ratchet is on the handle, outside the camera view.
    ///
    /// Sources:
    ///   https://accessgudid.nlm.nih.gov/devices/B382SD7725540320 (5 mm, 33 cm ratcheted grasper)
    ///   https://pmc.ncbi.nlm.nih.gov/articles/PMC9130935 (fundus over the liver toward the right shoulder)
    ///   https://image-ppubs.uspto.gov/dirsearch-public/print/downloadPdf/5483952 (spring pawl on a rack)
    ///
    /// Training only, not for clinical use.
    /// </summary>
    public class RatchetedFundusGrasper : HandedTwoJawInstrument
    {
        /// <summary>Scaled seconds the held structure may be missing from the probe before it slips.</summary>
        public const float SlipGraceS = 0.25f;

        // Jaw body and teeth, meters (tip frame: origin at the tip, +Z toward the tip).
        const float JawLen = 0.020f;
        const float JawWidth = 0.0030f;
        const float JawThick = 0.0010f;
        const float JawCenterY = 0.0007f;      // inner faces at +/-0.2 mm: 0.4 mm gap when closed
        const int TeethPerJaw = 8;
        const float ToothPitch = 0.002f;
        const float UpperToothZ0 = 0.003f;
        const float LowerToothZ0 = 0.004f;     // half a pitch from the upper teeth: they interdigitate
        const float ToothCenterY = 0.00005f;   // 0.05 mm into its jaw, 0.05 mm short of the other face
        static readonly Vector3 ToothSize = new Vector3(0.0012f, 0.0004f, 0.0006f);

        // Ratchet indicator band on the shaft, 12 mm behind the hinge (hinge at z = -JawLen).
        const float BandZ = -0.032f;
        const float BandDiameter = 0.0052f;    // wider than the 4 mm base shaft
        const float BandLength = 0.003f;
        static readonly Color BandOff = new Color(0.22f, 0.22f, 0.24f);
        static readonly Color BandLocked = new Color(0.15f, 0.85f, 1.0f); // not yellow or red (contact cues)
        static readonly Color PawlColor = new Color(0.35f, 0.35f, 0.37f);

        /// <summary>Raised once per slip, after HeldStructure was cleared, with the structure that slipped.</summary>
        public static event Action<RatchetedFundusGrasper, AnatomyStructure> Slipped;

        /// <summary>Write drop on Slip() while a task runs. Off until owner C settles design question C2.</summary>
        public bool WriteDropOnSlip = false;

        public override string DisplayName { get { return "ratcheted fundus grasper"; } }
        public override string ActionHelp { get { return "LMB or Space: close and lock / release ratchet"; } }

        protected override float JawLength { get { return JawLen; } }
        protected override float JawOpenAngle { get { return 25f; } }
        protected override float JawSpeed { get { return 6f; } }
        // Sealed: Hold mode would open the jaws when the input is let go, which defeats the ratchet.
        protected sealed override JawInput InputMode { get { return JawInput.Toggle; } }
        // ProbeCenter and ProbeRadius keep the base formula: (0, 0, -0.008), 0.004.

        // ---- public state (not in telemetry; read by the main session) ----

        /// <summary>Ratchet locked. True with HeldStructureId null is valid (closed on nothing, or after a slip).</summary>
        public bool Locked { get { return Closed; } }

        /// <summary>Structure bitten at the close press, or null. Cleared on release, slip, reset or hide.</summary>
        public AnatomyStructure HeldStructure { get; private set; }

        /// <summary>ID of the held structure, or null. Retraction logic should test == "gallbladder", not Locked.</summary>
        public string HeldStructureId { get { return HeldStructure != null ? HeldStructure.Id : null; } }

        /// <summary>The tip in HeldStructure.transform local space at the moment of grasp. Meaningful only while held.</summary>
        public Vector3 GrabPointLocal { get; private set; }

        float _absentS;
        Renderer _band;
        bool _bandLit;

        // ---- visuals ----

        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            float sign = upper ? 1f : -1f;
            GameObject body = MakeTipPart(PrimitiveType.Cube, upper ? "JawUpper" : "JawLower", hinge, color);
            body.transform.localScale = new Vector3(JawWidth, JawThick, JawLen);
            body.transform.localPosition = new Vector3(0f, sign * JawCenterY, JawLen * 0.5f);

            float z0 = upper ? UpperToothZ0 : LowerToothZ0;
            string toothName = upper ? "ToothUpper" : "ToothLower";
            for (int i = 0; i < TeethPerJaw; i++)
            {
                // Parented to the hinge, not the scaled body, so the cube scale is the tooth size.
                GameObject tooth = MakeTipPart(PrimitiveType.Cube, toothName + i, hinge, color);
                tooth.transform.localScale = ToothSize;
                tooth.transform.localPosition = new Vector3(0f, sign * ToothCenterY, z0 + ToothPitch * i);
            }
        }

        protected override void BuildExtras(Transform parent, Color color)
        {
            // Untinted MakePart, so the base per-frame tint never overwrites the lock colour.
            GameObject band = MakePart(PrimitiveType.Cylinder, ModelPrefix + "_ratchet_band", parent, BandOff);
            band.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            band.transform.localScale = new Vector3(BandDiameter, BandLength * 0.5f, BandDiameter); // cylinder is 2 units tall
            band.transform.localPosition = new Vector3(0f, 0f, BandZ);
            _band = band.GetComponent<Renderer>();
            _bandLit = false;

            GameObject pawl = MakePart(PrimitiveType.Cube, ModelPrefix + "_ratchet_pawl", parent, PawlColor);
            pawl.transform.localScale = new Vector3(0.0010f, 0.0008f, 0.0020f);
            pawl.transform.localPosition = new Vector3(0f, 0.0028f, BandZ);
        }

        void SetBand(bool lit)
        {
            _bandLit = lit;
            if (_band != null) _band.material.color = lit ? BandLocked : BandOff; // null after SetVisual
        }

        // ---- jaw callbacks ----

        protected override void OnClosedOn(List<AnatomyStructure> between)
        {
            HeldStructure = null;
            _absentS = 0f;
            if (between == null) return;

            // Same order as the base pose contact (critical first, then lowest ordinal ID), so
            // HeldStructureId equals the pose-line contact at close time.
            AnatomyStructure pick = null;
            for (int i = 0; i < between.Count; i++)
            {
                AnatomyStructure s = between[i];
                if (s == null || string.IsNullOrEmpty(s.Id)) continue;
                if (pick == null
                    || (s.Critical && !pick.Critical)
                    || (s.Critical == pick.Critical && string.CompareOrdinal(s.Id, pick.Id) < 0))
                    pick = s;
            }
            if (pick == null) return; // locked on nothing: legal, a real ratchet clicks either way

            HeldStructure = pick;
            GrabPointLocal = pick.transform.InverseTransformPoint(transform.position);
        }

        protected override void OnOpened()
        {
            // Voluntary release: never a drop.
            HeldStructure = null;
            _absentS = 0f;
        }

        protected override void TickVariant()
        {
            if (Locked != _bandLit) SetBand(Locked);

            // Destroyed structure (case reloaded): forget it silently.
            if (!ReferenceEquals(HeldStructure, null) && HeldStructure == null)
            {
                HeldStructure = null;
                _absentS = 0f;
            }
            if (HeldStructure == null) return;

            if (StillTouching(HeldStructure))
            {
                _absentS = 0f;
                return;
            }
            // Scaled time: an overlay pause (timeScale 0) cannot cause a slip.
            _absentS += Time.deltaTime;
            if (_absentS >= SlipGraceS) Slip();
        }

        /// <summary>
        /// Breaks the grasp: clears HeldStructure but leaves the ratchet locked, raises Slipped, and
        /// writes drop only when WriteDropOnSlip is set and a task runs. The single path for slips, so
        /// drop is never written twice. Does nothing when nothing is held.
        /// </summary>
        public void Slip()
        {
            AnatomyStructure s = HeldStructure;
            HeldStructure = null;
            _absentS = 0f;
            if (s == null) return; // nothing held, or destroyed: no event

            Action<RatchetedFundusGrasper, AnatomyStructure> handler = Slipped;
            if (handler != null)
            {
                try { handler(this, s); }
                catch (Exception e) { Debug.LogException(e); } // a listener bug must not skip the drop line
            }

            if (!WriteDropOnSlip) return;
            TelemetryHub hub = TelemetryHub.Instance;
            if (hub != null && hub.TaskRunning && Ids.IsValidEvent(Ids.Drop)) hub.LogEvent(Ids.Drop, ToolId);
        }

        protected override void ResetVariant()
        {
            HeldStructure = null;
            _absentS = 0f;
            SetBand(false);
        }

        // Unity message (InstrumentBase does not define it). Hiding drops the hold silently, so a
        // later re-show never produces a slip or a drop. The ratchet itself stays as it was.
        void OnDisable()
        {
            HeldStructure = null;
            _absentS = 0f;
        }

        bool StillTouching(AnatomyStructure held)
        {
            // Touching is the base's dictionary key collection; iterating it as that type uses the
            // struct enumerator, so holding allocates nothing per frame. The fallback covers a change in the base.
            var keys = Touching as Dictionary<AnatomyStructure, bool>.KeyCollection;
            if (keys != null)
            {
                foreach (AnatomyStructure s in keys) if (ReferenceEquals(s, held)) return true;
                return false;
            }
            foreach (AnatomyStructure s in Touching) if (ReferenceEquals(s, held)) return true;
            return false;
        }
    }
}
