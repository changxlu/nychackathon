using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace SurgSim
{
    /// <summary>
    /// chole_cvs part: when the chole scene is built, hides every context organ (anything that is not the liver, the
    /// gallbladder, the cystic duct, the cystic artery or the common bile duct) that stands between the task camera and
    /// the operative field, so the trainee sees the gallbladder, the tubes and the tool tips. Hidden means its renderers
    /// and its colliders are off: a hidden organ neither covers the view nor blocks a sight line or an instrument.
    /// Everything is restored when the scene is left. Organs that do not block the view stay as they are.
    ///
    /// The test, once at Build: straight segments from the camera to sample points (cystic duct, cystic artery and
    /// common bile duct centrelines, the gallbladder neck, fundus and target point, both tool homes), cast both ways so
    /// an organ that encloses the camera or a point is found too. The camera is tested at its home pose and across the
    /// range ScopeCamera lets the trainee pan and zoom (ScopeCamera.Clamp), so the hidden set stays fixed for the case
    /// and holds wherever the camera is moved. Structures marked critical in the manifest are never hidden, so their
    /// contact and critical_contact keep working. Layout simplification of B's camera, not anatomy: the case meshes are
    /// not moved. Runs only inside chole_cvs; the anatomy explore view is unchanged.
    ///
    /// The duodenum is never hidden (unity/docs/review/chole-cvs-clinical-review.md item 2, section 6): when it blocks the
    /// view it is drawn see-through (Standard Fade copy of its material, alpha SeeThroughAlpha, no shadows) and keeps its
    /// collider, so pose-line contact with it is still written and instrument tips still stop on it. It is left out of the
    /// sight tests only (IsSeeThrough: CvsProxies sight lines and ScopeCamera's focus ray), and the HUD says so.
    /// </summary>
    public sealed class ContextOrganClearance : ICholePart
    {
        /// <summary>Structures the task works on; never hidden.</summary>
        public static readonly string[] Keep = { "liver", "gallbladder", "cystic_duct", "cystic_artery", "common_bile_duct",
                                                         "common_hepatic_duct", "right_hepatic_artery" };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register() { CholeCvsTask.RegisterPart(Create); }

        static ICholePart Create() { return new ContextOrganClearance(); }

        /// <summary>Drawn see-through instead of hidden when it blocks the view; keeps its collider.</summary>
        public const string SeeThroughId = "duodenum";

        /// <summary>Opacity of the see-through organ. A display choice, no source.</summary>
        public const float SeeThroughAlpha = 0.35f;

        public const string SeeThroughHud = "Duodenum shown see-through for this view (teaching view).";

        // Structures drawn see-through by the live scene: sight tests skip them. One chole scene at a time.
        static readonly HashSet<AnatomyStructure> SeeThrough = new HashSet<AnatomyStructure>();

        /// <summary>True when this structure is drawn see-through for the current chole scene, so a sight line or the
        /// camera's focus ray passes through it. Contact and instrument blocking still use its collider.</summary>
        public static bool IsSeeThrough(AnatomyStructure s) { return s != null && SeeThrough.Contains(s); }

        readonly List<Renderer> _renderers = new List<Renderer>();
        readonly List<Collider> _colliders = new List<Collider>();
        readonly List<string> _hiddenIds = new List<string>();
        readonly List<string> _seeThroughIds = new List<string>();
        readonly List<Renderer> _fadedRenderers = new List<Renderer>();
        readonly List<Material[]> _savedMaterials = new List<Material[]>();
        readonly List<ShadowCastingMode> _savedShadows = new List<ShadowCastingMode>();
        readonly List<Material> _madeMaterials = new List<Material>();
        readonly List<AnatomyStructure> _faded = new List<AnatomyStructure>();
        string _hud;

        /// <summary>IDs of the organs hidden for the current scene, in case order.</summary>
        public IReadOnlyList<string> HiddenIds { get { return _hiddenIds; } }

        /// <summary>IDs of the organs drawn see-through (collider kept) for the current scene.</summary>
        public IReadOnlyList<string> SeeThroughIds { get { return _seeThroughIds; } }

        public string HudText { get { return _hud; } }

        public void Build(CholeScene scene, CholeCvsTask task)
        {
            Restore();
            if (scene == null || scene.Case == null || scene.TaskCamera == null) return;

            var candidates = new List<AnatomyStructure>();
            IReadOnlyList<AnatomyStructure> all = scene.Case.Structures;
            for (int i = 0; i < all.Count; i++)
            {
                AnatomyStructure s = all[i];
                if (s != null && !s.Critical && System.Array.IndexOf(Keep, s.Id) < 0) candidates.Add(s);
            }
            if (candidates.Count == 0) return;

            Physics.SyncTransforms();
            var blockers = new HashSet<AnatomyStructure>();
            List<Vector3> points = SamplePoints(scene);
            List<Vector3> eyes = EyePositions(scene.TaskCamera.transform, scene.Target);
            for (int e = 0; e < eyes.Count; e++)
                for (int i = 0; i < points.Count; i++)
                {
                    Collect(eyes[e], points[i], candidates, blockers);
                    Collect(points[i], eyes[e], candidates, blockers);
                }

            var names = new StringBuilder();
            for (int i = 0; i < candidates.Count; i++)
            {
                AnatomyStructure s = candidates[i];
                if (!blockers.Contains(s)) continue;
                if (s.Id == SeeThroughId)
                {
                    Fade(s);
                    _seeThroughIds.Add(s.Id);
                    continue;
                }
                Hide(s);
                _hiddenIds.Add(s.Id);
                if (names.Length > 0) names.Append(", ");
                names.Append(s.Id.Replace('_', ' '));
            }

            if (_hiddenIds.Count > 0)
            {
                _hud = "Hidden so the camera sees the operative field: " + names + " (layout simplification).";
                Debug.Log("[ContextOrganClearance] " + scene.Case.CaseId + ": hid " + string.Join(", ", _hiddenIds)
                          + " (between the task camera and the operative field).");
            }
            if (_seeThroughIds.Count > 0)
            {
                _hud = _hud == null ? SeeThroughHud : _hud + " " + SeeThroughHud;
                Debug.Log("[ContextOrganClearance] " + scene.Case.CaseId + ": drew " + string.Join(", ", _seeThroughIds)
                          + " see-through (collider kept, left out of the sight tests).");
            }
        }

        public void ResetPart() { } // the camera does not move on restart, so the same organs stay hidden

        public void Tick(float dt) { }

        public void Dispose() { Restore(); }

        /// <summary>
        /// The home pose plus the edge of ScopeCamera's reach: 8 points on the pan circle, at home depth and zoomed fully
        /// in, and the centre zoomed fully in and fully out. Offsets are in the camera's own axes, as ScopeCamera applies
        /// them. Focus distance is estimated as the distance to the target point (ScopeCamera measures its own after this
        /// part has run, with the hidden organs out of the way, so the field is what it hits).
        /// </summary>
        public static List<Vector3> EyePositions(Transform cam, Vector3 target)
        {
            Vector3 home = cam.position;
            Quaternion rot = cam.rotation;
            float focus = Vector3.Distance(home, target);
            if (focus < 1e-3f) focus = ScopeCamera.FallbackFocusDistance;
            float pan = ScopeCamera.MaxPanFraction * focus;
            float zIn = ScopeCamera.MaxInFraction * focus;
            float zOut = -ScopeCamera.MaxOutFraction * focus;
            var eyes = new List<Vector3> { home, home + rot * new Vector3(0f, 0f, zIn), home + rot * new Vector3(0f, 0f, zOut) };
            for (int k = 0; k < 8; k++)
            {
                float a = k * Mathf.PI / 4f;
                Vector3 off = ScopeCamera.Clamp(new Vector3(Mathf.Cos(a) * pan, Mathf.Sin(a) * pan, 0f), focus);
                eyes.Add(home + rot * off);
                off.z = zIn;
                eyes.Add(home + rot * ScopeCamera.Clamp(off, focus));
            }
            return eyes;
        }

        static List<Vector3> SamplePoints(CholeScene scene)
        {
            var pts = new List<Vector3>
            {
                scene.Target, scene.NeckEnd, scene.FundusEnd, scene.LeftHome, scene.RightHome,
            };
            int n = Mathf.Max(2, scene.Config != null ? scene.Config.SightSamplesPerTube : 5);
            AddTube(pts, scene.CysticDuct, n);
            AddTube(pts, scene.CysticArtery, n);
            AddTube(pts, scene.Tube("common_bile_duct"), n);
            return pts;
        }

        static void AddTube(List<Vector3> pts, TubeModel tube, int n)
        {
            if (tube == null) return;
            for (int i = 0; i < n; i++) pts.Add(tube.PointAt(i / (float)(n - 1)));
        }

        static void Collect(Vector3 from, Vector3 to, List<AnatomyStructure> candidates, HashSet<AnatomyStructure> blockers)
        {
            Vector3 d = to - from;
            float len = d.magnitude;
            if (len < 1e-4f) return;
            RaycastHit[] hits = Physics.RaycastAll(from, d / len, len, Physics.AllLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider == null) continue;
                AnatomyStructure s = hits[i].collider.GetComponentInParent<AnatomyStructure>();
                if (s != null && candidates.Contains(s)) blockers.Add(s);
            }
        }

        void Hide(AnatomyStructure s)
        {
            foreach (Renderer r in s.GetComponentsInChildren<Renderer>(true))
                if (r.enabled) { r.enabled = false; _renderers.Add(r); }
            foreach (Collider c in s.GetComponentsInChildren<Collider>(true))
                if (c.enabled) { c.enabled = false; _colliders.Add(c); }
        }

        // Standard Fade copies of the structure's materials (CaseLoader makes Standard materials), as SuctionIrrigator does.
        void Fade(AnatomyStructure s)
        {
            foreach (Renderer r in s.GetComponentsInChildren<Renderer>(true))
            {
                Material[] saved = r.sharedMaterials;
                var faded = new Material[saved.Length];
                for (int i = 0; i < saved.Length; i++)
                {
                    if (saved[i] == null) continue;
                    var m = new Material(saved[i]) { name = saved[i].name + " (see-through)" };
                    if (m.HasProperty("_Mode")) m.SetFloat("_Mode", 2f);
                    if (m.HasProperty("_SrcBlend")) m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    if (m.HasProperty("_DstBlend")) m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    if (m.HasProperty("_ZWrite")) m.SetInt("_ZWrite", 0);
                    m.DisableKeyword("_ALPHATEST_ON");
                    m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                    m.EnableKeyword("_ALPHABLEND_ON");
                    m.renderQueue = (int)RenderQueue.Transparent;
                    if (m.HasProperty("_Color")) { Color c = m.color; c.a = SeeThroughAlpha; m.color = c; }
                    faded[i] = m;
                    _madeMaterials.Add(m);
                }
                _fadedRenderers.Add(r);
                _savedMaterials.Add(saved);
                _savedShadows.Add(r.shadowCastingMode);
                r.sharedMaterials = faded;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
            SeeThrough.Add(s);
            _faded.Add(s);
        }

        void Restore()
        {
            for (int i = 0; i < _fadedRenderers.Count; i++)
            {
                if (_fadedRenderers[i] == null) continue;
                _fadedRenderers[i].sharedMaterials = _savedMaterials[i];
                _fadedRenderers[i].shadowCastingMode = _savedShadows[i];
            }
            for (int i = 0; i < _madeMaterials.Count; i++) if (_madeMaterials[i] != null) Object.Destroy(_madeMaterials[i]);
            for (int i = 0; i < _faded.Count; i++) SeeThrough.Remove(_faded[i]);
            _fadedRenderers.Clear();
            _savedMaterials.Clear();
            _savedShadows.Clear();
            _madeMaterials.Clear();
            _faded.Clear();
            _seeThroughIds.Clear();
            for (int i = 0; i < _renderers.Count; i++) if (_renderers[i] != null) _renderers[i].enabled = true;
            for (int i = 0; i < _colliders.Count; i++) if (_colliders[i] != null) _colliders[i].enabled = true;
            _renderers.Clear();
            _colliders.Clear();
            _hiddenIds.Clear();
            _hud = null;
        }
    }
}
