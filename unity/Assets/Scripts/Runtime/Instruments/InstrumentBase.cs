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
    /// Contact (design section 5): an overlap sphere at the tip (TipPosition, TipRadius) against
    /// colliders that belong to an AnatomyStructure; triggers are ignored. Contact on pose lines is
    /// the structure whose surface is nearest the tip (ContactProbe), or null. With no case loaded
    /// nothing matches, so Contact stays null and no cut or critical_contact event can fire.
    ///
    /// A passive touch writes no event. critical_contact:&lt;id&gt; is written only by the tools the
    /// design names: an energised Hook (see Hook) and a Grasper jaw closing on the structure.
    ///
    /// A new instrument is one subclass (ToolId, BuildTip, and what Press / ActionHeld do) plus
    /// one InstrumentRack.Register call, which may live in the subclass's own file.
    /// </summary>
    public abstract class InstrumentBase : MonoBehaviour, ITelemetryTool
    {
        protected const float ShaftLength = 0.30f;
        protected const float ShaftRadiusScale = 0.004f;

        /// <summary>Raised after a cut:&lt;id&gt; event was written for the structure. The cut is at the instrument's TipPosition.</summary>
        public static event Action<InstrumentBase, AnatomyStructure> CutMade;

        /// <summary>
        /// Asked before a cut is written: (instrument, structure) returns false to refuse it (no event,
        /// no CutMade). For scene rules such as "this tube is already divided". Add in a part's Build
        /// and remove in its Dispose, so nothing is left behind when domain reload is off.
        /// </summary>
        public static readonly List<Func<InstrumentBase, AnatomyStructure, bool>> CutGuards =
            new List<Func<InstrumentBase, AnatomyStructure, bool>>();

        /// <summary>
        /// A tool action input began: a grasper jaw is about to close, or an instrument's action was
        /// pressed. Raised BEFORE the action takes effect, so a task that starts on the first action
        /// (chole_cvs) has its session open when the action writes its events.
        /// </summary>
        public static event Action<ITelemetryTool> ActionStarted;

        /// <summary>Raises ActionStarted. Called by Grasper and by Act; VR input calls Act as well.</summary>
        public static void RaiseActionStarted(ITelemetryTool tool)
        {
            Action<ITelemetryTool> handler = ActionStarted;
            if (handler == null || tool == null) return;
            try { handler(tool); }
            catch (Exception e) { Debug.LogError("[InstrumentBase] ActionStarted handler threw: " + e); }
        }

        /// <summary>Where input wants the tip, world meters.</summary>
        public Vector3 TargetPosition;
        /// <summary>The port the shaft passes through, world meters. The rack copies it from the hand's grasper.</summary>
        public Vector3 Pivot;
        /// <summary>Where ResetTool puts the tip, world meters. The rack copies it from the hand's grasper.</summary>
        public Vector3 Home { get; set; }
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
        /// <summary>Action input went down (one call per press). Input code calls Act, not this.</summary>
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

        /// <summary>The structure Contact names (nearest surface to the tip), or null.</summary>
        public AnatomyStructure ContactStructure { get { return _contact; } }
        /// <summary>Centre of the contact probe, world meters. Events of this tool happen here.</summary>
        public Vector3 TipPosition { get { return transform.TransformPoint(ProbeCenter); } }
        /// <summary>Radius of the contact probe, meters.</summary>
        public float TipRadius { get { return ProbeRadius; } }

        /// <summary>Every structure inside the probe right now (recomputed each LateUpdate and by RefreshNow). No order.</summary>
        protected IReadOnlyList<AnatomyStructure> Touching { get { return _touching; } }
        protected bool Built { get { return _built; } }

        readonly List<AnatomyStructure> _touching = new List<AnatomyStructure>();
        readonly List<Renderer> _tintRenderers = new List<Renderer>();
        AnatomyStructure _contact;
        GameObject _visualRoot;   // primitives, or A's model after SetVisual
        Transform _shadow;
        Color _baseColor;
        bool _built;
        bool _visible = true;

        public void Init(Vector3 pivot, Vector3 home, Color color)
        {
            if (_built) return;
            Pivot = pivot;
            Home = home;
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

        /// <summary>
        /// The action input went down: announces it (ActionStarted), then runs the instrument's Press.
        /// Desktop and VR input call this once per press.
        /// </summary>
        public void Act()
        {
            if (!_built || !_visible) return;
            RaiseActionStarted(this);
            Press();
        }

        /// <summary>Back to the start pose, idle.</summary>
        public void ResetTool()
        {
            TargetPosition = Home;
            ActionHeld = false;
            _touching.Clear();
            _contact = null;
            OnReset();
            TipBlocker.Forget(transform); // a reset jumps home, it does not sweep through tissue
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

        /// <summary>Writes cut:&lt;id&gt;. False when nothing was written: no task is running, or a CutGuard refused.</summary>
        protected bool LogCut(AnatomyStructure s)
        {
            TelemetryHub hub = TelemetryHub.Instance;
            if (s == null || hub == null || !hub.TaskRunning) return false;
            for (int i = 0; i < CutGuards.Count; i++)
            {
                Func<InstrumentBase, AnatomyStructure, bool> guard = CutGuards[i];
                if (guard == null) continue;
                try { if (!guard(this, s)) return false; }
                catch (Exception e) { Debug.LogError("[" + ToolId + "] cut guard threw, ignored: " + e); }
            }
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
            TargetPosition = TipBlocker.Move(transform, TargetPosition, null, null, Pivot, TipLength); // tip and shaft stop at solid things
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

        // Everything inside the probe goes to Touching; the nearest surface is the pose line's contact.
        // No event is written here: a passive touch is only visible as contact (design sections 4 and 5).
        void UpdateContacts()
        {
            _contact = ContactProbe.Nearest(transform.TransformPoint(ProbeCenter), ProbeRadius, _touching);
        }

        void OnDestroy()
        {
            if (_shadow != null) Destroy(_shadow.gameObject);
        }
    }
}
