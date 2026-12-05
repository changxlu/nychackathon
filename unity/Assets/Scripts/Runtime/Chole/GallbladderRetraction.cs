using System.Globalization;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Scripted gallbladder retraction (design 2.1, baseline). Deterministic: no dynamic bodies.
    ///
    /// Grasp: when the retractor (CholeConfig.RetractorToolId, grasper_L) closes its jaw with the tip
    /// within GrabRadius of a gallbladder capsule surface, the grasper is told it holds the
    /// gallbladder (Grasper.HoldStructure, so its pose lines report "gallbladder") and the tip's
    /// position is stored in gallbladder local space as the grab point.
    ///
    /// Each frame while held: the wanted rotation about NeckPivot is
    /// FromToRotation(grabRest - NeckPivot, tip - NeckPivot), clamped to MaxSwingDeg from rest; the
    /// gallbladder turns toward it at SwingSpeedDegPerS. Released or slipped, it returns to rest at
    /// ReturnSpeedDegPerS. Duct and artery do not move.
    ///
    /// Neck traction (the other grasper, grasper_R): closing it within GrabRadius of the gallbladder,
    /// within the neck-side NeckGrabFraction of its long axis, holds the neck (infundibulum). While held, the whole
    /// gallbladder, neck pivot included, shifts by the tip's movement since the grasp, clamped to
    /// MaxNeckShiftM, at NeckShiftSpeedMPerS. Pulling the neck laterally (toward the patient's right)
    /// moves it out from in front of the cystic artery, which the fundus swing alone cannot do, since
    /// it turns about the neck. Released, slipped or hidden (instrument swap), the shift returns to
    /// zero at NeckReturnSpeedMPerS. The neck grasp slips when the tip is farther than SlipDistance
    /// from the held point (which also follows the fundus swing); a slip writes 'drop' with grasper_R,
    /// like the retractor's. While shifted, the retractor's slip limit grows by the shift.
    ///
    /// Slip: when the tip is farther than SlipDistance from where the grab point is under the
    /// clamped wanted rotation, the tool was pulled past the limit and the grasp breaks
    /// (Grasper.LoseStructure). Measuring against the clamped target, not the lagging current pose,
    /// means a fast but legal pull does not slip. A slip while a task is running writes one 'drop'
    /// line with the retractor's tool ID (same meaning as owner B decision 4b: the grasp was lost,
    /// not released). Opening the jaw on purpose writes nothing.
    ///
    /// Solid against the free tools, and the neck against the liver: before a held swing or neck-shift step
    /// is committed, the candidate pose is tried. If any gallbladder capsule would come within
    /// TipBlocker.TipRadius + 0.001 m of the tip of a tool that is not holding the gallbladder, or (neck
    /// shift only) would sink more than LiverSlackM deeper into an enabled liver collider than it sat at rest
    /// (LiverDepth, a ray-parity volume test; a capsule already past that, from the swing, is exempt for that step), the step is halved, up to MaxStepHalvings times, else the
    /// previous pose is kept. Returning to rest is not limited.
    /// The fundus swing is not tested against the liver: in this rigid model every cephalad or lateral fundus
    /// pull (the retract_gallbladder manoeuvre, fundus over the liver) passes through the liver mesh within
    /// about 1 degree, because the real liver edge lifts and the rigid one cannot. Testing it froze the step.
    ///
    /// Every number is a tunable simulation parameter, not a clinical threshold.
    /// Built and ticked by CholeCvsTask before the registered parts, so parts read a current AngleDeg.
    /// </summary>
    public sealed class GallbladderRetraction : ICholePart
    {
        /// <summary>A closing jaw takes hold when its tip is this close to a gallbladder capsule surface, meters.</summary>
        public float GrabRadius = 0.010f;
        /// <summary>Largest rotation away from rest, degrees.</summary>
        public float MaxSwingDeg = 60f;
        /// <summary>How fast the held gallbladder follows the tip, degrees per second.</summary>
        public float SwingSpeedDegPerS = 120f;
        /// <summary>The grasp breaks when the tip is farther than this from the (clamped) grab point, meters.</summary>
        public float SlipDistance = 0.015f;
        /// <summary>How fast a released gallbladder returns to rest, degrees per second.</summary>
        public float ReturnSpeedDegPerS = 60f;
        /// <summary>Retraction angle that counts as retracted (step retract_gallbladder, dissection gate), degrees.</summary>
        public float RetractMinDeg = 20f;
        /// <summary>Largest neck shift from rest under neck traction, meters.</summary>
        public float MaxNeckShiftM = 0.012f;
        /// <summary>How fast the held neck follows the tip, meters per second.</summary>
        public float NeckShiftSpeedMPerS = 0.04f;
        /// <summary>How fast a released neck returns to rest, meters per second.</summary>
        public float NeckReturnSpeedMPerS = 0.02f;
        /// <summary>The neck can be taken only within this fraction of the long axis from the neck end.</summary>
        public float NeckGrabFraction = 1f / 3f;
        /// <summary>A held neck-shift step may push a capsule at most this much deeper into the liver than at rest, meters.</summary>
        public float LiverSlackM = 0.0005f;
        /// <summary>How many times a blocked step is halved before the previous pose is kept.</summary>
        public int MaxStepHalvings = 6;
        /// <summary>Clearance kept between any capsule and the tip of a tool not holding the gallbladder, meters.</summary>
        public static float ToolClearanceM { get { return TipBlocker.TipRadius + 0.001f; } }

        /// <summary>Current rotation away from rest, degrees.</summary>
        public float AngleDeg { get { return Quaternion.Angle(Quaternion.identity, _current); } }
        /// <summary>The retractor holds the gallbladder now.</summary>
        public bool IsHeld { get { return _held; } }
        /// <summary>AngleDeg is at least RetractMinDeg.</summary>
        public bool IsRetracted { get { return AngleDeg >= RetractMinDeg; } }
        /// <summary>Slips written as drop in the current session.</summary>
        public int Slips { get; private set; }
        /// <summary>The grasper that retracts, or null.</summary>
        public Grasper Retractor { get { return _grasper; } }
        /// <summary>The other grasper, which can hold the neck, or null.</summary>
        public Grasper NeckGrasper { get { return _neckGrasper; } }
        /// <summary>The neck grasper holds the gallbladder neck now.</summary>
        public bool IsNeckHeld { get { return _neckHeld; } }
        /// <summary>Current neck shift from rest, meters (world space).</summary>
        public Vector3 NeckShift { get { return _shift; } }

        /// <summary>Practice HUD line.</summary>
        public string HudText
        {
            get
            {
                if (_scene == null) return null;
                return "Retraction: " + AngleDeg.ToString("F0", CultureInfo.InvariantCulture) + " deg (needs "
                     + RetractMinDeg.ToString("F0", CultureInfo.InvariantCulture) + ")" + (_held ? ", held by " + _grasper.ToolId : ", not held")
                     + "; neck shift " + (_shift.magnitude * 1000f).ToString("F0", CultureInfo.InvariantCulture) + " mm"
                     + (_neckHeld ? ", held by " + _neckGrasper.ToolId : "");
            }
        }

        CholeScene _scene;
        CholeCvsTask _task;
        Grasper _grasper;
        Transform _body;
        Vector3 _restPos;
        Quaternion _restRot;
        Quaternion _current = Quaternion.identity;
        Vector3 _grabLocal;  // grab point in the body's local space
        bool _held;
        bool _wasClosed;
        string _slipSession;
        Grasper _neckGrasper;
        bool _neckHeld;
        bool _neckWasClosed;
        Vector3 _shift;          // current neck shift, world meters
        Vector3 _neckGrabTip;    // tip where the neck was taken
        Vector3 _neckLocal;      // neck grab point in the body's local space
        Vector3 _shiftAtGrab;    // shift when the neck was taken
        Collider[] _liver = new Collider[0];
        float[,] _restDepth = new float[0, 0];   // [capsule, liver collider] penetration at rest, meters
        readonly System.Collections.Generic.List<Vector3> _freeTips = new System.Collections.Generic.List<Vector3>();

        /// <summary>Held steps that were shortened or refused by the liver or tool test (for checks).</summary>
        public int BlockedSteps { get; private set; }

        /// <summary>Finds the retractor among the task's graspers and stores the gallbladder's rest pose.</summary>
        public void Build(CholeScene scene, CholeCvsTask task)
        {
            _scene = scene;
            _task = task;
            _body = scene.GallbladderBody;
            _restPos = _body.position;
            _restRot = _body.rotation;
            _current = Quaternion.identity;
            string id = scene.Config.RetractorToolId;
            _grasper = task.Left != null && task.Left.ToolId == id ? task.Left
                     : task.Right != null && task.Right.ToolId == id ? task.Right : null;
            if (_grasper == null) Debug.LogError("[GallbladderRetraction] no grasper with tool ID '" + id + "'; retraction is off.");
            _wasClosed = _grasper != null && _grasper.Closed;
            _neckGrasper = _grasper == null ? null : _grasper == task.Left ? task.Right : task.Left;
            _neckWasClosed = _neckGrasper != null && _neckGrasper.Closed;
            _shift = Vector3.zero;
            _neckHeld = false;
            StoreRestDepths();
        }

        // The gallbladder is at rest here: record how deep each capsule already sits in each liver collider.
        void StoreRestDepths()
        {
            var list = new System.Collections.Generic.List<Collider>();
            if (_scene.Liver != null)
                foreach (Collider c in _scene.Liver.GetComponentsInChildren<Collider>(true))
                    if (c != null && !c.isTrigger) list.Add(c);
            _liver = list.ToArray();
            var caps = _scene.GallbladderCapsules;
            _restDepth = new float[caps.Count, _liver.Length];
            Physics.SyncTransforms();
            for (int i = 0; i < caps.Count; i++)
                for (int j = 0; j < _liver.Length; j++)
                    _restDepth[i, j] = Depth(caps[i], _liver[j]);
        }

        static float Depth(CapsuleCollider cap, Collider other) { return LiverDepth(cap, other); }

        static Vector3[] _rayDirs;
        /// <summary>Samples along each capsule's axis used by LiverDepth.</summary>
        public const int DepthSamples = 5;

        /// <summary>
        /// How deep a capsule sits inside a (possibly non-convex, closed) mesh collider, meters: over
        /// DepthSamples points on the capsule axis, the largest (distance to the surface + radius) for a
        /// point inside, or (radius - distance) for a point outside. A point is inside when most of 26
        /// rays from it first hit a back face; the distance is the shortest of those first hits.
        /// Physics.ComputePenetration is not used: against a non-convex mesh it only sees the triangles
        /// the capsule crosses, so a gallbladder that already rests in the liver bed reads noisy depths
        /// (every swing looked deeper) and a capsule wholly inside the liver reads 0.
        /// </summary>
        public static float LiverDepth(CapsuleCollider cap, Collider other)
        {
            if (cap == null || other == null) return 0f;
            if (_rayDirs == null)
            {
                var list = new System.Collections.Generic.List<Vector3>(26);
                for (int x = -1; x <= 1; x++)
                    for (int y = -1; y <= 1; y++)
                        for (int z = -1; z <= 1; z++)
                            if (x != 0 || y != 0 || z != 0) list.Add(new Vector3(x, y, z).normalized);
                _rayDirs = list.ToArray();
            }
            Transform t = cap.transform;
            Vector3 s = t.lossyScale;
            Vector3 axisLocal = cap.direction == 0 ? Vector3.right : cap.direction == 1 ? Vector3.up : Vector3.forward;
            float radScale = cap.direction == 0 ? Mathf.Max(Mathf.Abs(s.y), Mathf.Abs(s.z))
                           : cap.direction == 1 ? Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z))
                           : Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y));
            float rad = cap.radius * radScale;
            float half = Mathf.Max(0f, cap.height * Mathf.Abs(Vector3.Scale(s, axisLocal).magnitude) * 0.5f - rad);
            Vector3 c = t.TransformPoint(cap.center);
            Vector3 w = t.TransformDirection(axisLocal).normalized;
            bool backfaces = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            float best = 0f;
            for (int k = 0; k < DepthSamples; k++)
            {
                Vector3 p = c + w * (half * (2f * k / (DepthSamples - 1) - 1f));
                float near = float.MaxValue;
                int hits = 0, inside = 0;
                for (int d = 0; d < _rayDirs.Length; d++)
                {
                    RaycastHit h;
                    if (!other.Raycast(new Ray(p, _rayDirs[d]), out h, 1f)) continue;
                    hits++;
                    if (Vector3.Dot(h.normal, _rayDirs[d]) > 0f) inside++;
                    if (h.distance < near) near = h.distance;
                }
                if (hits == 0) continue;
                float depth = inside * 2 > hits ? near + rad : Mathf.Max(0f, rad - near);
                if (depth > best) best = depth;
            }
            Physics.queriesHitBackfaces = backfaces;
            return best;
        }

        // Tips of the tools that could be pushed into: each hand's grasper while it does not hold the
        // gallbladder, or the instrument that hand holds instead.
        void CollectFreeTips()
        {
            _freeTips.Clear();
            AddFreeTip(_grasper, _held);
            AddFreeTip(_neckGrasper, _neckHeld);
        }

        void AddFreeTip(Grasper g, bool holdsGallbladder)
        {
            if (g == null) return;
            if (g.gameObject.activeInHierarchy)
            {
                if (!holdsGallbladder && g.HeldStructure != _scene.Gallbladder) _freeTips.Add(g.TipPosition);
                return;
            }
            InstrumentRack rack = InstrumentRack.Instance;
            InstrumentBase inst = rack != null ? rack.HeldBy(g) : null;
            if (inst != null && inst.Visible && inst.gameObject.activeInHierarchy) _freeTips.Add(inst.TipPosition);
        }

        void SetPose(Quaternion rot, Vector3 shift)
        {
            Vector3 pivot = _scene.NeckPivot;
            _body.SetPositionAndRotation(pivot + shift + rot * (_restPos - pivot), rot * _restRot);
            Physics.SyncTransforms();
        }

        float MinTipDistance()
        {
            float best = float.MaxValue;
            var caps = _scene.GallbladderCapsules;
            for (int t = 0; t < _freeTips.Count; t++)
                for (int i = 0; i < caps.Count; i++)
                    best = Mathf.Min(best, ContactProbe.DistanceToCapsule(caps[i], _freeTips[t]));
            return best;
        }

        // Per capsule and enabled liver collider: how far it sits deeper than at rest + LiverSlackM, meters
        // (<= 0 = within the slack). For the body at its current pose. Disabled colliders read 0.
        float[,] _excessNow = new float[0, 0];
        bool[,] _exempt = new bool[0, 0];

        void MeasureExcess(float[,] into)
        {
            var caps = _scene.GallbladderCapsules;
            for (int j = 0; j < _liver.Length; j++)
            {
                Collider c = _liver[j];
                bool on = c != null && c.enabled && c.gameObject.activeInHierarchy;
                for (int i = 0; i < caps.Count && i < _restDepth.GetLength(0); i++)
                    into[i, j] = on ? Depth(caps[i], c) - _restDepth[i, j] - LiverSlackM : 0f;
            }
        }

        // Largest excess over the capsule/collider pairs that are not exempt (0 = within the slack everywhere).
        float LiverExcess()
        {
            int ni = _restDepth.GetLength(0), nj = _restDepth.GetLength(1);
            if (_excessNow.GetLength(0) != ni || _excessNow.GetLength(1) != nj) _excessNow = new float[ni, nj];
            MeasureExcess(_excessNow);
            bool useMask = _exempt.GetLength(0) == ni && _exempt.GetLength(1) == nj;
            float worst = 0f;
            for (int i = 0; i < ni; i++)
                for (int j = 0; j < nj; j++)
                    if (!(useMask && _exempt[i, j])) worst = Mathf.Max(worst, _excessNow[i, j]);
            return worst;
        }

        // The body is at the candidate pose. oldTip = MinTipDistance at the committed pose. Neck shift (checkLiver):
        // a capsule that sat within rest + LiverSlackM at the committed pose must stay within it: an absolute
        // limit, so many small steps cannot creep deeper. A capsule already past it at the committed pose (the
        // swing is not liver-limited, so a retracted fundus lies in the rigid liver) is exempt for this step:
        // refusing every step that moved it even slightly deeper froze the whole neck shift (critical view 7/8).
        bool PoseAllowed(float oldTip, bool checkLiver)
        {
            if (checkLiver && LiverExcess() > 0f) return false;
            if (_freeTips.Count > 0)
            {
                float d = MinTipDistance();
                // Moving away from a tip that is already too close is allowed.
                if (d < ToolClearanceM && d < oldTip) return false;
            }
            return true;
        }

        // Tries the step from (fromRot, fromShift) to (toRot, toShift), halving it up to MaxStepHalvings
        // times. Returns the fraction of the step taken (0 = keep the previous pose). Leaves the body at
        // the chosen pose. checkLiver: also test liver depth (neck shift only, see the class summary).
        float LimitStep(Quaternion fromRot, Vector3 fromShift, Quaternion toRot, Vector3 toShift, bool checkLiver)
        {
            CollectFreeTips();
            SetPose(fromRot, fromShift);
            float oldTip = _freeTips.Count > 0 ? MinTipDistance() : float.MaxValue;
            if (checkLiver)
            {
                int ni = _restDepth.GetLength(0), nj = _restDepth.GetLength(1);
                var at = new float[ni, nj];
                MeasureExcess(at);
                if (_exempt.GetLength(0) != ni || _exempt.GetLength(1) != nj) _exempt = new bool[ni, nj];
                for (int i = 0; i < ni; i++) for (int j = 0; j < nj; j++) _exempt[i, j] = at[i, j] > 0f;
            }
            float f = 1f;
            for (int k = 0; k <= MaxStepHalvings; k++, f *= 0.5f)
            {
                SetPose(Quaternion.Slerp(fromRot, toRot, f), Vector3.Lerp(fromShift, toShift, f));
                if (PoseAllowed(oldTip, checkLiver))
                {
                    if (k > 0) BlockedSteps++;
                    return f;
                }
            }
            BlockedSteps++;
            SetPose(fromRot, fromShift);
            return 0f;
        }

        /// <summary>Back to rest, not held. The grasper itself is reset by the task.</summary>
        public void ResetPart()
        {
            _held = false;
            _current = Quaternion.identity;
            Slips = 0;
            _slipSession = null;
            if (_grasper != null)
            {
                if (_grasper.HeldStructure == _scene.Gallbladder) _grasper.LoseStructure();
                _grasper.GrabHint = false;
                _wasClosed = _grasper.Closed;
            }
            _neckHeld = false;
            _shift = Vector3.zero;
            if (_neckGrasper != null)
            {
                if (_neckGrasper.HeldStructure == _scene.Gallbladder) _neckGrasper.LoseStructure();
                _neckGrasper.GrabHint = false;
                _neckWasClosed = _neckGrasper.Closed;
            }
            Apply();
        }

        /// <summary>Grasp, follow, slip and return for this frame. dt is unscaled seconds.</summary>
        public void Tick(float dt)
        {
            if (_scene == null || _body == null) return;
            Grasper g = _grasper;
            bool moved = TickNeck(dt);
            Vector3 pivot = _scene.NeckPivot + _shift;
            Quaternion wanted = Quaternion.identity;
            bool live = g != null && g.gameObject.activeInHierarchy;

            if (live)
            {
                Vector3 tip = g.TipPosition;
                bool closed = g.Closed;

                // Opened on purpose (or reset): let go, no event.
                if (_held && g.HeldStructure != _scene.Gallbladder) _held = false;

                if (!_held && closed && !_wasClosed && g.HeldStructure == null && NearGallbladder(tip))
                {
                    g.HoldStructure(_scene.Gallbladder);
                    if (g.HeldStructure == _scene.Gallbladder)
                    {
                        _held = true;
                        _grabLocal = _body.InverseTransformPoint(tip);
                    }
                }
                g.GrabHint = !closed && !_held && NearGallbladder(tip);

                if (_held)
                {
                    // Grab point at rest, carried by the current neck shift.
                    Vector3 grabRest = _restPos + _shift + _restRot * Quaternion.Inverse(_body.rotation) * (_body.TransformPoint(_grabLocal) - _body.position);
                    Vector3 from = grabRest - pivot, to = tip - pivot;
                    if (from.sqrMagnitude > 1e-10f && to.sqrMagnitude > 1e-10f)
                    {
                        wanted = Quaternion.FromToRotation(from, to);
                        float angle = Quaternion.Angle(Quaternion.identity, wanted);
                        if (angle > MaxSwingDeg) wanted = Quaternion.Slerp(Quaternion.identity, wanted, MaxSwingDeg / angle);
                    }
                    else wanted = _current;

                    // Past the limit: the tip is too far from where the grab point can be. The rigid
                    // gallbladder cannot stretch, so the distance the neck hand has shifted it is not
                    // counted against the fundus hand.
                    Vector3 reachable = pivot + wanted * (grabRest - pivot);
                    if ((tip - reachable).magnitude > SlipDistance + _shift.magnitude) Slip(g);
                }
                _wasClosed = g.Closed;
            }
            else if (_held)
            {
                _held = false; // the retractor was hidden (swapped out or explore view)
            }

            float speed = _held ? SwingSpeedDegPerS : ReturnSpeedDegPerS;
            Quaternion goal = _held ? wanted : Quaternion.identity;
            Quaternion next = Quaternion.RotateTowards(_current, goal, speed * Mathf.Max(0f, dt));
            if (_held && !next.Equals(_current))
            {
                float f = LimitStep(_current, _shift, next, _shift, false);
                next = f <= 0f ? _current : Quaternion.Slerp(_current, next, f);
                moved = true; // the body was posed for the test: always put it back with Apply
            }
            // Exact compare: Quaternion != treats rotations under about 0.1 degree as equal, so at a
            // high frame rate (headless runs, ~5000 fps) every per-frame step was dropped and the
            // gallbladder never turned.
            if (!next.Equals(_current))
            {
                _current = next;
                moved = true;
            }
            if (moved) Apply();
        }

        // Neck traction by the other grasper for this frame. True when the shift changed.
        bool TickNeck(float dt)
        {
            Grasper g = _neckGrasper;
            Vector3 goal = Vector3.zero;
            bool live = g != null && g.gameObject.activeInHierarchy;
            if (live)
            {
                Vector3 tip = g.TipPosition;
                bool closed = g.Closed;
                if (_neckHeld && g.HeldStructure != _scene.Gallbladder) _neckHeld = false; // opened on purpose

                if (!_neckHeld && closed && !_neckWasClosed && g.HeldStructure == null && NearNeck(tip))
                {
                    g.HoldStructure(_scene.Gallbladder);
                    if (g.HeldStructure == _scene.Gallbladder)
                    {
                        _neckHeld = true;
                        _neckGrabTip = tip;
                        _neckLocal = _body.InverseTransformPoint(tip);
                        _shiftAtGrab = _shift;
                    }
                }
                g.GrabHint = !closed && !_neckHeld && NearNeck(tip);

                if (_neckHeld)
                {
                    goal = Vector3.ClampMagnitude(_shiftAtGrab + (tip - _neckGrabTip), MaxNeckShiftM);
                    // Past the limit: the tip is too far from where the held neck point will be,
                    // which also follows the fundus swing (the body turns about the shifted pivot).
                    Vector3 reachable = _body.TransformPoint(_neckLocal) + (goal - _shift);
                    if ((tip - reachable).magnitude > SlipDistance) { _neckHeld = false; LoseAndLog(g); goal = Vector3.zero; }
                }
                _neckWasClosed = g.Closed;
            }
            else _neckHeld = false; // hidden: swapped for an instrument, or explore view

            float speed = _neckHeld ? NeckShiftSpeedMPerS : NeckReturnSpeedMPerS;
            Vector3 next = Vector3.MoveTowards(_shift, goal, speed * Mathf.Max(0f, dt));
            // Exact compare, as for the rotation: Vector3 == treats steps under 1e-5 m as equal.
            if (next.Equals(_shift)) return false;
            if (_neckHeld)
            {
                float f = LimitStep(_current, _shift, _current, next, true);
                if (f <= 0f) return true; // the body was posed for the test: Apply puts it back
                next = Vector3.Lerp(_shift, next, f);
            }
            _shift = next;
            return true;
        }

        // On the gallbladder, in the neck-side third of its long axis.
        bool NearNeck(Vector3 tip)
        {
            if (!NearGallbladder(tip)) return false;
            Vector3 neck = _scene.CurrentNeckEnd, fundus = _scene.CurrentFundusEnd;
            Vector3 axis = fundus - neck;
            float len2 = axis.sqrMagnitude;
            if (len2 < 1e-10f) return false;
            return Vector3.Dot(tip - neck, axis) / len2 <= NeckGrabFraction;
        }

        void Slip(Grasper g)
        {
            _held = false;
            LoseAndLog(g);
        }

        // The grasp broke (not released on purpose): one 'drop' line with that grasper's tool ID.
        void LoseAndLog(Grasper g)
        {
            g.LoseStructure();
            TelemetryHub hub = TelemetryHub.Instance;
            if (_task != null && _task.Running && hub != null && hub.TaskRunning)
            {
                if (_slipSession != hub.SessionId) { _slipSession = hub.SessionId; Slips = 0; }
                hub.LogEvent(Ids.Drop, g.ToolId);
                Slips++;
            }
        }

        bool NearGallbladder(Vector3 tip)
        {
            var caps = _scene.GallbladderCapsules;
            for (int i = 0; i < caps.Count; i++)
                if (ContactProbe.DistanceToCapsule(caps[i], tip) <= GrabRadius) return true;
            return false;
        }

        // Pose = rest pose turned by _current about NeckPivot, then shifted by the neck traction.
        // Physics queries this frame see it.
        void Apply()
        {
            if (_body == null) return;
            Vector3 pivot = _scene.NeckPivot;
            _body.SetPositionAndRotation(pivot + _shift + _current * (_restPos - pivot), _current * _restRot);
            Physics.SyncTransforms();
        }

        /// <summary>Puts the gallbladder back to rest and lets go of it.</summary>
        public void Dispose()
        {
            if (_grasper != null)
            {
                if (_scene != null && _grasper.HeldStructure == _scene.Gallbladder) _grasper.LoseStructure();
                _grasper.GrabHint = false;
            }
            if (_neckGrasper != null)
            {
                if (_scene != null && _neckGrasper.HeldStructure == _scene.Gallbladder) _neckGrasper.LoseStructure();
                _neckGrasper.GrabHint = false;
            }
            _held = false;
            _neckHeld = false;
            _current = Quaternion.identity;
            _shift = Vector3.zero;
            if (_body != null) Apply();
            _scene = null;
            _body = null;
        }
    }
}
