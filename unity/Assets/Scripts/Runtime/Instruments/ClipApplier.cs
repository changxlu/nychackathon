using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// A laparoscopic clip applier built from primitives, same pose model as Grasper: origin is the
    /// tip, local +Z points from the pivot to the tip. It never picks anything up. Closing the jaw
    /// with a StructureTag within ClipRadius of the tip places one clip (clip_placed:&lt;id&gt;) and
    /// leaves a small visual clip parented to that structure. Closing over nothing places nothing.
    /// </summary>
    public class ClipApplier : MonoBehaviour, ITelemetryTool
    {
        public const float ClipRadius = 0.010f;
        const float ShaftLength = 0.30f;
        const float JawLength = 0.010f;
        const float JawOpenAngle = 28f;

        /// <summary>Where input wants the tip, world meters. Applied every Update.</summary>
        public Vector3 TargetPosition;
        public Vector3 Pivot;
        public Vector3 Home { get; private set; }
        public bool Closed { get; private set; }
        public bool IsActive; // set by input, only affects tint
        public int ClipCount;

        string _toolId;
        string _contact;
        StructureTag _contactTag;
        float _jaw = 1f;
        Transform _jawUpper, _jawLower, _shadow;
        Renderer _jawUpperR, _jawLowerR;
        Color _baseColor;
        readonly List<GameObject> _clips = new List<GameObject>();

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
            blade.transform.localScale = new Vector3(0.003f, 0.0012f, JawLength);
            blade.transform.localPosition = new Vector3(0f, 0f, JawLength * 0.5f);
            rend = blade.GetComponent<Renderer>();
            return hinge.transform;
        }

        public void ToggleJaw() { SetClosed(!Closed); }

        public void SetClosed(bool closed)
        {
            if (closed == Closed) return;
            Closed = closed;
            ApplyPose(); // act where input put the tip this frame, not one frame behind
            if (closed) TryPlaceClip();
        }

        /// <summary>Back to the start pose with an open jaw, removing the clips this tool placed. Raises no events.</summary>
        public void ResetTool()
        {
            Closed = false;
            _jaw = 1f;
            for (int i = 0; i < _clips.Count; i++)
                if (_clips[i] != null) Destroy(_clips[i]);
            _clips.Clear();
            ClipCount = 0;
            _contact = null;
            _contactTag = null;
            TargetPosition = Home;
            ApplyPose();
        }

        void TryPlaceClip()
        {
            Physics.SyncTransforms(); // tips are moved through transforms
            StructureTag tag = StructureTag.Nearest(transform.position, ClipRadius);
            if (tag == null) return;

            GameObject clip = PegTransferSceneBuilder.MakePrimitive(PrimitiveType.Cube, "Clip_" + tag.Id, null, new Color(0.85f, 0.85f, 0.9f), false);
            clip.transform.position = transform.position;
            clip.transform.rotation = transform.rotation;
            clip.transform.localScale = new Vector3(0.004f, 0.0008f, 0.002f);
            Collider col = clip.GetComponent<Collider>();
            if (col != null) Destroy(col);
            clip.transform.SetParent(tag.transform, true); // world position kept
            _clips.Add(clip);
            ClipCount++;

            if (TelemetryHub.Instance != null) TelemetryHub.Instance.LogEvent(Ids.ClipPlaced(tag.Id), ToolId);
        }

        void Update()
        {
            if (_jawUpper == null) return; // Init has not run yet

            ApplyPose();

            // Contact: nearest structure at the tip. critical_contact fires once when entering a critical one.
            StructureTag tag = StructureTag.Nearest(transform.position, ClipRadius);
            if (tag != _contactTag)
            {
                _contactTag = tag;
                _contact = tag != null ? tag.Id : null;
                if (tag != null && tag.Critical && TelemetryHub.Instance != null)
                    TelemetryHub.Instance.LogEvent(Ids.CriticalContact(tag.Id), ToolId);
            }

            _jaw = Mathf.MoveTowards(_jaw, Closed ? 0f : 1f, Time.unscaledDeltaTime * 8f);
            float angle = _jaw * JawOpenAngle;
            _jawUpper.localRotation = Quaternion.Euler(-angle, 0f, 0f);
            _jawLower.localRotation = Quaternion.Euler(angle, 0f, 0f);

            // Tint: yellow when closing now would place a clip, brighter when this is the active tool.
            Color c = IsActive ? _baseColor : Color.Lerp(_baseColor, Color.gray, 0.6f);
            if (!Closed && _contactTag != null) c = Color.yellow;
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
                bool overBoard = Mathf.Abs(TargetPosition.x) <= PegTransferSceneBuilder.BoardWidth * 0.5f
                              && Mathf.Abs(TargetPosition.z) <= PegTransferSceneBuilder.BoardDepth * 0.5f;
                float surfaceY = overBoard ? 0f : -PegTransferSceneBuilder.BoardThickness;
                _shadow.position = new Vector3(TargetPosition.x, surfaceY + 0.0004f, TargetPosition.z);
            }
        }
    }
}
