using System;
using System.Numerics;
namespace Nych.Tissue.Working
{
    // Explicit, deterministic substitute for a NOT LOADED instrument. Never returned by the rack binder.
    public static class LocatorExercise
    {
        static readonly Quaternion BenchRotation=Quaternion.CreateFromAxisAngle(Vector3.UnitX,-(float)Math.PI*.5f);
        public static Vector3 WorkLocal(int tool) {return tool==2?(Lands.LeftMarker+Lands.RightMarker)*.5f:new Vector3(0,0,.0224f);}
        public static Vector3 Home(int tool) {return new Vector3(tool==0?-.009f:tool==1?.009f:0,0,0);}
        public static Frame At(int tool,Vector3 aim,float open,bool close)
        {
            var hinge=aim-Vector3.Transform(WorkLocal(tool),BenchRotation);
            var angle=(float)(Math.PI/180)*(tool==2?-22:25)*open;
            return new Frame(new JawPose(hinge,Quaternion.Multiply(BenchRotation,Quaternion.CreateFromAxisAngle(Vector3.UnitX,angle))),new JawPose(hinge,Quaternion.Multiply(BenchRotation,Quaternion.CreateFromAxisAngle(Vector3.UnitX,-angle))),open,close);
        }
        // Same fixed 120 Hz input tape for every A/B profile: nine registered bites, two grasps,
        // independent outward retraction; leaves both grips engaged for inspection/release.
        public const int BiteTicks=44, TotalTicks=9*BiteTicks+144;
        public static void Cue(int tick,ref Vector3 left,ref Vector3 right,ref Vector3 scissors,bool[] closed)
        {
            left=Home(0);right=Home(1);scissors=Home(2);closed[0]=closed[1]=closed[2]=false;
            if(tick<9*BiteTicks){int site=tick/BiteTicks;scissors.Y=(site-4)*.002f;int phase=tick%BiteTicks;closed[2]=phase>=8 && phase<27;return;}
            int drag=tick-9*BiteTicks;scissors=new Vector3(.022f,0,0);closed[0]=closed[1]=true;
            float t=Math.Max(0,Math.Min(1,(drag-25)/68f));left.X-=.0025f*t;right.X+=.005f*t;right.Z-=.001f*t;
        }
        public const int TugTicks=180;
        public static void Tug(int tick,ref Vector3 left,ref Vector3 right,ref Vector3 scissors,bool[] closed)
        {
            left=Home(0);right=Home(1);scissors=new Vector3(.022f,0,0);closed[0]=false;closed[1]=tick>=8;closed[2]=false;
            float t=Math.Max(0,Math.Min(1,(tick-30)/48f));right.X+=.004f*t;right.Z-=.010f*t;
        }
        public static float Towards(float value,bool closed,float delta){return closed?Math.Max(0,value-delta*8):Math.Min(1,value+delta*8);}
    }
}
