// Offline geometry recorder only. Source slices compiled next to this file live in a temporary directory.
// No UnityEngine stub assembly, native editor, scene, physics, camera or input code is run.
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Q = System.Numerics.Quaternion;
using V = System.Numerics.Vector3;

record struct Color(float r,float g,float b,float a=1);
record struct Vector3(float x,float y,float z) {
    public V v => new(x,y,z);
    public static Vector3 To(V v) => new(v.X,v.Y,v.Z);
    public static Vector3 up => new(0,1,0); public static Vector3 zero => new();
    public static Vector3 forward => new(0,0,1);
    public static Vector3 operator +(Vector3 a,Vector3 b) => To(a.v+b.v);
    public static Vector3 operator *(Vector3 a,float f) => To(a.v*f);
    public float[] array => new[]{x,y,z};
}
record struct Quaternion(float x,float y,float z,float w) {
    Q q => new(x,y,z,w); static Quaternion To(Q v) => new(v.X,v.Y,v.Z,v.W);
    public static Quaternion Identity => To(Q.Identity);
    public static Quaternion AngleAxis(float deg,Vector3 axis) => To(Q.CreateFromAxisAngle(V.Normalize(axis.v),deg*MathF.PI/180f));
    public static Quaternion Euler(float x,float y,float z) => AngleAxis(y,Vector3.up)*AngleAxis(x,new(1,0,0))*AngleAxis(z,Vector3.forward);
    public static Vector3 operator *(Quaternion a,Vector3 b) => Vector3.To(V.Transform(b.v,a.q));
    public static Quaternion operator *(Quaternion a,Quaternion b) => To(Q.Multiply(a.q,b.q));
    public static Quaternion Inverse(Quaternion a) => To(Q.Inverse(a.q));
    // Only the non-antiparallel vectors of the selected neutral lens pose are in scope.
    public static Quaternion FromToRotation(Vector3 a,Vector3 b) {
        var u=V.Normalize(a.v); var v=V.Normalize(b.v); var q=new Q(V.Cross(u,v),1+V.Dot(u,v));
        if(q.LengthSquared()<1e-8f)throw new Exception("unsupported antiparallel optical axis");return To(Q.Normalize(q));
    }
    public float[] array => new[]{x,y,z,w};
}
static class Mathf {
    public const float PI=MathF.PI, Rad2Deg=180f/MathF.PI;
    public static float Cos(float a)=>MathF.Cos(a); public static float Sin(float a)=>MathF.Sin(a);
    public static int Clamp(int a,int b,int c)=>Math.Clamp(a,b,c);
    public static float Lerp(float a,float b,float t)=>a+(b-a)*Math.Clamp(t,0,1);
}
enum PrimitiveType { Cylinder,Cube,Sphere }
class Transform {
    public GameObject owner; public List<GameObject> children=new();
    public Vector3 localPosition=new(),localScale=new(1,1,1); public Quaternion localRotation=Quaternion.Identity;
    public Quaternion rotation => Quaternion.Identity; // read only for the neutral scope root
    public void SetParent(Transform parent,bool keepWorld) { if(keepWorld)throw new Exception();parent.children.Add(owner); }
}
class GameObject {
    public string name; public Transform transform=new(); public PrimitiveType? shape; public Color color; public bool activeSelf=true, tint;
    public GameObject(string name){this.name=name;transform.owner=this;} public void SetActive(bool value)=>activeSelf=value;
    public object Snapshot()=>new {name,shape=shape?.ToString(),tint,color=new[]{color.r,color.g,color.b,color.a},t=transform.localPosition.array,q=transform.localRotation.array,s=transform.localScale.array,children=transform.children.Where(x=>x.activeSelf).Select(x=>x.Snapshot()).ToArray()};
}
abstract partial class InstrumentBase {
    protected GameObject _visualRoot=new("Visual"); protected Transform transform=new();
    protected abstract float TipLength {get;} protected abstract void BuildTip(Transform parent,Color color);
    protected GameObject MakePart(PrimitiveType s,string name,Transform parent,Color c){var o=new GameObject(name){shape=s,color=c};o.transform.SetParent(parent,false);return o;}
    protected GameObject MakeTipPart(PrimitiveType s,string name,Transform parent,Color c){var o=MakePart(s,name,parent,c);o.tint=true;return o;}
    public virtual void Pose(string state){} public object Data => new {reach=ShaftLength+TipLength, root=_visualRoot.Snapshot()};
}
class Collector {
    static void Main(string[] a) {
        var outp=new Dictionary<string,object>();
        foreach(var (id,m,states) in new (string,InstrumentBase,string[])[]{
            ("suction_irrigator",new SuctionIrrigator(),new[]{"rest"}), ("scope",new LaparoscopeCamera(),new[]{"neutral"}),
            ("retrieval_bag",new RetrievalBag(),new[]{"stowed","open","cinched"}), ("liver_retractor",new LiverFanRetractor(),new[]{"folded","fanned"})}){
            m.BuildVisual(new Color(.70f,.73f,.76f)); // neutral stand-in for BuildTip's caller-supplied hand color
            var stages=new Dictionary<string,object>(); foreach(string state in states){m.Pose(state);stages.Add(state,m.Data);}outp.Add(id,stages);
        }
        File.WriteAllText(a[0],JsonSerializer.Serialize(outp));
    }
}
