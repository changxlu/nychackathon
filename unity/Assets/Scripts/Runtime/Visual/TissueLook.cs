using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace SurgSim.Visual
{
    /// <summary>
    /// Optional moist-tissue look for loaded case anatomy (switch -tissueLook, off by default).
    /// Stylised for orientation, not a validated tissue appearance.
    ///
    /// Swaps each structure's materials for SurgSim/MoistTissue copies that keep CaseLoader's base
    /// colour, with parameters chosen by tissue type. Structures with origin "hand_modeled" get a flat
    /// matte tint with fine diagonal stripes so nobody mistakes them for scan data.
    ///
    /// Material count and index order are kept, and property blocks are never touched, so
    /// OverlayHighlighter's per-material colour pulse (on _Color) works before, during and after.
    /// Off() puts the exact original material arrays back and destroys every material it made.
    /// </summary>
    public sealed class TissueLook : MonoBehaviour
    {
        public const string Switch = "-tissueLook";
        public const string HostName = "SurgSim.Visual.TissueLook";
        public const string ShaderResource = "MoistTissue";
        public const string ShaderName = "SurgSim/MoistTissue";
        public const string HandModeled = "hand_modeled";
        public const string Legend =
            "Striped matte = hand-modelled teaching structure, not scan data. Stylised look, not validated.";

        const float PollSeconds = 0.5f;

        /// <summary>Stylised shading parameters; not validated against real tissue.</summary>
        public struct TissueParams
        {
            public float Gloss, SpecStrength, Wrap, FresnelStrength, FresnelPower, Hatch, HatchPeriod;

            public TissueParams(float gloss, float spec, float wrap, float fresnel, float power, float hatch, float hatchPeriod)
            {
                Gloss = gloss; SpecStrength = spec; Wrap = wrap; FresnelStrength = fresnel;
                FresnelPower = power; Hatch = hatch; HatchPeriod = hatchPeriod;
            }
        }

        public static TissueLook Instance { get; private set; }
        public bool IsOn { get; private set; }
        /// <summary>False once the MoistTissue shader was found missing or unsupported.</summary>
        public bool ShaderAvailable { get; private set; } = true;
        /// <summary>Number of renderers currently wearing TissueLook materials.</summary>
        public int DressedRendererCount { get { return saved.Count; } }

        sealed class RefComparer<T> : IEqualityComparer<T> where T : class
        {
            public bool Equals(T a, T b) { return ReferenceEquals(a, b); }
            public int GetHashCode(T o) { return RuntimeHelpers.GetHashCode(o); }
        }

        // Keys may be destroyed Unity objects: compare by reference, never by Unity's == null.
        readonly Dictionary<Renderer, Material[]> saved = new Dictionary<Renderer, Material[]>(new RefComparer<Renderer>());
        readonly Dictionary<Renderer, Material[]> applied = new Dictionary<Renderer, Material[]>(new RefComparer<Renderer>());
        readonly Dictionary<Renderer, AnatomyStructure> owner = new Dictionary<Renderer, AnatomyStructure>(new RefComparer<Renderer>());
        readonly Dictionary<Material, Material> replacements = new Dictionary<Material, Material>(new RefComparer<Material>());

        Shader shader;
        bool loggedMissing;
        bool legendNeeded;
        float nextPoll;
        GUIStyle legendStyle;

        static int colorId, glossId, specId, wrapId, fresnelId, fresnelPowerId, hatchId, hatchPeriodId;
        static bool idsReady;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart()
        {
            if (RepoPaths.HasFlag(Switch)) Ensure().On();
        }

        /// <summary>Creates or returns the host and component. Does not turn the look on.</summary>
        public static TissueLook Ensure()
        {
            if (Instance != null) return Instance;
            GameObject host = new GameObject(HostName);
            DontDestroyOnLoad(host);
            return host.AddComponent<TissueLook>();
        }

        /// <summary>The stylised table. Unknown tissue uses soft; hand_modeled overrides any tissue.</summary>
        public static TissueParams ParamsFor(string tissue, string origin)
        {
            TissueParams p;
            switch (tissue)
            {
                case "duct": p = new TissueParams(40f, 0.45f, 0.40f, 0.30f, 4f, 0f, 0.004f); break;
                case "vessel": p = new TissueParams(48f, 0.50f, 0.35f, 0.30f, 4f, 0f, 0.004f); break;
                case "bone": p = new TissueParams(12f, 0.15f, 0.20f, 0.10f, 5f, 0f, 0.004f); break;
                case "rigid": p = new TissueParams(64f, 0.60f, 0.10f, 0.05f, 5f, 0f, 0.004f); break;
                default: p = new TissueParams(24f, 0.35f, 0.50f, 0.25f, 4f, 0f, 0.004f); break; // soft, unknown
            }
            if (origin == HandModeled)
            {
                p.SpecStrength = 0f;
                p.FresnelStrength = 0f;
                p.Wrap = 1f;
                p.Hatch = 0.18f;
                p.HatchPeriod = 0.004f;
            }
            return p;
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
        }

        void OnDestroy()
        {
            Off();
            if (Instance == this) Instance = null;
        }

        public void On()
        {
            if (IsOn) return;
            if (!EnsureShader()) return;
            IsOn = true;
            nextPoll = Time.unscaledTime + PollSeconds;
            Refresh();
            Debug.Log("[TissueLook] On (" + saved.Count + " renderers). Stylised for orientation, not a validated tissue appearance.");
        }

        public void Off()
        {
            if (!IsOn && saved.Count == 0 && replacements.Count == 0) return;
            foreach (KeyValuePair<Renderer, Material[]> kv in saved)
            {
                Renderer r = kv.Key;
                if (r == null) continue; // destroyed with its case
                r.sharedMaterials = kv.Value;
            }
            foreach (Material m in replacements.Values) DestroyMaterial(m);
            saved.Clear();
            applied.Clear();
            owner.Clear();
            replacements.Clear();
            legendNeeded = false;
            if (IsOn) Debug.Log("[TissueLook] Off; original materials restored.");
            IsOn = false;
        }

        /// <summary>Dresses every eligible structure that is not dressed yet. Does nothing while off.</summary>
        public void Refresh()
        {
            if (!IsOn || shader == null) return;
            EnsureIds();
            AnatomyStructure[] structures = Object.FindObjectsByType<AnatomyStructure>(FindObjectsSortMode.None);
            for (int s = 0; s < structures.Length; s++)
            {
                AnatomyStructure st = structures[s];
                if (st == null) continue;
                CaseLoader loader = st.GetComponentInParent<CaseLoader>();
                if (loader != null && !loader.Loaded) continue;

                Renderer[] renderers = st.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer r = renderers[i];
                    if (r == null || saved.ContainsKey(r)) continue;
                    if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
                    // A renderer under a nested structure takes the nearest structure's tissue.
                    AnatomyStructure nearest = r.GetComponentInParent<AnatomyStructure>();
                    if (nearest == null) nearest = st;
                    Dress(r, nearest);
                }
            }
            UpdateLegend();
        }

        void Dress(Renderer r, AnatomyStructure st)
        {
            Material[] original = r.sharedMaterials;
            if (original == null || original.Length == 0) return;
            TissueParams p = ParamsFor(st.Tissue, st.Origin);
            Material[] replacement = new Material[original.Length];
            bool changed = false;
            for (int m = 0; m < original.Length; m++)
            {
                Material src = original[m];
                if (src == null || !src.HasProperty(colorId))
                {
                    replacement[m] = src;
                    continue;
                }
                Material dst;
                if (!replacements.TryGetValue(src, out dst) || dst == null)
                {
                    dst = new Material(shader);
                    dst.name = src.name + " (TissueLook)";
                    dst.hideFlags = HideFlags.HideAndDontSave;
                    dst.SetColor(colorId, src.GetColor(colorId));
                    Apply(dst, p);
                    replacements[src] = dst;
                }
                replacement[m] = dst;
                changed = true;
            }
            if (!changed) return;
            saved[r] = original;
            applied[r] = replacement;
            owner[r] = st;
            r.sharedMaterials = replacement;
        }

        static void Apply(Material mat, TissueParams p)
        {
            mat.SetFloat(glossId, Mathf.Max(1f, p.Gloss));
            mat.SetFloat(specId, Mathf.Clamp01(p.SpecStrength));
            mat.SetFloat(wrapId, Mathf.Clamp01(p.Wrap));
            mat.SetFloat(fresnelId, Mathf.Clamp01(p.FresnelStrength));
            mat.SetFloat(fresnelPowerId, p.FresnelPower);
            mat.SetFloat(hatchId, Mathf.Clamp01(p.Hatch));
            mat.SetFloat(hatchPeriodId, p.HatchPeriod);
        }

        void Update()
        {
            if (!IsOn || Time.unscaledTime < nextPoll) return;
            nextPoll = Time.unscaledTime + PollSeconds;
            Prune();
            Refresh();
        }

        // CaseView destroys the old case on every Show: forget its renderers and free unused materials.
        void Prune()
        {
            List<Renderer> dead = null;
            foreach (Renderer r in saved.Keys)
                if (r == null) (dead ?? (dead = new List<Renderer>())).Add(r);
            if (dead != null)
            {
                for (int i = 0; i < dead.Count; i++)
                {
                    saved.Remove(dead[i]);
                    applied.Remove(dead[i]);
                    owner.Remove(dead[i]);
                }
            }

            HashSet<Material> used = new HashSet<Material>(new RefComparer<Material>());
            foreach (Material[] arr in applied.Values)
                for (int m = 0; m < arr.Length; m++)
                    if (!ReferenceEquals(arr[m], null)) used.Add(arr[m]);

            List<Material> unusedKeys = null;
            foreach (KeyValuePair<Material, Material> kv in replacements)
                if (!used.Contains(kv.Value)) (unusedKeys ?? (unusedKeys = new List<Material>())).Add(kv.Key);
            if (unusedKeys != null)
            {
                for (int i = 0; i < unusedKeys.Count; i++)
                {
                    DestroyMaterial(replacements[unusedKeys[i]]);
                    replacements.Remove(unusedKeys[i]);
                }
            }
        }

        void UpdateLegend()
        {
            legendNeeded = false;
            foreach (KeyValuePair<Renderer, AnatomyStructure> kv in owner)
            {
                if (kv.Key == null || kv.Value == null) continue;
                if (kv.Value.Origin == HandModeled) { legendNeeded = true; return; }
            }
        }

        void OnGUI()
        {
            if (!IsOn || !legendNeeded) return;
            if (legendStyle == null)
            {
                legendStyle = new GUIStyle(GUI.skin.label);
                legendStyle.alignment = TextAnchor.UpperRight;
                legendStyle.wordWrap = false;
                legendStyle.fontSize = 12;
                legendStyle.normal.textColor = new Color(0.92f, 0.92f, 0.92f, 0.9f);
            }
            const float margin = 8f;
            GUI.Label(new Rect(margin, margin, Screen.width - 2f * margin, 22f), Legend, legendStyle);
        }

        bool EnsureShader()
        {
            if (shader != null && shader.isSupported) return true;
            Shader found = null;
            try { found = Resources.Load<Shader>(ShaderResource); }
            catch (System.Exception) { found = null; }
            if (found == null) found = Shader.Find(ShaderName);
            if (found == null || !found.isSupported)
            {
                ShaderAvailable = false;
                shader = null;
                if (!loggedMissing)
                {
                    loggedMissing = true;
                    Debug.Log("[TissueLook] MoistTissue shader not available; keeping the existing materials.");
                }
                return false;
            }
            shader = found;
            ShaderAvailable = true;
            return true;
        }

        static void EnsureIds()
        {
            if (idsReady) return;
            colorId = Shader.PropertyToID("_Color");
            glossId = Shader.PropertyToID("_Gloss");
            specId = Shader.PropertyToID("_SpecStrength");
            wrapId = Shader.PropertyToID("_Wrap");
            fresnelId = Shader.PropertyToID("_FresnelStrength");
            fresnelPowerId = Shader.PropertyToID("_FresnelPower");
            hatchId = Shader.PropertyToID("_Hatch");
            hatchPeriodId = Shader.PropertyToID("_HatchPeriod");
            idsReady = true;
        }

        static void DestroyMaterial(Material m)
        {
            if (m == null) return;
            if (Application.isPlaying) Destroy(m);
            else DestroyImmediate(m);
        }
    }
}
