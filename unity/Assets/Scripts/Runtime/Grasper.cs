using System;
using System.Collections.Generic;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// A laparoscopic grasper built from primitives. The GameObject origin is the jaw tip.
    /// The shaft always points from a fixed pivot (the port in the abdominal wall) to the tip,
    /// so the reported rotation behaves like a real instrument through a trocar.
    ///
    /// Grasp: when the jaw closes, the nearest PegObject inside the grab sphere at the tip is
    /// parented to the tip (kinematic). A second grasper closing on a held object takes it over,
    /// which is how a mid-air hand-off works; the first grasper then holds nothing and opens.
    ///
    /// The tool itself has no solid collider, so it cannot knock objects off their pegs.
    ///
    /// Anatomy (a loaded case). Contact on pose lines is the structure under the tip (ContactProbe,
    /// sphere of ContactRadius), or the structure this grasper holds for as long as it holds it.
    /// Holding tissue is decided by the scene (GallbladderRetraction calls HoldStructure); the
    /// grasper only remembers it and lets go when the jaw opens. A jaw CLOSING on a structure the
    /// manifest marks critical writes critical_contact:&lt;id&gt;, once per continuous contact
    /// (CriticalContactLatch). What the jaw closes on is what the visible jaw parts pass through,
    /// from their opening when the press came down to closed (ContactProbe.InClosingJaws): owner A's
    /// model jaws while the model is shown, else the two blades. Every critical structure in that
    /// sweep counts. Each part is swept as the bounding box of its meshes, so the volume includes
    /// the outside of the open jaws and box margin beyond the drawn jaw (model: up to 1.4 mm):
    /// it over-reports, never under-reports. Holding a closed jaw against a structure writes
    /// nothing. With no case loaded nothing matches, and a closure costs a few box queries.
    ///
    /// Visual. The primitives, or owner A's model through IToolModelHost (ToolModelLoader). Only
    /// renderers swap: colliders, the grab and contact probes, TipPosition and the jaw value are
    /// the same either way. The bite is not: its swept volume is the visible jaws, so it differs
    /// between the model and the blades, and the session does not record which was shown.
    /// </summary>
    public class Grasper : MonoBehaviour, ITelemetryTool, IToolModelHost
    {
        public const float GrabRadius = 0.010f;
        /// <summary>Radius of the sphere at the tip that decides the pose line's Contact, meters. The bite (critical_contact) is ContactProbe.InClosingJaws, not this sphere.</summary>
        public const float ContactRadius = 0.003f;
        const float ShaftLength = 0.30f;
        const float JawLength = 0.010f;
        const float JawOpenAngle = 28f;

        public static event Action<Grasper, PegObject> Grasped;
        public static event Action<Grasper, PegObject> Released;

        /// <summary>Where input wants the tip, world meters. Applied every Update.</summary>
        public Vector3 TargetPosition;
        /// <summary>The port the shaft passes through, world meters. A scene may move it at runtime.</summary>
        public Vector3 Pivot;
        /// <summary>Where ResetTool puts the tip, world meters. A scene may move it at runtime (peg-board value by default).</summary>
        public Vector3 Home { get; set; }
        public bool Closed { get; private set; }
        public PegObject Held { get; private set; }
        /// <summary>The anatomy structure this grasper holds, or null. Set by the scene's grasp logic, cleared when the jaw opens.</summary>
        public AnatomyStructure HeldStructure { get; private set; }
        public bool IsActive; // set by input, only affects tint
        /// <summary>Set each frame by a scene: closing now would take hold of tissue. Only affects tint.</summary>
        public bool GrabHint;

        /// <summary>Draw the depth-cue disc on the peg board under the tip. Off in a case scene, where there is no board.</summary>
        public bool ShadowOnBoard
        {
            get { return _shadowOnBoard; }
            set
            {
                _shadowOnBoard = value;
                if (_shadow != null) _shadow.gameObject.SetActive(value && gameObject.activeSelf);
            }
        }

        /// <summary>Centre of the contact probe: the jaw tip, world meters.</summary>
        public Vector3 TipPosition { get { return transform.position; } }
        /// <summary>Radius of the contact probe, meters.</summary>
        public float TipRadius { get { return ContactRadius; } }

        string _toolId;
        float _jaw = 1f;
        Transform _jawUpper, _jawLower, _shadow;
        Renderer _jawUpperR, _jawLowerR;
        Color _baseColor;
        bool _shadowOnBoard = true;
        readonly CriticalContactLatch _bite = new CriticalContactLatch(); // critical structures the jaw closed on
        readonly List<AnatomyStructure> _under = new List<AnatomyStructure>();
        readonly List<Renderer> _primitives = new List<Renderer>(); // shaft and blades: hidden while a model is shown
        ToolModel _model; // owner A's model while it is the visual, else null

        // ITelemetryTool
        public string ToolId { get { return _toolId; } }
        public Vector3 Position { get { return transform.position; } }
        public Quaternion Rotation { get { return transform.rotation; } }
        public float Jaw { get { return _jaw; } }
        /// <summary>
        /// Structure ID for the pose line: the held structure while holding, else the structure
        /// nearest the tip inside ContactRadius, else null. Peg objects are not anatomy.
        /// Runs one overlap query per call (the hub samples it at 30 Hz while a task is running).
        /// </summary>
        public string Contact
        {
            get
            {
                if (HeldStructure != null) return HeldStructure.Id;
                AnatomyStructure s = ContactProbe.Nearest(transform.position, ContactRadius, null);
                return s != null ? s.Id : null;
            }
        }
        public float? Force { get { return null; } }   // built-in physics reports no usable force

        public void Init(string toolId, Vector3 pivot, Vector3 home, Color color)
        {
            _toolId = toolId;
            Pivot = pivot;
            Home = home;
            TargetPosition = home;
            _baseColor = color;
            name = toolId;

            var rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            // Grab volume. The actual pick uses an overlap query of the same sphere at close time,
            // which is deterministic and does not depend on trigger callback ordering.
            var trigger = gameObject.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = GrabRadius;

            // Local +Z points from the pivot to the tip.
            GameObject shaft = PegTransferSceneBuilder.MakePrimitive(PrimitiveType.Cylinder, "Shaft", transform, new Color(0.75f, 0.76f, 0.78f), false);
            shaft.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            shaft.transform.localScale = new Vector3(0.004f, ShaftLength * 0.5f, 0.004f);
            shaft.transform.localPosition = new Vector3(0f, 0f, -JawLength - ShaftLength * 0.5f);
            _primitives.Add(shaft.GetComponent<Renderer>());

            _jawUpper = MakeJaw("JawUpper", color, out _jawUpperR);
            _jawLower = MakeJaw("JawLower", color, out _jawLowerR);
            _primitives.Add(_jawUpperR);
            _primitives.Add(_jawLowerR);

            // Flat disc on the board under the tip: the only depth cue on a flat screen.
            GameObject shadow = PegTransferSceneBuilder.MakePrimitive(PrimitiveType.Cylinder, toolId + "_shadow", null, new Color(0.05f, 0.05f, 0.05f), false);
            shadow.transform.localScale = new Vector3(0.006f, 0.0001f, 0.006f);
            _shadow = shadow.transform;

            ApplyPose();
        }

        Transform MakeJaw(string jawName, Color color, out Renderer rend)
        {
            var hinge = new GameObject(jawName);
            hinge.transform.SetParent(transform, false);
            hinge.transform.localPosition = new Vector3(0f, 0f, -JawLength);
            GameObject blade = PegTransferSceneBuilder.MakePrimitive(PrimitiveType.Cube, "Blade", hinge.transform, color, false);
            blade.transform.localScale = new Vector3(0.003f, 0.0012f, JawLength);
            blade.transform.localPosition = new Vector3(0f, 0f, JawLength * 0.5f);
            rend = blade.GetComponent<Renderer>();
            return hinge.transform;
        }

        /// <summary>Shows or hides the tool and its board disc (hidden while a case is viewed).</summary>
        public void SetVisible(bool visible)
        {
            gameObject.SetActive(visible);
            if (_shadow != null) _shadow.gameObject.SetActive(visible && _shadowOnBoard);
        }

        /// <summary>
        /// IToolModelHost: show owner A's model instead of the shaft and blades, or the primitives
        /// again when model is null. ToolModelLoader owns the model; nothing is destroyed here.
        /// </summary>
        public bool AttachToolModel(ToolModel model)
        {
            if (_jawUpper == null) return false; // Init has not run: no primitives to swap yet
            _model = model;
            if (model != null) model.AttachTo(transform); // tip on this origin, +Z toward the tip
            for (int i = 0; i < _primitives.Count; i++)
                if (_primitives[i] != null) _primitives[i].enabled = model == null;
            return true;
        }

        public void ToggleJaw() { SetClosed(!Closed); }

        public void SetClosed(bool closed)
        {
            if (closed == Closed) return;
            if (closed)
            {
                // A hidden grasper (swapped out for an instrument, or the explore view) cannot bite.
                if (!gameObject.activeInHierarchy) return;
                // A jaw closing is a tool action. A task that starts on the first action starts here,
                // before the grab and the bite below, so their events land in the new session.
                InstrumentBase.RaiseActionStarted(this);
            }
            Closed = closed;
            ApplyPose(); // grab or release where input put the tip this frame, not one frame behind
            if (closed)
            {
                TryGrab();
                Bite();
            }
            else
            {
                ReleaseHeld();
                HeldStructure = null; // opened on purpose: the scene sees it and writes nothing
                _bite.Clear();
            }
        }

        /// <summary>
        /// The scene's grasp logic decided this closed jaw has hold of the structure. Contact reports
        /// its ID until the jaw opens, ResetTool runs, or LoseStructure is called. Ignored while open.
        /// </summary>
        public void HoldStructure(AnatomyStructure structure)
        {
            if (Closed) HeldStructure = structure;
        }

        /// <summary>
        /// The held structure slipped out of the jaw (not released on purpose). The jaw opens by
        /// itself, as after a hand-off, so the next press grabs again instead of opening.
        /// </summary>
        public void LoseStructure()
        {
            if (HeldStructure == null) return;
            HeldStructure = null;
            Closed = false;
            _bite.Clear();
        }

        /// <summary>Back to the start pose with an open jaw, letting go without raising events.</summary>
        public void ResetTool()
        {
            Held = null;
            HeldStructure = null;
            GrabHint = false;
            _bite.Clear();
            Closed = false;
            _jaw = 1f;
            TargetPosition = Home;
            TipBlocker.Forget(transform); // a reset jumps home, it does not sweep through tissue
            ApplyPose();
        }

        // Design section 4: a jaw closing on a critical structure is a critical contact. Runs once per
        // closure, right after TryGrab (which synced the physics transforms), while _jaw still holds
        // the opening the jaw closes from. Every critical structure the closing jaw parts pass through
        // counts: two tubes between the open blades are two contacts, a tube beside them is none.
        void Bite()
        {
            ContactProbe.InClosingJaws(_model, _jawUpperR, _jawLowerR, JawOpenAngle, _jaw, _under);
            float now = Time.unscaledTime;
            for (int i = 0; i < _under.Count; i++)
                if (_under[i] != null && _under[i].Critical) _bite.Touch(_under[i], _toolId, now);
            _under.Clear();
        }

        // While the jaw stays closed on what it bit, the contact continues (no second event). It ends
        // when the jaw opens, or 0.25 s after the structure left the closed jaw.
        void KeepBite()
        {
            ContactProbe.InClosingJaws(_model, _jawUpperR, _jawLowerR, JawOpenAngle, 0f, _under);
            float now = Time.unscaledTime;
            for (int i = 0; i < _under.Count; i++)
                if (_bite.Contains(_under[i])) _bite.Touch(_under[i], _toolId, now);
            _under.Clear();
            _bite.Expire(now);
        }

        PegObject FindCandidate()
        {
            Collider[] hits = Physics.OverlapSphere(transform.position, GrabRadius, ~0, QueryTriggerInteraction.Ignore);
            PegObject best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                PegObject obj = hits[i].GetComponentInParent<PegObject>();
                if (obj == null || obj == Held) continue;
                float d = (obj.transform.position - transform.position).sqrMagnitude;
                if (d < bestDist) { bestDist = d; best = obj; }
            }
            return best;
        }

        void TryGrab()
        {
            Physics.SyncTransforms(); // tips and held objects are moved through transforms
            PegObject obj = FindCandidate();
            if (obj == null) return;
            obj.Grab(this);
            Held = obj;
            if (Grasped != null) Grasped(this, obj);
        }

        void ReleaseHeld()
        {
            PegObject obj = Held;
            Held = null;
            if (obj == null || obj.Holder != this) return; // nothing held, or handed off already
            obj.Release(this);
            if (Released != null) Released(this, obj);
        }

        void Update()
        {
            if (_jawUpper == null) return; // Init has not run yet
            // The model was destroyed or taken off this tool without a call: show the primitives again.
            if (!ReferenceEquals(_model, null) && (_model == null || !_model.transform.IsChildOf(transform)))
                AttachToolModel(null);

            // The other grasper took the object (hand-off): this one is empty, so it opens again.
            // Otherwise it would stay closed around nothing and the next press would open, not grab.
            if (Held != null && Held.Holder != this)
            {
                Held = null;
                Closed = false;
            }

            ApplyPose();
            if (_bite.Count > 0) KeepBite(); // empty unless the jaw closed on a critical structure

            _jaw = Mathf.MoveTowards(_jaw, Closed ? 0f : 1f, Time.unscaledDeltaTime * 8f);
            float angle = _jaw * JawOpenAngle;
            _jawUpper.localRotation = Quaternion.Euler(-angle, 0f, 0f);
            _jawLower.localRotation = Quaternion.Euler(angle, 0f, 0f);

            // Tint: yellow when closing now would pick something up, brighter when this is the active tool.
            Color c = IsActive ? _baseColor : Color.Lerp(_baseColor, Color.gray, 0.6f);
            if (Held == null && !Closed && (GrabHint || FindCandidate() != null)) c = Color.yellow;
            _jawUpperR.material.color = c;
            _jawLowerR.material.color = c;
            if (_model != null) _model.SetTint(c); // same feedback on owner A's jaws
        }

        void ApplyPose()
        {
            TargetPosition = TipBlocker.Move(transform, TargetPosition, HeldStructure, Held != null ? Held.transform : null,
                                            Pivot, JawLength, 0f); // tip and shaft stop at solid things; jaws close on the capsule surface (no give)
            transform.position = TargetPosition;
            Vector3 dir = TargetPosition - Pivot;
            if (dir.sqrMagnitude > 1e-8f) transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            if (_shadow != null && _shadowOnBoard)
            {
                // The disc lies on the board, or on the table when the tip is beyond the board edge.
                bool overBoard = Mathf.Abs(TargetPosition.x) <= PegTransferSceneBuilder.BoardWidth * 0.5f
                              && Mathf.Abs(TargetPosition.z) <= PegTransferSceneBuilder.BoardDepth * 0.5f;
                float surfaceY = overBoard ? 0f : -PegTransferSceneBuilder.BoardThickness;
                _shadow.position = new Vector3(TargetPosition.x, surfaceY + 0.0004f, TargetPosition.z);
            }
        }
    }
}
