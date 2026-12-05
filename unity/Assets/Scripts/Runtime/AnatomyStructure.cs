using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// One structure of a loaded case (Contract 1). Sits on the root GameObject of the structure,
    /// which is named by the structure ID. Fields mirror the manifest entry.
    /// </summary>
    public class AnatomyStructure : MonoBehaviour
    {
        public string Id;
        public bool Critical;
        public string Tissue;  // soft, duct, vessel, bone, rigid
        public string Origin;  // auto, hand_modeled
        public Bounds WorldBounds;
        public int Triangles;
    }
}
