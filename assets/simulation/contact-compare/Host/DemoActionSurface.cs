using System;
using System.Collections.Generic;
using System.Numerics;
using Nych.ContactCompare;

namespace Nych.ContactCompare.Demo
{
    // A gate for an ILLUSTRATION, never a task action/score. The same assembly as the solver
    // supplies its exact finite-segment/triangle predicate. Input is the rendered (uncapped)
    // target mesh, not the cut-closure cap, a bounds primitive or a nominal centreline.
    public sealed class DemoActionSurface
    {
        readonly Triangle[] triangles;
        public const float MaxSurfaceGap=.0005f; // 0.30 mm solver skin + 0.20 mm measurement margin
        public struct Evidence {public int Lands;public float GapA,GapB,Opposition; public Vector3 WorldA,WorldB; public string Reason;}
        public DemoActionSurface(Vector3[] v,int[] tri){var result=new List<Triangle>(tri.Length/3);for(int i=0;i<tri.Length;i+=3){var t=new Triangle(new D(v[tri[i]]),new D(v[tri[i+1]]),new D(v[tri[i+2]]));if(t.N.Sq>0)result.Add(t);}triangles=result.ToArray();}
        public bool Paired(ToolShape shape,ToolPose accepted,RigidPose surface,Vector3 target,out Evidence result){
            result=new Evidence{GapA=float.PositiveInfinity,GapB=float.PositiveInfinity,Reason="tip outside authored tolerance"};
            if(Vector3.Distance(accepted.Tip,target)>DemoToolShapes.ReachTolerance)return false;
            var mark=surface.Local(target);Vector3 p0=default,p1=default,n0=default,n1=default;float patch=DemoToolShapes.PatchRadius;
            for(int i=0;i<shape.Count;i++){
                var part=shape[i];if(!part.Land)continue;if(result.Lands==2){result.Reason="unvalidated land count";return false;}
                part.World(accepted,out var wa,out var wb);var a=surface.Local(wa);var b=surface.Local(wb);var da=new D(a);var db=new D(b);var box=new Bounds3(da,db);Witness best=new Witness{Sq=double.PositiveInfinity};
                foreach(var t in triangles){if(!box.Touch(t.Box,part.Radius+MaxSurfaceGap))continue;var w=Geo.Nearest(da,db,t);if(w.Sq<best.Sq)best=w;}
                float gap=(float)Math.Sqrt(best.Sq)-part.Radius;
                if(result.Lands==0)result.GapA=gap;else result.GapB=gap;
                if(gap>MaxSurfaceGap || gap < -DemoToolShapes.Allowance-.00001f){result.Reason="missing finite land/surface proximity";return false;}
                var witness=best.Point.Float;var center=Vector3.Lerp(a,b,(float)best.T);var n=center-witness;
                if(n.LengthSquared()<1e-16f || Vector3.Distance(witness,mark)>patch){result.Reason="land witness not inside named patch";return false;}
                if(result.Lands==0){p0=witness;n0=Vector3.Normalize(n);}else{p1=witness;n1=Vector3.Normalize(n);} result.Lands++;
            }
            if(result.Lands!=2){result.Reason="two distinct terminal lands required";return false;}
            result.Opposition=Vector3.Dot(n0,n1);
            // Welded sides of the same triangle/side do not count as a straddle, nor do two
            // witnesses on the same side of the intended tube. No width/skin exemption here.
            var delta=p1-p0;float len=delta.Length();if(len<.0001f || result.Opposition>-.25f){result.Reason="surface witnesses do not oppose";return false;}
            var axis=delta/len;if(Vector3.Dot(n0,axis)>-.15f || Vector3.Dot(n1,axis)<.15f){result.Reason="witness normals do not face outward";return false;}
            float projected=Vector3.Dot(mark-p0,axis);if(projected < -.00025f || projected > len+.00025f){result.Reason="mark outside opposed lands";return false;}
            result.WorldA=surface.Position+Vector3.Transform(p0,surface.Rotation);result.WorldB=surface.Position+Vector3.Transform(p1,surface.Rotation);
            result.Reason="two opposed land witnesses at named patch";return true;
        }
        // This mesh may also be the material actually drawn for ONE jaw, already expressed in
        // tool-local metrical coordinates. Confirm a real material face at the tissue witness;
        // otherwise a conservative capsule over a grasper fenestration could fake a grasp.
        public bool MaterialNear(ToolPose pose,Vector3 worldWitness){var local=Vector3.Transform(worldWitness-pose.Tip,Quaternion.Conjugate(pose.Rotation));var x=new D(local);var region=new Bounds3(x,x);foreach(var t in triangles){if(!region.Touch(t.Box,MaxSurfaceGap))continue;if(Geo.Nearest(x,x,t).Sq<=(double)MaxSurfaceGap*MaxSurfaceGap)return true;}return false;}
        public static bool MaterialPair(DemoActionSurface first,DemoActionSurface second,ToolPose pose,Evidence e){return first!=null&&second!=null&&e.Lands==2 && ((first.MaterialNear(pose,e.WorldA)&&second.MaterialNear(pose,e.WorldB)) || (first.MaterialNear(pose,e.WorldB)&&second.MaterialNear(pose,e.WorldA)));}
        public static bool HookPatch(ToolShape tool,ToolPose accepted,Vector3 mark,float triggerRadius){
            if(!(triggerRadius>0) || (float.IsNaN(triggerRadius)||float.IsInfinity(triggerRadius)) || Vector3.Distance(accepted.Tip,mark)>DemoToolShapes.ReachTolerance)return false;
            int count=0;bool inside=false;for(int i=0;i<tool.Count;i++){var p=tool[i];if(!p.Land)continue;count++;p.World(accepted,out var a,out var b);var ab=b-a;float f=ab.LengthSquared()==0?0:Math.Max(0,Math.Min(1,Vector3.Dot(mark-a,ab)/ab.LengthSquared()));inside=Vector3.Distance(a+ab*f,mark)<=triggerRadius+p.Radius;}
            return count==1 && inside;
        }
    }
}
