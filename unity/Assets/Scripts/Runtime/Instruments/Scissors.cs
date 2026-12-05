using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Laparoscopic scissors (tool ID "scissors"). Two blades, Jaw 1 = open, 0 = closed.
    /// The action input toggles the blades like the grasper jaw. Closing writes cut:&lt;id&gt; for
    /// every structure between the blades at that moment, once per closing.
    /// critical_contact comes from InstrumentBase (once per contact entry), so a critical
    /// structure that is cut has both lines.
    /// </summary>
    public class Scissors : InstrumentBase
    {
        const float BladeLength = 0.012f;
        const float OpenAngle = 24f;

        public override string ToolId { get { return Ids.Scissors; } }
        public override string DisplayName { get { return "scissors"; } }
        public override string ActionHelp { get { return "LMB or Space: close/open blades"; } }
        public override float Jaw { get { return _jaw; } }
        protected override float TipLength { get { return BladeLength; } }
        // The blades cut along their length, not only at the tip.
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -BladeLength * 0.4f); } }
        protected override float ProbeRadius { get { return 0.004f; } }

        public bool Closed { get; private set; }

        float _jaw = 1f;
        Transform _bladeA, _bladeB;
        readonly List<AnatomyStructure> _toCut = new List<AnatomyStructure>();

        protected override void BuildTip(Transform parent, Color color)
        {
            _bladeA = MakeBlade("BladeA", parent, color, 0.0004f);
            _bladeB = MakeBlade("BladeB", parent, color, -0.0004f);
        }

        Transform MakeBlade(string bladeName, Transform parent, Color color, float xOffset)
        {
            var hinge = new GameObject(bladeName);
            hinge.transform.SetParent(parent, false);
            hinge.transform.localPosition = new Vector3(xOffset, 0f, -BladeLength);
            GameObject blade = MakeTipPart(PrimitiveType.Cube, "Blade", hinge.transform, color);
            blade.transform.localScale = new Vector3(0.0006f, 0.0022f, BladeLength); // thin, tall: a blade on edge
            blade.transform.localPosition = new Vector3(0f, 0f, BladeLength * 0.5f);
            return hinge.transform;
        }

        public override void Press() { SetClosed(!Closed); }

        public void SetClosed(bool closed)
        {
            if (closed == Closed || !Built) return;
            Closed = closed;
            if (!closed) return;

            RefreshNow(); // cut what is between the blades where input put them this frame
            _toCut.Clear();
            foreach (AnatomyStructure s in Touching) if (s != null) _toCut.Add(s);
            for (int i = 0; i < _toCut.Count; i++) LogCut(_toCut[i]);
        }

        protected override void Tick()
        {
            if (_bladeA == null) return;
            _jaw = Mathf.MoveTowards(_jaw, Closed ? 0f : 1f, Time.unscaledDeltaTime * 8f);
            float angle = _jaw * OpenAngle;
            _bladeA.localRotation = Quaternion.Euler(-angle, 0f, 0f);
            _bladeB.localRotation = Quaternion.Euler(angle, 0f, 0f);
        }

        protected override void OnReset()
        {
            Closed = false;
            _jaw = 1f;
        }
    }
}
