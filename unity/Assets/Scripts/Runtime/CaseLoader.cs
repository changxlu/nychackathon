using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Loads one case from A's asset bundle (Contract 1): reads assets/&lt;case_id&gt;/manifest.json and
    /// imports each structure's GLB with glTFast at runtime. Nothing is copied into the Unity project,
    /// so A's folder stays the single source.
    ///
    /// Space (AGENTS.md 2.1): A exports plain glTF in meters, +Y up, glTF +X = patient right.
    /// glTFast converts right-handed glTF to left-handed Unity by negating X and nothing else, so in
    /// Unity world space +X is the patient's LEFT, +Y is superior and +Z is posterior. This loader
    /// applies no extra flip, rotation or scale.
    ///
    /// Any manifest problem fails the whole load with an error (never a silent skip), because a
    /// structure that is missing or misnamed here would be missing from telemetry and scoring too.
    /// </summary>
    public class CaseLoader : MonoBehaviour
    {
        public const int SchemaVersion = 1;

        [Serializable]
        class ManifestStructure
        {
            public string id;
            public string mesh;
            public bool critical;
            public string tissue;
            public string origin;
        }

        [Serializable]
        class Manifest
        {
            public int schema_version;
            public string case_id;
            public string source;
            public string modality;
            public ManifestStructure[] structures;
        }

        static readonly string[] Tissues = { "soft", "duct", "vessel", "bone", "rigid" };
        static readonly string[] Origins = { "auto", "hand_modeled" };

        public string CaseId { get; private set; }
        public string Source { get; private set; }
        public string Modality { get; private set; }
        public bool Loaded { get; private set; }
        /// <summary>Why the last load failed, or null.</summary>
        public string Error { get; private set; }
        /// <summary>False: a failed load only sets Error, so the caller can report it once in its own words.</summary>
        public bool LogErrors = true;
        public int Triangles { get; private set; }
        public readonly List<AnatomyStructure> Structures = new List<AnatomyStructure>();

        readonly List<GltfImport> _imports = new List<GltfImport>(); // own the meshes; disposed with this component
        static Material _defaultMaterial;

        /// <summary>&lt;repo&gt;/assets, or null when the repo root is not found.</summary>
        public static string AssetsRoot
        {
            get
            {
                string overrideDir = RepoPaths.Arg("-assetsDir");
                if (!string.IsNullOrEmpty(overrideDir)) return overrideDir;
                string root = RepoPaths.RepoRoot;
                return root != null ? Path.Combine(root, "assets") : null;
            }
        }

        /// <summary>Case IDs that have a manifest.json, sorted.</summary>
        public static string[] ListCases()
        {
            var found = new List<string>();
            try
            {
                string root = AssetsRoot;
                if (root != null && Directory.Exists(root))
                {
                    foreach (string dir in Directory.GetDirectories(root))
                        if (File.Exists(Path.Combine(dir, "manifest.json"))) found.Add(Path.GetFileName(dir));
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CaseLoader] could not list cases: " + e.Message);
            }
            found.Sort(StringComparer.Ordinal);
            return found.ToArray();
        }

        public AnatomyStructure Find(string structureId)
        {
            for (int i = 0; i < Structures.Count; i++)
                if (Structures[i] != null && Structures[i].Id == structureId) return Structures[i];
            return null;
        }

        /// <summary>World bounds of all loaded structures.</summary>
        public Bounds WorldBounds()
        {
            bool any = false;
            var b = new Bounds(transform.position, Vector3.zero);
            foreach (AnatomyStructure s in Structures)
            {
                if (s == null) continue;
                if (!any) { b = s.WorldBounds; any = true; }
                else b.Encapsulate(s.WorldBounds);
            }
            return b;
        }

        /// <summary>Loads the case under this GameObject. Returns false and sets Error on any problem.</summary>
        public async Task<bool> LoadAsync(string caseId)
        {
            Loaded = false;
            Error = null;
            try
            {
                string root = AssetsRoot;
                if (root == null) return Fail("repo root not found, so there is no assets folder to read");
                string dir = Path.Combine(root, caseId ?? "");
                string manifestPath = Path.Combine(dir, "manifest.json");
                if (string.IsNullOrEmpty(caseId) || !File.Exists(manifestPath)) return Fail("no manifest at " + manifestPath);

                Manifest m = JsonUtility.FromJson<Manifest>(File.ReadAllText(manifestPath));
                if (m == null) return Fail(manifestPath + " is not a JSON object");
                if (m.schema_version != SchemaVersion)
                    return Fail(manifestPath + " has schema_version " + m.schema_version + ", this build reads " + SchemaVersion + ". Ask A.");
                if (m.case_id != caseId)
                    return Fail(manifestPath + " says case_id '" + m.case_id + "' but sits in folder '" + caseId + "'. Ask A.");
                if (m.structures == null || m.structures.Length == 0) return Fail(manifestPath + " lists no structures");

                // Check every entry before importing anything.
                var seen = new HashSet<string>();
                string dirFull = Path.GetFullPath(dir) + Path.DirectorySeparatorChar;
                var paths = new string[m.structures.Length];
                for (int i = 0; i < m.structures.Length; i++)
                {
                    ManifestStructure s = m.structures[i];
                    if (s == null || string.IsNullOrEmpty(s.id)) return Fail(manifestPath + ": structure " + i + " has no id");
                    // An ID must be usable in an event name, or contact with it could never be reported.
                    if (!Ids.IsValidEvent(Ids.CriticalContact(s.id))) return Fail(manifestPath + ": '" + s.id + "' is not a valid structure ID");
                    if (!seen.Add(s.id)) return Fail(manifestPath + ": structure ID '" + s.id + "' appears twice");
                    if (Array.IndexOf(Tissues, s.tissue) < 0) return Fail(manifestPath + ": '" + s.id + "' has unknown tissue '" + s.tissue + "'");
                    if (Array.IndexOf(Origins, s.origin) < 0) return Fail(manifestPath + ": '" + s.id + "' has unknown origin '" + s.origin + "'");
                    if (string.IsNullOrEmpty(s.mesh)) return Fail(manifestPath + ": '" + s.id + "' has no mesh");

                    // Paths in a manifest are relative to the manifest file and stay inside its folder.
                    string full = Path.GetFullPath(Path.Combine(dir, s.mesh));
                    if (!full.StartsWith(dirFull, StringComparison.Ordinal)) return Fail(manifestPath + ": mesh '" + s.mesh + "' points outside the case folder");
                    if (!File.Exists(full)) return Fail("mesh file missing: " + full);
                    if (IsLfsPointer(full)) return Fail(full + " is a Git LFS pointer, not the mesh. Run 'git lfs pull' in the repo.");
                    paths[i] = full;
                }

                CaseId = m.case_id;
                Source = m.source;
                Modality = m.modality;
                name = "Case_" + caseId;

                for (int i = 0; i < m.structures.Length; i++)
                {
                    ManifestStructure s = m.structures[i];
                    var import = new GltfImport();
                    _imports.Add(import);
                    if (!await import.LoadFile(paths[i])) return Fail("glTFast could not read " + paths[i]);
                    if (this == null) return false; // destroyed while loading (Play stopped)

                    var go = new GameObject(s.id);
                    go.transform.SetParent(transform, false); // identity: no flip, no scale (AGENTS.md 2.1)
                    if (!await import.InstantiateMainSceneAsync(go.transform)) return Fail("glTFast could not instantiate " + paths[i]);
                    if (this == null) return false;

                    var st = go.AddComponent<AnatomyStructure>();
                    st.Id = s.id;
                    st.Critical = s.critical;
                    st.Tissue = s.tissue;
                    st.Origin = s.origin;
                    Dress(st);
                    if (st.Triangles == 0) return Fail(paths[i] + " contains no triangles");
                    Structures.Add(st);
                    Triangles += st.Triangles;
                }

                // AGENTS.md 2.2: whole scene under 100k triangles. A decimates; B does not (4.7).
                if (Triangles > 100000)
                    Debug.LogWarning("[CaseLoader] " + caseId + " has " + Triangles + " triangles, over the 100k budget. Tell A.");

                Loaded = true;
                return true;
            }
            catch (Exception e)
            {
                return Fail("loading " + caseId + " threw: " + e);
            }
        }

        bool Fail(string message)
        {
            Error = message;
            if (LogErrors) Debug.LogError("[CaseLoader] " + message);
            return false;
        }

        static bool IsLfsPointer(string path)
        {
            try
            {
                var info = new FileInfo(path);
                if (info.Length > 1024) return false;
                return File.ReadAllText(path).StartsWith("version https://git-lfs", StringComparison.Ordinal);
            }
            catch (Exception) { return false; }
        }

        // Our own material (no dependency on glTFast shaders being in a build), a static collider per
        // mesh for tool contact, and the world bounds the overlay and camera use.
        void Dress(AnatomyStructure st)
        {
            Material mat = MakeMaterial(st);
            bool any = false;
            var bounds = new Bounds(st.transform.position, Vector3.zero);
            int triangles = 0;
            foreach (MeshFilter mf in st.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = mf.sharedMesh;
                if (mesh == null) continue;
                for (int sub = 0; sub < mesh.subMeshCount; sub++) triangles += (int)(mesh.GetIndexCount(sub) / 3);

                var r = mf.GetComponent<Renderer>();
                if (r != null)
                {
                    var mats = new Material[Mathf.Max(1, mesh.subMeshCount)];
                    for (int k = 0; k < mats.Length; k++) mats[k] = mat;
                    r.sharedMaterials = mats;
                    if (!any) { bounds = r.bounds; any = true; }
                    else bounds.Encapsulate(r.bounds);
                }

                try
                {
                    var col = mf.gameObject.AddComponent<MeshCollider>();
                    col.sharedMesh = mesh; // static, non-convex: anatomy does not move in this build
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[CaseLoader] no collider for '" + st.Id + "': " + e.Message);
                }
            }
            st.WorldBounds = bounds;
            st.Triangles = triangles;
        }

        static Material MakeMaterial(AnatomyStructure st)
        {
            if (_defaultMaterial == null)
            {
                // The built-in default material is always present in the editor and in builds.
                GameObject probe = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _defaultMaterial = probe.GetComponent<Renderer>().sharedMaterial;
                Destroy(probe);
            }
            var mat = new Material(_defaultMaterial);
            mat.name = "Anatomy_" + st.Id;
            mat.color = ColorFor(st);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.45f);
            return mat;
        }

        // Display colours only. They carry no clinical meaning.
        static Color ColorFor(AnatomyStructure st)
        {
            switch (st.Id)
            {
                case "liver": return new Color(0.52f, 0.20f, 0.17f);
                case "gallbladder": return new Color(0.36f, 0.56f, 0.30f);
                case "stomach": return new Color(0.82f, 0.60f, 0.56f);
                case "colon": return new Color(0.70f, 0.50f, 0.40f);
                case "duodenum": return new Color(0.80f, 0.64f, 0.48f);
                case "pancreas": return new Color(0.88f, 0.76f, 0.44f);
                case "portal_vein_and_splenic_vein": return new Color(0.30f, 0.34f, 0.66f);
            }
            switch (st.Tissue)
            {
                case "duct": return new Color(0.80f, 0.72f, 0.28f);
                case "vessel": return new Color(0.78f, 0.16f, 0.16f);
                case "bone": return new Color(0.90f, 0.88f, 0.80f);
                case "rigid": return new Color(0.60f, 0.62f, 0.66f);
                default: return new Color(0.78f, 0.55f, 0.52f);
            }
        }

        void OnDestroy()
        {
            foreach (GltfImport import in _imports)
            {
                try { if (import != null) import.Dispose(); }
                catch (Exception) { }
            }
            _imports.Clear();
        }
    }
}
