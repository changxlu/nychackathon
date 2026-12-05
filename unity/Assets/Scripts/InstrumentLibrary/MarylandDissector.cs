// MarylandDissector: 5 mm laparoscopic Maryland-type dissecting forceps. Long insulated shaft (real
// working length 310 to 450 mm), ring handle WITHOUT a ratchet, double-action jaws (both move), serrated
// jaws about 21 mm long that taper from shaft width at the joint to a fine, blunt, rounded tip curved to
// one side. Usually the surgeon's right-hand working instrument in lap chole.
//
// Tasks and steps: chole_cvs. Opens the peritoneum over the gallbladder neck, clears the hepatocystic
// triangle by blunt spreading (push the closed tips into a tissue plane, then open them), and passes the
// curved tip behind the cystic duct and cystic artery to make a window: the work of clear_triangle,
// expose_cystic_plate and critical_view, and the windows needed before clip_duct and clip_artery. NOT a
// retractor (retract_gallbladder is the other hand's ratcheted grasper). Step completion belongs to the
// task, never to this tool; a task may read SpreadCount / LastSpreadStructureId.
//
// Tool ID: grasper_L or grasper_R through HandToolId (default grasper_L). Both are on the AGENTS.md 2.3
// list, so this is NOT a proposed ID. Set HandToolId (and MirrorCurve, HoldToClose) before Init, and
// unregister or disable the plain grasper using the same hand's ID first: TelemetryHub refuses a second
// tool with the same ID. C cannot tell this tool from the plain grasper in telemetry (contract question
// for the owners, not solved here).
//
// Action input (LMB or Space on desktop, VR trigger press calls Press):
//   - Toggle (default): press 1 closes both jaws (0.2 s travel), press 2 opens them.
//   - Opening while the closed tips (Jaw <= 0.15 at the press, about 2 mm tip gap) touch a structure is
//     one blunt spread: SpreadCount++ and LastSpreadStructureId = Contact.
//   - Optional HoldToClose (set before Init): closed only while the input is held, like the real
//     non-ratcheted handle; releasing on tissue is then the spread.
//
// Events written by this class: none. There is no spread or grasp event on the closed list, so the spread
// counter is in-sim state only, never telemetry and never a learner score (AGENTS.md 2.6).
// critical_contact:<structure_id> is written by InstrumentBase once per contact entry with cystic_duct,
// cystic_artery or common_bile_duct while a task runs. No cut: (monopolar energy is not modelled), no
// clip_placed:, no drop. Pose lines (TelemetryHub, 30 Hz) carry jaw (1 open, 0 closed) and contact.
//
// Unconfirmed values (engineering estimates, no published figure found): the 22 degree lateral curve and
// 3.6 mm tip offset, 18 degrees opening per jaw, jaw width and taper, JawSpeed 5 per second, the 0.15
// spread threshold.
//
// Sources:
//   https://patents.google.com/patent/US6001120   (Maryland dissector: jaws with curved dissecting ends)
//   https://patents.google.com/patent/US9987030   (blunt dissection: closed tips enter, opening separates)
//   https://www.ncbi.nlm.nih.gov/books/NBK448145/ (lap chole: Maryland dissector, hepatocystic triangle)
//
// Training only, not for clinical use.

using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Maryland-type curved dissecting forceps (tool ID grasper_L or grasper_R through HandToolId).
    /// Training only, not for clinical use.
    ///
    /// Spread: an opening that starts with the tips closed (Jaw &lt;= <see cref="SpreadMaxStartJaw"/> at
    /// the press) while the tip probe touches a structure adds 1 to <see cref="SpreadCount"/> and sets
    /// <see cref="LastSpreadStructureId"/> to the structure the pose line reports (critical first, then
    /// lowest ordinal ID). A re-press while the jaws are still closing, an opening in free space, ResetTool
    /// and a hidden tool never count. A forced SetClosed(false) on tissue does count: use ResetTool on swaps.
    ///
    /// Telemetry: this class writes NO events. critical_contact:&lt;id&gt; comes from InstrumentBase (no
    /// debounce there, so 1 mm hand jitter at a tube surface repeats the line). SpreadCount and
    /// LastSpreadStructureId are not in the .jsonl and must never be shown to a learner as a score
    /// (AGENTS.md 2.6). C can rebuild spreads from pose lines (jaw rising from &lt;= 0.15 with a non-null
    /// contact), with small mismatches because the press-time refresh is not one of the 30 Hz samples.
    ///
    /// Tip offset: the origin (and telemetry pos) is on the shaft axis at the jaw-tip depth, but the curved
    /// tip sits 3.6 mm to the side, at tool-local <see cref="TipOffsetLocal"/> (+X, or -X with
    /// <see cref="MirrorCurve"/>). The tool cannot roll (InstrumentBase aims it with LookRotation(dir, up)),
    /// so the curve side is fixed at build time; with a near-vertical shaft the side can flip.
    ///
    /// Probe: r 2.5 mm, fixed in the tool frame on the curved distal segment 80% of the way to the tip, so
    /// it does not reach the cystic duct and artery at once across their ~5 mm gap. It does not follow the
    /// opening jaws: it samples where the closed tips are. A probe fully inside a structure (deep in liver,
    /// near the axis of common_bile_duct) reads null: base behaviour. Jaws are millimetre-scale: keep the
    /// camera near clip at 0.005 m or less.
    /// </summary>
    public class MarylandDissector : HandedTwoJawInstrument
    {
        /// <summary>Highest Jaw at the opening press that still counts as closed tips (about 2 mm gap).</summary>
        public const float SpreadMaxStartJaw = 0.15f;

        /// <summary>Curve toward tool-local -X instead of +X. Set before Init (latched at build).</summary>
        public bool MirrorCurve;

        /// <summary>
        /// Closed only while the action input is held (the real handle has no ratchet). Default false:
        /// Toggle, as the brief asks. Set before Init (latched at build).
        /// </summary>
        public bool HoldToClose;

        /// <summary>Blunt spreads since the last ResetTool. In-sim state only, never telemetry or a score.</summary>
        public int SpreadCount { get; private set; }

        /// <summary>Structure of the last counted spread; null before the first one or after ResetTool.</summary>
        public string LastSpreadStructureId { get; private set; }

        // ---- geometry, meters (hinge frame: hinge on the shaft axis at tool z = -JawLen, jaw toward +Z) ----
        const float JawLen = 0.020f;        // Z extent hinge to tip; the curved arc is about 20.7 mm
        const float OpenAngleDeg = 18f;     // per jaw: about 12.4 mm tip gap fully open
        const float TravelPerSecond = 5f;   // 0.2 s full travel: a deliberate spread, not a snap
        const float ProxLen = 0.011f;       // straight proximal segment
        const float ProxWidth = 0.0030f;    // about shaft width at the joint
        const float ProxThick = 0.0012f;    // per jaw; closed stack 2.4 mm
        const float DistLen = 0.0097f;      // curved distal segment, elbow to tip
        const float DistWidth = 0.0016f;    // taper: 3.0 mm at the joint to 1.6 mm distal
        const float DistThick = 0.0008f;
        const float CurveDeg = 22f;         // lateral curve; keep <= 22 so the tip offset stays under ~4 mm
        const float ElbowOverlap = 0.0008f; // distal box sinks into the proximal one: no wedge gap at the bend
        const float ProbeAlong = 0.8f;      // probe at 80% of the distal segment
        const float ProbeR = 0.0025f;       // not the 4 mm default: it would touch duct and artery together
        const float FlashSeconds = 0.15f;

        static readonly float CurveSin = Mathf.Sin(CurveDeg * Mathf.Deg2Rad);
        static readonly float CurveCos = Mathf.Cos(CurveDeg * Mathf.Deg2Rad);
        // Tool-local tip and probe for side = +1 (x flips with MirrorCurve), derived from the jaw shape so
        // the probe always sits on the drawn jaw.
        static readonly float TipX = DistLen * CurveSin;                                     // ~0.0036
        static readonly float TipZ = ProxLen + DistLen * CurveCos - JawLen;                  // ~0
        static readonly float ProbeX = ProbeAlong * DistLen * CurveSin;                      // ~0.0029
        static readonly float ProbeZ = ProxLen + ProbeAlong * DistLen * CurveCos - JawLen;   // ~-0.0018

        static readonly Color ClevisColor = new Color(0.55f, 0.55f, 0.55f);

        bool _latched;      // MirrorCurve and HoldToClose frozen at build, so visual, probe and input agree
        float _side = 1f;
        bool _hold;
        float _flashUntil;

        float Side { get { return _latched ? _side : (MirrorCurve ? -1f : 1f); } }
        bool Hold { get { return _latched ? _hold : HoldToClose; } }

        public override string DisplayName { get { return "Maryland dissector"; } }
        public override string ActionHelp
        {
            get
            {
                return Hold
                    ? "hold LMB or Space: close jaws (release on tissue = spread)"
                    : "LMB or Space: close/open jaws (open on tissue = spread)";
            }
        }

        protected override float JawLength { get { return JawLen; } }
        protected override float JawOpenAngle { get { return OpenAngleDeg; } }
        protected override float JawSpeed { get { return TravelPerSecond; } }
        protected override JawInput InputMode { get { return Hold ? JawInput.Hold : JawInput.Toggle; } }
        // BothJawsMove stays true (double action), the base default.

        protected override Vector3 ProbeCenter { get { return new Vector3(ProbeX * Side, 0f, ProbeZ); } }
        protected override float ProbeRadius { get { return ProbeR; } }

        /// <summary>Curved tip relative to the tool origin, tool-local meters (about (0.0036 * side, 0, 0)).</summary>
        public Vector3 TipOffsetLocal { get { return new Vector3(TipX * Side, 0f, TipZ); } }

        /// <summary>World position of the curved tip (telemetry pos is the shaft-axis origin, not this point).</summary>
        public Vector3 CurvedTipPosition { get { return transform.TransformPoint(TipOffsetLocal); } }

        // ---- spread ----

        protected override void OnOpened()
        {
            float startJaw = Jaw; // Tick has not moved the jaw yet this frame
            // A hidden tool has no contact (InstrumentBase.SetVisible); RefreshNow would give it one.
            if (!Visible || !gameObject.activeInHierarchy) return;
            RefreshNow(); // Touching is one LateUpdate old; the base refreshes it only on closing
            string id = Contact;
            // Still closing (quick double press) or nothing under the tips: not a spread.
            if (startJaw > SpreadMaxStartJaw || id == null) return;

            SpreadCount++;
            LastSpreadStructureId = id;
            _flashUntil = Time.unscaledTime + FlashSeconds;
        }

        // OnClosedOn is not overridden: closing on tissue is a grasp or the start of a spread, and no
        // grasp event exists.

        protected override void ResetVariant()
        {
            // ResetTool goes through the sealed OnReset, which opens the jaw without OnOpened, so a reset
            // never counts as a spread.
            SpreadCount = 0;
            LastSpreadStructureId = null;
            _flashUntil = 0f;
        }

        // Brief cyan flash on a counted spread, never over the base's red critical-contact tint.
        protected override Color Tint(Color normal)
        {
            if (Time.unscaledTime < _flashUntil && normal != Color.red) return Color.cyan;
            return normal;
        }

        // ---- visuals (primitives sized to the real jaw; owner A supplies a real model via SetVisual) ----

        void Latch()
        {
            if (_latched) return;
            _side = MirrorCurve ? -1f : 1f;
            _hold = HoldToClose;
            _latched = true;
        }

        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            Latch();
            float s = upper ? 1f : -1f; // closed jaws meet on the y = 0 plane
            string prefix = ModelPrefix + (upper ? "_jaw_left" : "_jaw_right");
            Quaternion curve = Quaternion.Euler(0f, CurveDeg * _side, 0f); // turns +Z toward +X (or -X)
            Vector3 dir = curve * Vector3.forward;

            // 1) Straight proximal segment, shaft width at the joint.
            GameObject prox = MakeTipPart(PrimitiveType.Cube, prefix + "_proximal", hinge, color);
            prox.transform.localScale = new Vector3(ProxWidth, ProxThick, ProxLen);
            prox.transform.localPosition = new Vector3(0f, s * ProxThick * 0.5f, ProxLen * 0.5f);

            // 2) Tapered distal segment turned laterally. Runs from ElbowOverlap behind the elbow to the
            //    centre of the tip cap.
            float capR = DistWidth * 0.5f;
            float boxLen = DistLen - capR + ElbowOverlap;
            Vector3 elbow = new Vector3(0f, s * DistThick * 0.5f, ProxLen);
            GameObject dist = MakeTipPart(PrimitiveType.Cube, prefix + "_distal", hinge, color);
            dist.transform.localRotation = curve;
            dist.transform.localScale = new Vector3(DistWidth, DistThick, boxLen);
            dist.transform.localPosition = elbow + dir * (boxLen * 0.5f - ElbowOverlap);

            // 3) Blunt rounded tip: flattened sphere whose front lands DistLen from the elbow,
            //    hinge-local (3.6 mm * side, ., 20.0 mm) = tool-local (0.0036 * side, 0, 0).
            GameObject cap = MakeTipPart(PrimitiveType.Sphere, prefix + "_tip", hinge, color);
            cap.transform.localRotation = curve;
            cap.transform.localScale = new Vector3(DistWidth, DistThick, DistWidth);
            cap.transform.localPosition = elbow + dir * (DistLen - capR);
        }

        protected override void BuildExtras(Transform parent, Color color)
        {
            // Clevis on the hinge pin (cylinder axis Y turned to X), 4 mm across, 4.2 mm long. The jaws
            // open about X (YZ plane) while the curve is in X, so the curve stays perpendicular to the
            // opening plane. The base shaft (4 mm, real 5 mm) is left as built.
            GameObject clevis = MakePart(PrimitiveType.Cylinder, ModelPrefix + "_clevis", parent, ClevisColor);
            clevis.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            clevis.transform.localScale = new Vector3(0.004f, 0.0021f, 0.004f);
            clevis.transform.localPosition = new Vector3(0f, 0f, -JawLen);
        }
    }
}
