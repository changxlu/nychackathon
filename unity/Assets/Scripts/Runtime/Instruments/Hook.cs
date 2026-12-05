using SurgSim.Core;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// A laparoscopic hook built from primitives: a thin shaft ending in an L-shaped tip. The
    /// GameObject origin is the tip. No jaws (Jaw is always 0). ToggleJaw/SetClosed only switch an
    /// "energized" flag, shown as a tip colour change, with no other effect. It never picks anything
    /// up and emits no cut or clip events; it only emits critical_contact.
    /// </summary>
    public class Hook : MonoBehaviour, ITelemetryTool
    {
        public const float ContactRadius = 0.004f;
        const float ShaftLength = 0.30f;
        const float StemLength = 0.010f;
        const float FootLength = 0.006f;

        /// <summary>Where input wants the tip, world meters. Applied every Update.</summary>
        public Vector3 TargetPosition;
        public Vector3 Pivot;
        public Vector3 Home { get; private set; }
        public bool Closed { get; private set; } // energized flag
        public bool IsActive; // set by input, only affects tint

        string _toolId;
        string _contact;
        StructureTag _contactTag;
        Transform _shadow;
        Renderer _stemR, _footR;
        Color _baseColor;
        Color _lastColor;
        bool _hasColor;

        // ITelemetryTool
        public string ToolId { get { return _toolId; } }
        public Vector3 Position { get { return transform.position; } }
        public Quaternion Rotation { get { return transform.rotation; } }
        public float Jaw { get { return 0f; } }
        public string Contact { get { return _contact; } }
        public float? Force { get { return null; } }

        public void Init(string toolId, Vector3 pivot, Vector3 home, Color color)
        {
            _toolId = toolId;
            Pivot = pivot;
            Home = home;
            TargetPosition = home;
            _baseColor = color;
            name = toolId;

            // Local +Z points from the pivot to the tip.
            GameObject shaft = PegTransferSceneBuilder.MakePrimitive(PrimitiveType.Cylinder, "Shaft", transform, new Color(0.75f, 0.76f, 0.78f), false);
            shaft.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            shaft.transform.localScale = new Vector3(0.004f, ShaftLength * 0.5f, 0.004f);
            shaft.transform.localPosition = new Vector3(0f, 0f, -StemLength - ShaftLength * 0.5f);

            // L-shaped tip: a stem continuing the shaft, then a foot bent up (local +Y) at the end.
            GameObject stem = PegTransferSceneBuilder.MakePrimitive(PrimitiveType.Cube, "Stem", transform, color, false);
            stem.transform.localScale = new Vector3(0.003f, 0.003f, StemLength);
            stem.transform.localPosition = new Vector3(0f, 0f, -StemLength * 0.5f);
            _stemR = stem.GetComponent<Renderer>();

            GameObject foot = PegTransferSceneBuilder.MakePrimitive(PrimitiveType.Cube, "Foot", transform, color, false);
            foot.transform.localScale = new Vector3(0.003f, FootLength, 0.003f);
            foot.transform.localPosition = new Vector3(0f, FootLength * 0.5f, -0.0015f);
            _footR = foot.GetComponent<Renderer>();

            // Flat disc on the board under the tip: the only depth cue on a flat screen.
            GameObject shadow = PegTransferSceneBuilder.MakePrimitive(PrimitiveType.Cylinder, toolId + "_shadow", null, new Color(0.05f, 0.05f, 0.05f), false);
            shadow.transform.localScale = new Vector3(0.006f, 0.0001f, 0.006f);
            _shadow = shadow.transform;

            ApplyPose();
        }

        public void ToggleJaw() { SetClosed(!Closed); }

        public void SetClosed(bool closed) { Closed = closed; }

        /// <summary>Back to the start pose, de-energized.</summary>
        public void ResetTool()
        {
            Closed = false;
            TargetPosition = Home;
            _contact = null;
            _contactTag = null;
            ApplyPose();
        }

        void Update()
        {
            if (_stemR == null) return; // Init has not run yet

            ApplyPose();
            UpdateContact();

            // Tint: orange when energized, brighter when this is the active tool.
            Color c = IsActive ? _baseColor : Color.Lerp(_baseColor, Color.gray, 0.6f);
            if (Closed) c = new Color(1f, 0.45f, 0.1f);
            if (!_hasColor || c != _lastColor)
            {
                _stemR.material.color = c;
                _footR.material.color = c;
                _lastColor = c;
                _hasColor = true;
            }
        }

        void UpdateContact()
        {
            StructureTag tag = StructureTag.Nearest(transform.position, ContactRadius);
            _contact = tag != null ? tag.Id : null;
            // Idle: leave _contactTag alone so a Critical structure already under the tip fires
            // critical_contact once the task starts instead of being swallowed.
            TelemetryHub hub = TelemetryHub.Instance;
            if (hub != null && !hub.TaskRunning) return;
            if (tag == _contactTag) return;
            _contactTag = tag;
            // Fires once per entry into contact, not every frame.
            if (tag != null && tag.Critical && hub != null)
                hub.LogEvent(Ids.CriticalContact(tag.Id), _toolId);
        }

        void ApplyPose()
        {
            transform.position = TargetPosition;
            Vector3 dir = TargetPosition - Pivot;
            if (dir.sqrMagnitude > 1e-8f) transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            if (_shadow != null)
            {
                bool overBoard = Mathf.Abs(TargetPosition.x) <= PegTransferSceneBuilder.BoardWidth * 0.5f
                              && Mathf.Abs(TargetPosition.z) <= PegTransferSceneBuilder.BoardDepth * 0.5f;
                float surfaceY = overBoard ? 0f : -PegTransferSceneBuilder.BoardThickness;
                _shadow.position = new Vector3(TargetPosition.x, surfaceY + 0.0004f, TargetPosition.z);
            }
        }
    }
}
