using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Tools are data: reads the tool models under &lt;repo&gt;/assets/instruments (ToolSpec says what a
    /// folder may hold), imports each GLB with glTFast at runtime, and gives one instance to the tool
    /// whose ToolId matches. Adding or swapping an instrument model is a file drop in owner A's
    /// folder; nothing is copied into the Unity project and no code changes. (A new BEHAVIOUR is
    /// still one InstrumentBase subclass and one InstrumentRack.Registry line.)
    ///
    /// Installs itself after scene load, like InstrumentRack (not with -noBootstrap), and does
    /// nothing when the folder is missing or empty. "-instrumentsDir &lt;path&gt;" reads another folder;
    /// "-assetsDir &lt;path&gt;" moves it together with the cases.
    ///
    /// Contact colliders are not this class's job: they are built by the contact lane from the
    /// ModelLoaded event (model root in owner A's frame). The small built-in proxy builder
    /// (ToolModelProxies, from owner A's *contact_reference.json) is optional and off by default:
    /// with no "-toolProxies trigger|solid" switch no proxy file is read and no collider is made.
    ///
    /// How a model reaches its tool, first match wins:
    ///   1. the tool component implements IToolModelHost: AttachToolModel(model);
    ///   2. the tool is an InstrumentBase: SetVisual(model root), the hook that class has today;
    ///   3. neither: the model stays parked (inactive) and one warning says so.
    /// After 1 or 2 the model's jaws follow the tool's ITelemetryTool.Jaw, ModelLoaded is raised (once
    /// per model instance) and, only when -toolProxies asks for them, proxies are built.
    /// Tools are looked for about once a second, so instruments the rack creates later, and tools
    /// rebuilt with the scene, get their model too.
    ///
    /// Space: glTFast reflects X once (AGENTS.md 4.2). This loader adds no flip and no scale; the
    /// only transform it adds is ToolModel's rigid tip alignment (on ToolModel.Content, so everything
    /// under ToolModel.ModelRoot keeps owner A's frame).
    ///
    /// Problems are logged (a missing file as a warning, the rest as errors) and kept in Problems: unknown tool ID, missing file, Git LFS
    /// pointer instead of a GLB, wrong units, a tip that is not at the tip, missing jaw nodes, proxy
    /// data that does not fit the model. A tool whose model has a problem keeps its primitives.
    /// </summary>
    public class ToolModelLoader : MonoBehaviour
    {
        /// <summary>Command line switch that names another instruments folder.</summary>
        public const string DirSwitch = "-instrumentsDir";
        /// <summary>Command line switch for the optional built-in proxies: off (default), trigger or solid.</summary>
        public const string ProxySwitch = "-toolProxies";
        /// <summary>Folder name under the assets root.</summary>
        public const string FolderName = "instruments";
        /// <summary>Seconds between looks for tools that still need their model.</summary>
        public const float PollSeconds = 1f;
        /// <summary>A model above this is reported (the whole scene budget is 100k, AGENTS.md 2.2).</summary>
        public const int TriangleWarning = 30000;

        /// <summary>The installed loader, or null.</summary>
        public static ToolModelLoader Instance;

        /// <summary>
        /// Raised once per loaded model instance, right after it is attached to its tool:
        /// (modelRoot, toolId). modelRoot is ToolModel.ModelRoot: its local space is owner A's GLB
        /// scene space as glTFast imported it (meters, +Z distal, +Y up, X reflected once), and A's
        /// node names are found under it. A subscriber may add children (contact proxies) under
        /// A's nodes but must not move, rename or re-parent them. A model destroyed with its tool is
        /// re-instantiated and raises again. Not raised for a model that never reaches a tool.
        /// </summary>
        public static event Action<Transform, string> ModelLoaded;

        internal class Source
        {
            public ToolSpec Spec;
            public GltfImport Import;          // owns the meshes of every instance
            public ToolModelProxySet Proxies;  // null when the tool has none, or they failed to load
        }

        /// <summary>One tool ID that has a model on disk.</summary>
        public class Slot
        {
            /// <summary>The tool ID (AGENTS.md 2.3) this slot is for.</summary>
            public string ToolId;
            /// <summary>The tool model description it was read from.</summary>
            public ToolSpec Spec;
            /// <summary>The instance for this tool: parked under the loader (inactive) or attached under the tool. Null when the model failed.</summary>
            public ToolModel Model;
            /// <summary>The tool component the model is attached to, or null.</summary>
            public Component Host;
            /// <summary>True while the model is on its tool.</summary>
            public bool Attached;
            /// <summary>Why this tool keeps its primitives for good (load or validation failure), or null.</summary>
            public string Error;
            /// <summary>Why a good model is not on a tool yet, or null.</summary>
            public string Waiting;
            /// <summary>True when proxy data was read for this tool's model (they are built on attach).</summary>
            public bool HasProxyData { get { return Source != null && Source.Proxies != null; } }

            internal Source Source;
            internal bool Instantiating;
            internal Component WarnedHost;
            internal float WaitingSince = -1f;
            internal bool WaitingLogged;
        }

        /// <summary>The folder read last, or null.</summary>
        public string ScannedDir { get; private set; }
        /// <summary>True while files are being read and models built.</summary>
        public bool Scanning { get; private set; }
        /// <summary>One slot per tool ID that has a model on disk.</summary>
        public IReadOnlyList<Slot> Slots { get { return _slots; } }
        /// <summary>Every error of the last scan, as logged.</summary>
        public IReadOnlyList<string> Problems { get { return _problems; } }
        /// <summary>
        /// Mode of the optional built-in proxies. Default: the -toolProxies switch, else Off, which
        /// reads no proxy file and builds nothing. Set it before ScanAsync to have proxy data read.
        /// </summary>
        public ToolProxyMode ProxyMode = ToolProxyMode.Off;

        readonly List<Slot> _slots = new List<Slot>();
        readonly List<Source> _sources = new List<Source>();
        readonly List<string> _problems = new List<string>();
        readonly List<Component> _tools = new List<Component>();
        int _generation;
        float _nextPoll;

        /// <summary>
        /// "-instrumentsDir &lt;path&gt;" if given, else &lt;assets root&gt;/instruments (the assets root honours
        /// -assetsDir), or null when the repo root is not found.
        /// </summary>
        public static string InstrumentsDir
        {
            get
            {
                string overrideDir = RepoPaths.Arg(DirSwitch);
                if (!string.IsNullOrEmpty(overrideDir)) return overrideDir;
                string assets = CaseLoader.AssetsRoot;
                return assets != null ? Path.Combine(assets, FolderName) : null;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (Instance != null) return;
            if (RepoPaths.HasFlag("-noBootstrap")) return;
            var go = new GameObject("ToolModelLoader");
            go.AddComponent<ToolModelLoader>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;

            string mode = RepoPaths.Arg(ProxySwitch);
            if (!string.IsNullOrEmpty(mode) && !ToolModelProxies.TryParseMode(mode, out ProxyMode))
                Debug.LogError("[ToolModelLoader] " + ProxySwitch + " " + mode + " is not off, trigger or solid; proxies stay off.");
        }

        void Start()
        {
            if (Instance == this) { var _ = ScanAsync(InstrumentsDir); }
        }

        /// <summary>The slot for a tool ID, or null when no model on disk is for it.</summary>
        public Slot Find(string toolId)
        {
            for (int i = 0; i < _slots.Count; i++) if (_slots[i].ToolId == toolId) return _slots[i];
            return null;
        }

        /// <summary>
        /// Drops every model, then reads directory again and builds one parked instance per tool ID.
        /// Tools that had a model go back to primitives if they implement IToolModelHost.
        /// True when the folder was read without a single problem (also when it holds no model).
        /// </summary>
        public async Task<bool> ScanAsync(string directory)
        {
            int generation = ++_generation;
            Clear();
            ScannedDir = directory;
            Scanning = true;
            try
            {
                var problems = new List<string>();
                var notes = new List<string>();
                List<ToolSpec> specs = ToolSpec.Discover(directory, problems, notes);
                for (int i = 0; i < notes.Count; i++) Debug.Log("[ToolModelLoader] " + notes[i]);
                for (int i = 0; i < problems.Count; i++) Report(problems[i]);

                for (int si = 0; si < specs.Count; si++)
                {
                    ToolSpec spec = specs[si];
                    var source = new Source { Spec = spec };
                    _sources.Add(source);
                    int first = _slots.Count;
                    for (int k = 0; k < spec.ToolIds.Length; k++)
                        _slots.Add(new Slot { ToolId = spec.ToolIds[k], Spec = spec, Source = source });

                    string error = CheckFile(spec.VisualPath, true);
                    if (error == null)
                    {
                        source.Import = new GltfImport();
                        bool loaded = await source.Import.LoadFile(spec.VisualPath);
                        if (this == null || generation != _generation) return false; // destroyed, or a newer scan started
                        if (!loaded) error = "glTFast could not read " + spec.VisualPath;
                    }
                    if (error != null)
                    {
                        Report(error);
                        for (int k = first; k < _slots.Count; k++) _slots[k].Error = error;
                        continue;
                    }

                    // Proxy data is optional and only read when -toolProxies asks for proxies: a problem
                    // with it leaves the tool without proxies, not without a model.
                    if (spec.ProxiesPath != null && ProxyMode != ToolProxyMode.Off)
                    {
                        string proxyError = CheckFile(spec.ProxiesPath, false);
                        if (proxyError == null) source.Proxies = ToolModelProxySet.Load(spec.ProxiesPath, out proxyError);
                        if (proxyError != null) Report(proxyError);
                    }

                    for (int k = first; k < _slots.Count; k++)
                    {
                        await InstantiateAsync(_slots[k], generation);
                        if (this == null || generation != _generation) return false;
                    }
                }
            }
            catch (Exception e)
            {
                if (this == null || generation != _generation) return false;
                Report("reading " + directory + " threw: " + e);
            }
            finally
            {
                if (this != null && generation == _generation) Scanning = false;
            }

            bool any = false;
            for (int i = 0; i < _slots.Count; i++) if (_slots[i].Error == null) any = true;
            enabled = any; // nothing to poll for otherwise
            if (_slots.Count == 0)
                Debug.Log("[ToolModelLoader] no tool models under " + (directory ?? "(no instruments folder)") + "; tools keep their primitive visuals.");
            if (any) AttachPending();
            return _problems.Count == 0;
        }

        async Task InstantiateAsync(Slot slot, int generation)
        {
            if (slot.Instantiating || slot.Source == null || slot.Source.Import == null) return;
            slot.Instantiating = true;
            GameObject go = null;
            try
            {
                ToolSpec spec = slot.Spec;
                go = new GameObject("Model_" + slot.ToolId);
                go.SetActive(false); // never visible half-built or parked
                go.transform.SetParent(transform, false);
                var model = go.AddComponent<ToolModel>();
                var content = new GameObject(ToolModel.ContentName);
                content.transform.SetParent(go.transform, false); // identity: no flip, no scale (AGENTS.md 2.1)

                bool ok = await slot.Source.Import.InstantiateMainSceneAsync(content.transform);
                if (this == null || generation != _generation)
                {
                    if (go != null) Destroy(go);
                    return;
                }
                string where = spec.VisualPath + " (" + slot.ToolId + ")";
                if (!ok) { Destroy(go); Fail(slot, "glTFast could not instantiate " + where); return; }

                var warnings = new List<string>();
                string error = model.Build(spec, slot.ToolId, content.transform, warnings);
                for (int i = 0; i < warnings.Count; i++) Debug.LogWarning("[ToolModelLoader] " + where + ": " + warnings[i]);
                if (error != null)
                {
                    model.ReleaseMaterials();
                    Destroy(go);
                    Fail(slot, where + ": " + error + ". The tool keeps its primitives. Ask A.");
                    return;
                }
                if (model.Triangles > TriangleWarning)
                    Debug.LogWarning("[ToolModelLoader] " + where + " has " + model.Triangles.ToString(CultureInfo.InvariantCulture)
                                     + " triangles; the whole scene budget is 100k (AGENTS.md 2.2). Tell A.");

                // Proxies are built when the model is on its tool. Check now that they would fit.
                ToolModelProxySet set = slot.Source.Proxies;
                if (set != null)
                {
                    string proxyError = set.Serves(slot.ToolId)
                        ? ToolModelProxies.Check(model, set)
                        : "its tool_instance_ids (" + string.Join(", ", set.ToolIds) + ") do not include " + slot.ToolId;
                    if (proxyError != null) Report(set.Path + " does not fit " + where + ": " + proxyError + ". No proxies for this tool. Ask A.");
                }

                slot.Model = model;
                slot.Attached = false;
                slot.Host = null;
                Vector3 size = model.LocalBounds.size;
                Debug.Log("[ToolModelLoader] " + slot.ToolId + ": " + spec.VisualPath + (spec.Inferred ? " (no " + ToolSpec.FileName + ", read by convention)" : "")
                          + ", " + model.Triangles.ToString(CultureInfo.InvariantCulture) + " triangles, "
                          + F(size.x) + " x " + F(size.y) + " x " + F(size.z) + " m, tip "
                          + (model.TipNode != null ? "at node '" + model.TipNode.name + "'" : "at the most distal mesh point") + ", "
                          + model.JawCount.ToString(CultureInfo.InvariantCulture) + " jaw node(s)"
                          + (set != null ? ", proxy data " + Path.GetFileName(set.Path) : ""));
            }
            catch (Exception e)
            {
                if (go != null) Destroy(go);
                if (this != null && generation == _generation) Fail(slot, "building the model for " + slot.ToolId + " threw: " + e);
            }
            finally
            {
                slot.Instantiating = false;
            }
        }

        void Fail(Slot slot, string message)
        {
            slot.Error = message;
            slot.Model = null;
            Report(message);
        }

        void Report(string message)
        {
            _problems.Add(message);
            // A missing GLB is a warning: the tool keeps its built-in shape, play is unaffected.
            if (message.StartsWith("missing file: ")) Debug.LogWarning("[ToolModelLoader] " + message + " (built-in shape kept)");
            else Debug.LogError("[ToolModelLoader] " + message);
        }

        void Update()
        {
            if (Time.unscaledTime < _nextPoll) return;
            AttachPending();
        }

        /// <summary>
        /// Looks for the tools that still need their model now, instead of at the next poll, and
        /// attaches what it can. Also replaces instances that were destroyed with their tool.
        /// </summary>
        public void AttachPending()
        {
            _nextPoll = Time.unscaledTime + PollSeconds;
            bool searched = false;
            for (int i = 0; i < _slots.Count; i++)
            {
                Slot slot = _slots[i];
                if (slot.Error != null || slot.Instantiating) continue;

                if (slot.Model == null)
                {
                    // Destroyed with its tool (scene rebuilt), or replaced through the tool's own hook.
                    if (!ReferenceEquals(slot.Model, null)) slot.Model.ReleaseMaterials();
                    slot.Model = null;
                    slot.Attached = false;
                    slot.Host = null;
                    if (!Scanning) { var _ = InstantiateAsync(slot, _generation); }
                    continue;
                }

                if (slot.Attached && slot.Host != null && slot.Model.transform.IsChildOf(slot.Host.transform)) continue;
                if (slot.Attached) Detach(slot); // the tool let go of it

                if (!searched)
                {
                    searched = true;
                    FindTools();
                }
                Component tool = null;
                for (int k = 0; k < _tools.Count && tool == null; k++)
                    if (((ITelemetryTool)_tools[k]).ToolId == slot.ToolId) tool = _tools[k];

                if (tool == null)
                {
                    slot.Waiting = "no tool '" + slot.ToolId + "' in the scene";
                    if (slot.WaitingSince < 0f) slot.WaitingSince = Time.unscaledTime;
                    else if (!slot.WaitingLogged && Time.unscaledTime - slot.WaitingSince > 5f)
                    {
                        slot.WaitingLogged = true;
                        Debug.Log("[ToolModelLoader] the model for '" + slot.ToolId + "' is loaded, but no tool with that ID is in the scene yet.");
                    }
                    continue;
                }
                TryAttach(slot, tool);
            }
            _tools.Clear();
        }

        void FindTools()
        {
            _tools.Clear();
            MonoBehaviour[] all = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
                if (all[i] is ITelemetryTool) _tools.Add(all[i]);
        }

        bool TryAttach(Slot slot, Component tool)
        {
            ToolModel model = slot.Model;
            var host = tool as IToolModelHost;
            try
            {
                if (host != null)
                {
                    if (!host.AttachToolModel(model))
                    {
                        slot.Waiting = slot.ToolId + " (" + tool.GetType().Name + ") is not ready for its model yet";
                        return false;
                    }
                }
                else if (!LegacySetVisual(tool, model))
                {
                    slot.Waiting = slot.ToolId + " (" + tool.GetType().Name + ") has no model hook: it must implement IToolModelHost";
                    if (!ReferenceEquals(slot.WarnedHost, tool))
                    {
                        slot.WarnedHost = tool;
                        Debug.LogWarning("[ToolModelLoader] " + slot.Spec.VisualPath + " is loaded, but " + slot.Waiting
                                         + " (see ToolModelHost.cs). It keeps its primitives until then.");
                    }
                    return false;
                }
            }
            catch (Exception e)
            {
                Fail(slot, "attaching the model to " + slot.ToolId + " threw: " + e);
                if (model != null) { model.ReleaseMaterials(); Destroy(model.gameObject); }
                return false;
            }

            model.AttachTo(tool.transform); // identity under the tool, whatever the hook did
            model.JawSource = tool as ITelemetryTool;
            if (model.JawSource != null) model.SetJaw(model.JawSource.Jaw);
            slot.Host = tool;
            slot.Attached = true;
            slot.Waiting = null;
            slot.WaitingSince = -1f;

            // After the hook: InstrumentBase.SetVisual removes every collider it finds in a model.
            if (ProxyMode != ToolProxyMode.Off) BuildProxies(slot);
            Debug.Log("[ToolModelLoader] " + slot.ToolId + " now shows " + slot.Spec.VisualPath
                      + (model.Proxies != null ? "; " + model.Proxies.Describe() : "; no built-in proxies") + ".");
            RaiseModelLoaded(model, slot.ToolId);
            return true;
        }

        static void RaiseModelLoaded(ToolModel model, string toolId)
        {
            if (model == null || model.LoadedRaised) return;
            model.LoadedRaised = true;
            Action<Transform, string> handlers = ModelLoaded;
            if (handlers == null) return;
            Delegate[] list = handlers.GetInvocationList();
            for (int i = 0; i < list.Length; i++)
            {
                try { ((Action<Transform, string>)list[i])(model.ModelRoot, toolId); }
                catch (Exception e) { Debug.LogError("[ToolModelLoader] a ModelLoaded handler threw for " + toolId + ": " + e); }
            }
        }

        // The hook that exists today on InstrumentBase. A tool class that implements IToolModelHost
        // never reaches this. Kept in one place: if SetVisual changes, this is the only line to edit.
        static bool LegacySetVisual(Component tool, ToolModel model)
        {
            var instrument = tool as InstrumentBase;
            if (instrument == null) return false;
            instrument.SetVisual(model.gameObject);
            return true;
        }

        /// <summary>
        /// Builds (or rebuilds) the optional built-in collider proxies on the slot's model from its
        /// proxy data, in the loader's ProxyMode. Returns null when built or when the tool has no proxy
        /// data (none is read while ProxyMode was Off at scan time), else the reason (also logged).
        /// The loader calls this on attach only when ProxyMode is not Off.
        /// </summary>
        public string BuildProxies(Slot slot)
        {
            if (slot == null || slot.Model == null) return "no model";
            ToolModelProxySet set = slot.Source != null ? slot.Source.Proxies : null;
            if (set == null || !set.Serves(slot.ToolId)) return null;

            ToolModelProxies proxies = slot.Model.Proxies;
            if (proxies == null) proxies = slot.Model.gameObject.AddComponent<ToolModelProxies>();
            string error = proxies.Build(slot.Model, set, slot.Spec.ProxyContactOffsetM);
            if (error != null)
            {
                Destroy(proxies);
                slot.Model.Proxies = null;
                Report(set.Path + " does not fit the " + slot.ToolId + " model: " + error + ". Ask A.");
                return error;
            }
            slot.Model.Proxies = proxies;
            if (ProxyMode != ToolProxyMode.Off) proxies.SetMode(ProxyMode);
            return null;
        }

        void Detach(Slot slot)
        {
            slot.Attached = false;
            slot.Host = null;
            if (slot.Model == null) return;
            if (slot.Model.Proxies != null) slot.Model.Proxies.Remove();
            slot.Model.Park(transform);
        }

        void Clear()
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                Slot slot = _slots[i];
                ToolModel model = slot.Model;
                if (ReferenceEquals(model, null)) continue;
                if (model != null)
                {
                    if (slot.Attached && slot.Host != null)
                    {
                        var host = slot.Host as IToolModelHost;
                        try { if (host != null) host.AttachToolModel(null); } // back to primitives
                        catch (Exception e) { Debug.LogWarning("[ToolModelLoader] " + slot.ToolId + " did not take its primitives back: " + e.Message); }
                    }
                    if (model.Proxies != null) model.Proxies.Remove();
                    Destroy(model.gameObject);
                }
                model.ReleaseMaterials();
            }
            _slots.Clear();
            for (int i = 0; i < _sources.Count; i++)
            {
                try
                {
                    if (_sources[i].Proxies != null) _sources[i].Proxies.Dispose();
                    if (_sources[i].Import != null) _sources[i].Import.Dispose();
                }
                catch (Exception) { }
            }
            _sources.Clear();
            _problems.Clear();
        }

        // Missing file, Git LFS pointer, or (for a model) not a binary glTF.
        static string CheckFile(string path, bool glb)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "missing file: " + path;
            try
            {
                var head = new byte[64];
                int n;
                using (FileStream fs = File.OpenRead(path)) n = fs.Read(head, 0, head.Length);
                if (Encoding.ASCII.GetString(head, 0, n).StartsWith("version https://git-lfs", StringComparison.Ordinal))
                    return path + " is a Git LFS pointer, not the file. Run 'git lfs pull' in the repo.";
                if (glb && !(n >= 4 && head[0] == (byte)'g' && head[1] == (byte)'l' && head[2] == (byte)'T' && head[3] == (byte)'F'))
                    return path + " is not a binary glTF (.glb) file";
            }
            catch (Exception e)
            {
                return "cannot read " + path + ": " + e.Message;
            }
            return null;
        }

        static string F(float v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }

        void OnDestroy()
        {
            if (Instance != this) return;
            _generation++; // stops any load in flight
            Clear();
            Instance = null;
        }
    }
}
