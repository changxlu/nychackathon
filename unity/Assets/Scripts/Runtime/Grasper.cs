using System;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// A laparoscopic grasper built from primitives. The GameObject origin is the jaw tip.
    /// The shaft always points from a fixed pivot (the port in the abdominal wall) to the tip,
    /// so the reported rotation behaves like a real instrument through a trocar.
    ///
    /// Grasp: when the jaw closes, the nearest PegObject inside the grab sphere at the tip is
    /// parented to the tip (kinematic). A second grasper closing on a held object takes it over,
    /// which is how a mid-air hand-off works; the first grasper then holds nothing and opens.
    ///
    /// The tool itself has no solid collider, so it cannot knock objects off their pegs.
    /// </summary>
    public class Grasper : MonoBehaviour, ITelemetryTool
    {
        public const float GrabRadius = 0.010f;
        const float ShaftLength = 0.30f;
        const float JawLength = 0.010f;
        const float JawOpenAngle = 28f;

        public static event Action<Grasper, PegObject> Grasped;
        public static event Action<Grasper, PegObject> Released;

        /// <summary>Where input wants the tip, world meters. Applied every Update.</summary>
        public Vector3 TargetPosition;
        public Vector3 Pivot;
        public Vector3 Home { get; private set; }
        public bool Closed { get; private set; }
        public PegObject Held { get; private set; }
        public bool IsActive; // set by input, only affects tint

        string _toolId;
        float _jaw = 1f;
        Transform _jawUpper, _jawLower, _shadow;
        Renderer _jawUpperR, _jawLowerR;
        Color _baseColor;

        // ITelemetryTool
        public string ToolId { get { return _toolId; } }
        public Vector3 Position { get { return transform.position; } }
        public Quaternion Rotation { get { return transform.rotation; } }
        public float Jaw { get { return _jaw; } }
        public string Contact { get { return null; } } // peg objects are not anatomy
        public float? Force { get { return null; } }   // built-in physics reports no usable force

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

            // Grab volume. The actual pick uses an overlap query of the same sphere at close time,
            // which is deterministic and does not depend on trigger callback ordering.
            var trigger = gameObject.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = GrabRadius;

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

        /// <summary>Shows or hides the tool and its board disc (hidden while a case is viewed).</summary>
        public void SetVisible(bool visible)
        {
            gameObject.SetActive(visible);
            if (_shadow != null) _shadow.gameObject.SetActive(visible);
        }

        public void ToggleJaw() { SetClosed(!Closed); }

        public void SetClosed(bool closed)
        {
            if (closed == Closed) return;
            Closed = closed;
            ApplyPose(); // grab or release where input put the tip this frame, not one frame behind
            if (closed) TryGrab();
            else ReleaseHeld();
        }

        /// <summary>Back to the start pose with an open jaw, letting go without raising events.</summary>
        public void ResetTool()
        {
            Held = null;
            Closed = false;
            _jaw = 1f;
            TargetPosition = Home;
            ApplyPose();
        }

        PegObject FindCandidate()
        {
            Collider[] hits = Physics.OverlapSphere(transform.position, GrabRadius, ~0, QueryTriggerInteraction.Ignore);
            PegObject best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                PegObject obj = hits[i].GetComponentInParent<PegObject>();
                if (obj == null || obj == Held) continue;
                float d = (obj.transform.position - transform.position).sqrMagnitude;
                if (d < bestDist) { bestDist = d; best = obj; }
            }
            return best;
        }

        void TryGrab()
        {
            Physics.SyncTransforms(); // tips and held objects are moved through transforms
            PegObject obj = FindCandidate();
            if (obj == null) return;
            obj.Grab(this);
            Held = obj;
            if (Grasped != null) Grasped(this, obj);
        }

        void ReleaseHeld()
        {
            PegObject obj = Held;
            Held = null;
            if (obj == null || obj.Holder != this) return; // nothing held, or handed off already
            obj.Release(this);
            if (Released != null) Released(this, obj);
        }

        void Update()
        {
            if (_jawUpper == null) return; // Init has not run yet

            // The other grasper took the object (hand-off): this one is empty, so it opens again.
            // Otherwise it would stay closed around nothing and the next press would open, not grab.
            if (Held != null && Held.Holder != this)
            {
                Held = null;
                Closed = false;
            }

            ApplyPose();

            _jaw = Mathf.MoveTowards(_jaw, Closed ? 0f : 1f, Time.unscaledDeltaTime * 8f);
            float angle = _jaw * JawOpenAngle;
            _jawUpper.localRotation = Quaternion.Euler(-angle, 0f, 0f);
            _jawLower.localRotation = Quaternion.Euler(angle, 0f, 0f);

            // Tint: yellow when closing now would pick something up, brighter when this is the active tool.
            Color c = IsActive ? _baseColor : Color.Lerp(_baseColor, Color.gray, 0.6f);
            if (Held == null && !Closed && FindCandidate() != null) c = Color.yellow;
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
