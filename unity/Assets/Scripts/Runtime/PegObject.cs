using System;
using UnityEngine;

namespace SurgSim
{
    /// <summary>One peg position on the board. Plain data, no component.</summary>
    public class Peg
    {
        public int Index;
        public bool Left;          // true = learner's left group (start side)
        public Vector3 Base;       // world position of the peg foot on the board surface
        public float Height;
        public PegObject Occupant; // null when free
    }

    /// <summary>
    /// A transfer object. Three states: seated on a peg (kinematic), held by a grasper
    /// (kinematic, parented to the tip), or loose (dynamic, falling or lying on the board).
    /// Pegs have no colliders; "on a peg" is decided by a zone test, not by ring-on-post physics,
    /// which PhysX cannot do reliably at 5 mm scale.
    ///
    /// Each release ends in exactly one of: Seated (on a free peg) or Dropped (anywhere else).
    /// </summary>
    public class PegObject : MonoBehaviour
    {
        public const float HalfHeight = 0.003f;

        // A loose object slower than this for RestSeconds counts as lying still.
        const float RestSpeed = 0.01f;        // m/s
        const float RestAngularSpeed = 0.5f;  // rad/s
        const float RestSeconds = 0.3f;
        // The tips cannot reach beyond this box (DesktopInput.Min/Max plus the grab radius),
        // so a loose object that comes to rest outside it is put back on the board.
        const float ReachX = 0.095f;
        const float ReachZ = 0.065f;
        const float FallenY = -0.3f;

        public static event Action<PegObject> Seated;           // placed on a peg
        public static event Action<PegObject, string> Dropped;  // landed off a peg; arg = last tool ID

        public int Index;
        public PegTransferSceneBuilder Board;
        public Grasper Holder { get; private set; }
        public Peg Seat { get; private set; }
        /// <summary>True from a release in mid-air until the object first lands. The landing decides seat vs drop.</summary>
        public bool Airborne { get; private set; }
        public string LastToolId { get; private set; }

        Rigidbody _rb;
        float _restTimer;

        void Awake() { _rb = GetComponent<Rigidbody>(); }

        /// <summary>Taken by a grasper. Also used for a hand-off: the new grasper simply becomes the holder.</summary>
        public void Grab(Grasper g)
        {
            if (g == null) return;
            if (Seat != null) { Seat.Occupant = null; Seat = null; }
            Holder = g;
            LastToolId = g.ToolId;
            Airborne = false;
            SetKinematic(true);
            transform.SetParent(g.transform, true);
        }

        /// <summary>Jaw opened. Ignored if another grasper has taken the object since (hand-off).</summary>
        public void Release(Grasper g)
        {
            if (Holder != g) return;
            Holder = null;
            transform.SetParent(null, true);

            Peg peg = Board != null ? Board.FindSeat(transform.position, true) : null;
            if (peg != null) { SeatOn(peg, true); return; }

            // Not over a peg at peg height: let it fall. Where it lands decides seat vs drop.
            SetKinematic(false);
            Airborne = true;
        }

        public void SeatOn(Peg peg, bool notify)
        {
            if (peg == null) return;
            if (Seat != null && Seat != peg) Seat.Occupant = null;
            Seat = peg;
            peg.Occupant = this;
            Holder = null;
            Airborne = false;
            transform.SetParent(null, true);
            SetKinematic(true);
            transform.position = peg.Base + Vector3.up * HalfHeight;
            transform.rotation = Quaternion.identity;
            if (notify && Seated != null) Seated(this);
        }

        void SetKinematic(bool kinematic)
        {
            if (_rb == null) _rb = GetComponent<Rigidbody>();
            if (_rb == null) return;
            _restTimer = 0f;
            _rb.isKinematic = kinematic;
            if (!kinematic)
            {
                // Released objects fall straight down; they are never thrown.
                _rb.linearVelocity = Vector3.zero;
                _rb.angularVelocity = Vector3.zero;
                _rb.WakeUp();
            }
        }

        void OnCollisionEnter(Collision collision)
        {
            if (Airborne) Land();
        }

        // Released high above a free peg: it falls onto the peg, which is a valid placement.
        // Anywhere else is a drop. Runs once per release.
        void Land()
        {
            Airborne = false;
            Peg peg = Board != null ? Board.FindSeat(transform.position, false) : null;
            if (peg != null) SeatOn(peg, true);
            else if (Dropped != null) Dropped(this, LastToolId);
        }

        void Update()
        {
            if (_rb == null || _rb.isKinematic) return; // seated or held

            // Loose from here on.
            if (transform.position.y < FallenY)
            {
                Recover(); // fell past the table
                return;
            }

            bool still = _rb.IsSleeping() ||
                         (_rb.linearVelocity.sqrMagnitude < RestSpeed * RestSpeed &&
                          _rb.angularVelocity.sqrMagnitude < RestAngularSpeed * RestAngularSpeed);
            _restTimer = still ? _restTimer + Time.deltaTime : 0f;
            if (_restTimer < RestSeconds) return;

            // Lying still but no collision callback arrived (released while already touching
            // something): decide seat vs drop now, so a release never goes uncounted.
            if (Airborne)
            {
                Land();
                if (_rb.isKinematic) return; // seated
            }

            Vector3 p = transform.position;
            if (Mathf.Abs(p.x) > ReachX || Mathf.Abs(p.z) > ReachZ) Recover(); // out of the tips' reach
        }

        // Puts a lost object back at the front edge of the board, spread by index, so the task
        // stays completable. Counts the drop if this release has not been decided yet.
        void Recover()
        {
            bool wasAirborne = Airborne;
            Airborne = false;
            _restTimer = 0f;
            transform.position = new Vector3((Index - 2.5f) * 0.014f, HalfHeight + 0.0005f, -0.032f);
            transform.rotation = Quaternion.identity;
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            if (wasAirborne && Dropped != null) Dropped(this, LastToolId);
        }
    }
}
