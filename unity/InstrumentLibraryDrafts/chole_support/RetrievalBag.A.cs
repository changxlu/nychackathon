// RetrievalBag: specimen retrieval bag for laparoscopic cholecystectomy.
//
// Real instrument: a 10 mm specimen retrieval pouch on a 29.5 cm introducer. A plunger push springs
// a flexible metal ring out of the shaft; the ring holds open the mouth of a polyurethane bag
// (about 220 mL, 6.35 x 15 cm flat). The assistant's grasper drops the detached gallbladder in, a
// pull on the plunger / finger ring cinches the mouth shut, and the bag leaves with the port.
//
// Tasks: chole_cvs specimen bagging after divide_duct / divide_artery (free practice only; the
// accepted chole_cvs steps have no extraction step, so no step_complete is written), and a
// free-practice bimanual drill (bag held open in one hand, specimen positioned with the other).
//
// Tool ID: "retrieval_bag" (LibraryIds.RetrievalBag). PROPOSED, needs owner approval: a contract
// change to AGENTS.md 2.3, the session validator and C's scorer. Until then TelemetryHub.RegisterTool
// refuses it, so this tool writes no pose lines.
//
// Action input (LMB or Space, one call to Press per press; ActionHeld is ignored), a 3-press cycle:
//   press 1  Stowed -> Open    deploy: the ring springs open at the tip, the bag hangs below it.
//   press 2  Open   -> Closed  cinch: every AnatomyStructure whose WorldBounds centre lies inside the
//                              bag volume is recorded in Contained (sorted by ID).
//   press 3  Closed -> Stowed  withdraw / reset.
//
// Events: none written by this class (no cut, clip_placed, drop or step_complete). critical_contact
// is written by InstrumentBase when the tip probe enters a critical structure while a task runs.
// Contained is a geometric record only (anatomy is static, nothing is extracted); it feeds no
// number and no event, and C must not score from it without a contract change (AGENTS.md 2.6).
//
// Dimensions come from manufacturer spec sheets for 10 mm, 220 mL retrieval pouches; the 40 mm ring
// diameter is inferred from the 6.35 cm flat mouth width (perimeter) and the 220 mL volume.
// Sources:
//   https://www.ncbi.nlm.nih.gov/pmc/articles/PMC10049925/  (bag vs direct gallbladder extraction)
//   https://www.ncbi.nlm.nih.gov/pmc/articles/PMC2997220/   (bag removal through the umbilical port)
//
// Training only, not for clinical use.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Specimen retrieval bag (proposed tool ID "retrieval_bag"). Pose rule as InstrumentBase: the
    /// GameObject origin is the tip, local +Z points from the port pivot toward the tip, meters.
    /// The ring lies in the local X-Z plane with its far apex at the origin, mouth facing local +Y;
    /// the bag hangs toward local -Y. The bag is rigid in tool space (no gravity drape).
    /// Contact probe: a constant 4 mm sphere at the origin in every state (the introducer end when
    /// stowed, the leading ring apex when deployed), so deploying never restarts a contact entry.
    /// </summary>
    public class RetrievalBag : InstrumentBase
    {
        public enum BagState { Stowed, Open, Closed }

        // ---- geometry, meters (see header for the real-instrument basis) ----
        const float RingRadius = 0.020f;      // wire centreline; 40 mm mouth
        const float RingCentreZ = -0.020f;    // ring centre, so its far apex sits at the origin
        const float Wire = 0.0012f;           // ring and strut wire thickness (chosen for visibility)
        const float ContainRadius = 0.019f;   // containment cylinder radius, inside the wire
        const float BagDepth = 0.060f;        // sim bag depth (real about 0.15 m, cut so it stays clear of the liver)
        const float MouthTolerance = 0.005f;  // a centre up to 5 mm above the mouth plane still counts as in
        const float CollarLen = 0.004f;       // collar at the start of the working end
        const float MouthSpeed = 4f;          // full open/close travels per second (about 0.25 s)
        const int RingSegments = 16;

        const float WorkingEnd = 0.050f;      // TipLength: collar 4 mm + struts 6 mm + ring 40 mm
        const float StrutLen = 0.0062f;       // spans collar face (-0.046) to the ring's near apex (-0.040)
        const float StrutHalfGap = 0.0025f;
        const float SleeveLen = 0.100f;       // 10 mm introducer sleeve over the base shaft
        const float RingClosedScale = 0.15f;  // ring X scale when the mouth is shut
        const float BagClosedScale = 0.5f;    // bag X scale when the mouth is shut

        static readonly Color SleeveGrey = new Color(0.55f, 0.56f, 0.58f);
        static readonly Color CollarDark = new Color(0.15f, 0.15f, 0.17f);
        static readonly Color BagColour = new Color(0.85f, 0.92f, 1.0f, 0.30f);

        static readonly Comparison<AnatomyStructure> ById = (a, b) => string.CompareOrdinal(a.Id, b.Id);

        public override string ToolId { get { return LibraryIds.RetrievalBag; } }
        public override string DisplayName { get { return "retrieval bag"; } }
        public override string ActionHelp { get { return "LMB or Space: deploy bag / close bag / stow (cycles)"; } }

        // Read once in Init to place the base shaft; must be right from the start.
        protected override float TipLength { get { return WorkingEnd; } }
        protected override Vector3 ProbeCenter { get { return Vector3.zero; } }
        protected override float ProbeRadius { get { return 0.004f; } }

        /// <summary>Mouth opening, 0 closed (or stowed), 1 fully open (Contract 2 jaw convention).</summary>
        public override float Jaw { get { return _mouth; } }

        public BagState State { get; private set; }

        /// <summary>
        /// Structures whose WorldBounds centre was inside the bag at the last close, sorted by ID.
        /// Geometric record only: anatomy is static and nothing is extracted. Cleared on deploy and stow.
        /// </summary>
        public IReadOnlyList<AnatomyStructure> Contained { get { return _contained; } }

        readonly List<AnatomyStructure> _contained = new List<AnatomyStructure>(8);
        CaseLoader _loader;
        float _mouth;

        GameObject _stowedTube;
        GameObject _deployed;
        Transform _ringRoot;
        Transform _bagRoot;

        public override void Press()
        {
            if (!Built) return;
            switch (State)
            {
                case BagState.Stowed:
                    // Plunger push: the ring springs out and opens (animated in Tick).
                    _contained.Clear();
                    State = BagState.Open;
                    break;

                case BagState.Open:
                    // Purse string: record what is inside at the pose input set this frame.
                    RefreshNow();
                    CaptureContents();
                    State = BagState.Closed;
                    break;

                default:
                    // Withdraw: ring retracts into the introducer.
                    _contained.Clear();
                    State = BagState.Stowed;
                    break;
            }
        }

        void CaptureContents()
        {
            _contained.Clear();
            if (_loader == null) _loader = FindAnyObjectByType<CaseLoader>();
            if (_loader == null) return;

            List<AnatomyStructure> structures = _loader.Structures;
            for (int i = 0; i < structures.Count; i++)
            {
                AnatomyStructure s = structures[i];
                if (s == null || string.IsNullOrEmpty(s.Id)) continue;
                // World AABB centre (computed at load), tested in this frame's tool space.
                if (InBag(transform.InverseTransformPoint(s.WorldBounds.center))) _contained.Add(s);
            }
            _contained.Sort(ById);
        }

        /// <summary>
        /// Vertical cylinder in tool-local space: axis local Y through the ring centre, from
        /// MouthTolerance above the mouth plane down to BagDepth below it. Always the constants,
        /// never the animated scale, so a close pressed mid-animation gives the same answer.
        /// </summary>
        static bool InBag(Vector3 p)
        {
            if (p.y > MouthTolerance || p.y < -BagDepth) return false;
            float dz = p.z - RingCentreZ;
            return p.x * p.x + dz * dz <= ContainRadius * ContainRadius;
        }

        protected override void Tick()
        {
            _mouth = Mathf.MoveTowards(_mouth, State == BagState.Open ? 1f : 0f, Time.unscaledDeltaTime * MouthSpeed);
            ApplyVisuals();
        }

        protected override void OnReset()
        {
            State = BagState.Stowed;
            _mouth = 0f;
            _contained.Clear();
            ApplyVisuals();
        }

        void ApplyVisuals()
        {
            if (_deployed == null || _stowedTube == null) return;
            bool stowed = State == BagState.Stowed;
            if (_deployed.activeSelf == stowed) _deployed.SetActive(!stowed);
            if (_stowedTube.activeSelf != stowed) _stowedTube.SetActive(stowed);
            // Only X scales, so the ring's far apex (on the local Z axis) stays at the origin.
            _ringRoot.localScale = new Vector3(Mathf.Lerp(RingClosedScale, 1f, _mouth), 1f, 1f);
            _bagRoot.localScale = new Vector3(Mathf.Lerp(BagClosedScale, 1f, _mouth), 1f, 1f);
        }

        protected override void BuildTip(Transform parent, Color color)
        {
            // 10 mm introducer sleeve over the base 4 mm shaft, behind the working end (visual only).
            GameObject sleeve = MakePart(PrimitiveType.Cylinder, "IntroducerSleeve", parent, SleeveGrey);
            sleeve.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            sleeve.transform.localScale = new Vector3(0.010f, SleeveLen * 0.5f, 0.010f);
            sleeve.transform.localPosition = new Vector3(0f, 0f, -WorkingEnd - SleeveLen * 0.5f);

            // Collar at the start of the working end, z -0.050 .. -0.046.
            GameObject collar = MakePart(PrimitiveType.Cylinder, "Collar", parent, CollarDark);
            collar.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            collar.transform.localScale = new Vector3(0.010f, CollarLen * 0.5f, 0.010f);
            collar.transform.localPosition = new Vector3(0f, 0f, -WorkingEnd + CollarLen * 0.5f);

            // Introducer end holding the furled ring and bag, z -0.046 .. 0 (stowed only).
            float tubeLen = WorkingEnd - CollarLen;
            _stowedTube = MakePart(PrimitiveType.Cylinder, "StowedTube", parent, SleeveGrey);
            _stowedTube.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            _stowedTube.transform.localScale = new Vector3(0.010f, tubeLen * 0.5f, 0.010f);
            _stowedTube.transform.localPosition = new Vector3(0f, 0f, -tubeLen * 0.5f);

            _deployed = new GameObject("Deployed");
            _deployed.transform.SetParent(parent, false);

            // Two struts from the collar face to the ring's near apex.
            float strutZ = -WorkingEnd + CollarLen + StrutLen * 0.5f - 0.0001f; // -0.043, slight overlap with the ring
            for (int k = 0; k < 2; k++)
            {
                GameObject strut = MakeTipPart(PrimitiveType.Cube, k == 0 ? "StrutL" : "StrutR", _deployed.transform, color);
                strut.transform.localScale = new Vector3(Wire, Wire, StrutLen);
                strut.transform.localPosition = new Vector3(k == 0 ? -StrutHalfGap : StrutHalfGap, 0f, strutZ);
            }

            // Spring ring: 16 wire segments in the local X-Z plane, centred at (0, 0, RingCentreZ).
            var ring = new GameObject("RingRoot");
            ring.transform.SetParent(_deployed.transform, false);
            ring.transform.localPosition = new Vector3(0f, 0f, RingCentreZ);
            _ringRoot = ring.transform;
            float segLen = 2f * Mathf.PI * RingRadius / RingSegments * 1.05f; // 5% overlap, no gaps
            for (int i = 0; i < RingSegments; i++)
            {
                float theta = i * 2f * Mathf.PI / RingSegments;
                GameObject seg = MakeTipPart(PrimitiveType.Cube, "RingSeg" + i, _ringRoot, color);
                seg.transform.localPosition = new Vector3(RingRadius * Mathf.Sin(theta), 0f, RingRadius * Mathf.Cos(theta));
                seg.transform.localRotation = Quaternion.Euler(0f, theta * Mathf.Rad2Deg + 90f, 0f); // +Z onto the tangent
                seg.transform.localScale = new Vector3(Wire, Wire, segLen);
            }

            // Translucent bag hanging below the ring. MakePart, not MakeTipPart: the per-frame tint
            // would overwrite the alpha.
            var bag = new GameObject("BagRoot");
            bag.transform.SetParent(_deployed.transform, false);
            bag.transform.localPosition = new Vector3(0f, 0f, RingCentreZ);
            _bagRoot = bag.transform;
            float bagDia = 2f * ContainRadius; // 0.038

            GameObject body = MakePart(PrimitiveType.Cylinder, "BagBody", _bagRoot, BagColour);
            body.transform.localScale = new Vector3(bagDia, 0.0205f, bagDia);   // y -0.042 .. -0.001
            body.transform.localPosition = new Vector3(0f, -0.0215f, 0f);
            MakeFade(body);

            GameObject bottom = MakePart(PrimitiveType.Sphere, "BagBottom", _bagRoot, BagColour);
            bottom.transform.localScale = new Vector3(bagDia, bagDia, bagDia); // y -0.060 .. -0.022
            bottom.transform.localPosition = new Vector3(0f, -BagDepth + ContainRadius, 0f);
            MakeFade(bottom);

            ApplyVisuals();
        }

        /// <summary>
        /// Built-in render pipeline Standard shader in Fade mode. Note: the _ALPHABLEND_ON variant can
        /// be stripped from player builds if no shipped material uses it, which renders the bag opaque.
        /// </summary>
        static void MakeFade(GameObject go)
        {
            Material m = go.GetComponent<Renderer>().material;
            if (!m.HasProperty("_Mode")) return; // not the Standard shader: leave it as is
            m.SetFloat("_Mode", 2f);
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.DisableKeyword("_ALPHATEST_ON");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.EnableKeyword("_ALPHABLEND_ON");
            m.renderQueue = 3000;
            m.color = BagColour;
        }
    }
}
