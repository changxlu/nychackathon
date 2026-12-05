using System;
using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Laparoscopic clip applier (tool ID "clip_applier"), built from primitives.
    ///
    /// The action input fires once per press. The instrument itself places nothing: it announces the
    /// fire through Fired with the tube under its tip (or null), and the scene that owns clips
    /// (chole_cvs: TubeClips) decides whether a clip is placed and writes clip_placed:&lt;id&gt;.
    /// Outside such a scene a fire changes nothing but the jaw.
    ///
    /// Telemetry (design section 5): jaw is 1, and 0 for FireDipS seconds after each fire. The
    /// clip_placed event, not the jaw, is the record that a clip was placed. The clip applier writes
    /// no critical_contact: a clip on a critical structure is recorded by its clip_placed line.
    /// </summary>
    public class ClipApplier : InstrumentBase
    {
        const float JawLength = 0.010f;
        const float OpenAngle = 14f;
        /// <summary>Radius of the contact sphere between the jaws, meters (design 2.3, ClipTipRadius).</summary>
        public const float TipRadiusM = 0.003f;
        /// <summary>How long jaw reads 0 after a fire, seconds (design section 5).</summary>
        public const float FireDipS = 0.2f;

        /// <summary>
        /// Raised once per fire, after the probe was refreshed at the fire pose: (instrument, tube under
        /// the tip or null). A tube is a structure with IsTube; when several are inside the probe the
        /// nearest surface wins. Handlers must not throw; one that does is logged and skipped.
        /// </summary>
        public static event Action<ClipApplier, AnatomyStructure> Fired;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void RegisterTool()
        {
            InstrumentRack.Register(new InstrumentRack.Entry(
                Ids.ClipApplier, KeyCode.C, go => go.AddComponent<ClipApplier>(), new Color(0.80f, 0.72f, 0.55f)));
        }

        public override string ToolId { get { return Ids.ClipApplier; } }
        public override string DisplayName { get { return "clip applier"; } }
        public override string ActionHelp { get { return "LMB or Space: fire a clip"; } }
        public override float Jaw { get { return Time.unscaledTime < _dipUntil ? 0f : 1f; } }
        protected override float TipLength { get { return JawLength; } }
        // The clip sits between the jaws, a little behind the very tip.
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -JawLength * 0.3f); } }
        protected override float ProbeRadius { get { return TipRadiusM; } }

        /// <summary>Number of fires since the last reset (placed or not). Diagnostic only, never scored.</summary>
        public int Fires { get; private set; }

        float _dipUntil = -1f;
        Transform _jawA, _jawB;

        protected override void BuildTip(Transform parent, Color color)
        {
            _jawA = MakeJaw("JawA", parent, color, 1f);
            _jawB = MakeJaw("JawB", parent, color, -1f);
        }

        Transform MakeJaw(string jawName, Transform parent, Color color, float side)
        {
            var hinge = new GameObject(jawName);
            hinge.transform.SetParent(parent, false);
            hinge.transform.localPosition = new Vector3(0f, side * 0.0006f, -JawLength);
            GameObject jaw = MakeTipPart(PrimitiveType.Cube, "Jaw", hinge.transform, color);
            jaw.transform.localScale = new Vector3(0.0022f, 0.0007f, JawLength); // wide, flat: a clip jaw
            jaw.transform.localPosition = new Vector3(0f, 0f, JawLength * 0.5f);
            return hinge.transform;
        }

        public override void Press()
        {
            if (!Built) return;
            RefreshNow(); // fire where input put the tip this frame
            _dipUntil = Time.unscaledTime + FireDipS;
            Fires++;

            AnatomyStructure tube = TubeUnderTip();
            Action<ClipApplier, AnatomyStructure> handler = Fired;
            if (handler == null) return;
            Delegate[] list = handler.GetInvocationList();
            for (int i = 0; i < list.Length; i++)
            {
                try { ((Action<ClipApplier, AnatomyStructure>)list[i])(this, tube); }
                catch (Exception e) { Debug.LogError("[clip_applier] Fired handler threw, skipped: " + e); }
            }
        }

        // The contact structure if it is a tube; otherwise the tube inside the probe whose surface is
        // nearest (a tube beside the liver still takes the clip when the liver is a hair closer).
        AnatomyStructure TubeUnderTip()
        {
            AnatomyStructure c = ContactStructure;
            if (c != null && c.IsTube) return c;
            IReadOnlyList<AnatomyStructure> touching = Touching;
            AnatomyStructure best = null;
            float bestDistance = float.MaxValue;
            Vector3 tip = TipPosition;
            for (int i = 0; i < touching.Count; i++)
            {
                AnatomyStructure s = touching[i];
                if (s == null || !s.IsTube) continue;
                float d = float.MaxValue;
                foreach (Collider col in s.GetComponentsInChildren<Collider>(false))
                {
                    if (col == null || !col.enabled || col.isTrigger) continue;
                    if (col.GetComponentInParent<AnatomyStructure>() != s) continue;
                    float cd = ContactProbe.Distance(col, tip, TipRadiusM);
                    if (cd < d) d = cd;
                }
                if (best == null || d < bestDistance) { best = s; bestDistance = d; }
            }
            return best;
        }

        protected override void Tick()
        {
            if (_jawA == null) return;
            float angle = Jaw * OpenAngle;
            _jawA.localRotation = Quaternion.Euler(-angle, 0f, 0f);
            _jawB.localRotation = Quaternion.Euler(angle, 0f, 0f);
        }

        protected override void OnReset()
        {
            _dipUntil = -1f;
            Fires = 0;
        }
    }
}
