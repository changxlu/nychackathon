using System.Collections.Generic;
using System.Globalization;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// chole_cvs steps clear_triangle and expose_cystic_plate (design 2.2 and section 3; as built in
    /// unity/docs/chole-steps.md). Simulated covering tissue: B-made patches, not from the scan and
    /// not manifest structures. Training only. Not for clinical use.
    ///
    /// Patches (one trigger SphereCollider of PatchRadius each, plus a flattened coloured sphere as
    /// its visual; the primitive's own collider is disabled and destroyed at once):
    ///  - Triangle: one chain per tube, at TriangleS along cystic_duct, then along cystic_artery,
    ///    centred on the tube's centreline so each patch covers its tube. (Midline patches between
    ///    the two tubes miss them on main's meshes.) Children of the root "CholeDissectionPatches",
    ///    a new GameObject at world origin, not under any AnatomyStructure. With tube radii of about
    ///    2 mm (duct) and 1.25 mm (artery) and the hook probe at 1.5 mm, a patch can be removed with
    ///    the hook tip 3 to 7.5 mm from the centreline, clear of the tube.
    ///  - Plate: at PlateU along the rest-pose fundus-to-neck axis (the neck-side third), on the
    ///    gallbladder capsule surface point nearest the liver found by 64 rays; children of
    ///    scene.GallbladderBody, so they follow retraction.
    ///
    /// Removal: while a task runs, the gallbladder is retracted (Retraction.IsRetracted) and the
    /// hook is shown and energised, every live patch whose centre is within PatchRadius + the hook's
    /// TipRadius of the hook tip gains dwell (unscaled seconds). At PatchDwellS the patch is removed
    /// at once (trigger off, counts drop) and its visual shrinks to nothing over FadeS, then the patch
    /// GameObject is deactivated. Dwell never decays. Several patches inside reach gain dwell together.
    ///
    /// Steps, through CholeCvsTask.Complete only: clear_triangle when every triangle patch is removed,
    /// expose_cystic_plate when every plate patch is removed. No other event is written (the hook
    /// itself writes critical_contact).
    ///
    /// Patch colliders are triggers, so ContactProbe and the tools never report a patch as contact.
    /// A part that casts through triggers asks IsLivePatchCollider.
    ///
    /// Every number here is a tunable simulation parameter, not a clinical threshold or a technique
    /// standard. Change the tuning fields before the scene is built. Clinical background and its
    /// sources: unity/docs/chole-steps.md (no clinical claim is made in this file).
    /// Registers itself and is on by default; "-noCholeSteps" on the command line leaves it out.
    /// </summary>
    public sealed class DissectionPatches : ICholePart
    {
        /// <summary>Which patch set a patch belongs to.</summary>
        public enum Group { Triangle, Plate }

        // ---- tuning (simulation parameters; read in Build, PatchRadius, PatchDwellS and FadeS also in Tick) ----
        /// <summary>Patch radius, meters: trigger sphere radius and visual half-width.</summary>
        public float PatchRadius = 0.006f;
        /// <summary>Energised hook contact that removes a patch, seconds in total.</summary>
        public float PatchDwellS = 1.5f;
        /// <summary>Time a removed patch's visual takes to shrink away, seconds.</summary>
        public float FadeS = 0.3f;
        /// <summary>Triangle patch positions along each cystic tube, TubeModel parameter s (0 = gallbladder end).</summary>
        public float[] TriangleS = { 0.3f, 0.5f, 0.7f };
        /// <summary>Plate patch positions along the rest-pose long axis, 0 = fundus end, 1 = neck end.</summary>
        public float[] PlateU = { 0.72f, 0.82f, 0.92f };
        /// <summary>Longest search ray from the long axis toward the liver when placing a plate patch, meters.</summary>
        public float PlateSearchM = 0.04f;
        /// <summary>Visual colour of triangle patches.</summary>
        public Color TriangleColor = new Color(0.95f, 0.86f, 0.45f);
        /// <summary>Visual colour of plate patches.</summary>
        public Color PlateColor = new Color(0.85f, 0.74f, 0.50f);

        // ---- read access for other parts ----
        public int TriangleTotal { get { return _triangleTotal; } }
        public int TriangleRemaining { get { return _triangleRemaining; } }
        public int PlateTotal { get { return _plateTotal; } }
        public int PlateRemaining { get { return _plateRemaining; } }
        /// <summary>At least one triangle patch was built and none is left.</summary>
        public bool TriangleCleared { get { return _triangleTotal > 0 && _triangleRemaining == 0; } }
        /// <summary>At least one plate patch was built and none is left.</summary>
        public bool PlateExposed { get { return _plateTotal > 0 && _plateRemaining == 0; } }
        /// <summary>Number of patches. Order: triangle patches (cystic_duct, then cystic_artery), then plate patches.</summary>
        public int PatchCount { get { return _patches.Count; } }

        /// <summary>Group of patch i (Triangle for an index out of range).</summary>
        public Group GroupOf(int i) { Patch p = At(i); return p != null ? p.Kind : Group.Triangle; }
        /// <summary>Patch i is still in place (false for an index out of range).</summary>
        public bool IsLive(int i) { Patch p = At(i); return p != null && p.Live; }
        /// <summary>Centre of patch i, world meters, now (plate patches follow retraction). Zero for an index out of range.</summary>
        public Vector3 PatchCentre(int i) { Patch p = At(i); return p != null && p.Go != null ? p.Go.transform.position : Vector3.zero; }
        /// <summary>Energised hook contact patch i has gained, seconds (0 for an index out of range).</summary>
        public float Dwell(int i) { Patch p = At(i); return p != null ? p.DwellS : 0f; }
        /// <summary>Structure ID of the tube a triangle patch covers; null for a plate patch or an index out of range.</summary>
        public string CoveredTubeId(int i) { Patch p = At(i); return p != null && p.Kind == Group.Triangle ? p.TubeId : null; }

        /// <summary>True only for the trigger collider of one of this part's patches while that patch is live.</summary>
        public bool IsLivePatchCollider(Collider c)
        {
            if (c == null) return false;
            for (int i = 0; i < _patches.Count; i++)
            {
                Patch p = _patches[i];
                if (p.Live && p.Trigger != null && ReferenceEquals(p.Trigger, c)) return true;
            }
            return false;
        }

        // ---- registration ----
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register() { if (RepoPaths.HasFlag("-noCholeSteps")) return; CholeCvsTask.RegisterPart(Create); }
        static ICholePart Create() { return new DissectionPatches(); }

        // ---- state ----
        sealed class Patch
        {
            public Group Kind;
            public string TubeId;          // triangle patches only
            public GameObject Go;          // carries the trigger
            public SphereCollider Trigger;
            public Transform Visual;
            public Vector3 VisualScale;    // local scale right after Build
            public Material Material;      // instance made by Renderer.material
            public bool Live;
            public float DwellS;
            public bool Fading;
            public float FadeT;
        }

        const string Tag = "[DissectionPatches] ";
        const int SearchRays = 64;
        const float NoHitStepM = 0.02f; // plate fallback: this far from the axis toward the liver bounds centre
        static readonly Vector3[] SearchDirs = FibonacciSphere(SearchRays);

        CholeScene _scene;
        CholeCvsTask _task;
        GameObject _root;
        readonly List<Patch> _patches = new List<Patch>();
        int _triangleTotal, _triangleRemaining, _plateTotal, _plateRemaining;

        string _hud;
        int _hudTri = -1, _hudTriTotal = -1, _hudPlate = -1, _hudPlateTotal = -1;
        float _hudDwell = -1f;

        // ------------------------------------------------------------------------------------------
        // ICholePart

        /// <summary>Builds 6 triangle and 3 plate patches (with the default tuning) at rest.</summary>
        public void Build(CholeScene scene, CholeCvsTask task)
        {
            DestroyAll();
            if (scene == null || task == null)
            {
                Debug.LogError(Tag + "built without a scene or task; no patches.");
                _scene = null;
                _task = null;
                return;
            }
            _scene = scene;
            _task = task;
            Physics.SyncTransforms();

            _root = new GameObject("CholeDissectionPatches");
            _root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _root.transform.localScale = Vector3.one;

            AddTriangleChain(scene.CysticDuct, CholeConfig.CysticDuct);
            AddTriangleChain(scene.CysticArtery, CholeConfig.CysticArtery);
            AddPlatePatches();
            Recount();
            Physics.SyncTransforms(); // the new triggers are where they are drawn for other parts' queries this frame
            LogBuild();
        }

        /// <summary>Back to the state right after Build: every patch live, no dwell, visuals full size.</summary>
        public void ResetPart()
        {
            for (int i = 0; i < _patches.Count; i++)
            {
                Patch p = _patches[i];
                p.Live = true;
                p.DwellS = 0f;
                p.Fading = false;
                p.FadeT = 0f;
                if (p.Go != null && !p.Go.activeSelf) p.Go.SetActive(true);
                if (p.Trigger != null) p.Trigger.enabled = true;
                if (p.Visual != null) p.Visual.localScale = p.VisualScale;
            }
            Recount();
        }

        /// <summary>Fades, hook dwell (only while a task runs) and the two steps.</summary>
        public void Tick(float dt)
        {
            if (_scene == null || _task == null) return;
            dt = Mathf.Clamp(dt, 0f, CvsProxies.MaxStepS); // a hitch does not count as hook dwell

            AdvanceFades(dt);
            if (!_task.Running) return;

            InstrumentRack rack = InstrumentRack.Instance;
            InstrumentBase hook = rack != null ? rack.Get(Ids.Hook) : null;
            if (hook != null && hook.Visible && hook.gameObject.activeInHierarchy)
            {
                Hook h = hook as Hook;
                bool energised = h != null ? h.Energised : hook.ActionHeld;
                bool retracted = _task.Retraction != null && _task.Retraction.IsRetracted;
                if (energised && retracted)
                {
                    Vector3 tip = hook.TipPosition;
                    float reach = PatchRadius + hook.TipRadius;
                    for (int i = 0; i < _patches.Count; i++)
                    {
                        Patch p = _patches[i];
                        if (!p.Live || p.Go == null) continue;
                        if ((p.Go.transform.position - tip).magnitude > reach) continue;
                        p.DwellS += dt;
                        if (p.DwellS >= PatchDwellS) Remove(i);
                    }
                }
            }

            if (TriangleCleared) _task.Complete(CholeSteps.ClearTriangle);
            if (PlateExposed) _task.Complete(CholeSteps.ExposeCysticPlate);
        }

        /// <summary>Destroys the root (triangle patches) and every plate patch under the gallbladder.</summary>
        public void Dispose()
        {
            DestroyAll();
            _scene = null;
            _task = null;
        }

        /// <summary>Practice mode only: patch counts and the simulation rule. Null in assessed mode.</summary>
        public string HudText
        {
            get
            {
                if (_scene == null || _task == null || _task.Mode != Ids.ModePractice) return null;
                if (_hud == null || _hudTri != _triangleRemaining || _hudTriTotal != _triangleTotal
                    || _hudPlate != _plateRemaining || _hudPlateTotal != _plateTotal || _hudDwell != PatchDwellS)
                {
                    CultureInfo inv = CultureInfo.InvariantCulture;
                    _hudTri = _triangleRemaining;
                    _hudTriTotal = _triangleTotal;
                    _hudPlate = _plateRemaining;
                    _hudPlateTotal = _plateTotal;
                    _hudDwell = PatchDwellS;
                    _hud = "Simulated covering tissue (yellow, B-made, not from the scan): hepatocystic triangle "
                         + _triangleRemaining.ToString(inv) + " of " + _triangleTotal.ToString(inv) + " left, gallbladder neck plate "
                         + _plateRemaining.ToString(inv) + " of " + _plateTotal.ToString(inv) + " left.\n"
                         + "Energised hook removes a patch after " + PatchDwellS.ToString("0.##", inv)
                         + " s of contact in total while the gallbladder is retracted (simulation rule, not a technique standard).";
                }
                return _hud;
            }
        }

        // ------------------------------------------------------------------------------------------
        // Build helpers

        void AddTriangleChain(TubeModel tube, string expectedId)
        {
            if (tube == null)
            {
                Debug.LogWarning(Tag + "no " + expectedId + " tube; its triangle patches are left out.");
                return;
            }
            string id = !string.IsNullOrEmpty(tube.Id) ? tube.Id : expectedId;
            float[] ss = TriangleS ?? new float[0];
            for (int k = 0; k < ss.Length; k++)
            {
                float s = Mathf.Clamp01(ss[k]);
                Vector3 centre = tube.PointAt(s);
                Vector3 tangent = tube.TangentAt(s);
                Quaternion rot = tangent.sqrMagnitude > 1e-12f ? Quaternion.LookRotation(tangent.normalized) : Quaternion.identity;

                var go = new GameObject("Patch_triangle_" + id + "_" + k.ToString(CultureInfo.InvariantCulture));
                go.transform.SetParent(_root.transform, false);
                go.transform.position = centre;
                // Flattened along the tube: 2r across, 1.2r along the centreline.
                _patches.Add(MakePatch(go, Group.Triangle, id, rot, new Vector3(2f, 2f, 1.2f) * PatchRadius, TriangleColor));
            }
        }

        void AddPlatePatches()
        {
            CholeScene scene = _scene;
            float[] us = PlateU ?? new float[0];
            if (us.Length == 0) return;

            var liver = new List<Collider>();
            if (scene.Liver != null)
                foreach (Collider lc in scene.Liver.GetComponentsInChildren<Collider>())
                    if (lc != null && lc.enabled && !lc.isTrigger) liver.Add(lc);

            Transform body = scene.GallbladderBody;
            IReadOnlyList<CapsuleCollider> caps = scene.GallbladderCapsules;
            int fallbacks = 0;
            int noCapsule = 0;

            for (int k = 0; k < us.Length; k++)
            {
                // Rest-pose values: Build runs before any retraction.
                Vector3 a = Vector3.Lerp(scene.FundusEnd, scene.NeckEnd, Mathf.Clamp01(us[k]));

                Vector3 h;
                if (!NearestLiverHit(a, liver, out h))
                {
                    fallbacks++;
                    Vector3 toLiver = scene.Liver != null ? scene.Liver.WorldBounds.center - a : Vector3.zero;
                    if (toLiver.sqrMagnitude < 1e-12f) toLiver = Vector3.up;
                    h = a + toLiver.normalized * NoHitStepM;
                }

                // Nearest gallbladder capsule surface point to the liver point.
                Vector3 c = h;
                float best = float.MaxValue;
                bool any = false;
                for (int j = 0; caps != null && j < caps.Count; j++)
                {
                    CapsuleCollider cap = caps[j];
                    if (cap == null) continue;
                    Vector3 q = cap.ClosestPoint(h);
                    float d = (q - h).sqrMagnitude;
                    if (d < best) { best = d; c = q; any = true; }
                }
                if (!any) noCapsule++;

                Vector3 n = h - c;
                if (n.sqrMagnitude < 1e-12f) n = h - a; // the liver point lies inside a capsule
                if (n.sqrMagnitude < 1e-12f) n = Vector3.up;

                var go = new GameObject("Patch_plate_" + k.ToString(CultureInfo.InvariantCulture));
                go.transform.SetPositionAndRotation(c, Quaternion.identity);
                go.transform.SetParent(body != null ? body : _root.transform, true);
                // Flattened along the surface normal: 2r across, 0.8r thick.
                _patches.Add(MakePatch(go, Group.Plate, null, Quaternion.LookRotation(n.normalized), new Vector3(2f, 2f, 0.8f) * PatchRadius, PlateColor));
            }

            if (fallbacks > 0)
                Debug.LogWarning(Tag + fallbacks.ToString(CultureInfo.InvariantCulture) + " of " + us.Length.ToString(CultureInfo.InvariantCulture)
                               + " plate patch(es) found no liver surface within " + PlateSearchM.ToString("F3", CultureInfo.InvariantCulture)
                               + " m of the long axis; placed toward the liver bounds centre instead. Check them in Play mode.");
            if (noCapsule > 0)
                Debug.LogWarning(Tag + "no gallbladder capsule to place " + noCapsule.ToString(CultureInfo.InvariantCulture) + " plate patch(es) on; they sit on the liver point.");
            if (body == null)
                Debug.LogWarning(Tag + "no GallbladderBody; plate patches will not follow retraction.");
        }

        // The nearest front-face hit on any liver collider from a, over SearchDirs, within PlateSearchM.
        bool NearestLiverHit(Vector3 a, List<Collider> liver, out Vector3 h)
        {
            h = a;
            float best = float.MaxValue;
            bool found = false;
            float len = Mathf.Max(1e-4f, PlateSearchM);
            for (int d = 0; d < SearchDirs.Length; d++)
            {
                var ray = new Ray(a, SearchDirs[d]);
                for (int i = 0; i < liver.Count; i++)
                {
                    Collider c = liver[i];
                    if (c == null) continue;
                    RaycastHit hit;
                    if (c.Raycast(ray, out hit, len) && hit.distance < best)
                    {
                        best = hit.distance;
                        h = hit.point;
                        found = true;
                    }
                }
            }
            return found;
        }

        // A patch: trigger sphere on go, and a primitive sphere child as its visual (collider removed).
        // visualRotation is world; visualWorldSize is the visual's world size along its own axes.
        Patch MakePatch(GameObject go, Group kind, string tubeId, Quaternion visualRotation, Vector3 visualWorldSize, Color color)
        {
            var p = new Patch();
            p.Kind = kind;
            p.TubeId = tubeId;
            p.Go = go;
            p.Live = true;

            float scale = Mathf.Max(1e-6f, Mathf.Abs(go.transform.lossyScale.x)); // same handling as CholeScene.AddCapsule
            SphereCollider trigger = go.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.center = Vector3.zero;
            trigger.radius = PatchRadius / scale;
            p.Trigger = trigger;

            GameObject vis = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            vis.name = "Visual";
            Collider solid = vis.GetComponent<Collider>();
            if (solid != null)
            {
                solid.enabled = false;            // off now: Destroy only takes effect at the end of the frame
                UnityEngine.Object.Destroy(solid);
            }
            vis.transform.SetParent(go.transform, false);
            vis.transform.localPosition = Vector3.zero;
            vis.transform.rotation = visualRotation;
            vis.transform.localScale = visualWorldSize / scale;
            Renderer rend = vis.GetComponent<Renderer>();
            if (rend != null)
            {
                Material m = rend.material;
                m.color = color;
                p.Material = m;
            }
            p.Visual = vis.transform;
            p.VisualScale = vis.transform.localScale;
            return p;
        }

        void LogBuild()
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            Vector3 cam = _scene.TaskCamera != null ? _scene.TaskCamera.transform.position : _scene.CameraPosition;
            int seen = 0;
            var plates = new List<string>();
            for (int i = 0; i < _patches.Count; i++)
            {
                Patch p = _patches[i];
                Vector3 centre = PatchCentre(i);
                if (p.Kind == Group.Plate)
                    plates.Add("(" + centre.x.ToString("F4", inv) + ", " + centre.y.ToString("F4", inv) + ", " + centre.z.ToString("F4", inv) + ")");
                // Diagnostic only: the patch surface point facing the camera, solid colliders only.
                Vector3 toCam = cam - centre;
                Vector3 surface = toCam.sqrMagnitude > 1e-12f ? centre + toCam.normalized * PatchRadius : centre;
                RaycastHit hit;
                if (!Physics.Linecast(cam, surface, out hit, ~0, QueryTriggerInteraction.Ignore)) seen++;
            }
            Debug.Log(Tag + _triangleTotal.ToString(inv) + " triangle + " + _plateTotal.ToString(inv)
                    + " plate patches (simulated covering tissue, B-made, not from the scan). Plate centres: "
                    + (plates.Count > 0 ? string.Join(", ", plates.ToArray()) : "none")
                    + ". Camera sees " + seen.ToString(inv) + " of " + _patches.Count.ToString(inv)
                    + " patch surfaces at rest (diagnostic only).");
        }

        static Vector3[] FibonacciSphere(int n)
        {
            var dirs = new Vector3[n];
            float golden = Mathf.PI * (3f - Mathf.Sqrt(5f));
            for (int i = 0; i < n; i++)
            {
                float y = 1f - 2f * (i + 0.5f) / n;
                float r = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
                float phi = golden * i;
                dirs[i] = new Vector3(Mathf.Cos(phi) * r, y, Mathf.Sin(phi) * r);
            }
            return dirs;
        }

        // ------------------------------------------------------------------------------------------
        // Tick helpers

        void Remove(int i)
        {
            Patch p = _patches[i];
            p.Live = false;
            if (p.Trigger != null) p.Trigger.enabled = false;
            p.Fading = true;
            p.FadeT = 0f;
            Recount();

            TelemetryHub hub = TelemetryHub.Instance;
            string t = hub != null ? hub.TaskTime.ToString("F2", CultureInfo.InvariantCulture) : "?";
            int left = p.Kind == Group.Triangle ? _triangleRemaining : _plateRemaining;
            Debug.Log(Tag + "removed " + (p.Go != null ? p.Go.name : "patch " + i.ToString(CultureInfo.InvariantCulture))
                    + " at t=" + t + " s (" + left.ToString(CultureInfo.InvariantCulture) + " "
                    + (p.Kind == Group.Triangle ? "triangle" : "plate") + " patch(es) left)");
        }

        void AdvanceFades(float dt)
        {
            for (int i = 0; i < _patches.Count; i++)
            {
                Patch p = _patches[i];
                if (!p.Fading) continue;
                p.FadeT += dt;
                float f = FadeS > 0f ? 1f - p.FadeT / FadeS : 0f;
                if (f <= 0f)
                {
                    p.Fading = false;
                    if (p.Visual != null) p.Visual.localScale = Vector3.zero;
                    if (p.Go != null) p.Go.SetActive(false);
                }
                else if (p.Visual != null)
                {
                    p.Visual.localScale = p.VisualScale * f;
                }
            }
        }

        void Recount()
        {
            _triangleTotal = _triangleRemaining = _plateTotal = _plateRemaining = 0;
            for (int i = 0; i < _patches.Count; i++)
            {
                Patch p = _patches[i];
                if (p.Kind == Group.Triangle)
                {
                    _triangleTotal++;
                    if (p.Live) _triangleRemaining++;
                }
                else
                {
                    _plateTotal++;
                    if (p.Live) _plateRemaining++;
                }
            }
        }

        Patch At(int i)
        {
            return i >= 0 && i < _patches.Count ? _patches[i] : null;
        }

        // Every patch GameObject and material this part made. Deactivated first, since Destroy is
        // deferred to the end of the frame and queries this frame must not see the triggers.
        void DestroyAll()
        {
            Transform rootT = _root != null ? _root.transform : null;
            for (int i = 0; i < _patches.Count; i++)
            {
                Patch p = _patches[i];
                if (p.Trigger != null) p.Trigger.enabled = false;
                if (p.Material != null) UnityEngine.Object.Destroy(p.Material);
                // Triangle patches go with the root; plate patches live under the gallbladder.
                if (p.Go != null && (rootT == null || !p.Go.transform.IsChildOf(rootT)))
                {
                    p.Go.SetActive(false);
                    UnityEngine.Object.Destroy(p.Go);
                }
            }
            if (_root != null)
            {
                _root.SetActive(false);
                UnityEngine.Object.Destroy(_root);
            }
            _root = null;
            _patches.Clear();
            Recount();
            _hud = null;
        }
    }
}
