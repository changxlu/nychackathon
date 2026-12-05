using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// 5 mm curved Maryland-type dissecting forceps: long insulated shaft, double-action serrated jaws
    /// (about 21 mm) that taper to a fine, blunt tip curved to one side, ring handle with no ratchet.
    /// Used in laparoscopic cholecystectomy (task chole_cvs) to open the peritoneum over the
    /// gallbladder neck, bluntly spread the fibrofatty tissue of the hepatocystic triangle and pass the
    /// curved tip behind the cystic duct and artery (steps clear_triangle, expose_cystic_plate,
    /// critical_view). It is not a retractor. Step rules are C's; a task may read SpreadCount.
    ///
    /// Tool ID: grasper_L or grasper_R through HandToolId (set before Init; Init names the GameObject).
    /// Both are on the AGENTS.md 2.3 list, so no new ID is proposed. It replaces the plain grasper for
    /// that hand: unregister or disable the plain grasper first, TelemetryHub refuses a second tool
    /// with the same ID. C cannot tell this tool from the plain grasper in telemetry (contract question
    /// for the owners, not solved here).
    ///
    /// Action input (LMB or Space, VR trigger press calls Press): toggles the jaws. Press 1 closes,
    /// press 2 opens. A blunt spread = the jaws open from nearly closed (Jaw &lt;= 0.15, tips within about
    /// 2 mm) while the probe touches a structure. Each spread adds 1 to SpreadCount and sets
    /// LastSpreadStructureId to the same structure the pose line reports (critical first, then lowest
    /// ID). A quick close-then-open before the jaws meet, or an open in free space, does not count.
    /// ResetTool zeroes both and never counts. A forced SetClosed(false) on tissue does count, so use
    /// ResetTool on tool swaps.
    ///
    /// Events: this class writes none. There is no spread event on the closed list, so SpreadCount and
    /// LastSpreadStructureId are in-sim state only: not in the .jsonl and never shown to a learner as a
    /// score (AGENTS.md 2.6). critical_contact:&lt;id&gt; comes from InstrumentBase, once per probe entry
    /// on cystic_duct, cystic_artery or common_bile_duct while a task runs (expect many during
    /// dissection; the base has no debounce, so 1 mm hand jitter at a tube surface repeats the line).
    /// No cut (energy is not modelled), no clip_placed, no drop. Pose lines carry Jaw (1 open,
    /// 0 closed, 0.2 s travel), Contact from the probe, Force null.
    ///
    /// Geometry: the curved tip sits 3.6 mm to the side of the tool origin, at tool-local
    /// (0.0036 * side, 0, 0) with side = MirrorCurve ? -1 : +1. Telemetry pos is the origin on the
    /// shaft axis, so it is off from the real tip by that fixed tool-frame offset. The tool cannot
    /// roll (InstrumentBase aims it with LookRotation(dir, up)), so the curve always points to
    /// local +X, or -X with MirrorCurve; with a near-vertical shaft the side can flip. The probe is
    /// fixed in the tool frame on the distal segment, 80% of the way to the tip, radius 2.5 mm; with
    /// the jaws open it samples where the closed tips would be. A probe fully inside a structure
    /// (deep in liver, or near the axis of common_bile_duct) reads null: base behaviour.
    /// Sizes: jaw Z extent 20 mm (arc about 20.7 mm), 18 degrees per jaw (about 12.4 mm tip gap),
    /// 22 degree curve. Curve angle, opening angle and taper are inferred, not published.
    /// Rendering: jaws are millimetre-scale; keep the camera near clip at 0.005 m or less.
    ///
    /// Sources:
    ///   https://patents.google.com/patent/US6001120 (Maryland dissector: jaws with curved dissecting ends)
    ///   https://patents.google.com/patent/US9987030 (blunt dissection: closed tips enter tissue, opening separates it)
    ///   https://www.ncbi.nlm.nih.gov/books/NBK448145/ (laparoscopic cholecystectomy, hepatocystic triangle, CVS)
    /// Training only, not for clinical use.
    /// </summary>
    public class MarylandDissector : HandedTwoJawInstrument
    {
        /// <summary>Opening counts as a spread only from this jaw value or lower (tips within about 2 mm).</summary>
        public const float SpreadMaxStartJaw = 0.15f;

        // Jaw shape, meters, in the hinge frame (hinge on the shaft axis at z = -JawLen, jaw toward +Z).
        const float JawLen = 0.020f;        // Z extent hinge to tip
        const float ProxLen = 0.011f;       // straight proximal segment
        const float ProxWidth = 0.0030f;
        const float ProxThick = 0.0012f;
        const float DistLen = 0.0097f;      // curved distal segment, elbow to tip
        const float DistWidth = 0.0016f;    // taper: 3.0 mm at the joint to 1.6 mm distal
        const float DistThick = 0.0008f;
        const float ElbowOverlap = 0.0008f; // distal box sinks into the proximal one: no wedge gap at the bend
        const float CurveDeg = 22f;         // keep <= 22 so the tip offset stays under about 4 mm
        const float FlashSeconds = 0.15f;

        static readonly Color ClevisColor = new Color(0.55f, 0.55f, 0.55f);

        /// <summary>Curve toward tool-local -X instead of +X. Set before Init; latched when the jaws are built.</summary>
        public bool MirrorCurve;

        /// <summary>Blunt spreads since the last ResetTool. In-sim state only, not telemetry.</summary>
        public int SpreadCount { get; private set; }
        /// <summary>Structure of the last blunt spread (pose-line contact rule), or null.</summary>
        public string LastSpreadStructureId { get; private set; }

        float _side = 1f; // +1 curve to +X, -1 to -X; probe and visuals always agree
        float _flashUntil;

        public override string DisplayName { get { return "Maryland dissector"; } }
        public override string ActionHelp { get { return "LMB or Space: close/open jaws (open on tissue = spread)"; } }

        protected override float JawLength { get { return JawLen; } }
        protected override float JawOpenAngle { get { return 18f; } }
        // 0.2 s full travel: a deliberate spread, not a snap.
        protected override float JawSpeed { get { return 5f; } }
        // 2.5 mm, not the 4 mm default: the cystic duct and artery start about 5 mm apart in case_001,
        // and a bigger sphere would touch both and always report the artery.
        protected override Vector3 ProbeCenter { get { return new Vector3(0.0029f * _side, 0f, -0.0018f); } }
        protected override float ProbeRadius { get { return 0.0025f; } }

        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            _side = MirrorCurve ? -1f : 1f;
            float s = upper ? 1f : -1f; // closed jaws meet on the y = 0 plane
            Quaternion curve = Quaternion.Euler(0f, CurveDeg * _side, 0f); // turns +Z toward +X (or -X)
            Vector3 dir = curve * Vector3.forward;

            GameObject prox = MakeTipPart(PrimitiveType.Cube, "JawProx", hinge, color);
            prox.transform.localScale = new Vector3(ProxWidth, ProxThick, ProxLen);
            prox.transform.localPosition = new Vector3(0f, s * ProxThick * 0.5f, ProxLen * 0.5f);

            // The distal box ends at the cap centre; the flattened cap rounds the tip, whose front lands
            // DistLen from the elbow: hinge-local (3.6 mm * side, ., 20.0 mm) = tool-local (0.0036 * side, 0, 0).
            float boxLen = DistLen - DistWidth * 0.5f + ElbowOverlap;
            Vector3 elbow = new Vector3(0f, s * DistThick * 0.5f, ProxLen);
            GameObject dist = MakeTipPart(PrimitiveType.Cube, "JawDist", hinge, color);
            dist.transform.localRotation = curve;
            dist.transform.localScale = new Vector3(DistWidth, DistThick, boxLen);
            dist.transform.localPosition = elbow + dir * (boxLen * 0.5f - ElbowOverlap);

            GameObject cap = MakeTipPart(PrimitiveType.Sphere, "JawTip", hinge, color);
            cap.transform.localRotation = curve;
            cap.transform.localScale = new Vector3(DistWidth, DistThick, DistWidth);
            cap.transform.localPosition = elbow + dir * (DistLen - DistWidth * 0.5f);
        }

        protected override void BuildExtras(Transform parent, Color color)
        {
            GameObject clevis = MakePart(PrimitiveType.Cylinder, "Clevis", parent, ClevisColor);
            clevis.transform.localRotation = Quaternion.Euler(0f, 0f, 90f); // axis along X, the hinge pin
            clevis.transform.localScale = new Vector3(0.004f, 0.0021f, 0.004f);
            clevis.transform.localPosition = new Vector3(0f, 0f, -JawLen);
        }

        protected override void OnOpened()
        {
            float startJaw = Jaw; // before Tick moves it this frame
            // A hidden tool has no contact; RefreshNow would give it one.
            if (!Visible || !gameObject.activeInHierarchy) return;
            RefreshNow(); // Touching is otherwise one LateUpdate old; the base refreshes only on closing
            string id = Contact;
            if (startJaw > SpreadMaxStartJaw || id == null) return;
            SpreadCount++;
            LastSpreadStructureId = id;
            _flashUntil = Time.unscaledTime + FlashSeconds;
        }

        protected override void ResetVariant()
        {
            SpreadCount = 0;
            LastSpreadStructureId = null;
            _flashUntil = 0f;
        }

        // Brief cyan on a counted spread. Never replaces the base's red for a critical contact.
        protected override Color Tint(Color normal)
        {
            if (Time.unscaledTime < _flashUntil && normal != Color.red) return Color.cyan;
            return normal;
        }
    }
}
