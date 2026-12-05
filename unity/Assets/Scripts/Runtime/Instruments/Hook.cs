using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// L-shaped electrocautery hook (tool ID "hook"). Energised while the action input is held.
    ///
    /// Telemetry (design sections 4 and 5):
    ///  - jaw is 0 while energised and 1 otherwise, so a pose line tells an energised touch from a
    ///    passive one (for example energised on the liver: "contact":"liver","jaw":0, no event).
    ///  - critical_contact:&lt;id&gt; is written while the energised tip overlaps a structure the
    ///    manifest marks critical: one line per continuous contact per structure, and only the
    ///    nearest critical structure when the tip overlaps several. A contact ends
    ///    0.25 s after the overlap ends, or at once when the hook is de-energised.
    ///  - The hook writes no cut event. What it removes (covering tissue) is not a manifest structure.
    /// A passive touch writes nothing. Nothing is written while no task is running.
    /// </summary>
    public class Hook : InstrumentBase
    {
        const float RodLength = 0.014f;
        const float BendLength = 0.004f;
        /// <summary>Radius of the contact sphere on the bend, meters (design 2.2, HookTipRadius).</summary>
        public const float TipRadiusM = 0.0015f;

        public override string ToolId { get { return Ids.Hook; } }
        public override string DisplayName { get { return "hook"; } }
        public override string ActionHelp { get { return "hold LMB or Space: energise"; } }
        public override float Jaw { get { return Energised ? 0f : 1f; } }
        protected override float TipLength { get { return RodLength; } }
        // The bend hangs below the origin; the probe sits on the middle of the bend.
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, -BendLength * 0.5f, 0f); } }
        protected override float ProbeRadius { get { return TipRadiusM; } }

        public bool Energised { get; private set; }

        readonly CriticalContactLatch _burn = new CriticalContactLatch();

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
            Energised = ActionHeld;
            if (!Energised)
            {
                _burn.Clear(); // de-energised: every contact is over
                return;
            }

            float now = Time.unscaledTime;
            // Only the nearest critical structure in the probe is burnt, so a tip between two
            // critical structures (duct and artery close together) writes one line, not two. An
            // overlap that began before task_start is written as soon as the task runs, while the
            // energised tip is still on the structure.
            AnatomyStructure burnt = ContactProbe.NearestCritical(TipPosition, TipRadiusM, Touching);
            if (burnt != null) _burn.Touch(burnt, ToolId, now);
            _burn.Expire(now);
        }

        protected override Color Tint(Color normal)
        {
            return Energised ? new Color(1f, 0.55f, 0.1f) : normal;
        }

        protected override void OnReset()
        {
            Energised = false;
            _burn.Clear();
        }
    }
}
