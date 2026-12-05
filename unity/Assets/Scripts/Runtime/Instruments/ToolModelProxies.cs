using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SurgSim
{
    /// <summary>What the proxy colliders of a tool model do.</summary>
    public enum ToolProxyMode
    {
        /// <summary>Built but inactive: no PhysX shapes, nothing can touch them. The default.</summary>
        Off,
        /// <summary>Active as triggers: they report overlaps and push nothing.</summary>
        Trigger,
        /// <summary>Active as solid kinematic colliders: they push dynamic bodies.</summary>
        Solid
    }

    /// <summary>
    /// Collider proxies on one tool model instance, built from owner A's contact reference
    /// (ToolModelProxySet). For the grasper: one capsule on the shaft and five convex bodies on each
    /// jaw, so the window in each jaw stays open.
    ///
    /// Owner A's attach recipe, kept exactly: one new group object per visual node
    /// (attach_grasper_shaft, attach_grasper_jaw_left, attach_grasper_jaw_right) is added under that
    /// node with an identity transform, and the bodies go under it. No original node is moved,
    /// renamed or re-parented, the hinge offset is not added again (the jaw node already carries it),
    /// and the bodies turn with the jaw because they are its children.
    ///
    /// Same-instrument exception: every body on one jaw ignores every body on the other jaw
    /// (5 x 5 pairs on the grasper), so the jaws can close to zero gap. Nothing else is masked.
    /// Contact offset is ToolSpec.ProxyContactOffsetM (0.30 mm) on every proxy collider.
    ///
    /// The mode starts Off because the peg transfer relies on tools having no solid collider: a
    /// solid jaw would push objects off their pegs, and PegObject counts any collision of a
    /// released object as its landing. Turn them on per tool with SetMode, or for every tool with
    /// the command line switch "-toolProxies trigger|solid".
    /// </summary>
    public class ToolModelProxies : MonoBehaviour
    {
        public ToolProxyMode Mode { get; private set; }
        public float ContactOffsetM { get; private set; }
        public int BodyCount { get { return _colliders.Count; } }
        public int CapsuleCount { get; private set; }
        public int ConvexCount { get; private set; }
        /// <summary>Number of same-instrument collider pairs that ignore each other.</summary>
        public int IgnoredPairCount { get { return _pairs.Count / 2; } }

        readonly List<Collider> _colliders = new List<Collider>();
        readonly List<int> _group = new List<int>();   // index of the jaw the body rides on, or -1
        readonly List<Collider> _pairs = new List<Collider>(); // a0, b0, a1, b1, ...
        readonly List<GameObject> _carriers = new List<GameObject>();
        Rigidbody _ownBody;
        bool _dirty;

        public Collider ColliderAt(int index) { return index >= 0 && index < _colliders.Count ? _colliders[index] : null; }

        /// <summary>The proxy collider with this body id ("px_left_heel"), or null.</summary>
        public Collider Find(string bodyId)
        {
            for (int i = 0; i < _colliders.Count; i++)
                if (_colliders[i] != null && _colliders[i].name == bodyId) return _colliders[i];
            return null;
        }

        /// <summary>Null when every body's parent node is in the model, else the first problem. Builds nothing.</summary>
        public static string Check(ToolModel model, ToolModelProxySet set)
        {
            if (model == null || set == null) return "no model or no proxy data";
            for (int i = 0; i < set.Bodies.Count; i++)
            {
                string error;
                if (model.FindNode(set.Bodies[i].ParentPath, out error) == null)
                    return "proxy body '" + set.Bodies[i].Id + "': " + error;
            }
            return null;
        }

        /// <summary>
        /// Builds the bodies under the model's nodes, in mode Off. Returns null on success, else why
        /// nothing was built (a partial build is removed).
        /// </summary>
        public string Build(ToolModel model, ToolModelProxySet set, float contactOffsetM)
        {
            Remove();
            if (model == null || set == null) return "no model or no proxy data";
            ContactOffsetM = contactOffsetM;

            for (int i = 0; i < set.Bodies.Count; i++)
            {
                ToolModelProxySet.Body body = set.Bodies[i];
                string error;
                Transform parent = model.FindNode(body.ParentPath, out error);
                if (parent == null) { Remove(); return "proxy body '" + body.Id + "': " + error; }

                // A scaled node would scale the collider with it.
                Vector3 rel = Divide(parent.lossyScale, model.transform.lossyScale);
                if (Mathf.Abs(rel.x - 1f) > 1e-4f || Mathf.Abs(rel.y - 1f) > 1e-4f || Mathf.Abs(rel.z - 1f) > 1e-4f)
                {
                    Remove();
                    return "proxy body '" + body.Id + "': node '" + body.ParentPath + "' is scaled; proxies need scale 1";
                }

                Transform carrier = parent.Find(body.Carrier);
                if (carrier == null || !_carriers.Contains(carrier.gameObject))
                {
                    var carrierGo = new GameObject(body.Carrier);
                    carrier = carrierGo.transform;
                    carrier.SetParent(parent, false);
                    ToolModelProxySet.CarrierPose pose = set.FindCarrier(body.Carrier);
                    carrier.localPosition = pose != null ? pose.LocalPosition : Vector3.zero;   // identity in owner A's file
                    carrier.localRotation = pose != null ? pose.LocalRotation : Quaternion.identity;
                    carrier.localScale = Vector3.one;
                    _carriers.Add(carrierGo);
                }

                // Inactive until a mode asks for them, so nothing is cooked or simulated while Off.
                var go = new GameObject(body.Id);
                go.SetActive(false);
                go.transform.SetParent(carrier, false);
                go.transform.localPosition = body.LocalPosition; // the body's node transform, not its shape centre
                go.transform.localRotation = body.LocalRotation;
                go.transform.localScale = Vector3.one;

                Collider col;
                if (body.IsCapsule)
                {
                    var capsule = go.AddComponent<CapsuleCollider>();
                    capsule.center = body.Centre; // the shape centre, applied here and nowhere else
                    capsule.direction = body.Axis;
                    capsule.radius = body.Radius;
                    capsule.height = body.Height;
                    col = capsule;
                    CapsuleCount++;
                }
                else
                {
                    var hull = go.AddComponent<MeshCollider>();
                    hull.convex = true;
                    hull.sharedMesh = body.Mesh; // points already hold their offset: no centre is added
                    col = hull;
                    ConvexCount++;
                }
                _colliders.Add(col);

                int group = -1;
                for (int j = 0; j < model.JawCount; j++) if (model.JawNode(j) == parent) group = j;
                _group.Add(group);
            }

            // Same-instrument exception: bodies on different jaws.
            for (int a = 0; a < _colliders.Count; a++)
            for (int b = a + 1; b < _colliders.Count; b++)
            {
                if (_group[a] < 0 || _group[b] < 0 || _group[a] == _group[b]) continue;
                _pairs.Add(_colliders[a]);
                _pairs.Add(_colliders[b]);
            }

            Mode = ToolProxyMode.Off;
            enabled = false; // nothing to do per frame while Off
            return null;
        }

        /// <summary>Switches every proxy collider of this tool off, to trigger or to solid.</summary>
        public void SetMode(ToolProxyMode mode)
        {
            Mode = mode;
            bool on = mode != ToolProxyMode.Off;
            if (on && _ownBody == null && GetComponentInParent<Rigidbody>(true) == null)
            {
                // Moving colliders need a kinematic body above them (Grasper has one, InstrumentBase does not).
                _ownBody = gameObject.AddComponent<Rigidbody>();
                _ownBody.isKinematic = true;
                _ownBody.useGravity = false;
            }
            for (int i = 0; i < _colliders.Count; i++)
            {
                Collider c = _colliders[i];
                if (c == null) continue;
                if (on) c.isTrigger = mode == ToolProxyMode.Trigger;
                if (c.gameObject.activeSelf != on) c.gameObject.SetActive(on);
            }
            enabled = on;
            _dirty = on;
            if (on && isActiveAndEnabled) Apply();
        }

        void OnEnable() { _dirty = true; } // the tool was shown again: colliders were re-created

        void Update()
        {
            // One frame after activation, so every collider of the hierarchy is live when pairs are set.
            if (!_dirty) return;
            _dirty = false;
            Apply();
        }

        // Contact offset and the ignored pairs live on the PhysX shapes, which exist only while the
        // colliders are active, so both are set again whenever the tool comes back.
        void Apply()
        {
            if (Mode == ToolProxyMode.Off) return;
            for (int i = 0; i < _colliders.Count; i++)
            {
                Collider c = _colliders[i];
                if (c != null && c.enabled && c.gameObject.activeInHierarchy) c.contactOffset = ContactOffsetM;
            }
            for (int i = 0; i + 1 < _pairs.Count; i += 2)
            {
                Collider a = _pairs[i], b = _pairs[i + 1];
                if (a == null || b == null) continue;
                if (!a.enabled || !b.enabled || !a.gameObject.activeInHierarchy || !b.gameObject.activeInHierarchy) continue;
                Physics.IgnoreCollision(a, b, true);
            }
        }

        /// <summary>Removes every proxy object this component added.</summary>
        public void Remove()
        {
            for (int i = 0; i < _carriers.Count; i++) if (_carriers[i] != null) Destroy(_carriers[i]);
            _carriers.Clear();
            _colliders.Clear();
            _group.Clear();
            _pairs.Clear();
            CapsuleCount = 0;
            ConvexCount = 0;
            if (_ownBody != null) Destroy(_ownBody);
            _ownBody = null;
            Mode = ToolProxyMode.Off;
            _dirty = false;
        }

        /// <summary>"off", "trigger" or "solid" (any case). False for anything else.</summary>
        public static bool TryParseMode(string text, out ToolProxyMode mode)
        {
            mode = ToolProxyMode.Off;
            if (string.Equals(text, "off", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(text, "trigger", StringComparison.OrdinalIgnoreCase)) { mode = ToolProxyMode.Trigger; return true; }
            if (string.Equals(text, "solid", StringComparison.OrdinalIgnoreCase)) { mode = ToolProxyMode.Solid; return true; }
            return false;
        }

        static Vector3 Divide(Vector3 a, Vector3 b)
        {
            return new Vector3(b.x != 0f ? a.x / b.x : a.x, b.y != 0f ? a.y / b.y : a.y, b.z != 0f ? a.z / b.z : a.z);
        }

        /// <summary>One line for logs: counts, mode and contact offset.</summary>
        public string Describe()
        {
            return BodyCount.ToString(CultureInfo.InvariantCulture) + " proxy bodies (" + CapsuleCount.ToString(CultureInfo.InvariantCulture)
                 + " capsule, " + ConvexCount.ToString(CultureInfo.InvariantCulture) + " convex), "
                 + IgnoredPairCount.ToString(CultureInfo.InvariantCulture) + " same-instrument pairs ignored, contact offset "
                 + (ContactOffsetM * 1000f).ToString("0.###", CultureInfo.InvariantCulture) + " mm, mode " + Mode;
        }
    }
}
