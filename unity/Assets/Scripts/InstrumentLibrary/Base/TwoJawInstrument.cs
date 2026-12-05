using System.Collections.Generic;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Shared base for library instruments with two jaws or blades (grasper, dissector, scissors and
    /// clip-applier variants). Same pose rule as InstrumentBase: origin at the tip, local +Z points from
    /// the port pivot toward the tip, meters. Jaw 1 = fully open, 0 = closed (Contract 2).
    ///
    /// Input: Toggle (default, like Grasper and Scissors) flips the jaw on each press of the action input;
    /// Hold keeps it closed while the action input is held. On every open-to-closed change the
    /// structures between the jaws at that moment are passed to OnClosedOn, once.
    /// Subclasses may only write events from the closed list in AGENTS.md 2.3.
    /// Not registered in InstrumentRack; the main B session integrates library instruments.
    /// </summary>
    public abstract class TwoJawInstrument : InstrumentBase
    {
        public enum JawInput { Toggle, Hold }

        /// <summary>Opening of each moving jaw at Jaw = 1, degrees.</summary>
        protected virtual float JawOpenAngle { get { return 28f; } }
        /// <summary>Jaw length from hinge to tip, meters.</summary>
        protected virtual float JawLength { get { return 0.012f; } }
        /// <summary>Full open-to-closed travels per second.</summary>
        protected virtual float JawSpeed { get { return 8f; } }
        protected virtual JawInput InputMode { get { return JawInput.Toggle; } }
        /// <summary>False for single-action jaws: only the upper jaw moves.</summary>
        protected virtual bool BothJawsMove { get { return true; } }

        protected override float TipLength { get { return JawLength; } }
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -JawLength * 0.4f); } }
        protected override float ProbeRadius { get { return 0.004f; } }

        public override float Jaw { get { return _jaw; } }
        public bool Closed { get; private set; }

        float _jaw = 1f;
        Transform _upper, _lower;
        readonly List<AnatomyStructure> _between = new List<AnatomyStructure>();

        /// <summary>
        /// Builds one jaw under its hinge. The hinge sits at z = -JawLength on the shaft axis; the jaw
        /// extends toward +Z, to the tip. upper = true for the +Y jaw. Use MakeTipPart for tinted parts.
        /// </summary>
        protected virtual void BuildJaw(Transform hinge, bool upper, Color color)
        {
            GameObject jaw = MakeTipPart(PrimitiveType.Cube, upper ? "JawUpper" : "JawLower", hinge, color);
            jaw.transform.localScale = new Vector3(0.0022f, 0.0008f, JawLength);
            jaw.transform.localPosition = new Vector3(0f, upper ? 0.0004f : -0.0004f, JawLength * 0.5f);
        }

        /// <summary>Optional parts of the working end besides the jaws.</summary>
        protected virtual void BuildExtras(Transform parent, Color color) { }

        /// <summary>
        /// Node-name prefix for procedural parts, following A's tool asset contract
        /// (assets/instruments/TOOL_SPEC.md): lowercase snake_case, e.g. maryland_dissector.
        /// </summary>
        protected virtual string ModelPrefix { get { return ToSnake(GetType().Name); } }

        /// <summary>Hinge of the jaw that tilts toward +Y (TOOL_SPEC name &lt;prefix&gt;_jaw_left); origin on the hinge pin.</summary>
        protected Transform JawLeft { get { return _upper; } }
        /// <summary>Hinge of the jaw that tilts toward -Y (TOOL_SPEC name &lt;prefix&gt;_jaw_right); origin on the hinge pin.</summary>
        protected Transform JawRight { get { return _lower; } }

        static string ToSnake(string name)
        {
            var sb = new System.Text.StringBuilder(name.Length + 4);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (char.IsUpper(c) && i > 0) sb.Append('_');
                sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        protected sealed override void BuildTip(Transform parent, Color color)
        {
            // Jaw nodes are named per TOOL_SPEC: each moving jaw's origin sits on the hinge pin.
            _upper = MakeHinge(ModelPrefix + "_jaw_left", parent);
            _lower = MakeHinge(ModelPrefix + "_jaw_right", parent);
            BuildJaw(_upper, true, color);
            BuildJaw(_lower, false, color);
            BuildExtras(parent, color);
            ApplyJaw();
        }

        Transform MakeHinge(string hingeName, Transform parent)
        {
            var go = new GameObject(hingeName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0f, -JawLength);
            return go.transform;
        }

        public override void Press()
        {
            if (InputMode == JawInput.Toggle) SetClosed(!Closed);
        }

        /// <summary>Opens or closes the jaw. Closing reports the structures between the jaws once.</summary>
        public void SetClosed(bool closed)
        {
            if (closed == Closed || !Built) return;
            Closed = closed;
            if (!closed) { OnOpened(); return; }
            RefreshNow(); // contacts where input put the tip this frame
            _between.Clear();
            foreach (AnatomyStructure s in Touching) if (s != null) _between.Add(s);
            OnClosedOn(_between);
        }

        /// <summary>Once per open-to-closed change, with the structures between the jaws (may be empty). Do not keep the list.</summary>
        protected virtual void OnClosedOn(List<AnatomyStructure> between) { }
        protected virtual void OnOpened() { }
        /// <summary>Per-frame behaviour, after the jaw has moved.</summary>
        protected virtual void TickVariant() { }
        /// <summary>Back to the idle state (called from ResetTool).</summary>
        protected virtual void ResetVariant() { }

        protected sealed override void Tick()
        {
            if (InputMode == JawInput.Hold && ActionHeld != Closed) SetClosed(ActionHeld);
            _jaw = Mathf.MoveTowards(_jaw, Closed ? 0f : 1f, Time.unscaledDeltaTime * JawSpeed);
            ApplyJaw();
            TickVariant();
        }

        void ApplyJaw()
        {
            if (_upper == null) return;
            float a = _jaw * JawOpenAngle;
            _upper.localRotation = Quaternion.Euler(-a, 0f, 0f);                  // tilts toward +Y
            _lower.localRotation = Quaternion.Euler(BothJawsMove ? a : 0f, 0f, 0f); // tilts toward -Y
        }

        protected sealed override void OnReset()
        {
            Closed = false;
            _jaw = 1f;
            ApplyJaw();
            ResetVariant();
        }
    }
}
