using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Desktop camera pan and zoom for task views (legacy UnityEngine.Input), the way a camera
    /// assistant moves the scope. Hold the right mouse button and drag to pan: the scene follows the
    /// cursor. Hold the right mouse button and scroll to move the camera in or out. Backspace or Home
    /// puts the camera back where its owner placed it.
    ///
    /// Translation only: the camera never turns, so the directions the tools move in stay the same.
    /// Pan and zoom are limited to a fraction of the distance to what the camera looks at, so the
    /// operative field cannot be lost.
    ///
    /// Whoever places the camera (Bootstrap, a task scene) keeps doing so. When other code moves the
    /// camera, that pose becomes the new home and the offset returns to zero. While other code drives
    /// the camera every frame (the anatomy view's orbit, see CaseView.LastCameraFrame) this stands
    /// aside and keeps its state, so the pan survives a trip to the anatomy view and back.
    ///
    /// While the right button is held, Panning is true and DesktopInput leaves the mouse and the
    /// scroll wheel to the camera, so the instruments do not move. The camera pose is not telemetry:
    /// nothing here is written to the session file or the socket.
    /// </summary>
    [DefaultExecutionOrder(-100)] // Update before DesktopInput reads Panning
    public class ScopeCamera : MonoBehaviour
    {
        public const int PanButton = 1; // right mouse button
        public const KeyCode ResetKey = KeyCode.Backspace;
        public const KeyCode ResetKeyAlt = KeyCode.Home;

        /// <summary>Largest sideways offset, as a fraction of the focus distance.</summary>
        public const float MaxPanFraction = 0.6f;
        /// <summary>Largest move toward the focus, as a fraction of the focus distance.</summary>
        public const float MaxInFraction = 0.6f;
        /// <summary>Largest move away from the focus, as a fraction of the focus distance.</summary>
        public const float MaxOutFraction = 0.8f;
        /// <summary>Camera travel per scroll notch, as a fraction of the focus distance.</summary>
        public const float ZoomStepFraction = 0.06f;
        /// <summary>Focus distance when nothing is hit straight ahead, meters.</summary>
        public const float FallbackFocusDistance = 0.25f;
        const float MaxFocusRay = 3f;

        /// <summary>True while the pan button is held over a task view. DesktopInput then ignores the mouse and scroll.</summary>
        public static bool Panning { get; private set; }

        public const string HelpText = "Right-drag: pan camera   Right button + scroll: camera in/out   Backspace: reset camera";

        /// <summary>Offset from home in the home's axes: x right, y up, z forward. Meters.</summary>
        public Vector3 Offset { get { return _offset; } }
        public float FocusDistance { get { return _focusDistance; } }

        Camera _cam;
        Vector3 _home;
        Quaternion _homeRot;
        Vector3 _offset;
        Vector3 _expected;
        float _focusDistance = FallbackFocusDistance;
        bool _hasHome;
        Vector3 _lastMouse;
        bool _hasLastMouse;

        void Awake() { _cam = GetComponent<Camera>(); }

        void OnDisable() { Panning = false; _hasLastMouse = false; }

        void OnDestroy() { Panning = false; }

        /// <summary>True while other code places the camera every frame (anatomy view orbit).</summary>
        static bool OthersDrive()
        {
            return CaseView.LastCameraFrame >= Time.frameCount - 1;
        }

        void Update()
        {
            Panning = Application.isFocused && Input.GetMouseButton(PanButton) && !OthersDrive();
        }

        void LateUpdate()
        {
            Transform t = transform;
            if (OthersDrive()) { _hasLastMouse = false; return; }

            if (!_hasHome || (t.position - _expected).sqrMagnitude > 1e-10f || Quaternion.Angle(t.rotation, _homeRot) > 0.01f)
                Rebase();

            Vector3 mouse = Input.mousePosition;
            Vector3 delta = _hasLastMouse ? mouse - _lastMouse : Vector3.zero;
            _lastMouse = mouse;
            _hasLastMouse = true;
            if (!Application.isFocused || delta.magnitude > 300f) delta = Vector3.zero; // focus regain jump

            if (Input.GetKeyDown(ResetKey) || Input.GetKeyDown(ResetKeyAlt)) ResetView();
            if (Panning) Pan(new Vector2(delta.x, delta.y), Input.mouseScrollDelta.y);
        }

        /// <summary>
        /// Pans by a screen-pixel drag (the scene follows it) and moves in by scroll notches, then
        /// places the camera. Mouse input calls this; tests and other input devices may too.
        /// </summary>
        public void Pan(Vector2 pixelDelta, float scrollNotches)
        {
            if (!_hasHome) Rebase();
            // Meters per pixel at the depth of the focus, so the point under the cursor stays under it.
            float depth = Mathf.Max(0.02f, _focusDistance - _offset.z);
            float fov = _cam != null ? _cam.fieldOfView : 40f;
            float metersPerPixel = 2f * depth * Mathf.Tan(0.5f * fov * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
            Vector3 next = _offset;
            next.x -= pixelDelta.x * metersPerPixel;
            next.y -= pixelDelta.y * metersPerPixel;
            next.z += scrollNotches * ZoomStepFraction * _focusDistance;
            Apply(next);
        }

        /// <summary>Back to where the camera's owner placed it.</summary>
        public void ResetView()
        {
            if (!_hasHome) return;
            Apply(Vector3.zero);
        }

        void Apply(Vector3 offset)
        {
            offset = Clamp(offset, _focusDistance);
            offset = Unblock(offset);
            if (offset == _offset && (transform.position - _expected).sqrMagnitude <= 1e-10f) return;
            _offset = offset;
            transform.position = _home + _homeRot * _offset;
            _expected = transform.position;
        }

        /// <summary>Clearance kept between the lens and a surface it was moved toward, meters.</summary>
        public const float SurfaceClearance = 0.002f;
        static readonly RaycastHit[] CastHits = new RaycastHit[32];
        static readonly Collider[] OverlapHits = new Collider[16];

        // The camera never passes into tissue, the board or the table: a sphere the size of the near
        // plane is swept from home to the wanted position and the move stops SurfaceClearance short of
        // the first solid that is not an instrument. If the lens would still overlap something there,
        // the last good offset is kept. Home itself is always allowed (the owner placed it), and so is
        // any offset when home already overlaps a collider. Scenes without colliders (the -site room)
        // are unaffected.
        Vector3 Unblock(Vector3 offset)
        {
            if (offset == Vector3.zero) return offset;
            float near = _cam != null ? _cam.nearClipPlane : 0.01f;
            float radius = near * 1.2f;
            Vector3 world = _homeRot * offset;
            float len = world.magnitude;
            if (len < 1e-7f) return offset;
            if (Overlaps(_home, near)) return offset; // home already inside something: cannot judge

            float best = float.MaxValue;
            int n = Physics.SphereCastNonAlloc(_home, radius, world / len, CastHits, len, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Collider c = CastHits[i].collider;
                if (c == null || c.GetComponentInParent<ITelemetryTool>() != null) continue;
                // Distance 0 is a collider the swept sphere already touches at home (within the
                // 1.2 x margin, since home passed the near-radius test): not in the way of the move.
                if (CastHits[i].distance <= 0f) continue;
                if (CastHits[i].distance < best) best = CastHits[i].distance;
            }
            if (best < float.MaxValue)
                offset *= Mathf.Max(0f, best - SurfaceClearance) / len;

            if (offset != Vector3.zero && Overlaps(_home + _homeRot * offset, near)) return _offset;
            return offset;
        }

        // True when a sphere of the given radius at pos touches a solid collider that is not an instrument.
        static bool Overlaps(Vector3 pos, float radius)
        {
            int n = Physics.OverlapSphereNonAlloc(pos, radius, OverlapHits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Collider c = OverlapHits[i];
                if (c != null && c.GetComponentInParent<ITelemetryTool>() == null) return true;
            }
            return false;
        }

        /// <summary>Limits an offset to the pan and zoom range for a focus distance.</summary>
        public static Vector3 Clamp(Vector3 offset, float focusDistance)
        {
            float maxPan = MaxPanFraction * focusDistance;
            Vector2 side = new Vector2(offset.x, offset.y);
            if (side.magnitude > maxPan) side = side.normalized * maxPan;
            float z = Mathf.Clamp(offset.z, -MaxOutFraction * focusDistance, MaxInFraction * focusDistance);
            return new Vector3(side.x, side.y, z);
        }

        // The current pose is the owner's: make it home and measure how far ahead the scene is.
        void Rebase()
        {
            Transform t = transform;
            _home = t.position;
            _homeRot = t.rotation;
            _expected = _home;
            _offset = Vector3.zero;
            _hasHome = true;
            _focusDistance = MeasureFocus(t.position, t.forward);
        }

        // Nearest hit straight ahead that is not an instrument (a tool tip in front of the lens is not the field)
        // or an organ drawn see-through (ContextOrganClearance).
        static float MeasureFocus(Vector3 origin, Vector3 forward)
        {
            RaycastHit[] hits = Physics.RaycastAll(origin, forward, MaxFocusRay, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider == null) continue;
                if (hits[i].collider.GetComponentInParent<ITelemetryTool>() != null) continue;
                if (ContextOrganClearance.IsSeeThrough(hits[i].collider.GetComponentInParent<AnatomyStructure>())) continue; // drawn see-through
                if (hits[i].distance > 0.01f && hits[i].distance < best) best = hits[i].distance;
            }
            return best < float.MaxValue ? best : FallbackFocusDistance;
        }
    }
}
