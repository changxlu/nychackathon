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
    /// Slip: when the tip is farther than SlipDistance from where the grab point is under the
    /// clamped wanted rotation, the tool was pulled past the limit and the grasp breaks
    /// (Grasper.LoseStructure). Measuring against the clamped target, not the lagging current pose,
    /// means a fast but legal pull does not slip. A slip while a task is running writes one 'drop'
    /// line with the retractor's tool ID (same meaning as owner B decision 4b: the grasp was lost,
    /// not released). Opening the jaw on purpose writes nothing.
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

        /// <summary>Practice HUD line.</summary>
        public string HudText
        {
            get
            {
                if (_scene == null) return null;
                return "Retraction: " + AngleDeg.ToString("F0", CultureInfo.InvariantCulture) + " deg (needs "
                     + RetractMinDeg.ToString("F0", CultureInfo.InvariantCulture) + ")" + (_held ? ", held by " + _grasper.ToolId : ", not held");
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
            Apply();
        }

        /// <summary>Grasp, follow, slip and return for this frame. dt is unscaled seconds.</summary>
        public void Tick(float dt)
        {
            if (_scene == null || _body == null) return;
            Grasper g = _grasper;
            Vector3 pivot = _scene.NeckPivot;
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
                    Vector3 grabRest = _restPos + _restRot * Quaternion.Inverse(_body.rotation) * (_body.TransformPoint(_grabLocal) - _body.position);
                    Vector3 from = grabRest - pivot, to = tip - pivot;
                    if (from.sqrMagnitude > 1e-10f && to.sqrMagnitude > 1e-10f)
                    {
                        wanted = Quaternion.FromToRotation(from, to);
                        float angle = Quaternion.Angle(Quaternion.identity, wanted);
                        if (angle > MaxSwingDeg) wanted = Quaternion.Slerp(Quaternion.identity, wanted, MaxSwingDeg / angle);
                    }
                    else wanted = _current;

                    // Past the limit: the tip is too far from where the grab point can be.
                    Vector3 reachable = pivot + wanted * (grabRest - pivot);
                    if ((tip - reachable).magnitude > SlipDistance) Slip(g);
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
            // Exact compare: Quaternion != treats rotations under about 0.1 degree as equal, so at a
            // high frame rate (headless runs, ~5000 fps) every per-frame step was dropped and the
            // gallbladder never turned.
            if (!next.Equals(_current))
            {
                _current = next;
                Apply();
            }
        }

        void Slip(Grasper g)
        {
            _held = false;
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

        // Pose = rest pose turned by _current about NeckPivot. Physics queries this frame see it.
        void Apply()
        {
            if (_body == null) return;
            Vector3 pivot = _scene.NeckPivot;
            _body.SetPositionAndRotation(pivot + _current * (_restPos - pivot), _current * _restRot);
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
            _held = false;
            _current = Quaternion.identity;
            if (_body != null) Apply();
            _scene = null;
            _body = null;
        }
    }
}
