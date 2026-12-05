using System;
using System.Numerics;

namespace Nych.ContactCompare
{
    /// <summary>Stateless port-constrained, finite-body contact for the unscored A demo.
    /// All mutable query state is stack-local; immutable meshes and shapes may be shared.</summary>
    public sealed class ContactSolver
    {
        public readonly int MaxQueries, MaxSlides, MaxSplits;
        public readonly float Skin,MaxSeconds,InsertionSpeed,AngularSpeed,JawSpeed;
        const double TimeResolution=1.0/8192; // normalized per command leg, not a collision sample spacing
        const float SlideGap=0.000035f;
        public ContactSolver(int maxQueries=200000,int maxSlides=3,int maxSplits=16,float skin=0.0003f,
            float maxSeconds=0.06666667f,float insertionSpeed=1.5f,float angularSpeed=20f,float jawSpeed=16f)
        {
            if(maxQueries<1||maxSlides<0||maxSlides>8||maxSplits<0||maxSplits>22||!Positive(maxSeconds)||!Positive(insertionSpeed)||!Positive(angularSpeed)||!Positive(jawSpeed)||!Mathx.Finite(skin)||skin<0)throw new ArgumentException("Invalid contact settings.");
            MaxQueries=maxQueries;MaxSlides=maxSlides;MaxSplits=maxSplits;Skin=skin;MaxSeconds=maxSeconds;InsertionSpeed=insertionSpeed;AngularSpeed=angularSpeed;JawSpeed=jawSpeed;
        }
        static bool Positive(float x){return Mathx.Finite(x)&&x>0;}
        struct Hit {public int ObstacleIndex,PartIndex;public float Along;public Vector3 Normal;}
        struct Work {public ToolShape Tool;public Obstacle[] Scene;public Permit Permit;public Budget Budget;public bool SplitLimit;}
        struct Leg
        {
            public ToolPose A,B;public double T0,T1;
            public Leg(ToolPose a,ToolPose b,double start,double end){A=a;B=b;T0=start;T1=end;}
        }
        static void Tag(ref Result r,ref Work w,Hit h){r.ObstacleId=w.Scene[h.ObstacleIndex].Id;r.PartId=w.Tool.Parts[h.PartIndex].Id;}
        static Result Fail(Result r,ref Work w,ContactStatus status){r.Safe=false;r.Status=w.Budget.Overflow?ContactStatus.QueryLimit:w.SplitLimit?ContactStatus.IterationLimit:status;r.Queries=w.Budget.Used;return r;}
        static Result Good(Result r,ref Work w,ToolPose pose,ContactStatus status){r.Safe=true;r.Queries=w.Budget.Used;r.Pose=pose;r.Status=status;return r;}
        static double Size(Vector3 v){return new D(v).MaxAbs;}

        static double PatchSpan(Vector3 center,Vector3 a,Vector3 b,Vector3 c,Vector3 e)
        {return Math.Max(Math.Max(Vector3.Distance(a,center),Vector3.Distance(b,center)),Math.Max(Vector3.Distance(c,center),Vector3.Distance(e,center)));}
        static float MinSide(Vector3 n,Vector3 center,Vector3 a,Vector3 b,Vector3 c,Vector3 e)
        {return Math.Min(Math.Min(Vector3.Dot(n,a-center),Vector3.Dot(n,b-center)),Math.Min(Vector3.Dot(n,c-center),Vector3.Dot(n,e-center)));}
        // Two labels alone are NOT opposition. Require a single plane through the target patch
        // separating the actual two finite LAND centerlines for the entire candidate interval.
        // Extrema of the four endpoint hull corners plus sagitta account for either land rotating.
        // Whole capsules must remain local to the patch. Empty space between them is never solid.
        static bool Opposed(ref Work w,int index,ToolPose p,ToolPose q,Vector3 a,Vector3 b,Vector3 c,Vector3 e,double myPad,double angle,double dd,double depth,double round)
        {
            Vector3 center=w.Permit.Center;double cap=Math.Min(.012,w.Permit.PatchRadius);
            if(PatchSpan(center,a,b,c,e)+w.Tool.Parts[index].Radius+myPad>cap)return false;
            for(int k=0;k<w.Tool.Count;k++){
                Part other=w.Tool.Parts[k];if(k==index||!other.Land)continue;
                double alpha=Math.Abs((q.Jaw-p.Jaw)*other.RadiansAtFullOpen),j=alpha*other.Lever;
                double pad=round+(angle*angle*(depth+other.Reach)+2*angle*(dd+j)+alpha*j)/8;
                Vector3 f,g,h,l;other.World(p,out f,out g);other.World(q,out h,out l);
                if(PatchSpan(center,f,g,h,l)+other.Radius+pad>cap)continue;
                Vector3 n=(a-f)+(b-g)+(c-h)+(e-l);float length=n.Length();if(length<1e-7f)continue;n/=length;
                if(MinSide(n,center,a,b,c,e)>myPad && MinSide(-n,center,f,g,h,l)>pad)return true;
            }return false;
        }
        // For an endpoint x=P+Q(t)[d(t)Z + h+J(t)(x0-h)], |x''| is bounded by:
        // theta²*(d+reach)+2*theta*(|dd|+alpha*lever)+alpha²*lever (unit interval).
        // In a moving mesh frame R^-1(x-T), add cross and centripetal terms for R,T.
        // Linear interpolation error <= sup|x''|/8, valid for any point on the continuous
        // segment (not just discrete centerline samples). Shortest-arc slerp on both frames.
        bool Interval(ref Work w,ToolPose p,ToolPose q,double t0,double t1,bool classifyStart,out Hit hit,out bool inside)
        {
            hit=default(Hit); inside=false;
            double angle=Mathx.Log(p.Rotation,q.Rotation).Length(), dd=Math.Abs(q.Insertion-p.Insertion), depth=Math.Max(p.Insertion,q.Insertion);
            for(int o=0;o<w.Scene.Length;o++){
                Obstacle obj=w.Scene[o]; RigidPose x=obj.At(t0),y=obj.At(t1);
                double beta=Mathx.Log(x.Rotation,y.Rotation).Length(), shift=(x.Position-y.Position).Length();
                double portDistance=Math.Max(Vector3.Distance(p.Port,x.Position),Vector3.Distance(p.Port,y.Position));
                // External pivot frame: R^-1(x-WorldPivot)+linear local pivot. Translation of the
                // local pivot adds zero second derivative; do NOT approximate an origin arc by a chord.
                if(obj.HasPivot){portDistance=Vector3.Distance(p.Port,obj.WorldPivot);shift=0;}
                for(int i=0;i<w.Tool.Parts.Length;i++){
                    Part part=w.Tool.Parts[i];double alpha=Math.Abs((q.Jaw-p.Jaw)*part.RadiansAtFullOpen);
                    double reach=depth+part.Reach, j=alpha*part.Lever;
                    double vel=angle*reach+dd+j;
                    double toolAcc=angle*angle*reach+2*angle*(dd+j)+alpha*j;
                    double relAcc=toolAcc+2*beta*(vel+shift)+beta*beta*(portDistance+reach);
                    Vector3 a,b,c,e;part.World(p,out a,out b);part.World(q,out c,out e);
                    double round=2e-6*(1+reach+Size(p.Port)+Size(x.Position)+Size(y.Position)+(obj.HasPivot?2*Size(obj.WorldPivot):0));
                    double r=part.Radius+Skin;
                    // Never exempt an organ or a shaft. Only a named land wholly contained in the
                    // authorized world patch can waive a shallow part of its radial shell. Its
                    // centerline still cannot cross a triangle, even with excessive allowance.
                    if(part.Land&&w.Tool.Lands>=2&&w.Permit.PatchRadius>0&&w.Permit.ObstacleId==obj.Id){
                        if(Opposed(ref w,i,p,q,a,b,c,e,toolAcc/8+round,angle,dd,depth,round))
                            r-=Math.Min(w.Permit.DepthAllowance,Math.Min(.0008, Skin+.5*part.Radius));
                    }
                    Vector3 a0=x.Local(a),b0=x.Local(b);var hull=new SweepHull(a0,b0,y.Local(c),y.Local(e),r+round+relAcc/8);
                    Witness witness;
                    if(obj.Mesh.Hit(hull,0,ref w.Budget,out witness)){
                        hit=new Hit{ObstacleIndex=o,PartIndex=i,Along=(float)witness.T,Normal=Vector3.Transform(witness.Normal.Float,x.Rotation)};return false;
                    }
                    // A connected capsule disjoint from all triangles is wholly on one side. Its
                    // first endpoint suffices for interior classification even if no face is nearby.
                    if(classifyStart&&obj.Mesh.Inside(a0,ref w.Budget)) {inside=true;hit=new Hit{ObstacleIndex=o,PartIndex=i};return false;}
                    if(w.Budget.Overflow)return false;
                }
            }return true;
        }
        // Chronological interval subdivision only at inconclusive support planes. No subdivision
        // cap grants clearance. At TOI resolution retain the LEFT certified prefix, not its midpoint.
        bool Walk(ref Work w,Leg leg,double a,double b,int depth,out double safe,out Hit hit)
        {
            bool inside;double ta=leg.T0+(leg.T1-leg.T0)*a,tb=leg.T0+(leg.T1-leg.T0)*b;
            if(Interval(ref w,ToolPose.At(leg.A,leg.B,a),ToolPose.At(leg.A,leg.B,b),ta,tb,false,out hit,out inside)){safe=b;return true;}
            if(w.Budget.Overflow||b-a<=TimeResolution){safe=a;return false;}
            if(depth>=MaxSplits){w.SplitLimit=true;safe=a;return false;}
            double m=(a+b)*0.5;
            if(!Walk(ref w,leg,a,m,depth+1,out safe,out hit))return false;
            return Walk(ref w,leg,m,b,depth+1,out safe,out hit);
        }
        ToolPose Limit(ToolPose a,ToolPose b,float dt,out bool limited)
        {
            double t=Math.Min(dt,MaxSeconds), angle=Mathx.Log(a.Rotation,b.Rotation).Length(),f=1;
            if(angle>0)f=Math.Min(f,t*AngularSpeed/angle);
            double d=Math.Abs(b.Insertion-a.Insertion);if(d>0)f=Math.Min(f,t*InsertionSpeed/d);
            double j=Math.Abs(b.Jaw-a.Jaw);if(j>0)f=Math.Min(f,t*JawSpeed/j);
            limited=f<1;return ToolPose.At(a,b,f);
        }
        static bool Different(ToolPose a,ToolPose b)
        {return Math.Abs(a.Insertion-b.Insertion)>1e-8||Math.Abs(a.Jaw-b.Jaw)>1e-6||Mathx.Log(a.Rotation,b.Rotation).Length()>1e-7;}
        static Quaternion Align(Vector3 a,Vector3 b)
        {
            Vector3 cross=Vector3.Cross(a,b);float l=cross.Length(),d=Vector3.Dot(a,b);
            if(l>1e-8f)return Quaternion.CreateFromAxisAngle(cross/l,(float)Math.Atan2(l,d));
            if(d>=0)return Quaternion.Identity;
            Vector3 seed=Math.Abs(a.X)<.75f?Vector3.UnitX:Vector3.UnitY;
            return Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(a,seed)),(float)Math.PI);
        }
        // Work in independent port-compatible controls: world TIP displacement, roll about the
        // shaft, and the jaw actuator. A tangential tip request must not stall merely because
        // wall sliding needs more pitch and less insertion than the original unconstrained pose.
        // For pure roll or pure jaw commands the tip stays put. Every projected candidate is swept.
        ToolPose Slide(ToolPose p,ToolPose desired,Part part,Hit hit,float timeLeft)
        {
            Vector3 n=hit.Normal;if(n.LengthSquared()<0.5f)return p;
            Vector3 local=Vector3.Lerp(part.A,part.B,hit.Along),basePt=p.Tip+Vector3.Transform(part.Local(local,p.Jaw),p.Rotation);
            Vector3 upZ=Vector3.Transform(Vector3.UnitZ,p.Rotation),goalZ=Vector3.Transform(Vector3.UnitZ,desired.Rotation);
            Quaternion aim0=Align(upZ,goalZ)*p.Rotation;
            float twist=Vector3.Dot(Mathx.Log(aim0,desired.Rotation),goalZ), jaw=desired.Jaw-p.Jaw;
            float length=Vector3.Distance(p.Tip,desired.Tip);
            bool lockedInsertion=Math.Abs(p.Insertion-desired.Insertion)<=1e-8f;
            bool doT=length>1e-7f,doR=Math.Abs(twist)>1e-6f,doJ=Math.Abs(jaw)>1e-7f;
            ToolPose q=desired;float roll=twist,j=q.Jaw;
            for(int it=0;it<3;it++){
                Vector3 z=Vector3.Transform(Vector3.UnitZ,q.Rotation),lp=part.Local(local,q.Jaw);
                Vector3 pt=q.Tip+Vector3.Transform(lp,q.Rotation),l=pt-q.Port;
                double need=SlideGap-Vector3.Dot(n,pt-basePt);if(need<=1e-7)break;
                Vector3 gr=Vector3.Cross(l,n);
                // omega_swing=(z cross deltaTip)/insertion; the axial component of deltaTip
                // changes insertion directly. This Jacobian is identity at the tip itself.
                Vector3 gt=z*Vector3.Dot(n,z)+Vector3.Cross(gr,z)/Math.Max(q.Insertion,.0001f);
                float gs=Vector3.Dot(gr,z),gj=Vector3.Dot(n,Vector3.Transform(Vector3.Cross(part.Axis,lp-part.Hinge)*part.RadiansAtFullOpen,q.Rotation));
                double rScale=Math.Max(.001,Vector3.Cross(l,z).Length()),jScale=Math.Max(.001,Math.Abs(part.RadiansAtFullOpen)*part.Lever);
                double ir=doR?1/(rScale*rScale):0,ij=doJ?1/(jScale*jScale):0;
                double g2=(doT?gt.LengthSquared():0)+gs*gs*ir+gj*gj*ij;if(g2<1e-12)return p;
                double k=need/g2;Vector3 tip=doT?q.Tip+gt*(float)k:p.Tip,delta=tip-p.Tip;
                float dl=delta.Length();if(dl>length+SlideGap)tip=p.Tip+delta*((length+SlideGap)/dl);
                roll=(float)Mathx.Clamp(roll+k*gs*ir,Math.Min(0,twist),Math.Max(0,twist));
                j=(float)Mathx.Clamp(j+k*gj*ij,Math.Min(p.Jaw,desired.Jaw),Math.Max(p.Jaw,desired.Jaw));
                Vector3 axis=tip-p.Port;float insertion=axis.Length();if(insertion<1e-6f)return p;axis/=insertion;
                Quaternion orient=Quaternion.CreateFromAxisAngle(axis,roll)*Align(upZ,axis)*p.Rotation;
                q=new ToolPose(p.Port,orient,lockedInsertion?p.Insertion:insertion,j);
            }
            bool limited;return Limit(p,q,timeLeft,out limited);
        }
        static bool Tangential(ToolPose a,ToolPose b,Part part,Hit h)
        {
            Vector3 p=Vector3.Lerp(part.A,part.B,h.Along),n=h.Normal;
            Vector3 d=b.Tip+Vector3.Transform(part.Local(p,b.Jaw),b.Rotation)-a.Tip-Vector3.Transform(part.Local(p,a.Jaw),a.Rotation);
            return (d-n*Vector3.Dot(n,d)).LengthSquared()>1e-10f; // exclude tiny skin/backoff changes
        }
        public Result Step(ToolShape tool,ToolPose from,ToolPose wanted,Obstacle[] scene,Permit permit,float dt)
        {return Step(tool,from,wanted,scene,permit,dt,null);}
        public Result Step(ToolShape tool,ToolPose from,ToolPose wanted,Obstacle[] scene,Permit permit,float dt,MotionPath path)
        {
            if(path!=null)path.Reset(from);
            Result r=new Result{Pose=from,ObstacleId=-1,PartId=-1,Status=ContactStatus.InvalidInput};
            if(tool==null||scene==null||!from.Valid||!wanted.Valid||from.Port!=wanted.Port||!Mathx.Finite(dt)||dt<0)return r;
            for(int i=0;i<scene.Length;i++){if(scene[i].Mesh==null||!scene[i].Previous.Valid||!scene[i].Current.Valid||(scene[i].HasPivot&&!Mathx.Spatial(scene[i].WorldPivot)))return r;for(int j=0;j<i;j++)if(scene[i].Id==scene[j].Id)return r;}
            Work w=new Work{Tool=tool,Scene=scene,Permit=permit,Budget=new Budget{Max=MaxQueries}};
            Hit h;bool inside;
            if(!Interval(ref w,from,from,0,0,true,out h,out inside)){if(!w.Budget.Overflow)Tag(ref r,ref w,h);return Fail(r,ref w,inside?ContactStatus.InitialInside:ContactStatus.InitialOverlap);}
            ToolPose desired=Limit(from,wanted,dt,out r.RateLimited),current=from,goal=desired;double clock=0;
            bool blocked=false;Hit slidePlane=default(Hit);
            for(int pass=0;pass<=MaxSlides;pass++){
                double f; if(Walk(ref w,new Leg(current,goal,clock,1),0,1,0,out f,out h)){
                    if(pass==0)r.Fraction=1;else r.Slid|=Tangential(current,goal,w.Tool.Parts[slidePlane.PartIndex],slidePlane);
                    if(path!=null)path.Finish(goal);
                    return Good(r,ref w,goal,blocked?(r.Slid?ContactStatus.Sliding:ContactStatus.Blocked):(r.RateLimited?ContactStatus.RateLimited:ContactStatus.Clear));
                }
                if(w.Budget.Overflow||w.SplitLimit)return Fail(r,ref w,ContactStatus.QueryLimit);
                if(pass==0){r.Fraction=(float)f;Tag(ref r,ref w,h);}blocked=true;
                ToolPose at=ToolPose.At(current,goal,f); if(pass>0)r.Slid|=Tangential(current,at,w.Tool.Parts[slidePlane.PartIndex],slidePlane);
                current=at;clock+=(1-clock)*f;if(path!=null)path.Add(at,clock);
                if(pass==MaxSlides){r.SlideLimit=true;break;}
                // Project the current leg's residual, not the original residual; otherwise two
                // contact planes fight (wall/corner oscillation). Never alter the physical port.
                slidePlane=h;goal=Slide(current,pass==0?wanted:goal,w.Tool.Parts[h.PartIndex],h,(float)(Math.Min(dt,MaxSeconds)*(1-clock)));
                if(!Different(current,goal))break;
            }
            // The moving world still has to complete its tick. A safe prefix at t<1 isn't proof
            // that a stationary presentation survives the rest of the organ motion.
            double ignored;
            if(!Walk(ref w,new Leg(current,current,clock,1),0,1,0,out ignored,out h)){
                if(!w.Budget.Overflow&&!w.SplitLimit)Tag(ref r,ref w,h);return Fail(r,ref w,ContactStatus.MovingConflict);
            }
            if(path!=null)path.Finish(current);
            return Good(r,ref w,current,r.Slid?ContactStatus.Sliding:ContactStatus.Blocked);
        }
    }
}
