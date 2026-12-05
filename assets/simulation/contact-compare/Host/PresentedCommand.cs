using System;
using System.Numerics;
namespace Nych.ContactCompare.Demo
{
    /// The same input filter used by the disposable Unity host and offline presentation replay.
    /// Filter the requested position only; accepted/rendered poses are never smoothed after CCD.
    public static class PresentedCommand
    {
        public const float FollowSeconds = .018f;
        public static Vector3 Filter(Vector3 previous, Vector3 wanted, float dt, float maximumStep)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0 || maximumStep <= 0) throw new ArgumentOutOfRangeException("dt");
            float alpha=1f-(float)Math.Exp(-Math.Min(dt,maximumStep)/FollowSeconds);
            return previous+(wanted-previous)*alpha;
        }
        // LookRotation(ray,world Y) in the authored tip-root basis; row vectors in System.Numerics.
        // Parallel/antiparallel up uses the shortest rotation from +Z, like Unity LookRotation.
        public static ToolPose Aim(Vector3 port, Vector3 target, float jaw)
        {
            var delta=target-port; float insertion=delta.Length();
            if (!(insertion>1e-6f)) throw new ArgumentOutOfRangeException("target", "Degenerate or nonfinite port aim");
            var z=delta/insertion; var x=Vector3.Cross(Vector3.UnitY,z); Quaternion q;
            if(x.LengthSquared()<1e-12f){var v=Vector3.Cross(Vector3.UnitZ,z);q=Quaternion.Normalize(new Quaternion(v,1f+z.Z));}
            else { x=Vector3.Normalize(x);var y=Vector3.Cross(z,x);var m=new Matrix4x4(x.X,x.Y,x.Z,0,y.X,y.Y,y.Z,0,z.X,z.Y,z.Z,0,0,0,0,1);q=Quaternion.CreateFromRotationMatrix(m); }
            return new ToolPose(port,q,insertion,jaw);
        }
    }
}
