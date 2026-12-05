using SurgSim.Core;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Laparoscopic scissors built from primitives. The GameObject origin is the blade tip.
    /// Same pose and jaw model as Grasper, but it never picks anything up.
    /// Cut: when the blades go from open to closed with a StructureTag within CutRadius of the tip,
    /// emits cut:&lt;structure_id&gt; once. Closing over nothing emits nothing.
    /// Also emits critical_contact:&lt;structure_id&gt; once each time the tip enters a critical structure.
    /// </summary>
    public class Scissors : MonoBehaviour, ITelemetryTool
    {
        public const float CutRadius = 0.010f;
        public const float ContactRadius = 0.004f;
        const float ShaftLength = 0.30f;
        const float JawLength = 0.012f;
        const float JawOpenAngle = 22f;

        /// <summary>Where input wants the tip, world meters. Applied every Update.</summary>
        public Vector3 TargetPosition;
        public Vector3 Pivot;
        public Vector3 Home { get; private set; }
        public bool Closed { get; private set; }
        public bool IsActive; // set by input, only affects tint

        string _toolId;
        float _jaw = 1f;
        string _contact;
        Transform _jawUpper, _jawLower, _shadow;
        Renderer _jawUpperR, _jawLowerR;
        Color _baseColor;

        // ITelemetryTool
        public string ToolId { get { return _toolId; } }
        public Vector3 Position { get { return transform.position; } }
        public Quaternion Rotation { get { return transform.rotation; } }
        public float Jaw { get { return _jaw; } }
        public string Contact { get { return _contact; } }
        public float? Force { get { return null; } } // built-in physics reports no usable force

        public void Init(string toolId, Vector3 pivot, Vector3 home, Color color)
        {
            _toolId = toolId;
            Pivot = pivot;
            Home = home;
            TargetPosition = home;
            _baseColor = color;
            name = toolId;

            var rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            // Local +Z points from the pivot to the tip.
            GameObject shaft = PegTransferSceneBuilder.MakePrimitive(PrimitiveType.Cylinder, "Shaft", transform, new Color(0.75f, 0.76f, 0.78f), false);
            shaft.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            shaft.transform.localScale = new Vector3(0.004f, ShaftLength * 0.5f, 0.004f);
            shaft.transform.localPosition = new Vector3(0f, 0f, -JawLength - ShaftLength * 0.5f);

            _jawUpper = MakeJaw("JawUpper", color, out _jawUpperR);
            _jawLower = MakeJaw("JawLower", color, out _jawLowerR);

            // Flat disc on the board under the tip: the only depth cue on a flat screen.
            GameObject shadow = PegTransferSceneBuilder.MakePrimitive(PrimitiveType.Cylinder, toolId + "_shadow", null, new Color(0.05f, 0.05f, 0.05f), false);
            shadow.transform.localScale = new Vector3(0.006f, 0.0001f, 0.006f);
            _shadow = shadow.transform;

            ApplyPose();
        }

        Transform MakeJaw(string jawName, Color color, out Renderer rend)
        {
            var hinge = new GameObject(jawName);
            hinge.transform.SetParent(transform, false);
            hinge.transform.localPosition = new Vector3(0f, 0f, -JawLength);
            GameObject blade = PegTransferSceneBuilder.MakePrimitive(PrimitiveType.Cube, "Blade", hinge.transform, color, false);
            blade.transform.localScale = new Vector3(0.002f, 0.0008f, JawLength);
            blade.transform.localPosition = new Vector3(0f, 0f, JawLength * 0.5f);
            rend = blade.GetComponent<Renderer>();
            return hinge.transform;
        }

        public void ToggleJaw() { SetClosed(!Closed); }

        public void SetClosed(bool closed)
        {
            if (closed == Closed) return;
            Closed = closed;
            ApplyPose(); // cut where input put the tip this frame, not one frame behind
            if (closed) TryCut();
        }

        /// <summary>Back to the start pose with open blades, without raising events.</summary>
        public void ResetTool()
        {
            Closed = false;
            _jaw = 1f;
            _contact = null;
            TargetPosition = Home;
            ApplyPose();
        }

        void TryCut()
        {
            Physics.SyncTransforms(); // the tip is moved through transforms
            StructureTag tag = StructureTag.Nearest(transform.position, CutRadius);
            if (tag == null || string.IsNullOrEmpty(tag.Id)) return;
            if (TelemetryHub.Instance != null) TelemetryHub.Instance.LogEvent(Ids.Cut(tag.Id), ToolId);
        }

        void UpdateContact()
        {
            StructureTag tag = StructureTag.Nearest(transform.position, ContactRadius);
            string id = (tag == null || string.IsNullOrEmpty(tag.Id)) ? null : tag.Id;
            // Fire only on entering a critical structure (or moving from one to another), not every frame.
            if (id != null && id != _contact && tag.Critical && TelemetryHub.Instance != null)
                TelemetryHub.Instance.LogEvent(Ids.CriticalContact(id), ToolId);
            _contact = id;
        }

        void Update()
        {
            if (_jawUpper == null) return; // Init has not run yet

            ApplyPose();
            UpdateContact();

            _jaw = Mathf.MoveTowards(_jaw, Closed ? 0f : 1f, Time.unscaledDeltaTime * 8f);
            float angle = _jaw * JawOpenAngle;
            _jawUpper.localRotation = Quaternion.Euler(-angle, 0f, 0f);
            _jawLower.localRotation = Quaternion.Euler(angle, 0f, 0f);

            // Tint: yellow when closing now would cut something, brighter when this is the active tool.
            Color c = IsActive ? _baseColor : Color.Lerp(_baseColor, Color.gray, 0.6f);
            if (IsActive && !Closed && StructureTag.Nearest(transform.position, CutRadius) != null) c = Color.yellow;
            _jawUpperR.material.color = c;
            _jawLowerR.material.color = c;
        }

        void ApplyPose()
        {
            transform.position = TargetPosition;
            Vector3 dir = TargetPosition - Pivot;
            if (dir.sqrMagnitude > 1e-8f) transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            if (_shadow != null)
            {
                // The disc lies on the board, or on the table when the tip is beyond the board edge.
                bool overBoard = Mathf.Abs(TargetPosition.x) <= PegTransferSceneBuilder.BoardWidth * 0.5f
                              && Mathf.Abs(TargetPosition.z) <= PegTransferSceneBuilder.BoardDepth * 0.5f;
                float surfaceY = overBoard ? 0f : -PegTransferSceneBuilder.BoardThickness;
                _shadow.position = new Vector3(TargetPosition.x, surfaceY + 0.0004f, TargetPosition.z);
            }
        }
    }
}
