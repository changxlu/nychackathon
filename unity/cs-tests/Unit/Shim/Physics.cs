// Physics.cs: stand-in for UnityEngine.PhysicsModule, for the editor-free unit suite only.
//
// Types here: Collider, BoxCollider, SphereCollider, CapsuleCollider, MeshCollider, Rigidbody, Collision,
// ContactPoint, RaycastHit, Physics, PhysicsMaterial, CollisionDetectionMode, QueryTriggerInteraction, ForceMode,
// RigidbodyConstraints (namespace UnityEngine); ShimPhysics and ShimRaycastQuery (namespace UnityShim).
//
// THERE IS NO PHYSICS SIMULATION. Nothing moves, falls, collides, sleeps or raises a message by itself.
// A test moves Transforms, sets velocities and the sleeping flag, decides what the overlap query returns and
// hands a Collision to OnCollisionEnter through ShimWorld.Send.
//
// NO-OP OR STORED VALUE ONLY
//   - Collider: enabled, isTrigger, contactOffset, sharedMaterial; material is the same reference as
//     sharedMaterial (Unity would make a per-collider copy: not modelled).
//   - BoxCollider center/size, SphereCollider center/radius, CapsuleCollider center/radius/height/direction,
//     MeshCollider sharedMesh/convex: stored. A new collider is NOT fitted to the object's mesh as Unity does.
//   - Rigidbody: mass, linearDamping, angularDamping, useGravity, isKinematic, linearVelocity, angularVelocity,
//     collisionDetectionMode, constraints, maxDepenetrationVelocity: stored, with no effect on anything.
//     Unity ignores a velocity written to a kinematic body; here it is stored all the same.
//   - Rigidbody.AddForce / AddTorque / AddForceAtPosition: recorded in ShimPhysics.ForceCalls, nothing moves.
//   - Physics.defaultContactOffset, defaultSolverIterations, defaultSolverVelocityIterations, sleepThreshold,
//     gravity, queriesHitTriggers: stored. Physics.SyncTransforms only counts (ShimPhysics.SyncTransformsCount).
//   - Physics.IgnoreCollision / IgnoreLayerCollision: recorded; GetIgnoreCollision / GetIgnoreLayerCollision
//     read the record back. Unity drops an ignored pair when a collider is deactivated: not modelled, so a
//     test that needs "set again after re-activation" counts ShimPhysics.IgnoreCollisionCalls.
//   - PhysicsMaterial: dynamicFriction, staticFriction, bounciness stored.
//   - Physics.Raycast overloads that take a Ray are left out (Ray is not a type of this file).
//
// REAL BEHAVIOUR (rule followed, and whether the rule is documented by Unity or assumed here)
//   - Enum member values of CollisionDetectionMode, QueryTriggerInteraction, ForceMode, RigidbodyConstraints
//     and the constants Physics.AllLayers / DefaultRaycastLayers / IgnoreRaycastLayer: documented.
//   - Collider.attachedRigidbody = the Rigidbody on the same object or the nearest parent, null if none:
//     documented. It is looked up with GetComponentInParent<Rigidbody>(), so what an inactive object reports
//     follows that method: assumed.
//   - Collider.bounds is in world space, and is an empty box at the origin while the collider is disabled or
//     its object inactive: documented.
//   - BoxCollider bounds = axis-aligned box around the 8 corners of (center, size) taken through the Transform:
//     documented (world-space bounding volume of a box in local space).
//   - SphereCollider bounds = cube around center (through the Transform) with radius scaled by the Transform:
//     documented. With a non-uniform scale the largest axis is used: assumed.
//   - CapsuleCollider bounds: direction 0, 1, 2 = local X, Y, Z: documented. Height scaled by that axis, radius
//     by the larger of the other two, height counted over both end caps, box around the two cap spheres: assumed.
//   - MeshCollider bounds = box around the 8 corners of sharedMesh.bounds taken through the Transform (never
//     tighter than the real one, can be looser when rotated); a point at the Transform when no mesh: assumed.
//   - Collider.ClosestPoint returns the input position when the collider is disabled: documented; the same for
//     an inactive object: assumed. Otherwise it returns the position clamped into the shape's bounding box
//     (above), so a position inside comes back unchanged: assumed. This is exact for a BoxCollider that is not
//     rotated; for every other shape it is the bounding box, not the surface.
//   - Rigidbody.position / rotation read and write the Transform at once: assumed (Unity applies a write at the
//     next physics step; there is no physics step here).
//   - Rigidbody.IsSleeping returns a flag: false on a new body, true after Sleep(), false after WakeUp():
//     documented (Sleep forces sleep, WakeUp forces awake). Nothing else changes it except
//     ShimPhysics.SetSleeping, because nothing simulates.
//   - Rigidbody defaults mass 1, linearDamping 0, angularDamping 0.05, useGravity true, isKinematic false,
//     collisionDetectionMode Discrete: documented. maxDepenetrationVelocity 10: assumed.
//   - Physics defaults: defaultContactOffset 0.01, defaultSolverIterations 6, defaultSolverVelocityIterations 1,
//     queriesHitTriggers true: documented. sleepThreshold 0.005, gravity (0, -9.81, 0): assumed.
//     A new collider takes contactOffset from Physics.defaultContactOffset: documented.
//   - Physics.OverlapSphere returns what ShimPhysics.OverlapSphere (a function a test sets) returns; an empty
//     array when no function is set. Unity's real answer comes from PhysX: not modelled.
//   - Physics.OverlapSphereNonAlloc writes the same answer into the buffer, stops at the buffer's length,
//     returns how many it wrote and leaves the rest of the buffer untouched: documented.
//   - Physics.Raycast returns false unless a test sets ShimPhysics.Raycast.
//   - ShimPhysics.OverlapByTransformPosition (opt-in, never the default): every collider that is not destroyed,
//     is enabled, sits on an object active in the hierarchy, is on a layer of the mask, passes the trigger rule
//     and whose Transform POSITION is within the radius, in the order the colliders were added. Layer mask and
//     trigger rule (Ignore: never; Collide: always; UseGlobal: Physics.queriesHitTriggers): documented.
//     Testing the Transform position instead of the shape: assumed, a deliberate simplification.
//   - Collision.rigidbody = the other collider's attachedRigidbody, null without one: documented.
//     Collision.transform / gameObject = those of that Rigidbody when there is one, else of the collider: assumed.
//   - RaycastHit.rigidbody / transform: same rule as Collision: documented for rigidbody, assumed for transform.
//
// Members named Shim... on the Unity types are internal plumbing for ShimPhysics. Tests and scripts do not
// call them: everything a test needs is on UnityShim.ShimPhysics.
using System;
using System.Collections.Generic;
using UnityShim;

namespace UnityEngine
{
    public enum CollisionDetectionMode
    {
        Discrete = 0,
        Continuous = 1,
        ContinuousDynamic = 2,
        ContinuousSpeculative = 3,
    }

    public enum QueryTriggerInteraction
    {
        UseGlobal = 0,
        Ignore = 1,
        Collide = 2,
    }

    public enum ForceMode
    {
        Force = 0,
        Impulse = 1,
        VelocityChange = 2,
        Acceleration = 5,
    }

    public enum RigidbodyConstraints
    {
        None = 0,
        FreezePositionX = 2,
        FreezePositionY = 4,
        FreezePositionZ = 8,
        FreezeRotationX = 16,
        FreezeRotationY = 32,
        FreezeRotationZ = 64,
        FreezePosition = 14,
        FreezeRotation = 112,
        FreezeAll = 126,
    }

    public class PhysicsMaterial : Object
    {
        public PhysicsMaterial() { }
        public PhysicsMaterial(string name) { this.name = name; }

        public float dynamicFriction { get; set; } = 0.6f;
        public float staticFriction { get; set; } = 0.6f;
        public float bounciness { get; set; }
    }

    public class Collider : Component
    {
        public bool enabled { get; set; } = true;
        public bool isTrigger { get; set; }
        public float contactOffset { get; set; } = Physics.defaultContactOffset;
        public PhysicsMaterial sharedMaterial { get; set; }
        public PhysicsMaterial material { get { return sharedMaterial; } set { sharedMaterial = value; } }

        public Rigidbody attachedRigidbody { get { return GetComponentInParent<Rigidbody>(); } }

        public Bounds bounds
        {
            get { return ShimLive() ? ShimShapeBounds() : new Bounds(Vector3.zero, Vector3.zero); }
        }

        public Vector3 ClosestPoint(Vector3 position)
        {
            if (!ShimLive()) return position;
            return ShimPhysics.ShimClamp(position, ShimShapeBounds());
        }

        // Enabled, attached and on an object that is active in the hierarchy.
        internal bool ShimLive()
        {
            if (!enabled) return false;
            GameObject go = gameObject;
            return go != null && go.activeInHierarchy;
        }

        // World-space box of the shape, whatever the enabled and active state.
        internal virtual Bounds ShimShapeBounds() { return new Bounds(transform.position, Vector3.zero); }

        protected internal override void ShimOnAttached()
        {
            base.ShimOnAttached();
            ShimPhysics.ShimRegister(this);
        }
    }

    public class BoxCollider : Collider
    {
        public Vector3 center { get; set; }
        public Vector3 size { get; set; } = new Vector3(1f, 1f, 1f);

        internal override Bounds ShimShapeBounds() { return ShimPhysics.ShimWorldBox(transform, center, size); }
    }

    public class SphereCollider : Collider
    {
        public Vector3 center { get; set; }
        public float radius { get; set; } = 0.5f;

        internal override Bounds ShimShapeBounds()
        {
            Transform t = transform;
            Vector3 s = ShimPhysics.ShimAxisScales(t);
            float r = Math.Abs(radius) * Math.Max(s.x, Math.Max(s.y, s.z));
            return new Bounds(t.TransformPoint(center), new Vector3(2f * r, 2f * r, 2f * r));
        }
    }

    public class CapsuleCollider : Collider
    {
        public Vector3 center { get; set; }
        public float radius { get; set; } = 0.5f;
        public float height { get; set; } = 1f;
        /// <summary>0, 1 or 2: the capsule lies along local X, Y or Z.</summary>
        public int direction { get; set; } = 1;

        internal override Bounds ShimShapeBounds()
        {
            Transform t = transform;
            Vector3 origin = t.TransformPoint(Vector3.zero);
            Vector3 unit = direction == 0 ? new Vector3(1f, 0f, 0f) : direction == 1 ? new Vector3(0f, 1f, 0f) : new Vector3(0f, 0f, 1f);
            Vector3 along = t.TransformPoint(unit) - origin; // world direction of the capsule axis, length = that axis' scale
            Vector3 s = ShimPhysics.ShimAxisScales(t);
            float alongScale = direction == 0 ? s.x : direction == 1 ? s.y : s.z;
            float acrossScale = direction == 0 ? Math.Max(s.y, s.z) : direction == 1 ? Math.Max(s.x, s.z) : Math.Max(s.x, s.y);
            float r = Math.Abs(radius) * acrossScale;
            float half = Math.Max(0f, Math.Abs(height) * alongScale * 0.5f - r); // centre to the centre of an end cap
            Vector3 step = alongScale > 1e-12f ? along * (half / alongScale) : Vector3.zero;
            Vector3 c = t.TransformPoint(center);
            Vector3 a = c - step, b = c + step;
            var min = new Vector3(Math.Min(a.x, b.x) - r, Math.Min(a.y, b.y) - r, Math.Min(a.z, b.z) - r);
            var max = new Vector3(Math.Max(a.x, b.x) + r, Math.Max(a.y, b.y) + r, Math.Max(a.z, b.z) + r);
            return ShimPhysics.ShimMinMax(min, max);
        }
    }

    public class MeshCollider : Collider
    {
        public Mesh sharedMesh { get; set; }
        public bool convex { get; set; }

        internal override Bounds ShimShapeBounds()
        {
            Mesh mesh = sharedMesh;
            if (mesh == null) return new Bounds(transform.position, Vector3.zero);
            Bounds local = mesh.bounds;
            return ShimPhysics.ShimWorldBox(transform, local.center, local.extents * 2f);
        }
    }

    public class Rigidbody : Component
    {
        internal bool ShimSleeping;
        internal int ShimWakeUps;

        public float mass { get; set; } = 1f;
        public float linearDamping { get; set; }
        public float angularDamping { get; set; } = 0.05f;
        public bool useGravity { get; set; } = true;
        public bool isKinematic { get; set; }
        public Vector3 linearVelocity { get; set; }
        public Vector3 angularVelocity { get; set; }
        public CollisionDetectionMode collisionDetectionMode { get; set; }
        public RigidbodyConstraints constraints { get; set; }
        public float maxDepenetrationVelocity { get; set; } = 10f;

        public Vector3 position { get { return transform.position; } set { transform.position = value; } }
        public Quaternion rotation { get { return transform.rotation; } set { transform.rotation = value; } }

        public bool IsSleeping() { return ShimSleeping; }
        public void Sleep() { ShimSleeping = true; }
        public void WakeUp() { ShimSleeping = false; ShimWakeUps++; }

        public void AddForce(Vector3 force) { AddForce(force, ForceMode.Force); }
        public void AddForce(Vector3 force, ForceMode mode) { ShimPhysics.ShimNoteForce(this, "AddForce", force, Vector3.zero, mode); }
        public void AddForce(float x, float y, float z) { AddForce(new Vector3(x, y, z), ForceMode.Force); }
        public void AddForce(float x, float y, float z, ForceMode mode) { AddForce(new Vector3(x, y, z), mode); }
        public void AddTorque(Vector3 torque) { AddTorque(torque, ForceMode.Force); }
        public void AddTorque(Vector3 torque, ForceMode mode) { ShimPhysics.ShimNoteForce(this, "AddTorque", torque, Vector3.zero, mode); }
        public void AddForceAtPosition(Vector3 force, Vector3 position) { AddForceAtPosition(force, position, ForceMode.Force); }
        public void AddForceAtPosition(Vector3 force, Vector3 position, ForceMode mode) { ShimPhysics.ShimNoteForce(this, "AddForceAtPosition", force, position, mode); }
    }

    /// <summary>One contact of a Collision. Made by ShimPhysics.MakeContact.</summary>
    public struct ContactPoint
    {
        readonly Vector3 _point, _normal, _impulse;
        readonly Collider _this, _other;
        readonly float _separation;

        internal ContactPoint(Vector3 point, Vector3 normal, Collider thisCollider, Collider otherCollider, float separation)
        {
            _point = point;
            _normal = normal;
            _impulse = Vector3.zero;
            _this = thisCollider;
            _other = otherCollider;
            _separation = separation;
        }

        public Vector3 point { get { return _point; } }
        public Vector3 normal { get { return _normal; } }
        public Vector3 impulse { get { return _impulse; } }
        public Collider thisCollider { get { return _this; } }
        public Collider otherCollider { get { return _other; } }
        public float separation { get { return _separation; } }
    }

    /// <summary>What OnCollisionEnter receives. Made by ShimPhysics.MakeCollision.</summary>
    public class Collision
    {
        readonly Collider _collider;
        readonly Vector3 _relativeVelocity;
        readonly ContactPoint[] _contacts;

        internal Collision(Collider other, Vector3 relativeVelocity, ContactPoint[] contacts)
        {
            _collider = other;
            _relativeVelocity = relativeVelocity;
            _contacts = contacts ?? new ContactPoint[0];
        }

        public Vector3 relativeVelocity { get { return _relativeVelocity; } }
        public Vector3 impulse { get { return Vector3.zero; } }
        public Collider collider { get { return _collider; } }
        public Rigidbody rigidbody { get { return _collider != null ? _collider.attachedRigidbody : null; } }

        public Transform transform
        {
            get
            {
                Rigidbody body = rigidbody;
                if (body != null) return body.transform;
                return _collider != null ? _collider.transform : null;
            }
        }

        public GameObject gameObject
        {
            get
            {
                Rigidbody body = rigidbody;
                if (body != null) return body.gameObject;
                return _collider != null ? _collider.gameObject : null;
            }
        }

        public int contactCount { get { return _contacts.Length; } }
        public ContactPoint[] contacts { get { return (ContactPoint[])_contacts.Clone(); } }
        public ContactPoint GetContact(int index) { return _contacts[index]; }
    }

    /// <summary>The answer of a raycast. One with a collider is made by ShimPhysics.MakeRaycastHit.</summary>
    public struct RaycastHit
    {
        readonly Collider _collider;

        internal RaycastHit(Collider collider, Vector3 point, Vector3 normal, float distance)
        {
            _collider = collider;
            this.point = point;
            this.normal = normal;
            this.distance = distance;
        }

        public Vector3 point { get; set; }
        public Vector3 normal { get; set; }
        public float distance { get; set; }
        public Collider collider { get { return _collider; } }
        public Rigidbody rigidbody { get { return _collider != null ? _collider.attachedRigidbody : null; } }

        public Transform transform
        {
            get
            {
                Rigidbody body = rigidbody;
                if (body != null) return body.transform;
                return _collider != null ? _collider.transform : null;
            }
        }
    }

    public class Physics
    {
        public const int IgnoreRaycastLayer = 1 << 2;
        public const int DefaultRaycastLayers = ~IgnoreRaycastLayer;
        public const int AllLayers = ~0;

        public static Vector3 gravity { get; set; }
        public static float defaultContactOffset { get; set; }
        public static int defaultSolverIterations { get; set; }
        public static int defaultSolverVelocityIterations { get; set; }
        public static float sleepThreshold { get; set; }
        public static bool queriesHitTriggers { get; set; }

        static Physics() { ShimResetSettings(); }

        // Unity's defaults for a new project. Called before every test by ShimPhysics.Reset.
        internal static void ShimResetSettings()
        {
            gravity = new Vector3(0f, -9.81f, 0f);
            defaultContactOffset = 0.01f;
            defaultSolverIterations = 6;
            defaultSolverVelocityIterations = 1;
            sleepThreshold = 0.005f;
            queriesHitTriggers = true;
        }

        public static void SyncTransforms() { ShimPhysics.SyncTransformsCount++; }

        public static Collider[] OverlapSphere(Vector3 position, float radius, int layerMask = AllLayers,
            QueryTriggerInteraction queryTriggerInteraction = QueryTriggerInteraction.UseGlobal)
        {
            return ShimPhysics.ShimRunOverlap(position, radius, layerMask, queryTriggerInteraction);
        }

        public static int OverlapSphereNonAlloc(Vector3 position, float radius, Collider[] results, int layerMask = AllLayers,
            QueryTriggerInteraction queryTriggerInteraction = QueryTriggerInteraction.UseGlobal)
        {
            Collider[] found = ShimPhysics.ShimRunOverlap(position, radius, layerMask, queryTriggerInteraction);
            int n = Math.Min(found.Length, results.Length);
            Array.Copy(found, results, n);
            return n;
        }

        public static bool Raycast(Vector3 origin, Vector3 direction, float maxDistance = float.PositiveInfinity,
            int layerMask = DefaultRaycastLayers, QueryTriggerInteraction queryTriggerInteraction = QueryTriggerInteraction.UseGlobal)
        {
            RaycastHit ignored;
            return Raycast(origin, direction, out ignored, maxDistance, layerMask, queryTriggerInteraction);
        }

        public static bool Raycast(Vector3 origin, Vector3 direction, out RaycastHit hitInfo, float maxDistance = float.PositiveInfinity,
            int layerMask = DefaultRaycastLayers, QueryTriggerInteraction queryTriggerInteraction = QueryTriggerInteraction.UseGlobal)
        {
            hitInfo = default(RaycastHit);
            ShimRaycastQuery query = ShimPhysics.Raycast;
            return query != null && query(origin, direction, maxDistance, layerMask, queryTriggerInteraction, out hitInfo);
        }

        public static void IgnoreCollision(Collider collider1, Collider collider2, bool ignore = true)
        {
            ShimPhysics.IgnoreCollisionCalls.Add(new ShimPhysics.IgnoreCollisionCall
            {
                a = collider1,
                b = collider2,
                ignore = ignore,
                bothLive = collider1 != null && collider2 != null && collider1.ShimLive() && collider2.ShimLive(),
            });
        }

        public static bool GetIgnoreCollision(Collider collider1, Collider collider2)
        {
            List<ShimPhysics.IgnoreCollisionCall> calls = ShimPhysics.IgnoreCollisionCalls;
            for (int i = calls.Count - 1; i >= 0; i--)
            {
                bool same = ReferenceEquals(calls[i].a, collider1) && ReferenceEquals(calls[i].b, collider2);
                bool swapped = ReferenceEquals(calls[i].a, collider2) && ReferenceEquals(calls[i].b, collider1);
                if (same || swapped) return calls[i].ignore;
            }
            return false;
        }

        public static void IgnoreLayerCollision(int layer1, int layer2, bool ignore = true)
        {
            int key = ShimPhysics.ShimLayerPair(layer1, layer2);
            if (ignore) ShimPhysics.ShimIgnoredLayerPairs.Add(key);
            else ShimPhysics.ShimIgnoredLayerPairs.Remove(key);
        }

        public static bool GetIgnoreLayerCollision(int layer1, int layer2)
        {
            return ShimPhysics.ShimIgnoredLayerPairs.Contains(ShimPhysics.ShimLayerPair(layer1, layer2));
        }
    }
}

namespace UnityShim
{
    /// <summary>The function a test gives ShimPhysics.Raycast. Return true and fill hit to report a hit.</summary>
    public delegate bool ShimRaycastQuery(Vector3 origin, Vector3 direction, float maxDistance, int layerMask,
        QueryTriggerInteraction queryTriggerInteraction, out RaycastHit hit);

    /// <summary>
    /// Test controls for the physics stand-in. Nothing here exists in Unity.
    ///
    ///   ShimPhysics.OverlapSphere = (centre, radius, mask, triggers) => new Collider[] { pegCollider };
    ///   ShimPhysics.UseTransformPositionOverlap();                    // or: answer from Transform positions
    ///   ShimPhysics.SetSleeping(body, true);                          // what Rigidbody.IsSleeping() returns
    ///   ShimWorld.Send(peg, "OnCollisionEnter", ShimPhysics.MakeCollision(boardCollider, Vector3.down));
    /// </summary>
    public static class ShimPhysics
    {
        /// <summary>One call of Physics.IgnoreCollision. bothLive: both colliders were enabled and active when it was made.</summary>
        public struct IgnoreCollisionCall
        {
            public Collider a, b;
            public bool ignore;
            public bool bothLive;
        }

        /// <summary>One call of Rigidbody.AddForce, AddTorque or AddForceAtPosition (method holds which).</summary>
        public struct ForceCall
        {
            public Rigidbody body;
            public string method;
            public Vector3 vector;
            public Vector3 position;
            public ForceMode mode;
        }

        /// <summary>
        /// What Physics.OverlapSphere and OverlapSphereNonAlloc answer: (position, radius, layerMask,
        /// queryTriggerInteraction) to colliders. Null (the default) answers with nothing. The function gets the
        /// layer mask and trigger rule and applies them itself; its answer is passed on unfiltered.
        /// </summary>
        public static Func<Vector3, float, int, QueryTriggerInteraction, Collider[]> OverlapSphere;

        /// <summary>What Physics.Raycast answers. Null (the default) means every raycast misses.</summary>
        public static ShimRaycastQuery Raycast;

        /// <summary>Every Physics.IgnoreCollision call of this test, in order.</summary>
        public static readonly List<IgnoreCollisionCall> IgnoreCollisionCalls = new List<IgnoreCollisionCall>();

        /// <summary>Every force or torque a script asked for in this test, in order. None of them moved anything.</summary>
        public static readonly List<ForceCall> ForceCalls = new List<ForceCall>();

        /// <summary>How often Physics.SyncTransforms was called in this test.</summary>
        public static int SyncTransformsCount;

        static readonly List<Collider> Registered = new List<Collider>();
        internal static readonly HashSet<int> ShimIgnoredLayerPairs = new HashSet<int>();

        [SurgSim.UnitTests.BeforeEachTest]
        public static void Reset()
        {
            OverlapSphere = null;
            Raycast = null;
            IgnoreCollisionCalls.Clear();
            ForceCalls.Clear();
            SyncTransformsCount = 0;
            Registered.Clear();
            ShimIgnoredLayerPairs.Clear();
            Physics.ShimResetSettings();
        }

        /// <summary>Opt in: overlap queries are answered by OverlapByTransformPosition from now on.</summary>
        public static void UseTransformPositionOverlap() { OverlapSphere = OverlapByTransformPosition; }

        /// <summary>
        /// A stand-in overlap answer that needs no set-up per query: the colliders created in this test that are
        /// not destroyed, are enabled, sit on an object active in the hierarchy, are on a layer of the mask, pass
        /// the trigger rule, and whose Transform position (not their shape) is within radius of position.
        /// In the order the colliders were added.
        /// </summary>
        public static Collider[] OverlapByTransformPosition(Vector3 position, float radius, int layerMask,
            QueryTriggerInteraction queryTriggerInteraction)
        {
            var found = new List<Collider>();
            float r2 = radius * radius;
            for (int i = 0; i < Registered.Count; i++)
            {
                Collider c = Registered[i];
                if (c == null || !c.ShimLive()) continue; // destroyed, disabled or inactive
                if ((layerMask & (1 << c.gameObject.layer)) == 0) continue;
                if (c.isTrigger && !QueryHitsTriggers(queryTriggerInteraction)) continue;
                if ((c.transform.position - position).sqrMagnitude <= r2) found.Add(c);
            }
            return found.ToArray();
        }

        /// <summary>Unity's trigger rule for a query: Ignore never, Collide always, UseGlobal as Physics.queriesHitTriggers says.</summary>
        public static bool QueryHitsTriggers(QueryTriggerInteraction queryTriggerInteraction)
        {
            if (queryTriggerInteraction == QueryTriggerInteraction.Ignore) return false;
            if (queryTriggerInteraction == QueryTriggerInteraction.Collide) return true;
            return Physics.queriesHitTriggers;
        }

        /// <summary>Sets what body.IsSleeping() returns until the script calls WakeUp or Sleep.</summary>
        public static void SetSleeping(Rigidbody body, bool sleeping) { body.ShimSleeping = sleeping; }

        /// <summary>How often WakeUp was called on this body.</summary>
        public static int WakeUpCount(Rigidbody body) { return body.ShimWakeUps; }

        /// <summary>A Collision to hand to OnCollisionEnter: ShimWorld.Send(target, "OnCollisionEnter", collision).</summary>
        public static Collision MakeCollision(Collider other, Vector3 relativeVelocity, params ContactPoint[] contacts)
        {
            return new Collision(other, relativeVelocity, contacts);
        }

        public static ContactPoint MakeContact(Vector3 point, Vector3 normal, Collider thisCollider = null,
            Collider otherCollider = null, float separation = 0f)
        {
            return new ContactPoint(point, normal, thisCollider, otherCollider, separation);
        }

        /// <summary>A hit for a ShimPhysics.Raycast function to report.</summary>
        public static RaycastHit MakeRaycastHit(Collider collider, Vector3 point, Vector3 normal, float distance)
        {
            return new RaycastHit(collider, point, normal, distance);
        }

        // ---- plumbing for the Unity types above ----

        internal static void ShimRegister(Collider c)
        {
            for (int i = 0; i < Registered.Count; i++) if (ReferenceEquals(Registered[i], c)) return;
            Registered.Add(c);
        }

        internal static Collider[] ShimRunOverlap(Vector3 position, float radius, int layerMask, QueryTriggerInteraction queryTriggerInteraction)
        {
            Func<Vector3, float, int, QueryTriggerInteraction, Collider[]> query = OverlapSphere;
            Collider[] found = query != null ? query(position, radius, layerMask, queryTriggerInteraction) : null;
            return found ?? new Collider[0];
        }

        internal static void ShimNoteForce(Rigidbody body, string method, Vector3 vector, Vector3 position, ForceMode mode)
        {
            ForceCalls.Add(new ForceCall { body = body, method = method, vector = vector, position = position, mode = mode });
        }

        internal static int ShimLayerPair(int layer1, int layer2)
        {
            return Math.Min(layer1, layer2) * 64 + Math.Max(layer1, layer2);
        }

        // Length of each local axis after the Transform (its scale along that axis, parents included).
        internal static Vector3 ShimAxisScales(Transform t)
        {
            Vector3 origin = t.TransformPoint(Vector3.zero);
            return new Vector3(
                (t.TransformPoint(new Vector3(1f, 0f, 0f)) - origin).magnitude,
                (t.TransformPoint(new Vector3(0f, 1f, 0f)) - origin).magnitude,
                (t.TransformPoint(new Vector3(0f, 0f, 1f)) - origin).magnitude);
        }

        // Axis-aligned world box around the 8 corners of a local box taken through the Transform.
        internal static Bounds ShimWorldBox(Transform t, Vector3 center, Vector3 size)
        {
            float hx = size.x * 0.5f, hy = size.y * 0.5f, hz = size.z * 0.5f;
            var min = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
            for (int i = 0; i < 8; i++)
            {
                Vector3 w = t.TransformPoint(new Vector3(
                    center.x + ((i & 1) == 0 ? -hx : hx),
                    center.y + ((i & 2) == 0 ? -hy : hy),
                    center.z + ((i & 4) == 0 ? -hz : hz)));
                min = new Vector3(Math.Min(min.x, w.x), Math.Min(min.y, w.y), Math.Min(min.z, w.z));
                max = new Vector3(Math.Max(max.x, w.x), Math.Max(max.y, w.y), Math.Max(max.z, w.z));
            }
            return ShimMinMax(min, max);
        }

        internal static Bounds ShimMinMax(Vector3 min, Vector3 max)
        {
            return new Bounds((min + max) * 0.5f, max - min);
        }

        // The point of the box nearest p; p itself when it is inside.
        internal static Vector3 ShimClamp(Vector3 p, Bounds box)
        {
            Vector3 c = box.center, e = box.extents;
            return new Vector3(
                Math.Max(c.x - e.x, Math.Min(c.x + e.x, p.x)),
                Math.Max(c.y - e.y, Math.Min(c.y + e.y, p.y)),
                Math.Max(c.z - e.z, Math.Min(c.z + e.z, p.z)));
        }
    }
}
