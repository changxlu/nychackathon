using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Collider proxies of one tool model, read from owner A's contact reference JSON
    /// (assets/instruments/grasper/companion-v2/grasper_contact_reference.json, schema_version 2).
    /// Parsed once per file and shared by every instance of the model (grasper_L and grasper_R).
    ///
    /// Only what a collider needs is read: each body's parent node, its shape and its own node
    /// transform. The file's coordinates are authored glTF (right-handed); they are reflected in X
    /// exactly once here, which is what glTFast does to the visual, so both end up in the same frame.
    ///
    /// A shape centre is used once: a capsule's centre becomes CapsuleCollider.center, and hull
    /// points already carry their offset. "local_center_m" is a bounding-box midpoint for
    /// reference and is never read, and no body node is moved by it.
    /// Gold patches (the gripping faces) are labels, not colliders, and are not read here.
    /// </summary>
    public class ToolModelProxySet
    {
        public const int SchemaVersion = 2;

        public class Body
        {
            public string Id;
            /// <summary>Slash-joined path of the visual node this body rides on.</summary>
            public string ParentPath;
            /// <summary>Name of the group object created under that node.</summary>
            public string Carrier;
            public bool IsCapsule;
            // Capsule (Unity numbers).
            public Vector3 Centre;
            public int Axis; // 0 = X, 1 = Y, 2 = Z
            public float Radius, Height;
            // Convex body (Unity numbers).
            public Vector3[] Points;
            public Mesh Mesh;
            // The body's own node under its carrier. Identity in owner A's file.
            public Vector3 LocalPosition = Vector3.zero;
            public Quaternion LocalRotation = Quaternion.identity;
            public Vector3 LocalScale = Vector3.one;
        }

        public class CarrierPose
        {
            public string Name;
            public Vector3 LocalPosition = Vector3.zero;
            public Quaternion LocalRotation = Quaternion.identity;
            public Vector3 LocalScale = Vector3.one;
        }

        public string Path { get; private set; }
        /// <summary>"tool_instance_ids" of the file; empty when it names none.</summary>
        public string[] ToolIds { get; private set; }
        public readonly List<Body> Bodies = new List<Body>();
        public readonly List<CarrierPose> Carriers = new List<CarrierPose>();
        public int CapsuleCount { get; private set; }
        public int ConvexCount { get; private set; }

        public bool Serves(string toolId)
        {
            return ToolIds.Length == 0 || Array.IndexOf(ToolIds, toolId) >= 0;
        }

        public CarrierPose FindCarrier(string name)
        {
            for (int i = 0; i < Carriers.Count; i++) if (Carriers[i].Name == name) return Carriers[i];
            return null;
        }

        /// <summary>Destroys the hull meshes. Call after every collider that used them is gone.</summary>
        public void Dispose()
        {
            for (int i = 0; i < Bodies.Count; i++)
            {
                if (Bodies[i].Mesh != null) UnityEngine.Object.Destroy(Bodies[i].Mesh);
                Bodies[i].Mesh = null;
            }
        }

        /// <summary>Reads the file (main thread: it creates meshes). Any problem fails the whole file: null, with error set.</summary>
        public static ToolModelProxySet Load(string path, out string error)
        {
            error = null;
            var set = new ToolModelProxySet { Path = path, ToolIds = new string[0] };
            try
            {
                var root = MiniJson.Parse(File.ReadAllText(path)) as Dictionary<string, object>;
                if (root == null) return Fail(set, "is not a JSON object", out error);

                double version;
                if (!Num(root, "schema_version", out version) || version != SchemaVersion)
                    return Fail(set, "has schema_version " + (root.ContainsKey("schema_version") ? Convert.ToString(root["schema_version"], CultureInfo.InvariantCulture) : "(none)")
                                     + ", this build reads " + SchemaVersion.ToString(CultureInfo.InvariantCulture), out error);

                var frame = Obj(root, "frame");
                string unit = frame != null ? Str(frame, "length_unit") : null;
                if (unit != "metre" && unit != "meter" && unit != "m")
                    return Fail(set, "has frame.length_unit '" + unit + "'; proxies must be in meters", out error);
                if (frame.ContainsKey("scale"))
                {
                    Vector3 scale;
                    if (!Vec(frame["scale"], out scale) || (scale - Vector3.one).sqrMagnitude > 1e-10f)
                        return Fail(set, "has a frame.scale other than [1,1,1]", out error);
                }

                var ids = root.ContainsKey("tool_instance_ids") ? root["tool_instance_ids"] as List<object> : null;
                if (ids != null)
                {
                    var list = new List<string>();
                    foreach (object o in ids)
                    {
                        string id = o as string;
                        if (!Ids.IsValidTool(id)) return Fail(set, "names unknown tool ID '" + id + "' in tool_instance_ids (AGENTS.md 2.3)", out error);
                        list.Add(id);
                    }
                    set.ToolIds = list.ToArray();
                }

                var carriers = root.ContainsKey("carriers") ? root["carriers"] as List<object> : null;
                if (carriers != null)
                {
                    foreach (object o in carriers)
                    {
                        var c = o as Dictionary<string, object>;
                        string name = c != null ? Str(c, "name") : null;
                        if (string.IsNullOrEmpty(name)) return Fail(set, "has a carrier without a name", out error);
                        var pose = new CarrierPose { Name = name };
                        string why = ReadPose(c, "attached_local_translation_m", "attached_local_rotation_xyzw", "attached_local_scale",
                                              out pose.LocalPosition, out pose.LocalRotation, out pose.LocalScale);
                        if (why != null) return Fail(set, "carrier '" + name + "': " + why, out error);
                        set.Carriers.Add(pose);
                    }
                }

                var bodies = root.ContainsKey("bodies") ? root["bodies"] as List<object> : null;
                if (bodies == null || bodies.Count == 0) return Fail(set, "lists no bodies", out error);
                var seen = new HashSet<string>();
                foreach (object o in bodies)
                {
                    var b = o as Dictionary<string, object>;
                    if (b == null) return Fail(set, "has a body that is not an object", out error);
                    string id = Str(b, "id");
                    if (string.IsNullOrEmpty(id) || !seen.Add(id)) return Fail(set, "has a body with a missing or repeated id ('" + id + "')", out error);
                    if (b.ContainsKey("is_independent_collider") && !(b["is_independent_collider"] is bool && (bool)b["is_independent_collider"]))
                        continue; // a label, not a collider

                    var body = new Body { Id = id, ParentPath = Str(b, "visual_parent_path"), Carrier = Str(b, "carrier") };
                    if (string.IsNullOrEmpty(body.ParentPath)) return Fail(set, "body '" + id + "' has no visual_parent_path", out error);
                    if (string.IsNullOrEmpty(body.Carrier)) body.Carrier = "attach_proxies";
                    string poseError = ReadPose(b, "local_origin_translation_m", "local_rotation_xyzw", "local_scale",
                                                out body.LocalPosition, out body.LocalRotation, out body.LocalScale);
                    if (poseError != null) return Fail(set, "body '" + id + "': " + poseError, out error);

                    string shape = Str(b, "shape_type");
                    if (shape == "analytic_capsule")
                    {
                        var cap = Obj(b, "analytic_capsule");
                        double axis, radius, height;
                        Vector3 centre;
                        if (cap == null || !cap.ContainsKey("center_m") || !Vec(cap["center_m"], out centre)
                            || !Num(cap, "axis_index_xyz", out axis) || !Num(cap, "radius_m", out radius) || !Num(cap, "height_including_caps_m", out height))
                            return Fail(set, "body '" + id + "' needs analytic_capsule with center_m, axis_index_xyz, radius_m, height_including_caps_m", out error);
                        if (axis != 0 && axis != 1 && axis != 2) return Fail(set, "body '" + id + "': axis_index_xyz must be 0, 1 or 2", out error);
                        if (!(radius >= 0.0002 && radius <= 0.05) || !(height >= 2 * radius && height <= 1.0))
                            return Fail(set, "body '" + id + "': capsule radius " + G(radius) + " m, height " + G(height) + " m is not a plausible instrument part (wrong units?)", out error);
                        body.IsCapsule = true;
                        body.Centre = ReflectX(centre);
                        body.Axis = (int)axis;
                        body.Radius = (float)radius;
                        body.Height = (float)height;
                        set.CapsuleCount++;
                    }
                    else if (shape == "convex_hull")
                    {
                        var pts = b.ContainsKey("convex_vertices_m") ? b["convex_vertices_m"] as List<object> : null;
                        if (pts == null) return Fail(set, "body '" + id + "' has no convex_vertices_m", out error);
                        var xyz = new double[pts.Count * 3];
                        body.Points = new Vector3[pts.Count];
                        for (int i = 0; i < pts.Count; i++)
                        {
                            var p = pts[i] as List<object>;
                            if (p == null || p.Count != 3 || !(p[0] is double) || !(p[1] is double) || !(p[2] is double))
                                return Fail(set, "body '" + id + "': convex_vertices_m[" + i.ToString(CultureInfo.InvariantCulture) + "] is not [x,y,z]", out error);
                            // The one X reflection (authored glTF to Unity). The hull is triangulated after it,
                            // so the triangles come out facing outward without a separate winding swap.
                            xyz[i * 3] = -(double)p[0];
                            xyz[i * 3 + 1] = (double)p[1];
                            xyz[i * 3 + 2] = (double)p[2];
                            if (Math.Abs(xyz[i * 3]) > 1.0 || Math.Abs(xyz[i * 3 + 1]) > 1.0 || Math.Abs(xyz[i * 3 + 2]) > 1.0)
                                return Fail(set, "body '" + id + "' has a point more than 1 m from its node; proxies must be in meters", out error);
                            body.Points[i] = new Vector3((float)xyz[i * 3], (float)xyz[i * 3 + 1], (float)xyz[i * 3 + 2]);
                        }
                        string hullError;
                        int[] triangles = ToolModelHull.Triangulate(xyz, out hullError);
                        if (triangles == null) return Fail(set, "body '" + id + "': " + hullError, out error);

                        var mesh = new Mesh { name = id };
                        mesh.vertices = body.Points;
                        mesh.triangles = triangles;
                        mesh.RecalculateNormals();
                        mesh.RecalculateBounds();
                        body.Mesh = mesh;
                        set.ConvexCount++;
                    }
                    else
                    {
                        return Fail(set, "body '" + id + "' has unknown shape_type '" + shape + "' (known: analytic_capsule, convex_hull)", out error);
                    }
                    set.Bodies.Add(body);
                }
                if (set.Bodies.Count == 0) return Fail(set, "lists no independent collider", out error);

                var counts = Obj(root, "counts");
                double expected;
                if (counts != null && Num(counts, "independent_colliders", out expected) && (int)expected != set.Bodies.Count)
                    return Fail(set, "says counts.independent_colliders = " + G(expected) + " but lists " + set.Bodies.Count.ToString(CultureInfo.InvariantCulture), out error);
                return set;
            }
            catch (Exception e)
            {
                return Fail(set, "could not be read: " + e.Message, out error);
            }
        }

        static ToolModelProxySet Fail(ToolModelProxySet partial, string what, out string error)
        {
            partial.Dispose();
            error = partial.Path + " " + what + ". Ask A.";
            return null;
        }

        // A node transform in authored glTF, turned into Unity's numbers the way glTFast turns the
        // visual's node transforms: position (-x, y, z), rotation (x, -y, -z, w), scale unchanged.
        static string ReadPose(Dictionary<string, object> obj, string positionKey, string rotationKey, string scaleKey,
                               out Vector3 position, out Quaternion rotation, out Vector3 scale)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            scale = Vector3.one;
            if (obj.ContainsKey(positionKey))
            {
                Vector3 p;
                if (!Vec(obj[positionKey], out p)) return positionKey + " is not [x,y,z]";
                position = ReflectX(p);
            }
            if (obj.ContainsKey(rotationKey))
            {
                var q = obj[rotationKey] as List<object>;
                if (q == null || q.Count != 4 || !(q[0] is double) || !(q[1] is double) || !(q[2] is double) || !(q[3] is double))
                    return rotationKey + " is not [x,y,z,w]";
                var raw = new Quaternion((float)(double)q[0], -(float)(double)q[1], -(float)(double)q[2], (float)(double)q[3]);
                float len = Mathf.Sqrt(raw.x * raw.x + raw.y * raw.y + raw.z * raw.z + raw.w * raw.w);
                if (len < 1e-6f) return rotationKey + " is a zero quaternion";
                rotation = new Quaternion(raw.x / len, raw.y / len, raw.z / len, raw.w / len);
            }
            if (obj.ContainsKey(scaleKey))
            {
                if (!Vec(obj[scaleKey], out scale)) return scaleKey + " is not [x,y,z]";
                if ((scale - Vector3.one).sqrMagnitude > 1e-10f) return scaleKey + " is not [1,1,1]; proxies must not be scaled";
            }
            return null;
        }

        static Vector3 ReflectX(Vector3 v) { return new Vector3(-v.x, v.y, v.z); }

        static bool Vec(object value, out Vector3 v)
        {
            v = Vector3.zero;
            var list = value as List<object>;
            if (list == null || list.Count != 3 || !(list[0] is double) || !(list[1] is double) || !(list[2] is double)) return false;
            v = new Vector3((float)(double)list[0], (float)(double)list[1], (float)(double)list[2]);
            return true;
        }

        static Dictionary<string, object> Obj(Dictionary<string, object> obj, string key)
        {
            object value;
            return obj.TryGetValue(key, out value) ? value as Dictionary<string, object> : null;
        }

        static string Str(Dictionary<string, object> obj, string key)
        {
            object value;
            return obj.TryGetValue(key, out value) ? value as string : null;
        }

        static bool Num(Dictionary<string, object> obj, string key, out double number)
        {
            number = 0;
            object value;
            if (!obj.TryGetValue(key, out value) || !(value is double)) return false;
            number = (double)value;
            return !double.IsNaN(number) && !double.IsInfinity(number);
        }

        static string G(double v) { return v.ToString("0.######", CultureInfo.InvariantCulture); }
    }
}
