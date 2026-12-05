// RetrievalBag: specimen retrieval bag for the laparoscopic cholecystectomy trainer.
//
// Real instrument emulated: a generic 10 mm specimen retrieval pouch. A 10 mm introducer (about
// 0.295 m shaft) goes down a 10 mm port; pushing the plunger springs out a flexible metal ring that
// holds open the mouth of a polyurethane bag (about 220 mL); a grasper in the other hand drops the
// freed gallbladder in; pulling back cinches the bag closed for removal through the port.
// Sim sizes: ring diameter 0.040 m (inferred from mouth perimeter and volume), wire 1.2 mm (chosen),
// working end 0.050 m, bag depth 0.060 m (deliberately cut from about 0.15 m real so a rigid column
// does not reach through the liver).
//
// Tasks and steps: chole_cvs, specimen bagging after divide_duct / divide_artery, free practice only.
// Extraction is not one of C's accepted chole_cvs steps, so no step_complete is ever written. Also a
// free-practice bimanual drill (bag in one hand, grasper in the other).
//
// Tool ID: "retrieval_bag" (LibraryIds.RetrievalBag). PROPOSED, needs owner approval: a contract change
// to AGENTS.md 2.3, the session validator and C's scorer. Until approved TelemetryHub.RegisterTool
// refuses it, so this tool writes no pose lines.
//
// Action input (LMB or Space, one InstrumentRack.Press per press; ActionHeld is ignored), a 3-press cycle:
//   press 1 (Stowed -> Open):   deploy; ring and translucent bag open at the tip.
//   press 2 (Open -> Closed):   cinch; records every AnatomyStructure whose WorldBounds centre lies in the
//                               bag volume (a fixed tool-local cylinder) in Contained, sorted by ID.
//   press 3 (Closed -> Stowed): withdraw; back to the bare introducer.
// Number keys are never used (they answer quiz cards).
//
// Events: this class writes none (no cut, clip_placed, drop or step_complete). critical_contact:<id> is
// written only by InstrumentBase, once per contact entry, when the probe at the tip (ring far apex when
// deployed) touches a critical structure while a task runs. While the ID is unapproved that line carries
// no tool field and TelemetryHub logs an error per entry.
// Contained is a geometric record only: anatomy is static, so it is not extraction, it is not on the
// closed event list, and it feeds no number or score (AGENTS.md 2.6). It may hold cystic_artery as well
// as gallbladder; never assume it is just the gallbladder.
//
// Simplifications: the bag is rigid in tool space and hangs along local -Y (roughly down for normal
// shaft angles); no gravity drape; no colliders on any part; one 4 mm probe sphere at the tip only.
// The Fade-mode Standard variant can be stripped from player builds, which renders the bag opaque.
//
// Sources:
//   https://www.ncbi.nlm.nih.gov/pmc/articles/PMC10049925/  (bag vs direct gallbladder extraction, 2023)
//   https://www.ncbi.nlm.nih.gov/pmc/articles/PMC2997220/   (gallbladder removal in a bag via the umbilical port)
//
// Training only, not for clinical use.

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Specimen retrieval bag (proposed tool ID "retrieval_bag"). Press cycles Stowed -> Open -> Closed
    /// -> Stowed. Closing records the structures inside the bag volume in Contained. Writes no events.
    /// Pose rule as InstrumentBase: origin at the tip, local +Z from the port pivot toward the tip, meters.
    /// The ring lies in the local X-Z plane with its far apex at the origin, mouth facing local +Y.
    /// </summary>
    public class RetrievalBag : InstrumentBase
    {
        public enum BagState { Stowed, Open, Closed }

        // ---- geometry, meters (tool-local: ring in the X-Z plane, mouth faces +Y, bag hangs to -Y) ----
        const float RingRadius = 0.020f;      // wire centreline; 40 mm mouth
        const float RingCentreZ = -0.020f;    // ring's far apex sits at the origin (the tip)
        const float Wire = 0.0012f;           // ring and strut wire (chosen for visibility, not sourced)
        const float ContainRadius = 0.019f;   // containment cylinder radius, just inside the wire
        const float BagDepth = 0.060f;        // sim bag depth (real about 0.15 m)
        const float MouthTolerance = 0.005f;  // a centre up to 5 mm above the mouth plane still counts
        const float CollarLen = 0.004f;
        const float MouthSpeed = 4f;          // full open/close travels per second (about 0.25 s)
        const int RingSegments = 16;
        const float WorkingEnd = 0.050f;      // TipLength: collar 4 mm + struts 6 mm + ring 40 mm

        const float IntroducerDia = 0.010f;   // 10 mm device
        const float SleeveLen = 0.100f;       // introducer sleeve over the base shaft, z -0.150 .. -0.050
        const float StrutLen = 0.0062f;       // collar face (-0.046) to the ring's near apex (-0.040), slight overlap
        const float StrutHalfGap = 0.0025f;
        const float StrutZ = -0.043f;
        const float RingClosedScale = 0.15f;  // ring X scale when the mouth is shut
        const float BagClosedScale = 0.5f;    // bag X scale when the mouth is shut

        static readonly Color SleeveGrey = new Color(0.55f, 0.56f, 0.58f);
        static readonly Color CollarDark = new Color(0.15f, 0.15f, 0.17f);
        static readonly Color BagColor = new Color(0.85f, 0.92f, 1.0f, 0.30f);

        static readonly Comparison<AnatomyStructure> ById = (a, b) => string.CompareOrdinal(a.Id, b.Id);

        public override string ToolId { get { return LibraryIds.RetrievalBag; } }
        public override string DisplayName { get { return "retrieval bag"; } }
        public override string ActionHelp { get { return "LMB or Space: deploy bag / close bag / stow (cycles)"; } }

        // Read once in Init to place the shaft: must be constant.
        protected override float TipLength { get { return WorkingEnd; } }
        // Constant in every state, so deploying or stowing never ends and restarts a contact entry.
        protected override Vector3 ProbeCenter { get { return Vector3.zero; } }
        protected override float ProbeRadius { get { return 0.004f; } }

        /// <summary>Contract 2 jaw: 0 closed (stowed or cinched), 1 open (ring fully open).</summary>
        public override float Jaw { get { return _mouth; } }

        public BagState State { get; private set; }

        /// <summary>Structures recorded at the last close, sorted by ID. Geometric record only, never scored.</summary>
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
                    // Purse string.
                    CloseBag();
                    break;
                default:
                    // Withdraw: ring retracts into the introducer.
                    _contained.Clear();
                    State = BagState.Stowed;
                    break;
            }
        }

        void CloseBag()
        {
            // Press runs in Update, before LateUpdate applies this frame's pose.
            RefreshNow();
            _contained.Clear();

            if (_loader == null) _loader = FindAnyObjectByType<CaseLoader>(); // also re-finds after a reload
            if (_loader != null)
            {
                List<AnatomyStructure> all = _loader.Structures;
                for (int i = 0; i < all.Count; i++)
                {
                    AnatomyStructure s = all[i];
                    if (s == null || string.IsNullOrEmpty(s.Id) || _contained.Contains(s)) continue;
                    // World AABB centre (computed at load), tested in this frame's tool space.
                    if (InBag(transform.InverseTransformPoint(s.WorldBounds.center))) _contained.Add(s);
                }
                if (_contained.Count > 1) _contained.Sort(ById); // order independent of loader order
            }
            State = BagState.Closed;
        }

        /// <summary>
        /// Tool-local vertical cylinder centred on the ring: radius ContainRadius, from MouthTolerance above
        /// the mouth plane down to BagDepth below it. Always the constants, never the animated scale, so a
        /// close pressed mid-animation gives the same answer.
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
            if (_deployed == null || _stowedTube == null || _ringRoot == null || _bagRoot == null) return;
            bool stowed = State == BagState.Stowed;
            if (_deployed.activeSelf == stowed) _deployed.SetActive(!stowed);
            if (_stowedTube.activeSelf != stowed) _stowedTube.SetActive(stowed);
            // Only X scales, so the ring's far apex (on the local Z axis) stays at the origin.
            _ringRoot.localScale = new Vector3(Mathf.Lerp(RingClosedScale, 1f, _mouth), 1f, 1f);
            _bagRoot.localScale = new Vector3(Mathf.Lerp(BagClosedScale, 1f, _mouth), 1f, 1f);
        }

        protected override void BuildTip(Transform parent, Color color)
        {
            // Introducer sleeve over the base shaft so the working end reads as a 10 mm device (visual only).
            GameObject sleeve = MakePart(PrimitiveType.Cylinder, "IntroducerSleeve", parent, SleeveGrey);
            sleeve.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            sleeve.transform.localScale = new Vector3(IntroducerDia, SleeveLen * 0.5f, IntroducerDia);
            sleeve.transform.localPosition = new Vector3(0f, 0f, -WorkingEnd - SleeveLen * 0.5f); // z -0.150 .. -0.050

            GameObject collar = MakePart(PrimitiveType.Cylinder, "Collar", parent, CollarDark);
            collar.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            collar.transform.localScale = new Vector3(IntroducerDia, CollarLen * 0.5f, IntroducerDia);
            collar.transform.localPosition = new Vector3(0f, 0f, -WorkingEnd + CollarLen * 0.5f); // z -0.050 .. -0.046

            // Closed introducer end holding the furled ring and bag: shown only while stowed.
            float tubeLen = WorkingEnd - CollarLen;
            _stowedTube = MakePart(PrimitiveType.Cylinder, "StowedTube", parent, SleeveGrey);
            _stowedTube.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            _stowedTube.transform.localScale = new Vector3(IntroducerDia, tubeLen * 0.5f, IntroducerDia);
            _stowedTube.transform.localPosition = new Vector3(0f, 0f, -tubeLen * 0.5f); // z -0.046 .. 0

            _deployed = new GameObject("Deployed");
            _deployed.transform.SetParent(parent, false);

            // Two struts from the collar to the ring's near apex (z -0.040).
            for (int side = -1; side <= 1; side += 2)
            {
                GameObject strut = MakeTipPart(PrimitiveType.Cube, side < 0 ? "StrutL" : "StrutR", _deployed.transform, color);
                strut.transform.localScale = new Vector3(Wire, Wire, StrutLen);
                strut.transform.localPosition = new Vector3(side * StrutHalfGap, 0f, StrutZ);
            }

            // Ring of straight wire segments, each cube's +Z along the tangent, 5% overlap so no gaps.
            var ring = new GameObject("RingRoot");
            ring.transform.SetParent(_deployed.transform, false);
            ring.transform.localPosition = new Vector3(0f, 0f, RingCentreZ);
            _ringRoot = ring.transform;
            float segLen = 2f * Mathf.PI * RingRadius / RingSegments * 1.05f;
            for (int i = 0; i < RingSegments; i++)
            {
                float theta = i * 2f * Mathf.PI / RingSegments;
                GameObject seg = MakeTipPart(PrimitiveType.Cube, "RingSeg" + i, _ringRoot, color);
                seg.transform.localPosition = new Vector3(RingRadius * Mathf.Sin(theta), 0f, RingRadius * Mathf.Cos(theta));
                seg.transform.localRotation = Quaternion.Euler(0f, theta * Mathf.Rad2Deg + 90f, 0f);
                seg.transform.localScale = new Vector3(Wire, Wire, segLen);
            }

            // Translucent bag: MakePart, not MakeTipPart, because the per-frame tint would overwrite alpha.
            var bag = new GameObject("BagRoot");
            bag.transform.SetParent(_deployed.transform, false);
            bag.transform.localPosition = new Vector3(0f, 0f, RingCentreZ);
            _bagRoot = bag.transform;
            float bagDia = 2f * ContainRadius; // 0.038

            GameObject body = MakePart(PrimitiveType.Cylinder, "BagBody", _bagRoot, BagColor);
            body.transform.localScale = new Vector3(bagDia, 0.0205f, bagDia);
            body.transform.localPosition = new Vector3(0f, -0.0215f, 0f); // y -0.042 .. -0.001
            MakeTranslucent(body);

            GameObject bottom = MakePart(PrimitiveType.Sphere, "BagBottom", _bagRoot, BagColor);
            bottom.transform.localScale = new Vector3(bagDia, bagDia, bagDia);
            bottom.transform.localPosition = new Vector3(0f, -BagDepth + ContainRadius, 0f); // y -0.060 .. -0.022
            MakeTranslucent(bottom);

            ApplyVisuals(); // starts stowed
        }

        /// <summary>Built-in RP Standard shader in Fade mode; no shadows so the bag never casts a dark blob.</summary>
        static void MakeTranslucent(GameObject go)
        {
            Renderer r = go.GetComponent<Renderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            Material m = r.material;
            if (m.HasProperty("_Mode")) m.SetFloat("_Mode", 2f);
            if (m.HasProperty("_SrcBlend")) m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetInt("_ZWrite", 0);
            m.DisableKeyword("_ALPHATEST_ON");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.EnableKeyword("_ALPHABLEND_ON");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.color = BagColor;
        }
    }
}
