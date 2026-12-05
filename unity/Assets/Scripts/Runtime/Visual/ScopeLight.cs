using System.Collections.Generic;
using UnityEngine;

namespace SurgSim.Visual
{
    /// <summary>
    /// Endoscope-style light: a spot light that copies the camera's position and rotation every LateUpdate,
    /// while the scene's directional lights and flat ambient are dimmed so the scope light dominates.
    /// Stylised for orientation, not a validated tissue appearance.
    ///
    /// Off by default. Starts only with the command-line switch -scopeLight. Off() restores the exact
    /// saved light intensities and RenderSettings.ambientLight and destroys the spot.
    ///
    /// Notes:
    /// - Everything in view is lit by it, including the rigid peg board.
    /// - The built-in forward path renders the spot as a per-pixel ForwardAdd light, so Quality settings
    ///   Pixel Light Count must be at least 1 (this component does not change ProjectSettings).
    /// - Not parented to the camera: CaseView and VR may move or swap the camera, so the pose is copied.
    /// - Directional lights created after On() are not dimmed.
    /// </summary>
    public sealed class ScopeLight : MonoBehaviour
    {
        public const string Switch = "-scopeLight";
        public const string HostName = "SurgSim.Visual.ScopeLight";
        public const string SpotName = "ScopeLight.Spot";

        public static ScopeLight Instance { get; private set; }

        public bool IsOn { get; private set; }

        /// <summary>The spot light while on, null while off.</summary>
        public Light SpotLight { get; private set; }

        [Tooltip("Outer cone angle in degrees. Inner angle is 60% of this.")]
        public float SpotAngle = 70f;
        [Tooltip("Range in meters.")]
        public float Range = 4f;
        public float Intensity = 1.4f;
        public Color LightColor = new Color(1f, 0.97f, 0.92f);
        [Tooltip("Multiplier applied to enabled directional lights while on.")]
        public float KeyLightScale = 0.35f;
        [Tooltip("Multiplier applied to RenderSettings.ambientLight rgb while on.")]
        public float AmbientScale = 0.6f;

        readonly Dictionary<Light, float> _savedIntensity = new Dictionary<Light, float>();
        Color _savedAmbient;
        bool _ambientSaved;
        GameObject _spotGo;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart()
        {
            if (RepoPaths.HasFlag(Switch)) Ensure().On();
        }

        /// <summary>Creates (or returns) the host and component. Does not turn it on.</summary>
        public static ScopeLight Ensure()
        {
            if (Instance != null) return Instance;
            var host = GameObject.Find(HostName);
            if (host == null)
            {
                host = new GameObject(HostName);
                if (Application.isPlaying) DontDestroyOnLoad(host);
            }
            var c = host.GetComponent<ScopeLight>();
            if (c == null) c = host.AddComponent<ScopeLight>();
            if (Instance == null) Instance = c;
            return c;
        }

        void Awake()
        {
            if (Instance == null) Instance = this;
        }

        public void On()
        {
            if (IsOn) return;

            _spotGo = new GameObject(SpotName);
            _spotGo.transform.SetParent(transform, false);
            var spot = _spotGo.AddComponent<Light>();
            spot.type = LightType.Spot;
            spot.spotAngle = SpotAngle;
            spot.innerSpotAngle = SpotAngle * 0.6f;
            spot.range = Range;
            spot.intensity = Intensity;
            spot.color = LightColor;
            spot.shadows = LightShadows.None;
            spot.renderMode = LightRenderMode.Auto;
            spot.enabled = false; // enabled once a camera is found
            SpotLight = spot;

            _savedIntensity.Clear();
            var lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                var l = lights[i];
                if (l == null || l == spot) continue;
                if (!l.enabled || !l.gameObject.activeInHierarchy) continue;
                if (l.type != LightType.Directional) continue;
                if (_savedIntensity.ContainsKey(l)) continue;
                _savedIntensity[l] = l.intensity;
                l.intensity = l.intensity * KeyLightScale;
            }

            _savedAmbient = RenderSettings.ambientLight;
            _ambientSaved = true;
            var a = _savedAmbient;
            RenderSettings.ambientLight = new Color(a.r * AmbientScale, a.g * AmbientScale, a.b * AmbientScale, a.a);

            IsOn = true;
            Follow();
            Debug.Log("[ScopeLight] on: dimmed " + _savedIntensity.Count + " directional light(s), ambient x" + AmbientScale);
        }

        public void Off()
        {
            if (!IsOn && _spotGo == null && _savedIntensity.Count == 0 && !_ambientSaved) return;

            foreach (var kv in _savedIntensity)
                if (kv.Key != null) kv.Key.intensity = kv.Value;
            _savedIntensity.Clear();

            if (_ambientSaved)
            {
                RenderSettings.ambientLight = _savedAmbient;
                _ambientSaved = false;
            }

            if (_spotGo != null)
            {
                if (Application.isPlaying) Destroy(_spotGo);
                else DestroyImmediate(_spotGo);
            }
            _spotGo = null;
            SpotLight = null;

            bool wasOn = IsOn;
            IsOn = false;
            if (wasOn) Debug.Log("[ScopeLight] off: lights and ambient restored");
        }

        void LateUpdate()
        {
            if (IsOn) Follow();
        }

        void Follow()
        {
            if (SpotLight == null) return;
            var cam = ResolveCamera();
            if (cam == null)
            {
                if (SpotLight.enabled) SpotLight.enabled = false;
                return;
            }
            var ct = cam.transform;
            _spotGo.transform.SetPositionAndRotation(ct.position, ct.rotation);
            if (!SpotLight.enabled) SpotLight.enabled = true;
        }

        static Camera ResolveCamera()
        {
            var cam = Camera.main;
            if (cam != null) return cam;
            if (Camera.allCamerasCount > 0)
            {
                var all = Camera.allCameras;
                if (all.Length > 0) return all[0];
            }
            return null;
        }

        void OnDestroy()
        {
            Off();
            if (Instance == this) Instance = null;
        }
    }
}
