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
        /// <summary>Diameter of the hole through a transfer ring, meters (the peg is PegDiameter).</summary>
        public const float ObjectHoleDiameter = 0.0065f;
        const int RingColliderSegments = 8;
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

                    // Solid: the primitive keeps its static CapsuleCollider (radius 2 mm, height 25 mm
                    // after the scale below), so objects and tools cannot pass through a peg. Seating is
                    // still a zone test (see PegObject), and grasping only picks PegObjects.
                    GameObject go = MakePrimitive(PrimitiveType.Cylinder, "Peg_" + peg.Index, transform,
                        left ? new Color(0.35f, 0.35f, 0.40f) : new Color(0.20f, 0.20f, 0.24f), true);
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

            // A ring with a hole that fits over a peg, drawn and collided as such. Seating is still the
            // zone test in PegObject (PhysX cannot do ring-on-post reliably at this scale), but nothing
            // solid now fills the hole: the collider is a loop of boxes around it.
            float outerR = ObjectDiameter * 0.5f, innerR = ObjectHoleDiameter * 0.5f, h = PegObject.HalfHeight * 2f;
            float midR = (outerR + innerR) * 0.5f, chord = 2f * midR * Mathf.Tan(Mathf.PI / RingColliderSegments) * 1.15f;
            for (int k = 0; k < RingColliderSegments; k++)
            {
                float a = 360f * k / RingColliderSegments;
                var seg = new GameObject("RingCollider" + k);
                seg.transform.SetParent(root.transform, false);
                seg.transform.localRotation = Quaternion.Euler(0f, a, 0f);
                seg.transform.localPosition = seg.transform.localRotation * new Vector3(0f, 0f, midR);
                var box = seg.AddComponent<BoxCollider>();
                box.size = new Vector3(chord, h, outerR - innerR);
            }

            GameObject visual = MakePrimitive(PrimitiveType.Cylinder, "Visual", root.transform, color, false);
            visual.GetComponent<MeshFilter>().sharedMesh = RingMesh(outerR, innerR, h);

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
        static Mesh _ringMesh;

        /// <summary>Flat ring (annulus prism) centred on the origin, axis +Y. One shared mesh.</summary>
        static Mesh RingMesh(float outerR, float innerR, float height)
        {
            if (_ringMesh != null) return _ringMesh;
            const int n = 32;
            var v = new System.Collections.Generic.List<Vector3>();
            var t = new System.Collections.Generic.List<int>();
            float y0 = -height * 0.5f, y1 = height * 0.5f;
            // Each face gets its own vertices so normals stay flat on the caps and round on the walls.
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = v.Count; v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
            }
            for (int k = 0; k < n; k++)
            {
                float a0 = 2f * Mathf.PI * k / n, a1 = 2f * Mathf.PI * (k + 1) / n;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                Vector3 up = Vector3.up * y1, dn = Vector3.up * y0;
                Quad(d0 * outerR + dn, d0 * outerR + up, d1 * outerR + up, d1 * outerR + dn); // outer wall
                Quad(d1 * innerR + dn, d1 * innerR + up, d0 * innerR + up, d0 * innerR + dn); // inner wall
                Quad(d0 * innerR + up, d1 * innerR + up, d1 * outerR + up, d0 * outerR + up); // top
                Quad(d0 * outerR + dn, d1 * outerR + dn, d1 * innerR + dn, d0 * innerR + dn); // bottom
            }
            _ringMesh = new Mesh { name = "PegRing" };
            _ringMesh.SetVertices(v);
            _ringMesh.SetTriangles(t, 0);
            _ringMesh.RecalculateNormals();
            _ringMesh.RecalculateBounds();
            return _ringMesh;
        }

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
