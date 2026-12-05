using System;
using System.Numerics;
using Nych.ContactCompare;

namespace Nych.ContactCompare.Demo
{
    // Shared by the real MonoBehaviour and managed regression tape. Inputs are Unity-world metres,
    // constructor-free snapshots; no Unity API fake. Motion and contact are separate: filtering
    // is upstream of CCD, not an interpolation of accepted positions through an obstacle.
    public static class DemoPoseDriver
    {
        public struct Tick {public Result Result;public Vector3 Filtered;public Permit Used;public bool SpawnRetracted,LimitHold;}
        public static ToolPose Aim(Vector3 port,Vector3 tip){return PresentedCommand.Aim(port,tip,1f);}
        public static Tick Evaluate(ContactSolver solver,ToolShape shape,Obstacle[] scene,Vector3 port,Vector3 raw,Vector3 previousFilter,
            ToolPose previous,ToolPose neutral,bool placed,bool exchanged,Permit active,Permit desired,float dt){
            if(scene==null||scene.Length==0)throw new ArgumentException("no validated case surface");
            if(float.IsNaN(dt)||float.IsInfinity(dt)||dt<0)throw new ArgumentException("invalid input duration");
            Tick t=new Tick{Used=desired,Filtered=PresentedCommand.Filter(previousFilter,raw,dt,solver.MaxSeconds)};
            if(!placed){
                var spawn=exchanged?previous:Aim(port,raw);if(port!=spawn.Port)throw new ArgumentException("port changed at exchange");
                t.Result=solver.Step(shape,spawn,spawn,scene,Permit.None,dt);
                if(!t.Result.Safe && !exchanged){var start=new ToolPose(spawn.Port,spawn.Rotation,.003f,1f);t.Result=solver.Step(shape,start,start,scene,Permit.None,dt);t.SpawnRetracted=t.Result.Safe;}
                t.Filtered=t.Result.Safe?t.Result.Pose.Tip:previousFilter;t.Used=Permit.None;return t;
            }
            if(port!=previous.Port)throw new ArgumentException("port changed without explicit reset");
            var want=Aim(port,t.Filtered);t.Result=solver.Step(shape,previous,want,scene,t.Used,dt);
            if(!t.Result.Safe && (t.Result.Status==ContactStatus.InitialOverlap||t.Result.Status==ContactStatus.InitialInside) && active.PatchRadius>0 && (desired.ObstacleId!=active.ObstacleId || desired.Center!=active.Center)){
                // The outgoing local exemption may only retire toward the last neutral pose. It
                // never becomes a shaft/organ-wide exemption or a teleport onto the next mark.
                t.Used=active;t.Result=solver.Step(shape,previous,neutral,scene,t.Used,dt);
            }
            if(!t.Result.Safe && (t.Result.Status==ContactStatus.QueryLimit || t.Result.Status==ContactStatus.IterationLimit)){
                var hold=solver.Step(shape,previous,previous,scene,t.Used,dt);if(hold.Safe){t.Result=hold;t.LimitHold=true;}
            }return t;
        }
    }
}
