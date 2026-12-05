using System.Collections.Generic;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Builds the FLS peg board from primitives at real scale (meters, +Y up, board top at y = 0,
    /// origin at the board centre). 6 pegs on the learner's left (x &lt; 0), 6 on the right, and
    /// 6 transfer objects starting on the left pegs. Not anatomy: no structure IDs here.
    ///
    /// Every dimension of the board is a constant in this class. The field the tips can reach
    /// (PegObject.ReachX, ReachZ) and the height below which an object is lost (PegObject.FallenY)
    /// are in PegObject, next to the rule that uses them.
    /// </summary>
    public class PegTransferSceneBuilder : MonoBehaviour
    {
        public const float BoardWidth = 0.11f;   // x
        public const float BoardDepth = 0.075f;  // z
        public const float BoardThickness = 0.006f;
        public const float PegHeight = 0.025f;
        public const float PegDiameter = 0.004f;
        public const float PegSpacing = 0.02f;
        public const float ObjectDiameter = 0.012f;
        /// <summary>Horizontal distance from a peg axis that still counts as "on the peg". Under half the peg spacing, so zones never overlap.</summary>
        public const float SeatRadius = 0.009f;

        public readonly List<Peg> Pegs = new List<Peg>();
        public readonly List<PegObject> Objects = new List<PegObject>();

        static readonly Color[] ObjectColors =
        {
            new Color(0.90f, 0.25f, 0.20f), new Color(0.20f, 0.55f, 0.90f), new Color(0.25f, 0.75f, 0.35f),
            new Color(0.95f, 0.75f, 0.15f), new Color(0.65f, 0.35f, 0.85f), new Color(0.95f, 0.50f, 0.15f),
        };

        public void Build()
        {
            // Table: thick collider so a fast-falling 6 mm object cannot tunnel through.
            GameObject table = MakePrimitive(PrimitiveType.Cube, "Table", transform, new Color(0.16f, 0.17f, 0.19f), true);
            table.transform.localScale = new Vector3(0.8f, 0.05f, 0.8f);
            table.transform.position = new Vector3(0f, -BoardThickness - 0.025f, 0f);

            GameObject board = MakePrimitive(PrimitiveType.Cube, "PegBoard", transform, new Color(0.82f, 0.80f, 0.74f), true);
            board.transform.localScale = new Vector3(BoardWidth, BoardThickness, BoardDepth);
            board.transform.position = new Vector3(0f, -BoardThickness * 0.5f, 0f);

            // Two columns by three rows on each side.
            float[] leftX = { -0.04f, -0.02f };
            float[] rightX = { 0.02f, 0.04f };
            AddPegGroup(leftX, true);
            AddPegGroup(rightX, false);

            int n = 0;
            foreach (Peg peg in Pegs)
            {
                if (!peg.Left) continue;
                PegObject obj = MakeObject(n, ObjectColors[n % ObjectColors.Length]);
                Objects.Add(obj);
                obj.SeatOn(peg, false);
                n++;
            }
        }

        void AddPegGroup(float[] xs, bool left)
        {
            foreach (float x in xs)
            {
                for (int row = -1; row <= 1; row++)
                {
                    var peg = new Peg
                    {
                        Index = Pegs.Count,
                        Left = left,
                        Base = new Vector3(x, 0f, row * PegSpacing),
                        Height = PegHeight,
                    };
                    Pegs.Add(peg);

                    // Visual only. No collider: seating is a zone test (see PegObject).
                    GameObject go = MakePrimitive(PrimitiveType.Cylinder, "Peg_" + peg.Index, transform,
                        left ? new Color(0.35f, 0.35f, 0.40f) : new Color(0.20f, 0.20f, 0.24f), false);
                    go.transform.localScale = new Vector3(PegDiameter, PegHeight * 0.5f, PegDiameter); // cylinder mesh is 2 units tall
                    go.transform.position = peg.Base + Vector3.up * (PegHeight * 0.5f);
                }
            }
        }

        PegObject MakeObject(int index, Color color)
        {
            var root = new GameObject("PegObject_" + index);
            root.transform.SetParent(transform, false);

            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 0.005f;
            rb.isKinematic = true;
            // Speculative is the one continuous mode that is valid while the body is kinematic
            // (seated or held) as well as while it falls, so the mode never has to be switched.
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.linearDamping = 0.2f;
            rb.angularDamping = 1.5f;
            // Default is 10 m/s: enough to fling a 5 g object across the table when it is let go
            // while overlapping the board or another object.
            rb.maxDepenetrationVelocity = 0.5f;

            var box = root.AddComponent<BoxCollider>();
            box.size = new Vector3(ObjectDiameter, PegObject.HalfHeight * 2f, ObjectDiameter);

            GameObject visual = MakePrimitive(PrimitiveType.Cylinder, "Visual", root.transform, color, false);
            visual.transform.localScale = new Vector3(ObjectDiameter, PegObject.HalfHeight, ObjectDiameter);

            var obj = root.AddComponent<PegObject>();
            obj.Index = index;
            obj.Board = this;
            return obj;
        }

        /// <summary>
        /// Nearest free peg whose seat zone contains the position, or null.
        /// requireLow = true (jaw opened while holding): the object must also be down at peg height,
        /// so opening the jaw high above a peg lets the object fall instead of teleporting.
        /// </summary>
        public Peg FindSeat(Vector3 worldPos, bool requireLow)
        {
            Peg best = null;
            float bestDist = SeatRadius;
            foreach (Peg peg in Pegs)
            {
                if (peg.Occupant != null) continue;
                float dx = worldPos.x - peg.Base.x;
                float dz = worldPos.z - peg.Base.z;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d > bestDist) continue;
                if (requireLow && worldPos.y > peg.Base.y + peg.Height + 0.012f) continue;
                best = peg;
                bestDist = d;
            }
            return best;
        }

        /// <summary>True when every object is seated on a peg of the given side.</summary>
        public bool AllOn(bool left)
        {
            foreach (PegObject obj in Objects)
                if (obj.Seat == null || obj.Seat.Left != left) return false;
            return Objects.Count > 0;
        }

        public int CountOn(bool left)
        {
            int n = 0;
            foreach (PegObject obj in Objects)
                if (obj.Seat != null && obj.Seat.Left == left) n++;
            return n;
        }

        /// <summary>
        /// Where a lost object is put back (PegObject.Recover): on the board along its front edge
        /// (the camera side, -z), one slot per object index, the row centred on x = 0. Inside the
        /// reachable field and clear of every peg seat zone.
        /// </summary>
        public static Vector3 RecoverPosition(int index, int objectCount)
        {
            const float slot = ObjectDiameter + 0.002f;
            float x = (index - (Mathf.Max(1, objectCount) - 1) * 0.5f) * slot;
            // 1 mm clear of an object seated on a front-row peg; the object overhangs the board's
            // front edge by 1.5 mm of its 12 mm and stays on it.
            float z = -BoardDepth * 0.5f + ObjectDiameter * 0.5f - 0.0015f;
            return new Vector3(x, PegObject.HalfHeight + 0.0005f, z);
        }

        /// <summary>Puts all objects back on the left pegs and discards any open release. Raises no events.</summary>
        public void ResetObjects()
        {
            foreach (Peg peg in Pegs) peg.Occupant = null;
            int n = 0;
            foreach (Peg peg in Pegs)
            {
                if (!peg.Left || n >= Objects.Count) continue;
                Objects[n].SeatOn(peg, false);
                n++;
            }
        }

        /// <summary>Primitive with a tinted material instance; optionally strips the default collider.</summary>
        public static GameObject MakePrimitive(PrimitiveType type, string name, Transform parent, Color color, bool keepCollider)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            if (parent != null) go.transform.SetParent(parent, false);
            if (!keepCollider)
            {
                var col = go.GetComponent<Collider>();
                if (col != null) { col.enabled = false; Destroy(col); }
            }
            var r = go.GetComponent<Renderer>();
            if (r != null) r.material.color = color; // .material instantiates, so tints are per object
            return go;
        }
    }
}
