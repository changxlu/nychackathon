using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;

namespace SurgSim.Room
{
    /// <summary>
    /// Puts an operating room around a loaded case (contracts/environment.md): "-site &lt;site_id&gt;" on the command line.
    /// Without the switch nothing happens. Display only: no colliders, no AnatomyStructure, no telemetry, no scoring.
    ///
    /// For every loaded CaseLoader it adds one child, "SiteRoom_&lt;site_id&gt;", in case space (the case keeps its frame,
    /// so cameras, reach boxes and sight lines are unchanged). The child holds:
    ///   - the room's environment.glb (RoomFiles.Load picks sites/&lt;id&gt; first, then assets/environments/&lt;id&gt;);
    ///   - assets/props/operating_table (its own manifest: patient_surface_y_m, head_direction +Z);
    ///   - the case's display-only "surfaces" (the patient's skin, Contract 1), drawn with back faces culled so the
    ///     laparoscope inside the abdomen still sees the anatomy.
    /// Placement: the room and table frame has +Y up and the table's head toward +Z, origin on the floor under the table
    /// (both contracts). Up maps to the case's anterior (-Z) and head to superior (+Y); the table's patient surface sits on
    /// the case's back plane (back_z_m of its body surface, else the deepest structure bound plus FallbackBackMarginM).
    /// The credit and the "scale not measured" note are shown on screen while a room is shown.
    ///
    /// Runtime control (Dextra shell): Use(siteId) turns a room on without the switch (or swaps to another site),
    /// SetVisible(false) hides every placed room and stops new placements until SetVisible(true). Visible says which.
    /// </summary>
    public sealed class SiteRoomStage : MonoBehaviour
    {
        public const string Switch = "-site";
        /// <summary>Used when a case has no body surface: its back plane is this far behind its deepest structure, meters.</summary>
        public const float FallbackBackMarginM = 0.08f;
        const float ScanIntervalS = 0.5f;

        /// <summary>The site_id from the command line, or null.</summary>
        public string SiteId { get; private set; }
        /// <summary>Last error, or null.</summary>
        public string Error { get; private set; }
        /// <summary>Rooms placed so far, by case root.</summary>
        public readonly Dictionary<CaseLoader, Transform> Placed = new Dictionary<CaseLoader, Transform>();
        /// <summary>The room that passed RoomFiles' checks, or null.</summary>
        public SiteRoom Room { get; private set; }
        public static SiteRoomStage Instance { get; private set; }
        /// <summary>False after SetVisible(false): placed rooms are hidden and no new ones are placed.</summary>
        public bool Visible { get; private set; } = true;

        readonly HashSet<CaseLoader> _busy = new HashSet<CaseLoader>();
        readonly List<GltfImport> _imports = new List<GltfImport>();
        float _nextScan;
        int _generation; // bumped when the site changes, so a placement still loading for the old site is dropped
        Material _skin;
        GUIStyle _label;

        void Awake()
        {
            Instance = this;
            string site = RepoPaths.Arg(Switch);
            if (site == null) { enabled = false; return; }
            LoadSite(site);
        }

        /// <summary>
        /// Turns the room of siteId on at runtime, without "-site" on the command line: uses the scene's stage, or adds
        /// one. Same checks as the switch (RoomFiles.Load). True when the room loaded; it is placed around every loaded case
        /// within half a second and is made visible.
        /// </summary>
        public static bool Use(string siteId)
        {
            SiteRoomStage stage = Instance;
            if (stage == null) stage = new GameObject("SiteRoomStage").AddComponent<SiteRoomStage>();
            return stage.LoadSite(siteId);
        }

        /// <summary>
        /// Loads siteId into this stage. The same site again only makes it visible. Another site removes the rooms
        /// placed for the old one first. On failure the stage is disabled, Room is null and Error says why.
        /// </summary>
        public bool LoadSite(string siteId)
        {
            if (string.IsNullOrEmpty(siteId)) { Fail("no site_id given"); return false; }
            if (Room != null && siteId == SiteId) { SetVisible(true); enabled = true; return true; }
            ClearPlaced();
            SiteId = siteId;
            Room = null;
            string reason;
            SiteRoom room;
            RoomFileStatus st = RoomFiles.Load(SiteId, out room, out reason);
            if (st != RoomFileStatus.Ok) { Fail("site '" + SiteId + "': " + st + ": " + reason); enabled = false; return false; }
            Room = room;
            Error = null;
            Visible = true;
            _nextScan = 0f;
            enabled = true;
            Debug.Log("[SiteRoomStage] site " + SiteId + " from " + room.Dir + (room.FromPrivateScan ? " (private scan)" : "")
                      + ", " + (room.Manifest != null ? room.Manifest.triangles : 0) + " triangles");
            return true;
        }

        /// <summary>Shows or hides every placed room (with its table and the patient's skin). Hidden: nothing new is placed.</summary>
        public void SetVisible(bool visible)
        {
            Visible = visible;
            foreach (KeyValuePair<CaseLoader, Transform> kv in Placed)
                if (kv.Value != null) kv.Value.gameObject.SetActive(visible);
            if (visible) _nextScan = 0f;
        }

        void ClearPlaced()
        {
            _generation++;
            foreach (KeyValuePair<CaseLoader, Transform> kv in Placed)
                if (kv.Value != null) Destroy(kv.Value.gameObject);
            Placed.Clear();
            _busy.Clear();
        }

        /// <summary>Turns the room on without the command-line switch (DemoFlow). False when the site cannot be loaded.</summary>
        public bool Open(string siteId)
        {
            if (Room != null) return true;
            string reason;
            SiteRoom room;
            RoomFileStatus st = RoomFiles.Load(siteId, out room, out reason);
            if (st != RoomFileStatus.Ok) { Fail("site '" + siteId + "': " + st + ": " + reason); return false; }
            SiteId = siteId;
            Room = room;
            enabled = true;
            return true;
        }

        void Update()
        {
            if (Room == null || !Visible || Time.unscaledTime < _nextScan) return;
            _nextScan = Time.unscaledTime + ScanIntervalS;
            foreach (CaseLoader c in FindObjectsByType<CaseLoader>(FindObjectsSortMode.None))
            {
                if (c == null || !c.Loaded || _busy.Contains(c)) continue;
                if (Placed.TryGetValue(c, out Transform t) && t != null) continue;
                _busy.Add(c);
                _ = PlaceAsync(c);
            }
        }

        async Task PlaceAsync(CaseLoader c)
        {
            int generation = _generation;
            try
            {
                var root = new GameObject("SiteRoom_" + SiteId).transform;
                root.SetParent(c.transform, false);
                float back = BackPlane(c, out GameObject[] surfaces);
                // Room and table frame: +Y up -> case anterior (-Z); +Z (table head) -> case superior (+Y).
                var frame = new GameObject("RoomFrame").transform;
                frame.SetParent(root, false);
                frame.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.back);

                float surfaceY = 0.8f;
                string tableDir = Path.Combine(CaseLoader.AssetsRoot ?? "", "props", "operating_table");
                TableManifest tm = ReadTable(tableDir);
                if (tm != null && tm.patient_surface_y_m > 0f) surfaceY = tm.patient_surface_y_m;
                frame.localPosition = new Vector3(0f, 0f, back + surfaceY);

                int tris = 0;
                tris += await Import(Room.GlbPath, frame, "room");
                if (tm != null) tris += await Import(Path.Combine(tableDir, tm.mesh), frame, "operating_table");
                if (this == null || c == null) return;
                if (generation != _generation)
                {
                    // The site changed while this one loaded: drop it, the new site places its own.
                    foreach (GameObject s in surfaces) if (s != null) Destroy(s);
                    if (root != null) Destroy(root.gameObject);
                    return;
                }
                foreach (GameObject s in surfaces) if (s != null) { s.transform.SetParent(root, true); }
                StripColliders(root);
                Placed[c] = root;
                root.gameObject.SetActive(Visible);
                Debug.Log("[SiteRoomStage] placed " + SiteId + " around " + c.CaseId + ": back plane z=" + F(back)
                          + " m, table surface " + F(surfaceY) + " m, room+table " + tris + " triangles, case " + c.Triangles
                          + (tris + c.Triangles > 100000 ? " (over the 100k budget)" : ""));
            }
            catch (Exception e) { Fail("placing room around " + (c != null ? c.CaseId : "?") + " threw: " + e); }
            finally { if (generation == _generation) _busy.Remove(c); }
        }

        // Case back plane (case-space z, +Z posterior) and the case's display-only surfaces, loaded here.
        float BackPlane(CaseLoader c, out GameObject[] surfaces)
        {
            var list = new List<GameObject>();
            float back = float.NaN;
            try
            {
                string dir = Path.Combine(CaseLoader.AssetsRoot ?? "", c.CaseId ?? "");
                string json = File.ReadAllText(Path.Combine(dir, "manifest.json"));
                CaseSurfaces m = JsonUtility.FromJson<CaseSurfaces>(json);
                if (m != null && m.surfaces != null)
                    foreach (Surface s in m.surfaces)
                    {
                        if (s == null || string.IsNullOrEmpty(s.mesh)) continue;
                        if (s.back_z_m > 0f && float.IsNaN(back)) back = s.back_z_m;
                        string full = Path.GetFullPath(Path.Combine(dir, s.mesh));
                        if (!full.StartsWith(Path.GetFullPath(dir) + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(full)) continue;
                        var go = new GameObject("surface_" + s.id);
                        go.transform.SetParent(c.transform, false);
                        list.Add(go);
                        _ = ImportSkin(full, go.transform);
                    }
            }
            catch (Exception e) { Debug.LogWarning("[SiteRoomStage] reading surfaces of " + c.CaseId + ": " + e.Message); }
            if (float.IsNaN(back))
            {
                float deepest = float.NegativeInfinity;
                foreach (AnatomyStructure st in c.Structures) if (st != null) deepest = Mathf.Max(deepest, st.WorldBounds.max.z - c.transform.position.z);
                back = (float.IsInfinity(deepest) ? 0f : deepest) + FallbackBackMarginM;
            }
            surfaces = list.ToArray();
            return back;
        }

        async Task ImportSkin(string path, Transform parent)
        {
            await Import(path, parent, null);
            if (parent == null) return;
            if (_skin == null)
            {
                GameObject probe = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _skin = new Material(probe.GetComponent<Renderer>().sharedMaterial) { name = "PatientSkin" };
                Destroy(probe);
                _skin.color = new Color(0.86f, 0.70f, 0.60f, 1f); // display only
            }
            foreach (Renderer r in parent.GetComponentsInChildren<Renderer>(true))
            {
                var mats = new Material[r.sharedMaterials.Length == 0 ? 1 : r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = _skin; // Standard culls back faces: invisible from inside
                r.sharedMaterials = mats;
            }
            StripColliders(parent);
        }

        async Task<int> Import(string path, Transform parent, string name)
        {
            var import = new GltfImport();
            _imports.Add(import);
            if (!await import.LoadFile(path)) { Fail("glTFast could not read " + path); return 0; }
            if (this == null || parent == null) return 0;
            Transform host = parent;
            if (name != null) { host = new GameObject(name).transform; host.SetParent(parent, false); }
            if (!await import.InstantiateMainSceneAsync(host)) { Fail("glTFast could not instantiate " + path); return 0; }
            int tris = 0;
            foreach (MeshFilter mf in host.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh != null) for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) tris += (int)(mf.sharedMesh.GetIndexCount(s) / 3);
            return tris;
        }

        static void StripColliders(Transform t)
        {
            foreach (Collider col in t.GetComponentsInChildren<Collider>(true)) Destroy(col);
        }

        static TableManifest ReadTable(string dir)
        {
            try
            {
                string p = Path.Combine(dir, "manifest.json");
                if (!File.Exists(p)) return null;
                TableManifest m = JsonUtility.FromJson<TableManifest>(File.ReadAllText(p));
                if (m == null || string.IsNullOrEmpty(m.mesh) || m.mesh.Contains("..") || !File.Exists(Path.Combine(dir, m.mesh))) return null;
                return m;
            }
            catch (Exception) { return null; }
        }

        void Fail(string message)
        {
            Error = message;
            Debug.LogError("[SiteRoomStage] " + message);
        }

        void OnGUI()
        {
            if (Room == null || Placed.Count == 0 || !Visible || DesktopInput.LegacyGuiHidden) return;
            string notice = Room.Notice;
            if (string.IsNullOrEmpty(notice)) return;
            if (_label == null) _label = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true };
            GUI.Label(new Rect(8, Screen.height - 44, Mathf.Min(720, Screen.width - 16), 40), notice, _label);
        }

        void OnDestroy()
        {
            foreach (GltfImport i in _imports) i.Dispose();
            _imports.Clear();
            if (Instance == this) Instance = null;
        }

        static string F(float v) { return v.ToString("F3", CultureInfo.InvariantCulture); }

        [Serializable] class TableManifest { public int schema_version; public string mesh; public float patient_surface_y_m; public string head_direction; }
        [Serializable] class Surface { public string id; public string mesh; public string origin; public float back_z_m; }
        [Serializable] class CaseSurfaces { public Surface[] surfaces; }
    }
}
