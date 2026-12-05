using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Marks a GameObject (with a Collider) as an anatomical structure. Id is the exact structure ID
    /// from contracts/ids.json and the case manifest, for example "cystic_duct". Instruments look
    /// this up to fill the telemetry `contact` field and to emit critical_contact / cut / clip_placed.
    /// </summary>
    public class StructureTag : MonoBehaviour
    {
        public string Id;
        /// <summary>From the manifest: touching it with the wrong tool is an error.</summary>
        public bool Critical;

        /// <summary>Tag of the nearest structure collider within radius of a point, or null.</summary>
        public static StructureTag Nearest(Vector3 point, float radius)
        {
            Collider[] hits = Physics.OverlapSphere(point, radius, ~0, QueryTriggerInteraction.Ignore);
            StructureTag best = null;
            float bestSqr = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                StructureTag tag = hits[i].GetComponentInParent<StructureTag>();
                if (tag == null) continue;
                float d = (hits[i].ClosestPoint(point) - point).sqrMagnitude;
                if (d < bestSqr) { bestSqr = d; best = tag; }
            }
            return best;
        }
    }
}
