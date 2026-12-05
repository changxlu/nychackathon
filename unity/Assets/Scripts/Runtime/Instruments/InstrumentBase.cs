using System;
using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Shared behaviour of every instrument that is not the grasper. Same pose rule as Grasper:
    /// the GameObject origin is the tip, local +Z points from the port pivot to the tip.
    ///
    /// Contact: an overlap sphere at the tip against colliders that belong to an AnatomyStructure
    /// (CaseLoader adds one MeshCollider per structure mesh). With no case loaded nothing matches,
    /// so Contact stays null and no cut or critical_contact event can fire.
    ///
    /// critical_contact:&lt;id&gt; is written here once per contact entry, for every instrument.
    /// If the entry happens before task_start it is written as soon as the task runs, while the
    /// tip is still on the structure.
    ///
    /// A new instrument is one subclass (ToolId, BuildTip, and what Press / ActionHeld do) plus
    /// one line in InstrumentRack.Registry.
    /// </summary>
    public abstract class InstrumentBase : MonoBehaviour, ITelemetryTool
    {
        protected const float ShaftLength = 0.30f;
        protected const float ShaftRadiusScale = 0.004f;

        /// <summary>Raised after a cut:&lt;id&gt; event was written for the structure.</summary>
        public static event Action<InstrumentBase, AnatomyStructure> CutMade;

        /// <summary>Where input wants the tip, world meters.</summary>
        public Vector3 TargetPosition;
        public Vector3 Pivot;
        public bool IsActive;       // tint only
        /// <summary>The action input is held down this frame (set by InstrumentRack or VR input).</summary>
        public bool ActionHeld;
        /// <summary>Draw the depth-cue disc on the peg board under the tip.</summary>
        public bool ShadowOnBoard;

        // ---- what a subclass defines ----
        public abstract string ToolId { get; }
        /// <summary>Short name for the on-screen help.</summary>
        public abstract string DisplayName { get; }
        /// <summary>What the action input does, for the on-screen help.</summary>
        public abstract string ActionHelp { get; }
        /// <summary>Builds the working end under parent (origin = tip, +Z = along the shaft). Start at z = -TipLength.</summary>
        protected abstract void BuildTip(Transform parent, Color color);
        /// <summary>Length of the working end, so the shaft stops where it starts.</summary>
        protected virtual float TipLength { get { return 0.012f; } }
        /// <summary>Contact probe: sphere centre in local space and radius, meters.</summary>
        protected virtual Vector3 ProbeCenter { get { return Vector3.zero; } }
        protected virtual float ProbeRadius { get { return 0.003f; } }
        /// <summary>Action input went down (one call per press).</summary>
        public virtual void Press() { }
        /// <summary>Runs every frame after pose and contacts are current.</summary>
        protected virtual void Tick() { }
        /// <summary>Colour of the working end this frame.</summary>
        protected virtual Color Tint(Color normal) { return normal; }
        protected virtual void OnReset() { }

        // ---- ITelemetryTool ----
        public Vector3 Position { get { return transform.position; } }
        public Quaternion Rotation { get { return transform.rotation; } }
        public virtual float Jaw { get { return 0f; } }
        public string Contact { get { return _contact != null ? _contact.Id : null; } }
        public float? Force { get { return null; } } // built-in physics reports no usable force

        /// <summary>Structures under the tip right now. Destroyed ones are dropped on the next frame.</summary>
        protected IEnumerable<AnatomyStructure> Touching { get { return _touching.Keys; } }
        protected bool Built { get { return _built; } }

        // structure under the tip -> critical_contact already written for this contact entry
        readonly Dictionary<AnatomyStructure, bool> _touching = new Dictionary<AnatomyStructure, bool>();
        readonly List<AnatomyStructure> _scratch = new List<AnatomyStructure>();
        readonly Collider[] _hits = new Collider[32];
        readonly List<Renderer> _tintRenderers = new List<Renderer>();
        AnatomyStructure _contact;
        GameObject _visualRoot;   // primitives, or A's model after SetVisual
        Transform _shadow;
        Color _baseColor;
        Vector3 _home;
        bool _built;
        bool _visible = true;

        public void Init(Vector3 pivot, Vector3 home, Color color)
        {
            if (_built) return;
            Pivot = pivot;
            _home = home;
            TargetPosition = home;
            _baseColor = color;
            name = ToolId;

            _visualRoot = new GameObject("Visual");
            _visualRoot.transform.SetParent(transform, false);

            GameObject shaft = MakePart(PrimitiveType.Cylinder, "Shaft", _visualRoot.transform, new Color(0.75f, 0.76f, 0.78f));
            shaft.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            shaft.transform.localScale = new Vector3(ShaftRadiusScale, ShaftLength * 0.5f, ShaftRadiusScale);
            shaft.transform.localPosition = new Vector3(0f, 0f, -TipLength - ShaftLength * 0.5f);

            BuildTip(_visualRoot.transform, color);

            GameObject shadow = MakePart(PrimitiveType.Cylinder, ToolId + "_shadow", null, new Color(0.05f, 0.05f, 0.05f));
            shadow.transform.localScale = new Vector3(0.006f, 0.0001f, 0.006f);
            _shadow = shadow.transform;

            _built = true;
            ApplyPose();
        }

        /// <summary>
        /// Replaces the primitives with a real model (owner A's tool GLB, already instantiated).
        /// The model must follow the pose rule: origin at the tip, +Z along the shaft toward the tip,
        /// meters. It is parented with identity transform; no flip or scale is applied here.
        /// The model is not tinted. Pass null to remove the visual.
        /// </summary>
        public void SetVisual(GameObject model)
        {
            _tintRenderers.Clear();
            if (_visualRoot != null) Destroy(_visualRoot);
            _visualRoot = model;
            if (model == null) return;
            model.transform.SetParent(transform, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            // A tool model must never be picked up as a contact or block physics.
            foreach (Collider c in model.GetComponentsInChildren<Collider>(true)) Destroy(c);
        }

        public bool Visible { get { return _visible; } }

        /// <summary>Shows or hides the tool and its board disc. A hidden tool has no contact.</summary>
        public void SetVisible(bool visible)
        {
            _visible = visible;
            if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
            if (_shadow != null) _shadow.gameObject.SetActive(visible && ShadowOnBoard);
            if (!visible)
            {
                ActionHeld = false;
                _touching.Clear();
                _contact = null;
            }
        }

        /// <summary>Back to the start pose, idle.</summary>
        public void ResetTool()
        {
            TargetPosition = _home;
            ActionHeld = false;
            _touching.Clear();
            _contact = null;
            OnReset();
            if (_built) ApplyPose();
        }

        /// <summary>Moves the tip to TargetPosition now and recomputes what it touches.</summary>
        protected void RefreshNow()
        {
            if (!_built) return;
            ApplyPose();
            Physics.SyncTransforms();
            UpdateContacts();
        }

        /// <summary>Writes cut:&lt;id&gt;. False when no task is running (nothing was written).</summary>
        protected bool LogCut(AnatomyStructure s)
        {
            TelemetryHub hub = TelemetryHub.Instance;
            if (s == null || hub == null || !hub.TaskRunning) return false;
            string evt = Ids.Cut(s.Id);
            if (!Ids.IsValidEvent(evt))
            {
                Debug.LogError("[" + ToolId + "] structure ID cannot be used in an event, cut not written: " + s.Id);
                return false;
            }
            hub.LogEvent(evt, ToolId);
            if (CutMade != null) CutMade(this, s);
            return true;
        }

        protected GameObject MakePart(PrimitiveType type, string partName, Transform parent, Color color)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = partName;
            if (parent != null) go.transform.SetParent(parent, false);
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col); // the tool has no solid collider, like the grasper
            go.GetComponent<Renderer>().material.color = color;
            return go;
        }

        /// <summary>Registers a part of the working end for the per-frame tint.</summary>
        protected GameObject MakeTipPart(PrimitiveType type, string partName, Transform parent, Color color)
        {
            GameObject go = MakePart(type, partName, parent, color);
            _tintRenderers.Add(go.GetComponent<Renderer>());
            return go;
        }

        // LateUpdate: the rack and other input write TargetPosition in Update.
        void LateUpdate()
        {
            if (!_built) return;
            ApplyPose();
            UpdateContacts();
            Tick();

            Color c = IsActive ? _baseColor : Color.Lerp(_baseColor, Color.gray, 0.6f);
            if (_contact != null) c = _contact.Critical ? Color.red : Color.yellow;
            c = Tint(c);
            for (int i = 0; i < _tintRenderers.Count; i++)
                if (_tintRenderers[i] != null) _tintRenderers[i].material.color = c;
        }

        void ApplyPose()
        {
            transform.position = TargetPosition;
            Vector3 dir = TargetPosition - Pivot;
            if (dir.sqrMagnitude > 1e-8f) transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            if (_shadow != null)
            {
                bool show = _visible && ShadowOnBoard;
                if (_shadow.gameObject.activeSelf != show) _shadow.gameObject.SetActive(show);
                bool overBoard = Mathf.Abs(TargetPosition.x) <= PegTransferSceneBuilder.BoardWidth * 0.5f
                              && Mathf.Abs(TargetPosition.z) <= PegTransferSceneBuilder.BoardDepth * 0.5f;
                float surfaceY = overBoard ? 0f : -PegTransferSceneBuilder.BoardThickness;
                _shadow.position = new Vector3(TargetPosition.x, surfaceY + 0.0004f, TargetPosition.z);
            }
        }

        void UpdateContacts()
        {
            Vector3 centre = transform.TransformPoint(ProbeCenter);
            int n = Physics.OverlapSphereNonAlloc(centre, ProbeRadius, _hits, ~0, QueryTriggerInteraction.Ignore);

            _scratch.Clear();
            for (int i = 0; i < n; i++)
            {
                Collider col = _hits[i];
                _hits[i] = null;
                if (col == null) continue;
                AnatomyStructure s = col.GetComponentInParent<AnatomyStructure>();
                if (s == null || string.IsNullOrEmpty(s.Id) || _scratch.Contains(s)) continue;
                _scratch.Add(s);
            }

            // Left structures: forget them, so coming back is a new contact entry.
            if (_touching.Count > 0)
            {
                List<AnatomyStructure> gone = null;
                foreach (KeyValuePair<AnatomyStructure, bool> kv in _touching)
                {
                    if (kv.Key != null && _scratch.Contains(kv.Key)) continue;
                    if (gone == null) gone = new List<AnatomyStructure>();
                    gone.Add(kv.Key);
                }
                if (gone != null) for (int i = 0; i < gone.Count; i++) _touching.Remove(gone[i]);
            }

            // Pose lines carry one contact: a critical structure first, then the lowest ID, so the
            // value does not depend on the order PhysX returns colliders in.
            TelemetryHub hub = TelemetryHub.Instance;
            bool running = hub != null && hub.TaskRunning;
            AnatomyStructure best = null;
            for (int i = 0; i < _scratch.Count; i++)
            {
                AnatomyStructure s = _scratch[i];
                bool logged;
                if (!_touching.TryGetValue(s, out logged)) { logged = false; _touching[s] = false; }
                if (s.Critical && !logged && running)
                {
                    string evt = Ids.CriticalContact(s.Id);
                    if (Ids.IsValidEvent(evt)) hub.LogEvent(evt, ToolId);
                    else Debug.LogError("[" + ToolId + "] structure ID cannot be used in an event: " + s.Id);
                    _touching[s] = true;
                }
                if (best == null
                    || (s.Critical && !best.Critical)
                    || (s.Critical == best.Critical && string.CompareOrdinal(s.Id, best.Id) < 0))
                    best = s;
            }
            _contact = best;
        }

        void OnDestroy()
        {
            if (_shadow != null) Destroy(_shadow.gameObject);
        }
    }
}
