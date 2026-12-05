// MarylandDissector: 5 mm laparoscopic Maryland dissecting forceps. Long insulated shaft (real working
// length 310 to 450 mm), ring handle WITHOUT a ratchet, double-action jaws (both move), serrated jaws
// about 21 mm long that taper from shaft width at the joint to a fine, blunt, rounded tip curved to one
// side. Usually the surgeon's right-hand working instrument in lap chole.
//
// Tasks and steps: chole_cvs. Used to open the peritoneum over the gallbladder neck and to clear the
// hepatocystic triangle by blunt spreading (push the closed tips into a tissue plane, then open them),
// and to pass the curved tip behind the cystic duct and cystic artery to make a window. That is the
// work of clear_triangle, expose_cystic_plate and critical_view, and the windows needed before
// clip_duct and clip_artery. It is NOT used for retract_gallbladder (the other hand's ratcheted
// grasper does that). Step completion belongs to the task, never to this tool.
//
// Tool ID: grasper_L or grasper_R through HandToolId (default grasper_L). Both are on the AGENTS.md 2.3
// list, so this is NOT a proposed ID. Set HandToolId before Init, and unregister the plain grasper
// that uses the same hand's ID first: TelemetryHub refuses a second tool with the same ID.
//
// Action input (LMB or Space on desktop, the VR trigger through Press):
//   - press 1 closes both jaws (0.2 s travel); press 2 opens them (Toggle, the library default).
//   - opening the jaws while the closed tips (Jaw <= 0.15 at the press, about 2 mm tip gap) touch a
//     structure is one blunt spread: SpreadCount++ and LastSpreadStructureId = Contact.
//   - optional HoldToClose (set before Init): closed only while the input is held, like the real
//     non-ratcheted handle; releasing on tissue is then the spread.
//
// Events written by this class: none. There is no spread or grasp event on the closed list, so the
// spread counter is in-sim state only, never telemetry and never a learner score (AGENTS.md 2.6).
// critical_contact:<structure_id> is written by InstrumentBase once per contact entry with
// cystic_duct, cystic_artery or common_bile_duct while a task runs. No cut: (monopolar energy is not
// modelled), no clip_placed:, no drop. Pose lines (from TelemetryHub, 30 Hz) carry jaw and contact.
//
// Unconfirmed values (engineering estimates, no published figure found): the 22 degree lateral
// curve and 3.6 mm tip offset, 18 degree opening per jaw, jaw width and taper, JawSpeed 5 per second,
// the 0.15 spread threshold. Real jaw length (about 21 mm), shaft and no-ratchet handle come from
// manufacturer product listings recorded in the surgeon-engineer spec.
//
// Sources:
//   https://patents.google.com/patent/US6001120   (Maryland dissector: jaws with curved dissecting ends)
//   https://patents.google.com/patent/US9987030   (blunt dissection: closed tips enter, opening separates)
//   https://www.ncbi.nlm.nih.gov/books/NBK448145/ (lap chole: Maryland dissector, hepatocystic triangle)
//
// Training only, not for clinical use.

using System;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Maryland dissecting forceps (tool ID grasper_L or grasper_R through HandToolId). Training only,
    /// not for clinical use.
    ///
    /// Mechanics: double-action curved jaws, Jaw 1 = open, 0 = closed. Toggle by default (first press
    /// closes, since the tool starts open). A blunt spread is an opening that starts with the tips
    /// closed (Jaw &lt;= <see cref="SpreadMaxStartJaw"/> at the press) while the tip probe touches a
    /// structure. It increments <see cref="SpreadCount"/> and sets <see cref="LastSpreadStructureId"/>
    /// to the same structure the pose line reports (critical first, then lowest ordinal ID). A quick
    /// re-press while the jaws are still closing, an opening in free space, ResetTool and a hidden tool
    /// never count.
    ///
    /// Telemetry: the class writes NO events. critical_contact:&lt;id&gt; comes from InstrumentBase.
    /// SpreadCount, LastSpreadStructureId and <see cref="SpreadMade"/> are in-sim state only, not in the
    /// .jsonl, and must never be shown to a learner as a score (AGENTS.md 2.6). C can rebuild spreads
    /// from pose lines (jaw rising from &lt;= 0.15 with a non-null contact), with small mismatches
    /// because the press-time contact refresh is not one of the 30 Hz samples.
    ///
    /// Pose offset: the origin (and the telemetry pos) is on the shaft axis at the jaw-tip depth, but
    /// the curved tip sits 3.6 mm to the side, at tool-local <see cref="TipOffsetLocal"/>
    /// (+X, or -X with <see cref="MirrorCurve"/>). The tool cannot roll (InstrumentBase aims it with
    /// LookRotation(dir, up)), so the curve's side is fixed at build time by MirrorCurve.
    ///
    /// Contact probe: r 2.5 mm, fixed in the tool frame on the curved distal segment, 80% of the way to
    /// the tip, so it does not reach the cystic duct and artery at once across their ~5 mm gap. It does
    /// not follow the opening jaws: it samples where the closed tips are. A probe deep inside a
    /// structure reads null (MeshColliders report surface crossings only); base behaviour.
    /// </summary>
    public class MarylandDissector : HandedTwoJawInstrument
    {
        /// <summary>Highest Jaw at the opening press that still counts as closed tips (about 2 mm gap).</summary>
        public const float SpreadMaxStartJaw = 0.15f;

        /// <summary>Raised after a blunt spread was counted, with the structure ID. In-sim only, not telemetry.</summary>
        public static event Action<MarylandDissector, string> SpreadMade;

        /// <summary>Curve toward tool-local -X instead of +X. Set before Init (read at build time).</summary>
        public bool MirrorCurve;

        /// <summary>
        /// Closed only while the action input is held (the real handle has no ratchet). Default false:
        /// Toggle, as the brief asks. Set before Init.
        /// </summary>
        public bool HoldToClose;

        /// <summary>Blunt spreads since the last ResetTool. In-sim only, never a score.</summary>
        public int SpreadCount { get; private set; }

        /// <summary>Structure of the last counted spread, null before the first one or after ResetTool.</summary>
        public string LastSpreadStructureId { get; private set; }

        // ---- geometry, meters (hinge frame: hinge at tool z = -JawLen, jaw toward +Z) ----
        const float JawLen = 0.020f;        // Z extent hinge to tip; the curved arc is about 20.7 mm
        const float OpenAngleDeg = 18f;     // per jaw: about 12.4 mm tip gap fully open
        const float TravelPerSecond = 5f;   // 0.2 s full travel: a deliberate spread, not a snap
        const float ProxLength = 0.011f;    // straight proximal segment
        const float ProxWidth = 0.0030f;    // about shaft width at the joint
        const float ProxThick = 0.0012f;    // per jaw; closed stack 2.4 mm
        const float DistLength = 0.0097f;   // curved distal segment, hinge-elbow to tip
        const float DistWidth = 0.0016f;    // tapered, fine tip
        const float DistThick = 0.0008f;
        const float CurveDeg = 22f;         // lateral curve; keep <= 22 so the tip offset stays under ~4 mm
        const float ElbowOverlap = 0.0008f; // distal box sinks into the proximal one: no wedge gap at the elbow
        const float CapLength = 0.0012f;    // rounded blunt tip, ends exactly at DistLength
        const float ProbeAlong = 0.8f;      // probe at 80% of the distal segment
        const float ProbeR = 0.0025f;
        const float FlashSeconds = 0.15f;

        static readonly float CurveSin = Mathf.Sin(CurveDeg * Mathf.Deg2Rad);
        static readonly float CurveCos = Mathf.Cos(CurveDeg * Mathf.Deg2Rad);
        // Tool-local tip and probe positions for side = +1 (x flips with MirrorCurve).
        static readonly float TipX = DistLength * CurveSin;                                // ~0.0036
        static readonly float TipZ = ProxLength + DistLength * CurveCos - JawLen;          // ~0
        static readonly float ProbeX = ProbeAlong * DistLength * CurveSin;                 // ~0.0029
        static readonly float ProbeZ = ProxLength + ProbeAlong * DistLength * CurveCos - JawLen; // ~-0.0018

        static readonly Color ClevisColor = new Color(0.55f, 0.55f, 0.55f);
        static readonly Color SpreadFlash = Color.cyan;

        float _side;        // 0 until built, then +1 or -1 (frozen so visual and probe always agree)
        float _flashUntil;

        public override string DisplayName { get { return "Maryland dissector"; } }
        public override string ActionHelp
        {
            get
            {
                return HoldToClose
                    ? "hold LMB or Space: close jaws; release on tissue = spread"
                    : "LMB or Space: close/open jaws (open on tissue = spread)";
            }
        }

        protected override float JawLength { get { return JawLen; } }
        protected override float JawOpenAngle { get { return OpenAngleDeg; } }
        protected override float JawSpeed { get { return TravelPerSecond; } }
        protected override JawInput InputMode { get { return HoldToClose ? JawInput.Hold : JawInput.Toggle; } }
        // BothJawsMove stays true (double action), the base default.

        protected override Vector3 ProbeCenter { get { return new Vector3(ProbeX * Side, 0f, ProbeZ); } }
        protected override float ProbeRadius { get { return ProbeR; } }

        /// <summary>+1 when the curve points to tool-local +X, -1 when mirrored.</summary>
        public float Side { get { return _side != 0f ? _side : (MirrorCurve ? -1f : 1f); } }

        /// <summary>Curved tip relative to the tool origin, tool-local meters (about (0.0036 * Side, 0, 0)).</summary>
        public Vector3 TipOffsetLocal { get { return new Vector3(TipX * Side, 0f, TipZ); } }

        /// <summary>World position of the curved tip (the telemetry pos is the origin, not this point).</summary>
        public Vector3 CurvedTipPosition { get { return transform.TransformPoint(TipOffsetLocal); } }

        /// <summary>Gap between the two tips now, meters (0 closed, about 0.0124 fully open).</summary>
        public float TipGap { get { return 2f * JawLen * Mathf.Sin(Jaw * OpenAngleDeg * Mathf.Deg2Rad); } }

        // ---- spread ----

        protected override void OnOpened()
        {
            // Tick has not moved the jaw yet this frame: this is the opening at the moment of the press.
            float startJaw = Jaw;
            // A hidden tool has no contact (InstrumentBase.SetVisible); do not let a press find one.
            if (!gameObject.activeInHierarchy) return;
            // Contacts are one LateUpdate old and the base refreshes them only on closing.
            RefreshNow();
            string id = Contact;
            // Still closing (quick double press) or nothing under the tips: not a spread.
            if (startJaw > SpreadMaxStartJaw || id == null) return;

            SpreadCount++;
            LastSpreadStructureId = id;
            _flashUntil = Time.unscaledTime + FlashSeconds;
            Action<MarylandDissector, string> handler = SpreadMade;
            if (handler != null) handler(this, id);
        }

        // Closing on tissue is a grasp or the start of a spread: nothing to do (no grasp event exists).

        protected override void ResetVariant()
        {
            // ResetTool goes through the sealed OnReset, which opens the jaw without OnOpened, so a reset
            // never counts as a spread.
            SpreadCount = 0;
            LastSpreadStructureId = null;
            _flashUntil = 0f;
        }

        protected override Color Tint(Color normal)
        {
            // Brief cyan flash on a counted spread, never over the base's red critical-contact tint.
            if (Time.unscaledTime < _flashUntil && normal != Color.red) return SpreadFlash;
            return normal;
        }

        // ---- visuals (primitives sized to the real jaw; owner A supplies a real model via SetVisual) ----

        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            if (_side == 0f) _side = MirrorCurve ? -1f : 1f;
            float s = upper ? 1f : -1f; // closed jaws meet on the y = 0 plane
            float theta = CurveDeg * _side;
            Vector3 dir = new Vector3(CurveSin * _side, 0f, CurveCos);
            Quaternion curve = Quaternion.Euler(0f, theta, 0f); // turns +Z toward +X (or -X when mirrored)

            // 1) Straight proximal segment, shaft width at the joint.
            GameObject prox = MakeTipPart(PrimitiveType.Cube, upper ? "JawProxUpper" : "JawProxLower", hinge, color);
            prox.transform.localScale = new Vector3(ProxWidth, ProxThick, ProxLength);
            prox.transform.localPosition = new Vector3(0f, s * ProxThick * 0.5f, ProxLength * 0.5f);

            // 2) Tapered distal segment, angled laterally. Runs from ElbowOverlap behind the elbow to the
            //    start of the rounded tip cap.
            Vector3 elbow = new Vector3(0f, s * DistThick * 0.5f, ProxLength);
            float capHalf = CapLength * 0.5f;
            float boxStart = -ElbowOverlap;
            float boxEnd = DistLength - capHalf;
            GameObject dist = MakeTipPart(PrimitiveType.Cube, upper ? "JawDistUpper" : "JawDistLower", hinge, color);
            dist.transform.localRotation = curve;
            dist.transform.localScale = new Vector3(DistWidth, DistThick, boxEnd - boxStart);
            dist.transform.localPosition = elbow + dir * ((boxStart + boxEnd) * 0.5f);

            // 3) Blunt rounded tip: an ellipsoid with the distal cross-section, ending exactly at the tip
            //    (hinge-local (3.6 mm * side, 0, 20.0 mm) = tool-local (0.0036 * side, 0, 0)).
            GameObject tip = MakeTipPart(PrimitiveType.Sphere, upper ? "JawTipUpper" : "JawTipLower", hinge, color);
            tip.transform.localRotation = curve;
            tip.transform.localScale = new Vector3(DistWidth, DistThick, CapLength);
            tip.transform.localPosition = elbow + dir * (DistLength - capHalf);
        }

        protected override void BuildExtras(Transform parent, Color color)
        {
            // Clevis joint across X at the hinge (cylinder axis Y turned to X), 4 mm across, 4.2 mm long.
            // The jaws open about X (YZ plane) while the curve is in X, so the curve stays perpendicular
            // to the opening plane. The base shaft (4 mm, real 5 mm) is left as built.
            GameObject clevis = MakePart(PrimitiveType.Cylinder, "Clevis", parent, ClevisColor);
            clevis.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            clevis.transform.localScale = new Vector3(0.004f, 0.0021f, 0.004f);
            clevis.transform.localPosition = new Vector3(0f, 0f, -JawLen);
        }
    }
}
