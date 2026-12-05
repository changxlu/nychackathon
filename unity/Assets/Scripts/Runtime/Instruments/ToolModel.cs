using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// One instance of a tool model (owner A's GLB, imported by glTFast) made ready for a tool:
    ///
    ///   &lt;tool GameObject&gt;         origin = tip, local +Z = from the port to the tip (Grasper, InstrumentBase)
    ///     Model_&lt;tool_id&gt;         this component, identity under the tool
    ///       Aligned                a rotation and a translation that put the model's tip on the origin
    ///         &lt;GLB nodes&gt;         exactly as glTFast made them: X reflected once, no added flip or scale
    ///
    /// The alignment is rigid (no mirror, scale 1). Owner A's convention (assets/instruments/TOOL_SPEC.md)
    /// puts &lt;tool&gt;_root at the shaft centre by the handle with +Z toward the tip, so the model is
    /// slid back along its own axis until its tip marker (tip_ref_closed on the grasper, hinge at
    /// z = 0.330 m) sits on the origin. A model without a tip marker uses the most distal point of
    /// its meshes on the distal axis: the model origin is never assumed to be the tip.
    /// Jaw nodes are turned about their hinge axis from a 0..1 value; nothing else in the GLB
    /// hierarchy is moved, renamed or re-parented.
    /// </summary>
    [DefaultExecutionOrder(100)] // after Grasper.Update and InstrumentBase.LateUpdate, which move the jaw value
    public class ToolModel : MonoBehaviour
    {
        public const string ContentName = "Aligned";

        struct Jaw
        {
            public Transform Node;
            public Quaternion Rest;  // local rotation as imported
            public Vector3 Axis;     // hinge axis in Unity's numbers
            public float OpenDeg, ClosedDeg;
        }

        public string ToolId { get; private set; }
        public ToolSpec Spec { get; private set; }
        /// <summary>Parent of the GLB's nodes. Its local transform is the tip alignment.</summary>
        public Transform Content { get; private set; }
        /// <summary>
        /// The model in owner A's frame: local space of this transform is the GLB scene space as glTFast
        /// imported it (meters, +Z distal, +Y up, X reflected once, no added flip or scale). Same object as Content.
        /// </summary>
        public Transform ModelRoot { get { return Content; } }
        /// <summary>The node that marks the tip, or null when the tip is the most distal mesh point on the distal axis.</summary>
        public Transform TipNode { get; private set; }
        /// <summary>True once ToolModelLoader.ModelLoaded was raised for this instance (it is raised once per instance).</summary>
        public bool LoadedRaised { get; internal set; }
        /// <summary>Bounding box of the meshes in this transform's space (tool space: tip at the origin, +Z distal), meters, jaws as in the file.</summary>
        public Bounds LocalBounds { get; private set; }
        public int Triangles { get; private set; }
        public int JawCount { get { return _jaws.Count; } }
        /// <summary>Last value given to SetJaw: 0 = closed, 1 = fully open.</summary>
        public float JawOpen { get; private set; }
        /// <summary>When set, the jaws follow this tool's Jaw value every frame. The loader sets it on attach.</summary>
        public ITelemetryTool JawSource;
        /// <summary>Collider proxies built on this instance, or null.</summary>
        public ToolModelProxies Proxies;

        readonly List<Jaw> _jaws = new List<Jaw>();
        readonly List<Material> _owned = new List<Material>();
        readonly List<Material> _tint = new List<Material>();
        readonly List<Color> _tintBase = new List<Color>();
        Transform[] _nodes = new Transform[0];
        Vector3 _tipInContent; // tip in Content space when there is no tip node
        bool _jawApplied, _tinted;
        Color _tintColor;
        static Material _baseMaterial;

        public Transform JawNode(int index) { return index >= 0 && index < _jaws.Count ? _jaws[index].Node : null; }

        /// <summary>Angle of a jaw about its hinge axis for an open value, degrees (the spec's sign).</summary>
        public float JawAngleDeg(int index, float open01)
        {
            if (index < 0 || index >= _jaws.Count) return 0f;
            return Mathf.Lerp(_jaws[index].ClosedDeg, _jaws[index].OpenDeg, Mathf.Clamp01(open01));
        }

        /// <summary>A jaw node's local rotation for an open value (0 closed, 1 open), as SetJaw sets it. Identity for a bad index.</summary>
        public Quaternion JawLocalRotation(int index, float open01)
        {
            if (index < 0 || index >= _jaws.Count) return Quaternion.identity;
            return _jaws[index].Rest * Quaternion.AngleAxis(JawAngleDeg(index, open01), _jaws[index].Axis);
        }

        /// <summary>Where the tip is in this transform's space. (0,0,0) after a correct build.</summary>
        public Vector3 TipLocal
        {
            get
            {
                if (Content == null) return Vector3.zero;
                return transform.InverseTransformPoint(TipNode != null ? TipNode.position : Content.TransformPoint(_tipInContent));
            }
        }

        /// <summary>
        /// Finds a GLB node by name, or by slash-joined path from the GLB scene root ("grasper_root/grasper_shaft").
        /// Null with error set when it is missing, or when a bare name fits more than one node.
        /// </summary>
        public Transform FindNode(string nameOrPath, out string error)
        {
            error = null;
            if (Content == null || string.IsNullOrEmpty(nameOrPath)) { error = "no node name given"; return null; }
            if (nameOrPath.IndexOf('/') >= 0)
            {
                Transform t = Content.Find(nameOrPath);
                // glTFast adds one scene object between Content and the nodes when a GLB has several root nodes.
                for (int i = 0; t == null && i < Content.childCount; i++) t = Content.GetChild(i).Find(nameOrPath);
                if (t == null) error = "node '" + nameOrPath + "' is not in the model";
                return t;
            }
            Transform found = null;
            int count = 0;
            for (int i = 0; i < _nodes.Length; i++)
            {
                if (_nodes[i] == null || _nodes[i] == Content || _nodes[i].name != nameOrPath) continue;
                if (found == null) found = _nodes[i];
                count++;
            }
            if (count == 0) error = "node '" + nameOrPath + "' is not in the model";
            else if (count > 1)
            {
                error = "node name '" + nameOrPath + "' is used by " + count.ToString(CultureInfo.InvariantCulture) + " nodes; give its path from the scene root";
                found = null;
            }
            return found;
        }

        /// <summary>
        /// Call once, after glTFast instantiated the GLB under content (a child of this object with an
        /// identity transform). Resolves tip and jaws, aligns the tip to the origin and checks the model.
        /// Returns null when the model is usable, else the reason it must not be attached.
        /// </summary>
        public string Build(ToolSpec spec, string toolId, Transform content, List<string> warnings)
        {
            if (spec == null || content == null) return "no model to build";
            Spec = spec;
            ToolId = toolId;
            Content = content;
            _nodes = content.GetComponentsInChildren<Transform>(true);
            _jaws.Clear();

            string error;
            // ---- tip
            TipNode = null;
            if (spec.TipNode != null)
            {
                if (spec.TipNode.Length > 0)
                {
                    TipNode = FindNode(spec.TipNode, out error);
                    if (TipNode == null) return "tip_node: " + error;
                }
            }
            else
            {
                for (int i = 0; i < ToolSpec.DefaultTipNodes.Length && TipNode == null; i++)
                    TipNode = FindNode(ToolSpec.DefaultTipNodes[i], out error);
            }

            // ---- jaws
            if (spec.Jaws != null)
            {
                for (int i = 0; i < spec.Jaws.Length; i++)
                {
                    ToolSpecJaw j = spec.Jaws[i];
                    Transform node = FindNode(j.Node, out error);
                    if (node == null) return "missing jaw node: " + error;
                    AddJaw(node, new Vector3(j.AxisX, j.AxisY, j.AxisZ), j.OpenDeg, j.ClosedDeg);
                }
                if (spec.Jaws.Length == 0 && ToolSpec.ExpectsJaws(toolId) && warnings != null)
                    warnings.Add("declares no jaws, so the " + toolId + " model will not open or close");
            }
            else
            {
                error = InferJaws(toolId);
                if (error != null) return error;
            }

            // ---- alignment: tip to the origin, distal axis to +Z. Rigid: no mirror, no scale.
            // The spec gives the axis in authored glTF coordinates; glTFast reflected the nodes in X
            // once, so the same single reflection turns that axis into Unity's numbers.
            Vector3 distal = new Vector3(-spec.DistalX, spec.DistalY, spec.DistalZ);
            if (distal.sqrMagnitude < 1e-12f) distal = Vector3.forward;
            distal.Normalize();
            Quaternion rot = Vector3.Dot(distal, Vector3.forward) < -0.9999f
                ? Quaternion.AngleAxis(180f, Vector3.up) // keeps +Y up; FromToRotation would pick an arbitrary roll
                : Quaternion.FromToRotation(distal, Vector3.forward);
            content.localPosition = Vector3.zero;
            content.localRotation = Quaternion.identity;
            content.localScale = Vector3.one;
            Vector3 tip = TipNode != null ? content.InverseTransformPoint(TipNode.position) : Vector3.zero;
            content.localRotation = rot;

            // ---- size and direction, measured with the rotation only
            bool any = false;
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            int triangles = 0;
            foreach (MeshFilter mf in content.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = mf.sharedMesh;
                if (mesh == null) continue;
                for (int sub = 0; sub < mesh.subMeshCount; sub++) triangles += (int)(mesh.GetIndexCount(sub) / 3);
                Bounds mb = mesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var local = new Vector3(
                        (corner & 1) == 0 ? mb.min.x : mb.max.x,
                        (corner & 2) == 0 ? mb.min.y : mb.max.y,
                        (corner & 4) == 0 ? mb.min.z : mb.max.z);
                    Vector3 p = transform.InverseTransformPoint(mf.transform.TransformPoint(local));
                    if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; }
                    else bounds.Encapsulate(p);
                }
            }
            Triangles = triangles;
            if (!any || triangles == 0) return "contains no triangles";

            // No tip marker: the most distal mesh point on the shaft axis (owner A's root is at the
            // handle end, so its origin is not the tip).
            Vector3 tipAligned = TipNode != null ? rot * tip : new Vector3(0f, 0f, bounds.max.z);
            _tipInContent = Quaternion.Inverse(rot) * tipAligned;
            if (TipNode == null && warnings != null)
                warnings.Add("has no tip node (" + string.Join(", ", ToolSpec.DefaultTipNodes) + ", or tip_node in " + ToolSpec.FileName
                             + "); the tip is taken as the most distal mesh point on the distal axis, " + M(bounds.max.z) + " m from the model origin");
            content.localPosition = -tipAligned;
            bounds.center -= tipAligned;
            LocalBounds = bounds;

            Vector3 size = bounds.size;
            float largest = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            if (largest < ToolSpec.MinExtentM || largest > ToolSpec.MaxExtentM)
                return "wrong units: its bounding box is " + M(size.x) + " x " + M(size.y) + " x " + M(size.z)
                     + " m, and an instrument is between " + M(ToolSpec.MinExtentM) + " and " + M(ToolSpec.MaxExtentM)
                     + " m long. glTF is in meters (a file in millimetres comes out 1000 times too big)";
            if (bounds.max.z > ToolSpec.TipToleranceM)
                return "reaches " + M(bounds.max.z * 1000f) + " mm beyond its tip node '" + (TipNode != null ? TipNode.name : "?")
                     + "'. The tip node (tip_node, else " + string.Join(", ", ToolSpec.DefaultTipNodes)
                     + ") must be at the distal end, with the shaft behind it along -distal_axis";

            if (warnings != null)
            {
                for (int i = 0; i < _nodes.Length; i++)
                {
                    Transform t = _nodes[i];
                    if (t == null || t == content) continue;
                    Vector3 s = t.localScale;
                    if (Mathf.Abs(s.x - 1f) > 1e-4f || Mathf.Abs(s.y - 1f) > 1e-4f || Mathf.Abs(s.z - 1f) > 1e-4f)
                    {
                        warnings.Add("node '" + t.name + "' has scale (" + M(s.x) + ", " + M(s.y) + ", " + M(s.z) + "); tool nodes should have scale 1");
                        break;
                    }
                }
            }

            Dress(warnings);
            return null;
        }

        void AddJaw(Transform node, Vector3 authoredAxis, float openDeg, float closedDeg)
        {
            // glTFast turns an authored rotation (x, y, z, w) into (x, -y, -z, w). For a rotation by an
            // angle about an axis that is the same angle about (x, -y, -z): the one X reflection again.
            var axis = new Vector3(authoredAxis.x, -authoredAxis.y, -authoredAxis.z);
            if (axis.sqrMagnitude < 1e-12f) axis = Vector3.right;
            _jaws.Add(new Jaw { Node = node, Rest = node.localRotation, Axis = axis.normalized, OpenDeg = openDeg, ClosedDeg = closedDeg });
        }

        // No tool.json: two nodes named "...jaw..." that extend along +Z from their hinge and meet
        // on a horizontal plane. The lower one opens downward, the upper one upward.
        string InferJaws(string toolId)
        {
            var found = new List<Transform>();
            for (int i = 0; i < _nodes.Length; i++)
            {
                Transform t = _nodes[i];
                if (t == null || t == Content) continue;
                if (t.name.IndexOf(ToolSpec.JawNameHint, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (t.GetComponentInChildren<MeshFilter>(true) == null) continue; // a marker, not a part
                bool nested = false;
                for (int k = 0; k < found.Count; k++) if (t.IsChildOf(found[k])) nested = true;
                if (!nested) found.Add(t);
            }
            if (found.Count == 0)
            {
                if (!ToolSpec.ExpectsJaws(toolId)) return null;
                return "missing jaw nodes: no node name contains '" + ToolSpec.JawNameHint + "'. Each jaw must be its own node pivoted at its hinge, or the model needs a "
                     + ToolSpec.FileName + " that lists its jaws (\"jaws\":[] for a rigid model)";
            }
            if (found.Count != 2)
                return found.Count.ToString(CultureInfo.InvariantCulture) + " jaw nodes found by name; only a two-jaw model can be read without a " + ToolSpec.FileName;

            Vector3 a, b, aLocal, bLocal;
            if (!MeshCentre(found[0], Content, out a) || !MeshCentre(found[1], Content, out b)
                || !MeshCentre(found[0], found[0], out aLocal) || !MeshCentre(found[1], found[1], out bLocal))
                return "a jaw node has no mesh";
            if (aLocal.z <= 0f || bLocal.z <= 0f || Mathf.Abs(a.y - b.y) < 2e-5f)
                return "cannot tell which way jaws '" + found[0].name + "' and '" + found[1].name + "' open (they should run along +Z from their hinges, one above the other). Describe them in a " + ToolSpec.FileName;

            // A positive angle about X takes a +Z jaw toward -Y, so the lower jaw gets the positive angle.
            bool firstIsLower = a.y < b.y;
            AddJaw(found[0], Vector3.right, firstIsLower ? ToolSpec.DefaultJawOpenDeg : -ToolSpec.DefaultJawOpenDeg, 0f);
            AddJaw(found[1], Vector3.right, firstIsLower ? -ToolSpec.DefaultJawOpenDeg : ToolSpec.DefaultJawOpenDeg, 0f);
            return null;
        }

        static bool MeshCentre(Transform part, Transform frame, out Vector3 centre)
        {
            centre = Vector3.zero;
            bool any = false;
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            foreach (MeshFilter mf in part.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var local = new Vector3(
                        (corner & 1) == 0 ? mb.min.x : mb.max.x,
                        (corner & 2) == 0 ? mb.min.y : mb.max.y,
                        (corner & 4) == 0 ? mb.min.z : mb.max.z);
                    Vector3 p = frame.InverseTransformPoint(mf.transform.TransformPoint(local));
                    if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; }
                    else bounds.Encapsulate(p);
                }
            }
            centre = bounds.center;
            return any;
        }

        // Our own materials (no dependency on glTFast's shaders being in a build), one per renderer
        // slot so a tint on the jaws cannot leak onto the shaft. Colour, metallic and roughness are kept.
        void Dress(List<string> warnings)
        {
            if (_baseMaterial == null)
            {
                GameObject probe = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                probe.SetActive(false); // never drawn, never in the physics scene
                _baseMaterial = probe.GetComponent<Renderer>().sharedMaterial; // built-in default, present in editor and builds
                Destroy(probe);
            }
            foreach (Renderer r in Content.GetComponentsInChildren<Renderer>(true))
            {
                Material[] source = r.sharedMaterials;
                var mats = new Material[Mathf.Max(1, source.Length)];
                for (int k = 0; k < mats.Length; k++)
                {
                    Material src = k < source.Length ? source[k] : null;
                    var mat = new Material(_baseMaterial);
                    mat.name = "Tool_" + ToolId + "_" + r.name;
                    Color colour = new Color(0.72f, 0.74f, 0.76f);
                    float metallic = 0.6f, roughness = 0.4f;
                    if (src != null)
                    {
                        if (src.HasProperty("baseColorFactor")) colour = src.GetColor("baseColorFactor");
                        else if (src.HasProperty("_Color")) colour = src.GetColor("_Color");
                        if (src.HasProperty("metallicFactor")) metallic = src.GetFloat("metallicFactor");
                        if (src.HasProperty("roughnessFactor")) roughness = src.GetFloat("roughnessFactor");
                    }
                    mat.color = colour;
                    if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", Mathf.Clamp01(metallic));
                    if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", Mathf.Clamp01(1f - roughness));
                    mats[k] = mat;
                    _owned.Add(mat);
                }
                r.sharedMaterials = mats;
            }

            // What SetTint colours: the nodes the spec names, else the jaws.
            _tint.Clear();
            _tintBase.Clear();
            if (Spec.TintNodes != null)
            {
                string error;
                for (int i = 0; i < Spec.TintNodes.Length; i++)
                {
                    Transform node = FindNode(Spec.TintNodes[i], out error);
                    if (node != null) AddTint(node);
                    else if (warnings != null) warnings.Add("tint_nodes: " + error);
                }
            }
            else
            {
                for (int i = 0; i < _jaws.Count; i++) AddTint(_jaws[i].Node);
            }
        }

        void AddTint(Transform node)
        {
            foreach (Renderer r in node.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                for (int k = 0; k < mats.Length; k++)
                {
                    if (mats[k] == null || _tint.Contains(mats[k])) continue;
                    _tint.Add(mats[k]);
                    _tintBase.Add(mats[k].color);
                }
            }
        }

        /// <summary>
        /// Puts this model under a tool: identity transform, so the tool's origin is the model's tip
        /// and the tool's +Z is the model's distal axis. Activates the model.
        /// </summary>
        public void AttachTo(Transform tool)
        {
            if (tool == null) return;
            if (transform.parent != tool) transform.SetParent(tool, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;
            if (!gameObject.activeSelf) gameObject.SetActive(true);
        }

        /// <summary>Takes this model off its tool: inactive under holder, jaws no longer driven.</summary>
        public void Park(Transform holder)
        {
            JawSource = null;
            if (gameObject.activeSelf) gameObject.SetActive(false);
            if (transform.parent != holder) transform.SetParent(holder, false);
        }

        /// <summary>Opens the jaws: 0 = closed, 1 = fully open (the Contract 2 "jaw" value).</summary>
        public void SetJaw(float open01)
        {
            open01 = Mathf.Clamp01(open01);
            if (_jawApplied && open01 == JawOpen) return;
            JawOpen = open01;
            _jawApplied = true;
            for (int i = 0; i < _jaws.Count; i++)
            {
                if (_jaws[i].Node != null) _jaws[i].Node.localRotation = JawLocalRotation(i, open01);
            }
        }

        /// <summary>Colours the working end (the jaws, or the spec's tint_nodes). Cheap to call every frame.</summary>
        public void SetTint(Color colour)
        {
            if (_tinted && colour == _tintColor) return;
            _tinted = true;
            _tintColor = colour;
            for (int i = 0; i < _tint.Count; i++) if (_tint[i] != null) _tint[i].color = colour;
        }

        /// <summary>Back to the model's own colours.</summary>
        public void ClearTint()
        {
            if (!_tinted) return;
            _tinted = false;
            for (int i = 0; i < _tint.Count; i++) if (_tint[i] != null) _tint[i].color = _tintBase[i];
        }

        void LateUpdate()
        {
            if (JawSource != null && _jaws.Count > 0) SetJaw(JawSource.Jaw);
        }

        /// <summary>
        /// Destroys the materials this instance made. Safe to call twice, and on an instance Unity has
        /// already destroyed (OnDestroy does not run for an object that was never active).
        /// </summary>
        public void ReleaseMaterials()
        {
            for (int i = 0; i < _owned.Count; i++) if (_owned[i] != null) Destroy(_owned[i]);
            _owned.Clear();
            _tint.Clear();
            _tintBase.Clear();
        }

        void OnDestroy() { ReleaseMaterials(); }

        static string M(float v) { return v.ToString("0.####", CultureInfo.InvariantCulture); }
    }
}
