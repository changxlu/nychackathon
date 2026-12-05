// RatchetedFundusGrasper: locking (ratcheted) toothed grasper for fundal traction.
//
// Real instrument: a 5 mm locking toothed grasper with a ratchet handle (about 33 cm working length,
// rotating shaft). In a four-port laparoscopic cholecystectomy the assistant bites the gallbladder
// fundus through a right-side 5 mm port, locks the ratchet and lifts the fundus cephalad over the
// liver edge toward the right shoulder, then leaves it locked for the whole case. In the handle a
// spring pawl rides a rack and holds the jaws at whatever closure they reached; a separate release
// lifts the pawl. The hand then only steers the shaft about the trocar.
//
// Tasks and steps: chole_cvs. Provides the hold that the task layer reads for
// step_complete:retract_gallbladder (Locked && HeldStructureId == "gallbladder" plus the retraction
// angle; the task layer writes that step, not this class) and keeps it through clear_triangle,
// expose_cystic_plate, critical_view and the clip and divide steps. Not usable for fls_peg_transfer:
// it never interacts with PegObject and raises no Grasper events.
//
// Tool ID: grasper_L (default, left/lateral port) or grasper_R, through HandToolId. Existing IDs on
// the AGENTS.md 2.3 list, not proposed: no contract change. Set HandToolId before Init. It replaces
// the plain grasper on that hand; never register both under the same ID.
//
// Action input (LMB or Space on desktop, a VR trigger edge): one press closes the jaws and locks the
// ratchet on whatever is in the jaw probe (possibly nothing); the next press releases. ActionHeld is
// ignored (no Hold mode, which would defeat the ratchet). A small band on the shaft lights cyan while
// locked and a pawl tick drops flat onto it; the real ratchet sits on the handle, out of view, so the
// band is a sim cue.
//
// Events written by this class:
// - none by default. A voluntary release is never a drop.
// - drop: only if WriteDropOnSlip is true (default false, until C settles design question C2), once
//   per Slip() while a task runs, tool = ToolId. Never on release, reset, disable or a destroyed
//   structure.
// - critical_contact:<structure_id> is written by InstrumentBase once per contact entry, never here.
//
// Pose lines: jaw animates to 0 while locked (the ratchet holds; tissue thickness is not faked),
// contact follows InstrumentBase (critical first, then lowest ID), force null.
//
// Sim parameters without a published source (not targets): jaw length 20 mm, 25 degrees per jaw,
// JawSpeed 6 (about 0.17 s to close), SlipGraceS 0.25 s, tooth pattern.
//
// Sources:
// - https://accessgudid.nlm.nih.gov/devices/B382SD7725540320 (5 mm, 33 cm ratcheted grasper)
// - https://pmc.ncbi.nlm.nih.gov/articles/PMC9130935 (fundus held over the liver toward the right shoulder)
// - https://image-ppubs.uspto.gov/dirsearch-public/print/downloadPdf/5483952 (spring pawl on a rack, trigger release)
//
// Training only, not for clinical use.

using System;
using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Locking toothed fundus grasper. Toggle input: press 1 closes and locks, press 2 releases.
    /// The structure picked at the close press is held while it stays in the jaw probe; if it is
    /// absent for SlipGraceS of scaled time the grasp slips, and the ratchet stays locked on nothing
    /// until the next press releases it. The class never moves anatomy: the main session's retraction
    /// script reads Locked, HeldStructureId and GrabPointLocal, and breaks the grasp through Slip().
    /// </summary>
    public class RatchetedFundusGrasper : HandedTwoJawInstrument
    {
        // ---- geometry, meters, tip frame (origin at the tip, +Z toward the tip) ----
        const float JawLengthM = 0.020f;
        const float JawOpenDeg = 25f;          // per jaw; about 16.9 mm tip span when open
        const float JawCloseSpeed = 6f;        // full travels per second, about 0.17 s to close
        const float JawWidth = 0.0030f;
        const float JawThickness = 0.0010f;
        const float JawCentreY = 0.0007f;      // inner faces at +/-0.0002: 0.4 mm gap when closed

        // Teeth: 1.2 x 0.4 x 0.6 mm at 2.0 mm pitch. Each is embedded 0.05 mm in its jaw and stops
        // 0.05 mm short of the opposite face; the lower row sits half a pitch ahead of the upper row,
        // and tooth length (0.6 mm) is under the half pitch (1.0 mm), so the rows interdigitate.
        const int TeethPerJaw = 8;
        const float ToothPitch = 0.002f;
        const float UpperToothStartZ = 0.003f;
        const float LowerToothStartZ = 0.004f;
        const float ToothCentreY = 0.00005f;
        static readonly Vector3 ToothSize = new Vector3(0.0012f, 0.0004f, 0.0006f);

        // Ratchet indicator band, 12 mm behind the hinge (hinge at z = -JawLength). Its 5.2 mm
        // diameter exceeds the 4 mm base shaft so it shows.
        const float IndicatorZ = -0.032f;
        const float IndicatorDiameter = 0.0052f;
        const float IndicatorLength = 0.003f;
        static readonly Vector3 PawlSize = new Vector3(0.0010f, 0.0008f, 0.0020f);
        const float PawlCentreY = 0.0028f;
        const float PawlLiftDeg = 20f;         // released: front of the pawl lifted off the band

        // Built-in pipeline: lit by albedo only (runtime _EMISSION can be stripped from builds).
        // Cyan avoids yellow and red, which already mean contact and critical contact.
        static readonly Color IndicatorOffColor = new Color(0.22f, 0.22f, 0.24f);
        static readonly Color IndicatorLockedColor = new Color(0.15f, 0.85f, 1.0f);
        static readonly Color PawlColor = new Color(0.35f, 0.36f, 0.38f);

        /// <summary>
        /// Raised once per slip, after HeldStructure was cleared, with the structure that was lost.
        /// GrabPointLocal still holds the bite point during the call and is cleared right after.
        /// </summary>
        public static event Action<RatchetedFundusGrasper, AnatomyStructure> Slipped;

        /// <summary>
        /// Scaled seconds the held structure may be missing from the jaw probe before the grasp slips.
        /// Tunable sim parameter, no published source; never shown as a target.
        /// </summary>
        public float SlipGraceS = 0.25f;

        /// <summary>
        /// Write drop on Slip() while a task runs. Off until C settles design question C2 (the 23:40
        /// decision limits drop to objects that leave reach and cannot be retrieved).
        /// </summary>
        public bool WriteDropOnSlip = false;

        /// <summary>The ratchet is engaged. True with HeldStructureId == null is valid (closed on air, or after a slip).</summary>
        public bool Locked { get { return Closed; } }

        /// <summary>Structure bitten at the close press, while the bite holds; null otherwise.</summary>
        public AnatomyStructure HeldStructure { get; private set; }

        /// <summary>Id of HeldStructure, or null. Consumers test this (== "gallbladder"), not Locked alone.</summary>
        public string HeldStructureId { get { return HeldStructure != null ? HeldStructure.Id : null; } }

        /// <summary>The tip in HeldStructure.transform local space at the moment of grasp; zero when nothing is held.</summary>
        public Vector3 GrabPointLocal { get; private set; }

        public override string DisplayName { get { return "ratcheted fundus grasper"; } }
        public override string ActionHelp { get { return "LMB or Space: close and lock / release ratchet"; } }

        protected override float JawLength { get { return JawLengthM; } }
        protected override float JawOpenAngle { get { return JawOpenDeg; } }
        protected override float JawSpeed { get { return JawCloseSpeed; } }
        // A ratchet is a latch: Toggle only, and no subclass may turn it into Hold.
        protected sealed override JawInput InputMode { get { return JawInput.Toggle; } }
        // ProbeCenter and ProbeRadius keep the base formula: (0, 0, -0.008), 0.004. The probe spans
        // z -0.012 to -0.004, so the jaws must sink about 2.4 mm into tissue before a close bites.

        float _absentS;          // scaled seconds the held structure has been out of the probe
        Renderer _indicator;     // untinted, so the base tint loop never overwrites it
        Transform _pawlPivot;
        bool _shownLocked;

        // ---------------------------------------------------------------- visuals

        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            float side = upper ? 1f : -1f;
            // Node names follow the TOOL_SPEC prefix; the hinge itself is <prefix>_jaw_left/right.
            string prefix = ModelPrefix + (upper ? "_jaw_left" : "_jaw_right");

            GameObject body = MakeTipPart(PrimitiveType.Cube, prefix + "_body", hinge, color);
            body.transform.localScale = new Vector3(JawWidth, JawThickness, JawLengthM);
            body.transform.localPosition = new Vector3(0f, side * JawCentreY, JawLengthM * 0.5f);

            // Teeth hang from the hinge (not the scaled body) so they keep their size; tinted with the jaws.
            float startZ = upper ? UpperToothStartZ : LowerToothStartZ;
            for (int i = 0; i < TeethPerJaw; i++)
            {
                GameObject tooth = MakeTipPart(PrimitiveType.Cube, prefix + "_tooth" + i, hinge, color);
                tooth.transform.localScale = ToothSize;
                tooth.transform.localPosition = new Vector3(0f, side * ToothCentreY, startZ + ToothPitch * i);
            }
        }

        protected override void BuildExtras(Transform parent, Color color)
        {
            // Band: a Cylinder is 1 m wide and 2 m tall along local Y, so scale.y is half the length.
            GameObject band = MakePart(PrimitiveType.Cylinder, ModelPrefix + "_ratchet_band", parent, IndicatorOffColor);
            band.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            band.transform.localScale = new Vector3(IndicatorDiameter, IndicatorLength * 0.5f, IndicatorDiameter);
            band.transform.localPosition = new Vector3(0f, 0f, IndicatorZ);
            _indicator = band.GetComponent<Renderer>();

            // Pawl tick, hinged at its rear end on the band surface: flush on the band when engaged,
            // front lifted when released, like the pawl on the handle rack. Engaged, its centre sits
            // at (0, 0.0028, -0.032).
            var pivot = new GameObject(ModelPrefix + "_ratchet_pawl_pivot");
            pivot.transform.SetParent(parent, false);
            float bandTop = IndicatorDiameter * 0.5f;
            pivot.transform.localPosition = new Vector3(0f, bandTop, IndicatorZ - PawlSize.z * 0.5f);
            GameObject pawl = MakePart(PrimitiveType.Cube, ModelPrefix + "_ratchet_pawl", pivot.transform, PawlColor);
            pawl.transform.localScale = PawlSize;
            pawl.transform.localPosition = new Vector3(0f, PawlCentreY - bandTop, PawlSize.z * 0.5f);
            _pawlPivot = pivot.transform;

            ShowLock(false);
        }

        /// <summary>Writes the indicator state. Called only when Locked changes (and on build and reset).</summary>
        void ShowLock(bool locked)
        {
            _shownLocked = locked;
            // Unity fake-null: SetVisual(model) destroys the primitive visual, band and pawl included.
            if (_indicator != null) _indicator.material.color = locked ? IndicatorLockedColor : IndicatorOffColor;
            if (_pawlPivot != null)
                _pawlPivot.localRotation = locked ? Quaternion.identity : Quaternion.Euler(-PawlLiftDeg, 0f, 0f);
        }

        // ---------------------------------------------------------------- ratchet and bite

        /// <summary>
        /// Press 1 (open to closed). The ratchet clicks whether or not tissue is in the jaws. The bite
        /// takes one structure, chosen like the pose-line contact (critical first, then the lowest Id
        /// by ordinal), so HeldStructureId equals contact at close time; at the fundus, gallbladder
        /// beats liver by ID order.
        /// </summary>
        protected override void OnClosedOn(List<AnatomyStructure> between)
        {
            AnatomyStructure pick = null;
            if (between != null)
            {
                for (int i = 0; i < between.Count; i++)
                {
                    AnatomyStructure s = between[i];
                    if (s == null || string.IsNullOrEmpty(s.Id)) continue;
                    if (pick == null
                        || (s.Critical && !pick.Critical)
                        || (s.Critical == pick.Critical && string.CompareOrdinal(s.Id, pick.Id) < 0))
                        pick = s;
                }
            }

            HeldStructure = pick; // null: locked on nothing, legal, a real ratchet clicks either way
            // SetClosed ran RefreshNow, so the transform is the tip where input put it this frame.
            GrabPointLocal = pick != null ? pick.transform.InverseTransformPoint(transform.position) : Vector3.zero;
            _absentS = 0f;
        }

        /// <summary>Press 2: the release lifts the pawl. Silent: a voluntary release is never a drop.</summary>
        protected override void OnOpened()
        {
            ClearHold();
        }

        protected override void TickVariant()
        {
            bool locked = Locked;
            if (locked != _shownLocked) ShowLock(locked);

            AnatomyStructure held = HeldStructure;
            if (ReferenceEquals(held, null)) return;
            if (held == null) { ClearHold(); return; } // structure destroyed: silent, never a drop

            // The hold is checked against everything in the probe, not Contact: a critical tube that
            // enters the probe changes contact but does not break the bite.
            if (StillTouching(held)) { _absentS = 0f; return; }

            // Scaled time: an overlay pause (Time.timeScale = 0) freezes the retraction script, and a
            // tip moved during the pause must not count as a slip.
            _absentS += Time.deltaTime;
            if (_absentS > 0f && _absentS >= SlipGraceS) Slip();
        }

        /// <summary>
        /// The bite tears out or slips. The jaws stay closed and the ratchet stays locked on nothing,
        /// because a real ratchet does not open itself; the next press releases. Public so the
        /// retraction script breaks the grasp through this one path and drop is never written twice.
        /// No effect when nothing is held.
        /// </summary>
        public void Slip()
        {
            AnatomyStructure lost = HeldStructure;
            if (lost == null) { ClearHold(); return; } // nothing held, or destroyed: silent
            HeldStructure = null;
            _absentS = 0f;

            Action<RatchetedFundusGrasper, AnatomyStructure> handler = Slipped;
            if (handler != null)
            {
                // A failing listener must not stop the drop line from being written.
                try { handler(this, lost); }
                catch (Exception e) { Debug.LogException(e, this); }
            }
            // A listener may already have released and re-bitten; keep a new grab point.
            if (HeldStructure == null) GrabPointLocal = Vector3.zero;

            if (!WriteDropOnSlip) return;
            TelemetryHub hub = TelemetryHub.Instance;
            if (hub != null && hub.TaskRunning && Ids.IsValidEvent(Ids.Drop)) hub.LogEvent(Ids.Drop, ToolId);
        }

        protected override void ResetVariant()
        {
            // Closed is already false here (TwoJawInstrument.OnReset). No events.
            ClearHold();
            ShowLock(false);
        }

        // Unity message; InstrumentBase defines none. SetVisible(false) and a later re-show elsewhere
        // must never produce a slip or a drop, so the hold is cleared silently. Locked is unchanged.
        void OnDisable()
        {
            ClearHold();
        }

        void ClearHold()
        {
            HeldStructure = null;
            GrabPointLocal = Vector3.zero;
            _absentS = 0f;
        }

        bool StillTouching(AnatomyStructure held)
        {
            // Touching is the base's dictionary key collection; iterating it as that type uses the
            // struct enumerator, so holding allocates nothing per frame. The fallback covers a change
            // in the base.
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
