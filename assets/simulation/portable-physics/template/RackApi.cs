using Nych.Tissue.Working;
using UnityEngine;
namespace Nych.Tissue.Unity
{
    // Minimal frame conversion for the standalone host and #167's unchanged BenchView.
    // Not the repository scene/rack adapter; no reflection, stock host impersonation or locator frames.
    internal static class RackApi
    {
        public static System.Numerics.Vector3 N(Vector3 p){return new System.Numerics.Vector3(p.x,p.y,p.z);}
        public static Vector3 U(System.Numerics.Vector3 p){return new Vector3(p.X,p.Y,p.Z);}
        public static bool IsRigid(Transform t){if(t==null)return false;for(;t!=null;t=t.parent)if((t.localScale-Vector3.one).sqrMagnitude>1e-9f)return false;return true;}
        public static JawPose Pose(Transform frame,Transform jaw){var q=Quaternion.Inverse(frame.rotation)*jaw.rotation;return new JawPose(N(frame.InverseTransformPoint(jaw.position)),new System.Numerics.Quaternion(q.x,q.y,q.z,q.w));}
    }
}
