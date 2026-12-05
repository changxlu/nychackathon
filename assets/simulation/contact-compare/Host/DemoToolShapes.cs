using System;
using System.Collections.Generic;
using System.Numerics;
using Nych.ContactCompare;

namespace Nych.ContactCompare.Demo
{
    // #188, tip root in metres. The cylinder part encloses the flat ends; cuboid blades use
    // half-diagonal radii. A closing/grasping action is NEVER synthesized by these shapes.
    public static class DemoToolShapes
    {
        static Vector3 V(float x,float y,float z) { return new Vector3(x,y,z); }
        static Part Shaft(float start,float end,float r) {return new Part(V(0,0,start),V(0,0,end),r,0);}
        static void Blade(List<Part> parts,int id,float x,float y,float a,float b,float radius,float hingeZ,float angle)
        {
            var h=V(x,y,hingeZ);float rad=angle*((float)Math.PI/180f), mid=b-.0025f;
            parts.Add(new Part(V(x,y,a),V(x,y,mid),radius,id,false,h,Vector3.UnitX,rad));
            parts.Add(new Part(V(x,y,mid),V(x,y,b),radius,id+1,true,h,Vector3.UnitX,rad));
        }
        public static ToolShape Build(string id,bool fullGrasper=false)
        {
            var p=new List<Part>();
            switch(id){
            case "grasper_L": case "grasper_R":
                if(fullGrasper){
                    // SHA-verified grasper_closed.glb: tip_ref_closed.z=.3532, hinge=.33.
                    p.Add(Shaft(-.3532f,-.0277f,.002501f));
                    p.Add(new Part(V(0,0,-.0277f),V(0,0,-.021751f),.002501f,1));
                    p.Add(new Part(V(0,-.03040f,-.446074f),V(0,-.03040f,-.3532f),.0400f,2));
                    // Distal two jaws are separate; no solid bridge fills the open gap.
                    Blade(p,10,0,0,-.024696f,.000001f,.00303f,-.0232f,25f);
                    Blade(p,20,0,0,-.024696f,.000001f,.00303f,-.0232f,-25f);
                }else{
                    p.Add(Shaft(-.310f,-.010f,.002f));
                    Blade(p,10,0,0,-.010f,0,.001617f,-.010f,-28);
                    Blade(p,20,0,0,-.010f,0,.001617f,-.010f,28);
                }break;
            case "clip_applier":
                p.Add(Shaft(-.310f,-.010f,.002f));
                Blade(p,10,0,.0006f,-.010f,0,.001155f,-.010f,-14);
                Blade(p,20,0,-.0006f,-.010f,0,.001155f,-.010f,14); break;
            case "scissors":
                p.Add(Shaft(-.312f,-.012f,.002f));
                Blade(p,10,.0004f,0,-.012f,0,.001141f,-.012f,-24);
                Blade(p,20,-.0004f,0,-.012f,0,.001141f,-.012f,24); break;
            case "hook":
                p.Add(Shaft(-.314f,-.014f,.002f));
                p.Add(new Part(V(0,0,-.014f),V(0,0,-.010f),.0015f,1));
                p.Add(new Part(V(0,0,-.014f),V(0,0,0),.0006f,2));
                p.Add(new Part(V(0,0,0),V(0,-.004f,0),.0006f,10,true));break;
            default: throw new ArgumentException("No validated visual envelope for " + id);
            }
            return new ToolShape(p.ToArray());
        }
        public const float PatchRadius=.006f, Allowance=.0006f, ReachTolerance=.0025f;
    }
}
