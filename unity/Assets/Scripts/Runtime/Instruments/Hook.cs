using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// L-shaped electrocautery hook (tool ID "hook"). Energised while the action input is held.
    /// While energised and touching a structure it writes cut:&lt;id&gt;, once per structure per
    /// activation. Jaw is always 0. critical_contact comes from InstrumentBase.
    /// </summary>
    public class Hook : InstrumentBase
    {
        const float RodLength = 0.014f;
        const float BendLength = 0.004f;

        public override string ToolId { get { return Ids.Hook; } }
        public override string DisplayName { get { return "hook"; } }
        public override string ActionHelp { get { return "hold LMB or Space: energise"; } }
        protected override float TipLength { get { return RodLength; } }
        // The bend hangs below the origin; the probe covers the origin and the bend.
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, -BendLength * 0.5f, 0f); } }
        protected override float ProbeRadius { get { return 0.003f; } }

        public bool Energised { get; private set; }

        readonly HashSet<AnatomyStructure> _cutThisActivation = new HashSet<AnatomyStructure>();

        protected override void BuildTip(Transform parent, Color color)
        {
            // Insulated collar where the wire leaves the shaft.
            GameObject collar = MakePart(PrimitiveType.Cylinder, "Collar", parent, new Color(0.15f, 0.15f, 0.17f));
            collar.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            collar.transform.localScale = new Vector3(0.003f, 0.002f, 0.003f);
            collar.transform.localPosition = new Vector3(0f, 0f, -RodLength + 0.002f);

            GameObject rod = MakeTipPart(PrimitiveType.Cylinder, "Rod", parent, color);
            rod.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            rod.transform.localScale = new Vector3(0.0012f, RodLength * 0.5f, 0.0012f);
            rod.transform.localPosition = new Vector3(0f, 0f, -RodLength * 0.5f);

            GameObject bend = MakeTipPart(PrimitiveType.Cylinder, "Bend", parent, color);
            bend.transform.localScale = new Vector3(0.0012f, BendLength * 0.5f, 0.0012f); // along local Y
            bend.transform.localPosition = new Vector3(0f, -BendLength * 0.5f, 0f);
        }

        protected override void Tick()
        {
            bool on = ActionHeld;
            if (on && !Energised) _cutThisActivation.Clear(); // new activation
            Energised = on;
            if (!Energised) return;

            foreach (AnatomyStructure s in Touching)
            {
                if (s == null || _cutThisActivation.Contains(s)) continue;
                // Only marked when the line was written, so an activation that began before
                // task_start still reports its cut once the task runs.
                if (LogCut(s)) _cutThisActivation.Add(s);
            }
        }

        protected override Color Tint(Color normal)
        {
            return Energised ? new Color(1f, 0.55f, 0.1f) : normal;
        }

        protected override void OnReset()
        {
            Energised = false;
            _cutThisActivation.Clear();
        }
    }
}
