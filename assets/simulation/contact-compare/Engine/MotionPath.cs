using System;

namespace Nych.ContactCompare
{
    /// <summary>Optional reusable fixed storage for collision-safe presentation. Sample only if
    /// the obstacle poses are sampled at the SAME normalized tick time; otherwise display the
    /// validated tick end directly. No interpolation across invalidation / tool swap / reset.</summary>
    public sealed class MotionPath
    {
        // One direct leg + <=8 slide attempts + terminal hold. Each entry is a certified prefix.
        readonly ToolPose[] _poses=new ToolPose[11];readonly double[] _time=new double[11];
        int _count; bool _valid;
        internal void Reset(ToolPose start){_valid=false;_count=1;_time[0]=0;_poses[0]=start;}
        internal void Add(ToolPose pose,double t){if(t<=_time[_count-1])return;_time[_count]=t;_poses[_count++]=pose;}
        internal void Finish(ToolPose end){Add(end,1);_valid=true;}
        public int SegmentCount {get{return _valid?_count-1:0;}}
        public bool TryEvaluate(float normalizedTick,out ToolPose pose)
        {
            pose=default(ToolPose);if(!_valid||!Mathx.Finite(normalizedTick)||normalizedTick<0||normalizedTick>1)return false;
            for(int i=1;i<_count;i++)if(normalizedTick<=_time[i]){double u=(normalizedTick-_time[i-1])/(_time[i]-_time[i-1]);pose=ToolPose.At(_poses[i-1],_poses[i],u);return true;}
            pose=_poses[_count-1];return true;
        }
    }
}
