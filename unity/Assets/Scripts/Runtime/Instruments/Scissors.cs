using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Laparoscopic scissors (tool ID "scissors"). Two blades, Jaw 1 = open, 0 = closed.
    /// The action input toggles the blades like the grasper jaw.
    ///
    /// Telemetry (design section 4): closing writes cut:&lt;id&gt; for the structure under the blades
    /// at that moment, the same structure the pose line names as contact (nearest surface), whatever
    /// it is, liver and gallbladder included. Debounce: a tube (manifest tissue duct or vessel) is
    /// cut at most once per session; any other structure at most once per MinCutGapS.
    /// Scissors write no critical_contact: the cut line itself names the structure.
    /// InstrumentBase.CutMade is raised after each cut that was written; InstrumentBase.CutGuards
    /// can refuse one. Nothing is written while no task is running.
    /// </summary>
    public class Scissors : InstrumentBase
    {
        const float BladeLength = 0.012f;
        const float OpenAngle = 24f;
        /// <summary>Radius of the contact sphere on the blades, meters (design 2.4, CutTipRadius).</summary>
        public const float TipRadiusM = 0.003f;
        /// <summary>Minimum time between two cuts of the same non-tube structure, seconds.</summary>
        public const float MinCutGapS = 0.5f;

        public override string ToolId { get { return Ids.Scissors; } }
        public override string DisplayName { get { return "scissors"; } }
        public override string ActionHelp { get { return "LMB or Space: close/open blades"; } }
        public override float Jaw { get { return _jaw; } }
        protected override float TipLength { get { return BladeLength; } }
        // The blades cut along their length, not only at the tip.
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -BladeLength * 0.4f); } }
        protected override float ProbeRadius { get { return TipRadiusM; } }

        public bool Closed { get; private set; }

        float _jaw = 1f;
        Transform _bladeA, _bladeB;
        string _session;                                                                  // session the two records below belong to
        readonly HashSet<AnatomyStructure> _tubesCut = new HashSet<AnatomyStructure>();   // tubes: once per session
        readonly Dictionary<AnatomyStructure, float> _lastCut = new Dictionary<AnatomyStructure, float>();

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
            AnatomyStructure s = ContactStructure;
            TelemetryHub hub = TelemetryHub.Instance;
            if (s == null || hub == null || !hub.TaskRunning) return;

            if (_session != hub.SessionId)
            {
                _session = hub.SessionId;
                _tubesCut.Clear();
                _lastCut.Clear();
            }

            float now = Time.unscaledTime;
            if (s.IsTube)
            {
                if (_tubesCut.Contains(s)) return;
                if (LogCut(s)) _tubesCut.Add(s);
            }
            else
            {
                float last;
                if (_lastCut.TryGetValue(s, out last) && now - last < MinCutGapS) return;
                if (LogCut(s)) _lastCut[s] = now;
            }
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
            // The cut records are per session (cleared when the session ID changes), not per reset.
        }
    }
}
