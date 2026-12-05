using System.Collections.Generic;
using System.Text;
using UnityEngine;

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
    /// </summary>
    public sealed class ContextOrganClearance : ICholePart
    {
        /// <summary>Structures the task works on; never hidden.</summary>
        public static readonly string[] Keep = { "liver", "gallbladder", "cystic_duct", "cystic_artery", "common_bile_duct",
                                                         "common_hepatic_duct", "right_hepatic_artery" };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register() { CholeCvsTask.RegisterPart(Create); }

        static ICholePart Create() { return new ContextOrganClearance(); }

        readonly List<Renderer> _renderers = new List<Renderer>();
        readonly List<Collider> _colliders = new List<Collider>();
        readonly List<string> _hiddenIds = new List<string>();
        string _hud;

        /// <summary>IDs of the organs hidden for the current scene, in case order.</summary>
        public IReadOnlyList<string> HiddenIds { get { return _hiddenIds; } }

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

        void Restore()
        {
            for (int i = 0; i < _renderers.Count; i++) if (_renderers[i] != null) _renderers[i].enabled = true;
            for (int i = 0; i < _colliders.Count; i++) if (_colliders[i] != null) _colliders[i].enabled = true;
            _renderers.Clear();
            _colliders.Clear();
            _hiddenIds.Clear();
            _hud = null;
        }
    }
}
