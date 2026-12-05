// Run in Play mode with: unity command script eval --file cs-tests/playmode/ToolModelCheck.cs
// First write the fixture:  python3 cs-tests/playmode/make_tool_fixture.py /tmp/surgsim_tool_fixture
// (another folder: set FixtureDir below, or env SURGSIM_TOOL_FIXTURE in the editor's environment).
//
// Scans the fixture folder, then the real instruments folder (<repo>/assets/instruments, which holds
// owner A's grasper_closed.glb), through ToolModelLoader, and returns JSON: per tool ID what was loaded,
// whether it reached a tool and through which hook, tip and bounds in tool space (tip should be at
// (0,0,0), the model behind it along -Z), jaw nodes and which way each moves when opened (left jaw of a
// grasper = lower, should move -Y), the tip marker in A's frame (ModelRoot space), how often
// ModelLoaded fired, and every logged problem. Ends by scanning the real folder again.
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using SurgSim;

static string F(double v) { return v.ToString("0.######", CultureInfo.InvariantCulture); }
static string V(Vector3 v) { return "[" + F(v.x) + "," + F(v.y) + "," + F(v.z) + "]"; }
static string S(string s) { return s == null ? "null" : "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ") + "\""; }

static Vector3 MeshCentre(Transform part, Transform frame)
{
    bool any = false; var b = new Bounds();
    foreach (MeshFilter mf in part.GetComponentsInChildren<MeshFilter>(true))
    {
        if (mf.sharedMesh == null) continue;
        Bounds mb = mf.sharedMesh.bounds;
        Vector3 p = frame.InverseTransformPoint(mf.transform.TransformPoint(mb.center));
        if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
    }
    return b.center;
}

string FixtureDir = System.Environment.GetEnvironmentVariable("SURGSIM_TOOL_FIXTURE");
if (string.IsNullOrEmpty(FixtureDir)) FixtureDir = "/tmp/surgsim_tool_fixture";

ToolModelLoader loader = ToolModelLoader.Instance;
if (loader == null) return "{\"error\":\"no ToolModelLoader in the scene (started with -noBootstrap?)\"}";

var events = new StringBuilder();
int eventCount = 0;
System.Action<Transform, string> onLoaded = (root, id) =>
{
    eventCount++;
    events.Append(events.Length > 0 ? "," : "").Append("{\"tool\":" + S(id) + ",\"model_root\":" + S(root != null ? root.name : null)
        + ",\"root_children\":" + (root != null ? root.childCount : -1) + "}");
};
ToolModelLoader.ModelLoaded += onLoaded;

string realDir = ToolModelLoader.InstrumentsDir;
var sb = new StringBuilder("{\"fixture_dir\":" + S(FixtureDir) + ",\"instruments_dir\":" + S(realDir) + ",\"scans\":[");
string[] dirs = { FixtureDir, realDir };
try
{
    for (int di = 0; di < dirs.Length; di++)
    {
        eventCount = 0; events.Length = 0;
        bool clean = await loader.ScanAsync(dirs[di]);
        await Task.Delay(1500);      // InstrumentRack may create tools a little later
        loader.AttachPending();
        await Task.Delay(200);

        sb.Append(di > 0 ? "," : "").Append("{\"dir\":" + S(dirs[di]) + ",\"clean\":" + (clean ? "true" : "false") + ",\"slots\":[");
        for (int i = 0; i < loader.Slots.Count; i++)
        {
            ToolModelLoader.Slot slot = loader.Slots[i];
            ToolModel m = slot.Model;
            sb.Append(i > 0 ? "," : "").Append("{\"tool\":" + S(slot.ToolId) + ",\"visual\":" + S(slot.Spec != null ? slot.Spec.VisualPath : null)
                + ",\"inferred\":" + (slot.Spec != null && slot.Spec.Inferred ? "true" : "false")
                + ",\"error\":" + S(slot.Error) + ",\"waiting\":" + S(slot.Waiting)
                + ",\"attached\":" + (slot.Attached ? "true" : "false")
                + ",\"host\":" + S(slot.Host != null ? slot.Host.GetType().Name : null)
                + ",\"hook\":" + S(slot.Host == null ? null : (slot.Host is IToolModelHost ? "IToolModelHost" : "InstrumentBase.SetVisual")));
            if (m != null)
            {
                Transform root = m.ModelRoot;
                Vector3 rs = root.lossyScale;
                Vector3 ms = m.transform.lossyScale;
                bool noMirror = rs.x * rs.y * rs.z > 0f && Mathf.Abs(Mathf.Abs(rs.x / ms.x) - 1f) < 1e-4f;
                sb.Append(",\"triangles\":" + m.Triangles + ",\"bounds_min\":" + V(m.LocalBounds.min) + ",\"bounds_max\":" + V(m.LocalBounds.max)
                    + ",\"tip_local\":" + V(m.TipLocal) + ",\"tip_node\":" + S(m.TipNode != null ? m.TipNode.name : null)
                    + ",\"tip_in_model_root\":" + (m.TipNode != null ? V(root.InverseTransformPoint(m.TipNode.position)) : "null")
                    + ",\"model_root\":" + S(root.name) + ",\"no_mirror_no_scale\":" + (noMirror ? "true" : "false")
                    + ",\"loaded_event_raised\":" + (m.LoadedRaised ? "true" : "false")
                    + ",\"parent\":" + S(m.transform.parent != null ? m.transform.parent.name : null)
                    + ",\"active\":" + (m.gameObject.activeInHierarchy ? "true" : "false") + ",\"jaws\":[");
                float keep = m.JawOpen;
                for (int j = 0; j < m.JawCount; j++)
                {
                    Transform node = m.JawNode(j);
                    m.SetJaw(0f); Vector3 closed = MeshCentre(node, m.transform);
                    m.SetJaw(1f); Vector3 open = MeshCentre(node, m.transform);
                    sb.Append(j > 0 ? "," : "").Append("{\"node\":" + S(node.name) + ",\"open_deg\":" + F(m.JawAngleDeg(j, 1f))
                        + ",\"hinge_in_model_root\":" + V(root.InverseTransformPoint(node.position))
                        + ",\"centre_move_when_opened\":" + V(open - closed) + "}");
                }
                m.SetJaw(keep);
                sb.Append("],\"proxies\":" + S(m.Proxies != null ? m.Proxies.Describe() : null));
            }
            sb.Append("}");
        }
        sb.Append("],\"model_loaded_events\":" + eventCount + ",\"events\":[" + events + "],\"problems\":[");
        for (int p = 0; p < loader.Problems.Count; p++) sb.Append(p > 0 ? "," : "").Append(S(loader.Problems[p]));
        sb.Append("]}");
    }
}
finally
{
    ToolModelLoader.ModelLoaded -= onLoaded;
}
await loader.ScanAsync(realDir); // leave the real models in place
sb.Append("]}");
return sb.ToString();
