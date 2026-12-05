// Run in Play mode with: unity command script eval --file cs-tests/playmode/CaseImport.cs
// Loads every case under <repo>/assets through CaseView and reports world-space mesh statistics as JSON,
// for check_case_import.py to compare with the raw GLB files (AGENTS.md 2.1, liver-on-right test).
using System.Globalization;
using System.Linq;
using System.Text;
using SurgSim;

static string F(double v) { return v.ToString("R", CultureInfo.InvariantCulture); }
static string V(Vector3 v) { return "[" + F(v.x) + "," + F(v.y) + "," + F(v.z) + "]"; }

var sb = new StringBuilder("{");
var view = Object.FindAnyObjectByType<CaseView>();
string[] cases = CaseLoader.ListCases();
for (int ci = 0; ci < cases.Length; ci++)
{
    bool ok = await view.Show(cases[ci]);
    sb.Append(ci > 0 ? "," : "").Append("\"" + cases[ci] + "\":{\"loaded\":" + (ok ? "true" : "false") + ",\"structures\":{");
    if (ok)
    {
        for (int si = 0; si < view.Current.Structures.Count; si++)
        {
            AnatomyStructure st = view.Current.Structures[si];
            Vector3 sum = Vector3.zero, mn = Vector3.one * 1e9f, mx = Vector3.one * -1e9f;
            double vol = 0; int verts = 0; bool identity = true;
            foreach (Transform tr in st.GetComponentsInChildren<Transform>())
                if ((tr.lossyScale - Vector3.one).magnitude > 1e-5f || Quaternion.Angle(tr.rotation, Quaternion.identity) > 0.01f || tr.position.magnitude > 1e-6f) identity = false;
            foreach (MeshFilter mf in st.GetComponentsInChildren<MeshFilter>())
            {
                Vector3[] vs = mf.sharedMesh.vertices;
                Matrix4x4 m = mf.transform.localToWorldMatrix;
                var w = new Vector3[vs.Length];
                for (int i = 0; i < vs.Length; i++) { w[i] = m.MultiplyPoint3x4(vs[i]); sum += w[i]; mn = Vector3.Min(mn, w[i]); mx = Vector3.Max(mx, w[i]); }
                verts += vs.Length;
                int[] t = mf.sharedMesh.triangles;
                for (int i = 0; i < t.Length; i += 3) vol += Vector3.Dot(w[t[i]], Vector3.Cross(w[t[i + 1]], w[t[i + 2]])) / 6.0;
            }
            sb.Append(si > 0 ? "," : "").Append("\"" + st.Id + "\":{\"verts\":" + verts + ",\"tris\":" + st.Triangles
                + ",\"centroid\":" + V(sum / Mathf.Max(1, verts)) + ",\"min\":" + V(mn) + ",\"max\":" + V(mx)
                + ",\"signed_volume_ml\":" + F(vol * 1e6) + ",\"identity_transforms\":" + (identity ? "true" : "false")
                + ",\"colliders\":" + st.GetComponentsInChildren<MeshCollider>().Length + "}");
        }
    }
    sb.Append("},\"error\":" + (ok ? "null" : "\"load failed, see the Unity console\"") + "}");
}
await view.Show(null); // back to the peg board
sb.Append("}");
return sb.ToString();
