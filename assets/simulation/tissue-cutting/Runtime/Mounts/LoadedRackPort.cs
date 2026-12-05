using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using Nych.Tissue.Working;
using UnityEngine;
using NV=System.Numerics.Vector3;
using NQ=System.Numerics.Quaternion;

namespace Nych.Tissue.Unity
{
    // The stock project has no runtime asmdef. Bind its public API, NOT private fields or fallback visuals.
    public static class RackApi
    {
        public static Type HostType(string name) { return Type.GetType("SurgSim."+name+", Assembly-CSharp",false); }
        internal static object Get(object o,string key) {var t=o.GetType();var p=t.GetProperty(key);return p!=null?p.GetValue(o,null):t.GetField(key)?.GetValue(o);}
        public static bool IsRigid(Transform t) { for(;t!=null;t=t.parent) if((t.localScale-Vector3.one).sqrMagnitude>1e-9f) return false; return true; }
        public static NV N(Vector3 p) { return new NV(p.x,p.y,p.z); }
        public static Vector3 U(NV p) { return new Vector3(p.X,p.Y,p.Z); }
        public static JawPose Pose(Transform target,Transform carrier) {var q=Quaternion.Inverse(target.rotation)*carrier.rotation;return new JawPose(N(target.InverseTransformPoint(carrier.position)),new NQ(q.x,q.y,q.z,q.w));}
        public static readonly string[] Names={"grasper_L","grasper_R","scissors"};
        public static bool HasNoBootstrap {get {foreach(string a in Environment.GetCommandLineArgs()) if(string.Equals(a,"-noBootstrap",StringComparison.OrdinalIgnoreCase)) return true;return false;}}
        // Safe existing-rack mode: a tool-only rack can have an idle TelemetryHub, but no waiting
        // peg/chole tasks, case/surgical structures, or active task. Ordinary/assessed scenes fail closed.
        public static bool SafeRack(out string why)
        {
            foreach(string name in new[]{"PegTransferTask","CholeCvsTask","AnatomyStructure","PegObject"}) {
                Type t=HostType(name);if(t!=null && UnityEngine.Object.FindObjectsByType(t,FindObjectsInactive.Include,FindObjectsSortMode.None).Length!=0){why="Refused: native target/task exists ("+name+"). Use the isolated bench.";return false;}
            }
            if(Recording()){why="Refused: native session is running.";return false;}why=null;return true;
        }
        static readonly Type HubType=HostType("TelemetryHub");
        public static bool Recording(){object hub=HubType?.GetField("Instance")?.GetValue(null);return hub is Component c && c!=null && (bool)Get(hub,"TaskRunning");}
    }
    public sealed class LoadedRackPort
    {
        const string GrasperSha="742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e";
        const string ScissorsSha="cb07db253de5092560ab8da08990a166f0a64d0ca382c1f09224e939a725f6c1";
        public readonly int Tool; public int Generation {get;private set;}
        public Transform Left {get;private set;} public Transform Right {get;private set;}
        public string Reason {get;private set;}
        public readonly Transform Host; Component model,owner;Transform content,root,mount;
        PropertyInfo amount,command,raised;FieldInfo source;float nextProbe;int rejectedId;string rejectedReason;
        public LoadedRackPort(int tool,Transform host){Tool=tool;Host=host;Reason="waiting for loaded host";}
        public bool Read(Transform tissue,out Frame frame)
        {
            frame=default(Frame);if(Host==null||!Host.gameObject.activeInHierarchy){Reason="absent or parked host";return false;}
            if(model==null||model.transform.parent!=Host||!model.gameObject.activeInHierarchy||Left==null||Right==null||root==null||mount==null||content==null||Left.parent!=root||Right.parent!=root||mount.parent!=root||!root.IsChildOf(content)||content.parent!=model.transform){
                model=null;if(Time.unscaledTime<nextProbe)return false;nextProbe=Time.unscaledTime+.25f;if(!TryBind())return false;
            }
            if(!RackApi.IsRigid(Left)||!RackApi.IsRigid(Right)||!RackApi.IsRigid(tissue)){Reason="mirrored/scaled hierarchy refused";return false;}
            if(owner==null||!((Behaviour)owner).isActiveAndEnabled||!((Behaviour)model).isActiveAndEnabled || !(bool)raised.GetValue(model,null) || !ReferenceEquals(source.GetValue(model),owner)) {Reason="inactive/unloaded host";return false;}
            float f=(float)amount.GetValue(model,null);if(float.IsNaN(f)||f<0f||f>1f){Reason="bad jaw state";return false;}
            frame=new Frame(RackApi.Pose(tissue,Left),RackApi.Pose(tissue,Right),f,(bool)command.GetValue(owner,null));Reason="loaded · calibrated";return true;
        }
        bool Deny(string why){Reason=why;return false;}
        bool TryBind()
        {
            if(Tool<0||Tool>2)return Deny("clip/hook and other tools are passive");
            string id=RackApi.Names[Tool];bool cut=Tool==2;var hostType=RackApi.HostType(cut?"Scissors":"Grasper");var mt=RackApi.HostType("ToolModel");if(hostType==null||mt==null||Host.name!=id)return Deny("wrong host id/type");
            owner=Host.GetComponent(hostType);if(owner==null||(string)RackApi.Get(owner,"ToolId")!=id)return Deny("wrong tool component or ID");
            var modelGo=Host.Find("Model_"+id);if(modelGo==null)return Deny("no loaded Model_"+id+" (primitives do not qualify)");
            var candidate=modelGo.GetComponent(mt);if(candidate==null || !(bool)RackApi.Get(candidate,"LoadedRaised"))return Deny("model not loaded");
            if(candidate.GetInstanceID()==rejectedId)return Deny(rejectedReason);
            if((string)RackApi.Get(candidate,"ToolId")!=id || !ReferenceEquals(RackApi.Get(candidate,"JawSource"),owner)) return Deny("parked/wrong owner");
            content=RackApi.Get(candidate,"ModelRoot") as Transform;if(content==null||content.name!="Aligned"||content.parent!=modelGo)return Deny("missing canonical Aligned root");
            string stem=cut?"scissors":"grasper"; string rootName=stem+"_root";
            root=null;int count=0;foreach(var t in content.GetComponentsInChildren<Transform>(true))if(t.name==rootName){root=t;count++;}
            if(count!=1||root==null||!RackApi.IsRigid(root))return Deny("ambiguous, scaled or mirrored root");
            Left=root.Find(stem+"_jaw_left");Right=root.Find(stem+"_jaw_right");mount=root.Find(cut?"scissors_closed_tip_ref":"tip_ref_closed");
            if(Left==null||Right==null||!RackApi.IsRigid(Left)||!RackApi.IsRigid(Right)||mount==null || (Transform)RackApi.Get(candidate,"TipNode")!=mount || (mount.localPosition-new Vector3(0,0,.3532f)).sqrMagnitude>1e-10f) return Deny("wrong fixed tip or signed-scale chain");
            var hinge=new Vector3(0,0,.330f);if((Left.localPosition-hinge).sqrMagnitude>1e-10f||(Right.localPosition-hinge).sqrMagnitude>1e-10f)return Deny("wrong jaw hinge or unit");
            if(Vector3.Distance(mount.position,Host.position)>.00002f || Quaternion.Angle(root.rotation,Host.rotation)>.05f)return Deny("fixed tip not aligned or root rotated twice");
            if((int)RackApi.Get(candidate,"JawCount")!=2)return Deny("expected two articulated jaws");
            MethodInfo j=mt.GetMethod("JawNode");Transform j0=(Transform)j.Invoke(candidate,new object[]{0}),j1=(Transform)j.Invoke(candidate,new object[]{1});if(!((Left==j0&&Right==j1)||(Right==j0&&Left==j1)))return Deny("inactive jaw transforms");
            var angle=mt.GetMethod("JawAngleDeg");int li=Left==j0?0:1;float sl=cut?-22f:25f;for(int i=0;i<2;i++){float closed=(float)angle.Invoke(candidate,new object[]{i,0f}), opened=(float)angle.Invoke(candidate,new object[]{i,1f});if(Mathf.Abs(closed)>.03f||Mathf.Abs(opened-(i==li?sl:-sl))>.03f)return Deny("wrong signed opening contract");}
            if(cut){if(!Marker(Left,"scissors_cutting_point",RackApi.U(Lands.LeftMarker))||!Marker(Right,"scissors_opposing_edge_point",RackApi.U(Lands.RightMarker)))return Deny("wrong per-blade marker or second reflection");}else if(!Marker(Left,"left_contact_ref",new Vector3(0,0,.0224f))||!Marker(Right,"right_contact_ref",new Vector3(0,0,.0224f)))return Deny("wrong grasper contact frames");
            object spec=RackApi.Get(candidate,"Spec");string path=spec==null?null:RackApi.Get(spec,"VisualPath") as string;
            if(!Digest(path,cut?ScissorsSha:GrasperSha)){rejectedId=candidate.GetInstanceID();rejectedReason="full visual hash mismatch/missing (LOD and alternate refused)";return Deny(rejectedReason);}
            model=candidate;Generation++;source=mt.GetField("JawSource");amount=mt.GetProperty("JawOpen");raised=mt.GetProperty("LoadedRaised");command=owner.GetType().GetProperty("Closed");return true;
        }
        static bool Marker(Transform parent,string id,Vector3 local){Transform m=parent.Find(id);return m!=null&&(m.localPosition-local).sqrMagnitude<1e-12f;}
        static bool Digest(string path,string expected){try{using(var stream=File.OpenRead(path))using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","").Equals(expected,StringComparison.OrdinalIgnoreCase);}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}catch(ArgumentException){return false;} }
    }
}
