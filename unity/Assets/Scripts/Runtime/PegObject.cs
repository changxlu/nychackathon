using System;
using System.Collections.Generic;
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
    /// (kinematic, parented to the tip), or loose (dynamic, falling or lying on the board or table).
    /// Pegs have static capsule colliders so nothing passes through them, but "on a peg" is still
    /// decided by a zone test, not by ring-on-post physics, which PhysX cannot do reliably at 5 mm scale.
    /// A held object is kinematic, so PhysX does not stop it: LateUpdate pushes it out of any solid
    /// it overlaps (pegs, board, other objects) every frame (ResolveOverlaps).
    ///
    /// A release is a grasper opening its jaw on the object it holds (a hand-off is not a release:
    /// the object goes from one jaw to the other). Every release ends in exactly one outcome, and
    /// exactly one of the three static events is raised for it:
    ///
    ///   Seated   On a free peg. Either the jaw opened inside a seat zone at peg height, or the
    ///            object's first touchdown after the release is inside a seat zone.
    ///   Landed   Off a peg but inside the field the tips can reach (InReach): the object lay
    ///            still there, or a grasper took it again before it lay still. It stays where it
    ///            is and can be picked up again. Nothing is written to telemetry.
    ///   Dropped  The object left the reachable field: it came to rest outside the reach box, or
    ///            fell past the table. It cannot be retrieved, so Recover puts it back at the
    ///            front edge of the board. This is the only outcome the task writes as the
    ///            `drop` event (owner B decision 4b; FLS: an object dropped outside the field).
    ///
    /// Not covered by an outcome: a restart or scene build (SeatOn with notify = false) discards
    /// an open release, and an object that is pushed out of reach after its release was already
    /// decided is put back without a second event.
    ///
    /// Nothing here depends on the session mode: seating, landing and recovery are the same in
    /// practice and assessed attempts.
    /// </summary>
    public class PegObject : MonoBehaviour
    {
        public const float HalfHeight = 0.003f;

        /// <summary>
        /// Half-size of the reachable field in world x and z, meters, centred on the board: the travel
        /// of the tips (DesktopInput.Min/Max, 0.09 and 0.06) plus the grab radius (Grasper, 0.010).
        /// An object whose centre rests inside this box can always be gripped again. One that comes
        /// to rest outside it is lost: the release is a drop and the object is put back.
        /// </summary>
        public const float ReachX = 0.100f;
        /// <summary>See ReachX.</summary>
        public const float ReachZ = 0.070f;
        /// <summary>A loose object below this height (world y, meters) has fallen past the table.</summary>
        public const float FallenY = -0.3f;

        // A loose object slower than this for RestSeconds counts as lying still.
        const float RestSpeed = 0.01f;        // m/s
        const float RestAngularSpeed = 0.5f;  // rad/s
        const float RestSeconds = 0.3f;

        /// <summary>Release outcome: placed on a peg.</summary>
        public static event Action<PegObject> Seated;
        /// <summary>Release outcome: off a peg, inside the reachable field, retrievable. Arg = ID of the tool that released it. Not telemetry.</summary>
        public static event Action<PegObject, string> Landed;
        /// <summary>Release outcome: left the reachable field and was put back. Arg = ID of the tool that released it. The task writes `drop` for this one only.</summary>
        public static event Action<PegObject, string> Dropped;

        public int Index;
        public PegTransferSceneBuilder Board;
        public Grasper Holder { get; private set; }
        public Peg Seat { get; private set; }
        /// <summary>True from a release in mid-air until the object first touches down. The touchdown decides whether it is seated.</summary>
        public bool Airborne { get; private set; }
        /// <summary>True from a release until its outcome (Seated, Landed or Dropped) has been raised.</summary>
        public bool Pending { get; private set; }
        public string LastToolId { get; private set; }

        /// <summary>Height of one ring, meters: how far Recover raises the drop point per object already in the slot.</summary>
        public const float RingHeight = HalfHeight * 2f;
        const int RecoverRaiseMax = 3;
        const int PushOutPasses = 2;

        Rigidbody _rb;
        float _restTimer;
        Vector3 _heldLocalPos;     // pose under the holder at the grab, before any push-out
        Quaternion _heldLocalRot;
        BoxCollider[] _boxes;
        static readonly Collider[] OverlapBuf = new Collider[32];
        static readonly List<Collider> PushCols = new List<Collider>();
        static readonly List<Vector3> PushVecs = new List<Vector3>();

        void Awake() { _rb = GetComponent<Rigidbody>(); }

        /// <summary>True when a world position is inside the reachable field (x and z only; height is not tested).</summary>
        public static bool InReach(Vector3 worldPos)
        {
            return Mathf.Abs(worldPos.x) <= ReachX && Mathf.Abs(worldPos.z) <= ReachZ;
        }

        /// <summary>
        /// Taken by a grasper. Also used for a hand-off: the new grasper simply becomes the holder.
        /// If the last release is still open (caught in the air, or picked up before it lay still),
        /// the object was retrieved inside the field, so that release ends here as Landed.
        /// </summary>
        public void Grab(Grasper g)
        {
            if (g == null) return;
            if (Seat != null) { Seat.Occupant = null; Seat = null; }
            bool retrieved = Pending;
            string releasedBy = LastToolId;
            Pending = false;
            Airborne = false;
            Holder = g;
            LastToolId = g.ToolId;
            SetKinematic(true);
            transform.SetParent(g.transform, true);
            _heldLocalPos = transform.localPosition;
            _heldLocalRot = transform.localRotation;
            if (retrieved && Landed != null) Landed(this, releasedBy);
        }

        /// <summary>Jaw opened. Ignored if another grasper has taken the object since (hand-off).</summary>
        public void Release(Grasper g)
        {
            if (Holder != g) return;
            Holder = null;
            transform.SetParent(null, true);

            Peg peg = Board != null ? Board.FindSeat(transform.position, true) : null;
            if (peg != null) { SeatOn(peg, true); return; }

            // Not over a free peg at peg height: let it fall. The release stays open until the
            // object is seated, lies still inside the field, or is lost.
            SetKinematic(false);
            Airborne = true;
            Pending = true;
        }

        /// <summary>
        /// Puts the object on a peg and closes any open release. notify = true raises Seated (the
        /// outcome of a release); notify = false is for the scene build and a restart and raises nothing.
        /// </summary>
        public void SeatOn(Peg peg, bool notify)
        {
            if (peg == null) return;
            if (Seat != null && Seat != peg) Seat.Occupant = null;
            Seat = peg;
            peg.Occupant = this;
            Holder = null;
            Airborne = false;
            Pending = false;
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

        // Held: kinematic and parented to the jaw, so PhysX lets it pass into pegs, the board and other
        // objects. Each frame it goes back to where the jaw holds it and is then pushed out of whatever
        // it overlaps, so the push never accumulates into a drift away from the jaw.
        void LateUpdate()
        {
            if (Holder == null || transform.parent != Holder.transform) return;
            transform.localPosition = _heldLocalPos;
            transform.localRotation = _heldLocalRot;
            ResolveOverlaps();
        }

        /// <summary>
        /// Moves the object out of every solid collider its ring boxes overlap, except its own, the
        /// holder's and the instruments' (jaw and shaft contact is not handled here). Per collider the
        /// deepest push of any box is used, and the pushes of different colliders are summed; two passes.
        /// Returns the total move, world meters. Public for the pass-through check.
        /// </summary>
        public Vector3 ResolveOverlaps()
        {
            if (_boxes == null) _boxes = GetComponentsInChildren<BoxCollider>(true);
            Vector3 total = Vector3.zero;
            for (int pass = 0; pass < PushOutPasses; pass++)
            {
                Physics.SyncTransforms();
                PushCols.Clear();
                PushVecs.Clear();
                for (int b = 0; b < _boxes.Length; b++)
                {
                    BoxCollider box = _boxes[b];
                    if (box == null || !box.enabled) continue;
                    Transform bt = box.transform;
                    Vector3 half = Vector3.Scale(box.size, Abs(bt.lossyScale)) * 0.5f;
                    int n = Physics.OverlapBoxNonAlloc(bt.TransformPoint(box.center), half, OverlapBuf, bt.rotation,
                                                       Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < n; i++)
                    {
                        Collider other = OverlapBuf[i];
                        if (!IsObstacle(other)) continue;
                        Vector3 dir; float dist;
                        if (!Physics.ComputePenetration(box, bt.position, bt.rotation,
                                                        other, other.transform.position, other.transform.rotation,
                                                        out dir, out dist) || dist <= 0f) continue;
                        Vector3 push = dir * dist;
                        int k = PushCols.IndexOf(other);
                        if (k < 0) { PushCols.Add(other); PushVecs.Add(push); }
                        else if (push.sqrMagnitude > PushVecs[k].sqrMagnitude) PushVecs[k] = push;
                    }
                }
                if (PushVecs.Count == 0) break;
                Vector3 sum = Vector3.zero;
                for (int i = 0; i < PushVecs.Count; i++) sum += PushVecs[i];
                transform.position += sum;
                total += sum;
            }
            if (total != Vector3.zero) Physics.SyncTransforms();
            return total;
        }

        bool IsObstacle(Collider c)
        {
            if (c == null || c.isTrigger || !c.enabled) return false;
            Transform ct = c.transform;
            if (ct.IsChildOf(transform)) return false;                                     // own ring boxes
            if (Holder != null && ct.IsChildOf(Holder.transform)) return false;            // the holding jaw
            if (c.GetComponentInParent<ITelemetryTool>() != null) return false;            // any instrument
            return true;
        }

        static Vector3 Abs(Vector3 v) { return new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z)); }

        // True when another transfer object's collider overlaps a ring-sized box at a position.
        bool OtherObjectAt(Vector3 pos)
        {
            float r = PegTransferSceneBuilder.ObjectDiameter * 0.5f;
            int n = Physics.OverlapBoxNonAlloc(pos, new Vector3(r, HalfHeight, r), OverlapBuf, Quaternion.identity,
                                               Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Collider c = OverlapBuf[i];
                if (c == null || c.isTrigger || c.transform.IsChildOf(transform)) continue;
                PegObject o = c.GetComponentInParent<PegObject>();
                if (o != null && o != this) return true;
            }
            return false;
        }

        void OnCollisionEnter(Collision collision)
        {
            // Only a surface under the object is a touchdown. Brushing a held or falling object in
            // mid-air is not; if no such contact ever arrives, Update decides once the object lies still.
            if (!Airborne || collision.contactCount == 0) return;
            if (collision.GetContact(0).normal.y > 0.5f) Touchdown();
        }

        // First contact after a release, once per release. Released high above a free peg, the
        // object falls onto the peg, which is a valid placement: Seated. Anywhere else nothing is
        // decided yet: the object may still slide or tumble out of the field, so the release stays
        // open until Update sees it lie still (Landed) or lost (Dropped).
        void Touchdown()
        {
            Airborne = false;
            Peg peg = Board != null ? Board.FindSeat(transform.position, false) : null;
            if (peg != null) SeatOn(peg, true);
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

            // Lying still. If no collision callback arrived (released while already touching
            // something), this is the touchdown, so a release never goes undecided.
            if (Airborne)
            {
                Touchdown();
                if (_rb.isKinematic) return; // seated
            }

            if (!InReach(transform.position))
            {
                Recover(); // out of the tips' reach
            }
            else if (Pending)
            {
                Pending = false; // retrievable where it lies: not a drop
                if (Landed != null) Landed(this, LastToolId);
            }
        }

        // The object is lost: outside the reachable field or past the table. It is put back at the
        // front edge of the board so the task stays completable. If its release is still open, this
        // is the outcome of that release: Dropped, the one outcome written as a `drop` line.
        void Recover()
        {
            if (_rb == null) _rb = GetComponent<Rigidbody>();
            bool wasPending = Pending;
            Pending = false;
            Airborne = false;
            _restTimer = 0f;
            Vector3 pos = PegTransferSceneBuilder.RecoverPosition(Index, Board != null ? Board.Objects.Count : 1);
            // Another object already lies in the slot (or was recovered there): drop from one ring
            // higher per object found, so the two are never put inside each other.
            Physics.SyncTransforms();
            for (int k = 0; k < RecoverRaiseMax && OtherObjectAt(pos); k++) pos.y += RingHeight;
            transform.position = pos;
            transform.rotation = Quaternion.identity;
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            if (wasPending && Dropped != null) Dropped(this, LastToolId);
        }
    }
}
