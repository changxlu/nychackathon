using UnityEngine;

namespace SurgSim.Visual
{
    /// <summary>
    /// Laparoscope-style circular vignette (built-in render pipeline image effect). Default off;
    /// starts only with the -scopeView command-line switch. Stylised for orientation, not a
    /// validated scope image.
    ///
    /// Geometry: coordinates centred on screen in units of half the screen height,
    /// aspect-corrected. Darkness d(r) = MaxDarkness * smoothstep(InnerRadius, OuterRadius, r).
    /// With the defaults the whole vertical span (r &lt;= 1) and the centre stay untouched, and
    /// the corners never go fully black, so an instrument tip near a corner stays visible.
    /// No GUI drawing: the "Not for clinical use" label is drawn after OnRenderImage.
    /// </summary>
    public sealed class ScopeView : MonoBehaviour
    {
        public const string Switch = "-scopeView";
        public const string HostName = "SurgSim.Visual.ScopeView";
        public const string ShaderResource = "ScopeVignette";
        public const string ShaderName = "Hidden/SurgSim/ScopeVignette";

        public static ScopeView Instance { get; private set; }

        public bool IsOn { get; private set; }

        /// <summary>False after On() could not find a supported vignette shader.</summary>
        public bool ShaderAvailable { get; private set; } = true;

        /// <summary>Radius where darkening starts, in half screen heights.</summary>
        public float InnerRadius = 1.15f;
        /// <summary>Radius where darkening reaches MaxDarkness, in half screen heights.</summary>
        public float OuterRadius = 1.70f;
        /// <summary>Darkness at and beyond OuterRadius, 0..1. Below 1 so nothing goes pure black.</summary>
        public float MaxDarkness = 0.85f;

        /// <summary>The camera the vignette hook is on, or null if none yet.</summary>
        public Camera TargetCamera { get; private set; }

        Material material;
        ScopeViewBlit blit;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart()
        {
            if (SurgSim.RepoPaths.HasFlag(Switch)) Ensure().On();
        }

        /// <summary>Creates (or returns) the host and component. Does not turn it on.</summary>
        public static ScopeView Ensure()
        {
            if (Instance != null) return Instance;
            GameObject host = GameObject.Find(HostName);
            if (host == null)
            {
                host = new GameObject(HostName);
                DontDestroyOnLoad(host);
            }
            ScopeView view = host.GetComponent<ScopeView>();
            if (view == null) view = host.AddComponent<ScopeView>();
            Instance = view;
            return view;
        }

        void Awake()
        {
            if (Instance == null) Instance = this;
        }

        /// <summary>
        /// Darkness at a viewport uv (0..1) for a given aspect (width / height). Mirrors the
        /// ScopeVignette shader exactly, including its guard when outer &lt;= inner.
        /// </summary>
        public static float Darkness(Vector2 uv, float aspect, float inner, float outer, float maxDark)
        {
            float px = (uv.x - 0.5f) * 2f * aspect;
            float py = (uv.y - 0.5f) * 2f;
            float r = Mathf.Sqrt(px * px + py * py);
            float span = Mathf.Max(outer - inner, 1e-5f);
            float t = Mathf.Clamp01((r - inner) / span);
            return Mathf.Clamp01(maxDark) * t * t * (3f - 2f * t);
        }

        public void On()
        {
            if (IsOn) return;
            Shader shader = null;
            try { shader = Resources.Load<Shader>(ShaderResource); }
            catch (System.Exception) { shader = null; }
            if (shader == null) shader = Shader.Find(ShaderName);
            if (shader == null || !shader.isSupported)
            {
                ShaderAvailable = false;
                Debug.Log("[ScopeView] Vignette shader not available; view left unchanged.");
                return;
            }
            ShaderAvailable = true;
            material = new Material(shader);
            material.name = "ScopeVignette (runtime)";
            material.hideFlags = HideFlags.HideAndDontSave;
            IsOn = true;
            Attach();
            Debug.Log("[ScopeView] On.");
        }

        public void Off()
        {
            if (!IsOn && material == null && blit == null) return;
            IsOn = false;
            Detach();
            if (material != null) DestroySafely(material);
            material = null;
            Debug.Log("[ScopeView] Off.");
        }

        void LateUpdate()
        {
            if (IsOn) Attach();
        }

        void OnDestroy()
        {
            Off();
            if (Instance == this) Instance = null;
        }

        // Lazily finds the camera (Bootstrap may run after us) and keeps exactly one hook on it.
        void Attach()
        {
            Camera cam = ResolveCamera();
            if (cam == null) return;
            if (blit != null && TargetCamera == cam) return;

            Detach();
            // Reuse a live hook; skip one retired this frame (Destroy is deferred to frame end).
            ScopeViewBlit hook = null;
            ScopeViewBlit[] existing = cam.GetComponents<ScopeViewBlit>();
            for (int i = 0; i < existing.Length; i++)
                if (existing[i] != null && !existing[i].Retired) { hook = existing[i]; break; }
            if (hook == null) hook = cam.gameObject.AddComponent<ScopeViewBlit>();
            hook.Owner = this;
            hook.Material = material;
            hook.enabled = true;
            blit = hook;
            TargetCamera = cam;
        }

        void Detach()
        {
            if (blit != null)
            {
                blit.Retired = true;
                blit.Owner = null;
                blit.Material = null;
                blit.enabled = false;
                DestroySafely(blit);
            }
            blit = null;
            TargetCamera = null;
        }

        static Camera ResolveCamera()
        {
            Camera cam = Camera.main;
            if (cam == null && Camera.allCamerasCount > 0) cam = Camera.allCameras[0];
            return cam;
        }

        static void DestroySafely(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }
    }
}
