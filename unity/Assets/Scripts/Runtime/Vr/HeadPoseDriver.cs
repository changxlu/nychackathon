using UnityEngine;

namespace SurgSim.Vr
{
    /// <summary>
    /// Copies the source's head pose (tracking space) onto this transform's local pose, so put it on a
    /// camera whose parent is the rig. Never polls: VrToolInput (order -100) polls before this (-90).
    /// Writing the same pose Unity's own XR camera tracking writes is harmless.
    /// </summary>
    [DefaultExecutionOrder(-90)]
    public class HeadPoseDriver : MonoBehaviour
    {
        public IHandSource Source;

        void Update()
        {
            if (Source == null) return;
            HeadState h = Source.Head;
            if (!h.Tracked) return;
            transform.localPosition = h.Position;
            transform.localRotation = h.Rotation;
        }
    }
}
