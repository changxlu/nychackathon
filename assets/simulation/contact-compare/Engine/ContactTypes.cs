using System;
using System.Numerics;

namespace Nych.ContactCompare
{
    // SI metres / radians. Tip-root local: +Z distal; tool pose is always on the fixed port.
    public struct ToolPose
    {
        public readonly Vector3 Port;
        public readonly Quaternion Rotation;
        public readonly float Insertion, Jaw;
        public Vector3 Tip { get { return Port + Vector3.Transform(new Vector3(0, 0, Insertion), Rotation); } }
        public ToolPose(Vector3 port, Quaternion rotation, float insertion, float jaw)
        { Port=port; Rotation=Mathx.Unit(rotation); Insertion=insertion; Jaw=jaw; }
        internal bool Valid { get { return Mathx.Spatial(Port) && Mathx.Valid(Rotation) && Mathx.Finite(Insertion) && Insertion>=0 && Insertion<=10 && Mathx.Finite(Jaw) && Jaw>=0 && Jaw<=1; } }
        internal static ToolPose At(ToolPose a, ToolPose b, double t)
        {
            if (t<=0) return a; if (t>=1) return b;
            return new ToolPose(a.Port,Mathx.Slerp(a.Rotation,b.Rotation,t),(float)(a.Insertion+(b.Insertion-a.Insertion)*t),(float)(a.Jaw+(b.Jaw-a.Jaw)*t));
        }
    }

    public struct Part
    {
        public readonly Vector3 A,B,Hinge,Axis;
        public readonly float Radius, RadiansAtFullOpen;
        public readonly int Id;
        public readonly bool Land;
        internal readonly double Lever, Reach;
        public Part(Vector3 a,Vector3 b,float radius,int id,bool land=false) : this(a,b,radius,id,land,Vector3.Zero,Vector3.UnitX,0) { }
        public Part(Vector3 a,Vector3 b,float radius,int id,bool land,Vector3 hinge,Vector3 axis,float radiansAtFullOpen)
        {
            if (!Mathx.Spatial(a)||!Mathx.Spatial(b)||!Mathx.Finite(radius)||radius<=0||radius>10||!Mathx.Spatial(hinge)||!Mathx.Spatial(axis)||!Mathx.Finite(radiansAtFullOpen)||Math.Abs(radiansAtFullOpen)>8*Math.PI||axis.LengthSquared()<1e-10f) throw new ArgumentException("Invalid finite-tool part.");
            A=a; B=b; Radius=radius; Id=id; Land=land; Hinge=hinge; Axis=Vector3.Normalize(axis); RadiansAtFullOpen=radiansAtFullOpen;
            Lever=Math.Max((a-hinge).Length(),(b-hinge).Length());
            Reach=radiansAtFullOpen==0 ? Math.Max(a.Length(),b.Length()) : hinge.Length()+Lever;
        }
        internal Vector3 Local(Vector3 p,float jaw)
        { return RadiansAtFullOpen==0 ? p : Hinge+Vector3.Transform(p-Hinge,Quaternion.CreateFromAxisAngle(Axis,jaw*RadiansAtFullOpen)); }
        public void World(ToolPose pose,out Vector3 a,out Vector3 b)
        {
            Vector3 root=pose.Tip;
            a=root+Vector3.Transform(Local(A,pose.Jaw),pose.Rotation);
            b=root+Vector3.Transform(Local(B,pose.Jaw),pose.Rotation);
        }
    }

    public sealed class ToolShape
    {
        internal readonly Part[] Parts;
        internal readonly int Lands;
        public int Count { get { return Parts.Length; } }
        public Part this[int index] { get { return Parts[index]; } }
        public ToolShape(Part[] parts)
        {
            if(parts==null||parts.Length==0) throw new ArgumentException("A finite body requires parts.");
            Parts=(Part[])parts.Clone();
            for(int i=0;i<Parts.Length;i++) { if(Parts[i].Land)Lands++; if(!(Parts[i].Radius>0)) throw new ArgumentException("Uninitialised part."); for(int j=0;j<i;j++) if(Parts[i].Id==Parts[j].Id) throw new ArgumentException("Part ids must be unique."); }
        }
    }
    public struct RigidPose
    {
        public readonly Vector3 Position;
        public readonly Quaternion Rotation;
        public RigidPose(Vector3 position,Quaternion rotation) { Position=position; Rotation=Mathx.Unit(rotation); }
        public static RigidPose Identity { get { return new RigidPose(Vector3.Zero,Quaternion.Identity); } }
        internal bool Valid { get { return Mathx.Spatial(Position)&&Mathx.Valid(Rotation); } }
        internal Vector3 Local(Vector3 world) { return Vector3.Transform(world-Position,Quaternion.Conjugate(Rotation)); }
        internal static RigidPose At(RigidPose a,RigidPose b,double t)
        { if(t<=0)return a; if(t>=1)return b; return new RigidPose(Vector3.Lerp(a.Position,b.Position,(float)t),Mathx.Slerp(a.Rotation,b.Rotation,t)); }
    }
    public struct Obstacle
    {
        public readonly int Id; public readonly ObstacleMesh Mesh; public readonly RigidPose Previous, Current;
        public readonly bool HasPivot; public readonly Vector3 WorldPivot;
        public Obstacle(int id,ObstacleMesh mesh,RigidPose previous,RigidPose current) { Id=id;Mesh=mesh;Previous=previous;Current=current;HasPivot=false;WorldPivot=Vector3.Zero; }
        // For a tracked object rotating about an external world pivot (e.g. #188 gallbladder).
        // Express the pivot in both local frames and interpolate that local offset. If truly
        // attached to the rigid body the offset is constant and the origin follows its true arc.
        public Obstacle(int id,ObstacleMesh mesh,RigidPose previous,RigidPose current,Vector3 worldPivot)
        { Id=id;Mesh=mesh;Previous=previous;Current=current;HasPivot=true;WorldPivot=worldPivot; }
        internal RigidPose At(double t)
        {
            if(!HasPivot||t<=0||t>=1)return RigidPose.At(Previous,Current,t);
            Quaternion q=Mathx.Slerp(Previous.Rotation,Current.Rotation,t);
            Vector3 local=Vector3.Lerp(Previous.Local(WorldPivot),Current.Local(WorldPivot),(float)t);
            return new RigidPose(WorldPivot-Vector3.Transform(local,q),q);
        }
    }
    public struct Permit
    {
        public readonly int ObstacleId; public readonly Vector3 Center; public readonly float PatchRadius, DepthAllowance;
        public static Permit None { get { return default(Permit); } }
        public Permit(int obstacleId,Vector3 center,float patchRadius,float depthAllowance)
        { if(!Mathx.Finite(center)||!Mathx.Finite(patchRadius)||!Mathx.Finite(depthAllowance)||patchRadius<0||depthAllowance<0)throw new ArgumentException("Invalid patch."); ObstacleId=obstacleId;Center=center;PatchRadius=patchRadius;DepthAllowance=depthAllowance; }
    }
    public enum ContactStatus { Clear, RateLimited, Blocked, Sliding, InitialOverlap, InitialInside, MovingConflict, QueryLimit, IterationLimit, InvalidInput }
    public struct Result
    {
        public ToolPose Pose; public bool Safe, Slid, RateLimited, SlideLimit;
        public ContactStatus Status; public int ObstacleId, PartId, Queries;
        public float Fraction;
    }
    internal static class Mathx
    {
        public static bool Finite(float x) { return !float.IsNaN(x)&&!float.IsInfinity(x); }
        public static bool Finite(Vector3 v) { return Finite(v.X)&&Finite(v.Y)&&Finite(v.Z); }
        public static bool Spatial(Vector3 v) { return Finite(v)&&Math.Abs(v.X)<=1000&&Math.Abs(v.Y)<=1000&&Math.Abs(v.Z)<=1000; }
        public static bool Valid(Quaternion q) { return Finite(q.LengthSquared())&&Math.Abs(q.LengthSquared()-1)<0.0001f; }
        public static Quaternion Unit(Quaternion q) { float l=q.LengthSquared(); return Finite(l)&&l>1e-14f ? Quaternion.Normalize(q):q; }
        public static double Clamp(double x,double lo,double hi) { return Math.Max(lo,Math.Min(hi,x)); }
        public static Vector3 Log(Quaternion a,Quaternion b)
        {
            Quaternion q=Quaternion.Normalize(b*Quaternion.Conjugate(a)); if(q.W<0)q=Quaternion.Negate(q);
            Vector3 v=new Vector3(q.X,q.Y,q.Z); double l=v.Length();
            return l<1e-12 ? v*2 : v*(float)(2*Math.Atan2(l,q.W)/l);
        }
        public static Quaternion Slerp(Quaternion a,Quaternion b,double t)
        { return Quaternion.Normalize(Quaternion.Slerp(a,b,(float)t)); }
        public static Quaternion Advance(Quaternion q,Vector3 omega)
        { float a=omega.Length();return a<1e-10f ? q:Quaternion.Normalize(Quaternion.CreateFromAxisAngle(omega/a,a)*q); }
    }
}
