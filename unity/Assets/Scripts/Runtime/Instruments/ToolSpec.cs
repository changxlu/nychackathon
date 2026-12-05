// Pure C#. No UnityEngine references, so discovery and tool.json parsing can be tested outside Unity.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SurgSim.Core;

namespace SurgSim
{
    /// <summary>One moving jaw or blade of a tool model.</summary>
    public class ToolSpecJaw
    {
        /// <summary>glTF node name, or slash-joined path from the GLB scene root. The node's origin is the hinge.</summary>
        public string Node;
        /// <summary>Hinge axis in the jaw node's own frame, in authored (right-handed) glTF coordinates.</summary>
        public float AxisX = 1f, AxisY, AxisZ;
        /// <summary>Angle about the axis when fully open (telemetry jaw = 1), degrees, right-handed in authored glTF. The sign is the direction.</summary>
        public float OpenDeg;
        /// <summary>Angle about the axis when closed (telemetry jaw = 0), degrees. 0 = the pose in the file.</summary>
        public float ClosedDeg;
    }

    /// <summary>
    /// Describes one tool model on disk: which tool IDs it is the visual for and how to use it.
    /// Read from assets/instruments/&lt;name&gt;/tool.json, or inferred from file and node names when
    /// that file is absent. All tool-model conventions and limits live in this class.
    ///
    /// Layout (owner A's folder, read only):
    ///   assets/instruments/&lt;tool_id&gt;.glb                      a model named by its tool ID, or
    ///   assets/instruments/&lt;name&gt;/tool.json                   optional, see Load for the keys
    ///   assets/instruments/&lt;name&gt;/&lt;tool_id&gt;.glb | one *.glb    the visual
    ///   assets/instruments/&lt;name&gt;/**/*contact_reference.json   optional collider proxies (owner A's format)
    ///
    /// Model rules, owner A's assets/instruments/TOOL_SPEC.md and AGENTS.md 2.1: plain glTF, meters,
    /// +Y up, +Z distal, &lt;tool&gt;_root at the shaft centre by the handle (not at the tip). glTFast
    /// reflects X once on import and nothing here adds a second reflection or a scale. The tip is the
    /// node named by tip_node (default: tip_ref_closed, tip_ref or tip if one exists, else the most
    /// distal mesh point on the distal axis; the model origin is never assumed to be the tip) and the
    /// tool points along distal_axis (default +Z), with the shaft behind the tip.
    /// </summary>
    public class ToolSpec
    {
        /// <summary>schema_version a tool.json must carry.</summary>
        public const int SchemaVersion = 1;
        /// <summary>Optional description file in a tool folder.</summary>
        public const string FileName = "tool.json";

        /// <summary>Tip marker node names tried, in order, when tool.json names none.</summary>
        public static readonly string[] DefaultTipNodes = { "tip_ref_closed", "tip_ref", "tip" };
        /// <summary>Without tool.json, a node whose name contains this (any case) is a jaw.</summary>
        public const string JawNameHint = "jaw";
        /// <summary>Without tool.json, each jaw opens this far from the pose in the file (owner A's grasper: 0 to 25 degrees per jaw).</summary>
        public const float DefaultJawOpenDeg = 25f;
        /// <summary>Without tool.json, a file ending in this, at most two folders down, is the proxy data.</summary>
        public const string ProxyFileSuffix = "contact_reference.json";
        /// <summary>PhysX contact offset for proxy colliders, meters (owner A's grasper handoff: 0.30 mm per collider).</summary>
        public const float DefaultProxyContactOffsetM = 0.00030f;

        /// <summary>Largest bounding-box side of a plausible instrument, meters. Outside this the file is not in meters.</summary>
        public const float MinExtentM = 0.01f, MaxExtentM = 1.5f;
        /// <summary>How far the model may reach beyond its tip along the distal axis, meters.</summary>
        public const float TipToleranceM = 0.005f;

        /// <summary>Folder the paths below are relative to.</summary>
        public string Folder;
        /// <summary>tool.json path, or null when this spec was inferred from names.</summary>
        public string SpecPath;
        /// <summary>Tool IDs (AGENTS.md 2.3) this model is the visual for.</summary>
        public string[] ToolIds = new string[0];
        /// <summary>Absolute path of the GLB.</summary>
        public string VisualPath;
        /// <summary>Free-text attribution from tool.json, or null.</summary>
        public string Source;
        /// <summary>Node at the working tip, or null for the defaults (DefaultTipNodes, else the most distal mesh point on the distal axis). "" skips the node search.</summary>
        public string TipNode;
        /// <summary>Direction from handle to tip in the GLB scene root frame, authored glTF coordinates.</summary>
        public float DistalX, DistalY, DistalZ = 1f;
        /// <summary>Jaws, or null to infer them from node names. An empty array means a rigid model.</summary>
        public ToolSpecJaw[] Jaws;
        /// <summary>Nodes whose renderers take the tool's state colour, or null for the jaws.</summary>
        public string[] TintNodes;
        /// <summary>Absolute path of the proxy data (contact reference JSON), or null.</summary>
        public string ProxiesPath;
        /// <summary>PhysX contact offset for this tool's proxy colliders, meters.</summary>
        public float ProxyContactOffsetM = DefaultProxyContactOffsetM;

        /// <summary>True when there is no tool.json and the spec was read from file and node names.</summary>
        public bool Inferred { get { return SpecPath == null; } }

        /// <summary>Short name for log lines: the tool.json or GLB path.</summary>
        public string Label { get { return SpecPath ?? VisualPath ?? Folder ?? "?"; } }

        /// <summary>False for tools that have no moving jaw, so a model without jaw nodes is complete.</summary>
        public static bool ExpectsJaws(string toolId) { return toolId != Ids.Hook; }

        /// <summary>
        /// Tool IDs a folder name stands for: the name itself when it is a tool ID, or
        /// &lt;name&gt;_L and &lt;name&gt;_R when both are ("grasper"). Empty when it is neither.
        /// </summary>
        public static string[] FamilyIds(string folderName)
        {
            if (Ids.IsValidTool(folderName)) return new[] { folderName };
            string left = folderName + "_L", right = folderName + "_R";
            if (Ids.IsValidTool(left) && Ids.IsValidTool(right)) return new[] { left, right };
            return new string[0];
        }

        /// <summary>
        /// Lists every tool model under instrumentsDir. Never throws. problems gets one line per thing
        /// that is wrong (the caller logs them as errors); notes gets lines that are only information.
        /// A tool ID offered twice goes to the first model in ordinal path order.
        /// </summary>
        public static List<ToolSpec> Discover(string instrumentsDir, List<string> problems, List<string> notes)
        {
            var specs = new List<ToolSpec>();
            try
            {
                if (string.IsNullOrEmpty(instrumentsDir) || !Directory.Exists(instrumentsDir)) return specs;
                var claimed = new Dictionary<string, string>(StringComparer.Ordinal);

                // GLBs directly in the instruments folder: the file name is the tool ID.
                foreach (string glb in Glbs(instrumentsDir))
                {
                    string stem = Path.GetFileNameWithoutExtension(glb);
                    if (!Ids.IsValidTool(stem))
                    {
                        problems.Add(glb + ": unknown tool ID '" + stem + "'. Name the file by a tool ID (AGENTS.md 2.3) or put it in a folder with a " + FileName + ".");
                        continue;
                    }
                    Claim(specs, claimed, problems, new ToolSpec { Folder = instrumentsDir, VisualPath = glb, ToolIds = new[] { stem } });
                }

                string[] folders = Directory.GetDirectories(instrumentsDir);
                Array.Sort(folders, StringComparer.Ordinal);
                foreach (string folder in folders)
                {
                    string name = Path.GetFileName(folder);
                    if (string.IsNullOrEmpty(name) || name[0] == '.') continue;
                    string specPath = Path.Combine(folder, FileName);
                    if (File.Exists(specPath))
                    {
                        string error;
                        ToolSpec spec = Load(specPath, notes, out error);
                        if (spec == null) problems.Add(error);
                        else Claim(specs, claimed, problems, spec);
                    }
                    else
                    {
                        InferFolder(folder, name, specs, claimed, problems, notes);
                    }
                }
            }
            catch (Exception e)
            {
                problems.Add("could not list tool models under " + instrumentsDir + ": " + e.Message);
            }
            return specs;
        }

        // A folder without tool.json: a GLB named by a tool ID is that tool; one other GLB is the
        // visual for the tool IDs the folder name stands for.
        static void InferFolder(string folder, string name, List<ToolSpec> specs, Dictionary<string, string> claimed,
                                List<string> problems, List<string> notes)
        {
            string proxies = FindProxyFile(folder, problems);
            string[] glbs = Glbs(folder);
            if (glbs.Length == 0)
            {
                notes.Add(folder + ": no tool GLB here yet" + (proxies != null ? " (proxy data only)" : "") + ", nothing to load.");
                return;
            }

            var unnamed = new List<string>();
            var named = new List<string>();
            foreach (string glb in glbs)
            {
                string stem = Path.GetFileNameWithoutExtension(glb);
                if (!Ids.IsValidTool(stem)) { unnamed.Add(glb); continue; }
                named.Add(stem);
                Claim(specs, claimed, problems, new ToolSpec { Folder = folder, VisualPath = glb, ToolIds = new[] { stem }, ProxiesPath = proxies });
            }
            if (unnamed.Count == 0) return;

            string[] family = FamilyIds(name);
            if (family.Length == 0)
            {
                foreach (string glb in unnamed)
                    problems.Add(glb + ": unknown tool ID. Neither the file name nor the folder name '" + name + "' is a tool ID (AGENTS.md 2.3). Rename it or add a " + FileName + ".");
                return;
            }
            if (unnamed.Count > 1)
            {
                problems.Add(folder + ": " + unnamed.Count.ToString(CultureInfo.InvariantCulture) + " GLBs are not named by a tool ID ("
                             + string.Join(", ", NamesOf(unnamed)) + "), so the visual is ambiguous. Keep one or add a " + FileName + ".");
                return;
            }
            var ids = new List<string>();
            foreach (string id in family) if (!named.Contains(id)) ids.Add(id);
            if (ids.Count == 0)
            {
                problems.Add(unnamed[0] + ": every tool ID of folder '" + name + "' already has its own file, so this one is not used.");
                return;
            }
            Claim(specs, claimed, problems, new ToolSpec { Folder = folder, VisualPath = unnamed[0], ToolIds = ids.ToArray(), ProxiesPath = proxies });
        }

        static void Claim(List<ToolSpec> specs, Dictionary<string, string> claimed, List<string> problems, ToolSpec spec)
        {
            var keep = new List<string>();
            foreach (string id in spec.ToolIds)
            {
                string owner;
                if (claimed.TryGetValue(id, out owner))
                {
                    problems.Add(spec.Label + ": tool ID '" + id + "' already has a model (" + owner + "); this one is ignored for it.");
                    continue;
                }
                claimed[id] = spec.Label;
                keep.Add(id);
            }
            if (keep.Count == 0) return;
            spec.ToolIds = keep.ToArray();
            specs.Add(spec);
        }

        static string[] Glbs(string folder)
        {
            var found = new List<string>();
            foreach (string file in Directory.GetFiles(folder))
                if (file.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)) found.Add(file);
            found.Sort(StringComparer.Ordinal);
            return found.ToArray();
        }

        static string[] NamesOf(List<string> paths)
        {
            var names = new string[paths.Count];
            for (int i = 0; i < names.Length; i++) names[i] = Path.GetFileName(paths[i]);
            return names;
        }

        // The folder itself and two levels below it (owner A ships companion-v2/<file>).
        static string FindProxyFile(string folder, List<string> problems)
        {
            var found = new List<string>();
            CollectProxyFiles(folder, 2, found);
            if (found.Count == 0) return null;
            found.Sort(StringComparer.Ordinal);
            if (found.Count > 1)
            {
                problems.Add(folder + ": " + found.Count.ToString(CultureInfo.InvariantCulture) + " proxy files (*" + ProxyFileSuffix
                             + "); none is used. Name one with \"proxies\" in a " + FileName + ".");
                return null;
            }
            return found[0];
        }

        static void CollectProxyFiles(string folder, int depth, List<string> found)
        {
            foreach (string file in Directory.GetFiles(folder))
                if (file.EndsWith(ProxyFileSuffix, StringComparison.OrdinalIgnoreCase)) found.Add(file);
            if (depth <= 0) return;
            foreach (string sub in Directory.GetDirectories(folder))
            {
                string name = Path.GetFileName(sub);
                if (!string.IsNullOrEmpty(name) && name[0] != '.') CollectProxyFiles(sub, depth - 1, found);
            }
        }

        static readonly string[] KnownKeys =
        {
            "schema_version", "tool_ids", "visual", "source", "tip_node", "distal_axis", "jaws", "tint_nodes",
            "proxies", "proxy_contact_offset_m"
        };

        /// <summary>
        /// Reads a tool.json. Any problem fails the whole file (null, with error set), like a case manifest.
        /// <code>
        /// {"schema_version":1,
        ///  "tool_ids":["grasper_L","grasper_R"],      required, AGENTS.md 2.3 tool IDs
        ///  "visual":"grasper_closed.glb",             required, relative to this file, inside its folder
        ///  "source":"who made it",                    optional
        ///  "tip_node":"tip_ref_closed",               optional, "" = no tip node: the most distal mesh point on distal_axis
        ///  "distal_axis":[0,0,1],                     optional, authored glTF axes
        ///  "jaws":[{"node":"grasper_jaw_left","axis":[1,0,0],"open_deg":25,"closed_deg":0},
        ///          {"node":"grasper_jaw_right","axis":[1,0,0],"open_deg":-25}],   optional, [] = rigid model
        ///  "tint_nodes":["grasper_jaw_left"],         optional, default = the jaw nodes
        ///  "proxies":"companion-v2/grasper_contact_reference.json",              optional
        ///  "proxy_contact_offset_m":0.0003}           optional
        /// </code>
        /// </summary>
        public static ToolSpec Load(string specPath, List<string> notes, out string error)
        {
            error = null;
            try
            {
                var root = MiniJson.Parse(File.ReadAllText(specPath)) as Dictionary<string, object>;
                if (root == null) return Fail(specPath, "is not a JSON object", out error);

                double version;
                if (!Number(root, "schema_version", out version) || version != SchemaVersion)
                    return Fail(specPath, "needs \"schema_version\":" + SchemaVersion.ToString(CultureInfo.InvariantCulture), out error);

                string folder = Path.GetDirectoryName(Path.GetFullPath(specPath));
                var spec = new ToolSpec { Folder = folder, SpecPath = specPath };

                string[] ids = Strings(root, "tool_ids");
                if (ids == null || ids.Length == 0) return Fail(specPath, "needs \"tool_ids\": a list of tool IDs", out error);
                var seen = new HashSet<string>();
                foreach (string id in ids)
                {
                    if (!Ids.IsValidTool(id)) return Fail(specPath, "unknown tool ID '" + id + "' in tool_ids (AGENTS.md 2.3)", out error);
                    if (!seen.Add(id)) return Fail(specPath, "tool ID '" + id + "' is listed twice", out error);
                }
                spec.ToolIds = ids;

                string visual = Str(root, "visual");
                if (string.IsNullOrEmpty(visual)) return Fail(specPath, "needs \"visual\": the GLB file name", out error);
                spec.VisualPath = Inside(folder, visual);
                if (spec.VisualPath == null) return Fail(specPath, "visual '" + visual + "' points outside the tool folder", out error);

                spec.Source = Str(root, "source");
                if (root.ContainsKey("tip_node"))
                {
                    if (!(root["tip_node"] is string)) return Fail(specPath, "tip_node must be a node name (\"\" = the most distal mesh point)", out error);
                    spec.TipNode = (string)root["tip_node"];
                }

                if (root.ContainsKey("distal_axis"))
                {
                    if (!Axis(root["distal_axis"], out spec.DistalX, out spec.DistalY, out spec.DistalZ))
                        return Fail(specPath, "distal_axis must be three numbers, not all zero", out error);
                }

                if (root.ContainsKey("jaws"))
                {
                    var list = root["jaws"] as List<object>;
                    if (list == null) return Fail(specPath, "jaws must be a list", out error);
                    var jaws = new ToolSpecJaw[list.Count];
                    for (int i = 0; i < jaws.Length; i++)
                    {
                        var j = list[i] as Dictionary<string, object>;
                        string where = "jaws[" + i.ToString(CultureInfo.InvariantCulture) + "]";
                        if (j == null) return Fail(specPath, where + " is not an object", out error);
                        var jaw = new ToolSpecJaw { Node = Str(j, "node") };
                        if (string.IsNullOrEmpty(jaw.Node)) return Fail(specPath, where + " needs \"node\"", out error);
                        if (j.ContainsKey("axis") && !Axis(j["axis"], out jaw.AxisX, out jaw.AxisY, out jaw.AxisZ))
                            return Fail(specPath, where + ".axis must be three numbers, not all zero", out error);
                        double open, closed;
                        if (!Number(j, "open_deg", out open)) return Fail(specPath, where + " needs \"open_deg\" (signed degrees at fully open)", out error);
                        jaw.OpenDeg = (float)open;
                        if (j.ContainsKey("closed_deg"))
                        {
                            if (!Number(j, "closed_deg", out closed)) return Fail(specPath, where + ".closed_deg must be a number", out error);
                            jaw.ClosedDeg = (float)closed;
                        }
                        if (Math.Abs(jaw.OpenDeg - jaw.ClosedDeg) < 0.01f || Math.Abs(jaw.OpenDeg) > 180f || Math.Abs(jaw.ClosedDeg) > 180f)
                            return Fail(specPath, where + ": open_deg and closed_deg must differ and lie within 180 degrees", out error);
                        jaws[i] = jaw;
                    }
                    spec.Jaws = jaws;
                }

                if (root.ContainsKey("tint_nodes"))
                {
                    spec.TintNodes = Strings(root, "tint_nodes");
                    if (spec.TintNodes == null) return Fail(specPath, "tint_nodes must be a list of node names", out error);
                }

                string proxies = Str(root, "proxies");
                if (root.ContainsKey("proxies") && string.IsNullOrEmpty(proxies)) return Fail(specPath, "proxies must be a file name", out error);
                if (proxies != null)
                {
                    spec.ProxiesPath = Inside(folder, proxies);
                    if (spec.ProxiesPath == null) return Fail(specPath, "proxies '" + proxies + "' points outside the tool folder", out error);
                }

                if (root.ContainsKey("proxy_contact_offset_m"))
                {
                    double offset;
                    if (!Number(root, "proxy_contact_offset_m", out offset) || !(offset > 0) || offset > 0.01)
                        return Fail(specPath, "proxy_contact_offset_m must be meters, above 0 and at most 0.01", out error);
                    spec.ProxyContactOffsetM = (float)offset;
                }

                if (notes != null)
                {
                    foreach (string key in root.Keys)
                        if (Array.IndexOf(KnownKeys, key) < 0) notes.Add(specPath + ": key '" + key + "' is not read (misspelt?).");
                }
                return spec;
            }
            catch (Exception e)
            {
                return Fail(specPath, "could not be read: " + e.Message, out error);
            }
        }

        static ToolSpec Fail(string specPath, string what, out string error)
        {
            error = specPath + " " + what + ". Ask A.";
            return null;
        }

        // Paths in a tool.json are relative to it and stay inside its folder, like a case manifest.
        static string Inside(string folder, string relative)
        {
            string root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(folder, relative));
            return full.StartsWith(root, StringComparison.Ordinal) ? full : null;
        }

        static string Str(Dictionary<string, object> obj, string key)
        {
            object value;
            return obj.TryGetValue(key, out value) ? value as string : null;
        }

        static bool Number(Dictionary<string, object> obj, string key, out double number)
        {
            number = 0;
            object value;
            if (!obj.TryGetValue(key, out value) || !(value is double)) return false;
            number = (double)value;
            return !double.IsNaN(number) && !double.IsInfinity(number);
        }

        static string[] Strings(Dictionary<string, object> obj, string key)
        {
            object value;
            if (!obj.TryGetValue(key, out value)) return null;
            var list = value as List<object>;
            if (list == null) return null;
            var result = new string[list.Count];
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = list[i] as string;
                if (string.IsNullOrEmpty(result[i])) return null;
            }
            return result;
        }

        static bool Axis(object value, out float x, out float y, out float z)
        {
            x = y = z = 0f;
            var list = value as List<object>;
            if (list == null || list.Count != 3 || !(list[0] is double) || !(list[1] is double) || !(list[2] is double)) return false;
            double dx = (double)list[0], dy = (double)list[1], dz = (double)list[2];
            double len = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (!(len > 1e-9) || double.IsInfinity(len)) return false;
            x = (float)(dx / len); y = (float)(dy / len); z = (float)(dz / len);
            return true;
        }
    }
}
