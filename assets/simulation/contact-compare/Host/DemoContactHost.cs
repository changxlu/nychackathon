using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using Nych.ContactCompare;
using Nych.ContactCompare.Demo;
using UnityEngine;
using static SurgSim.DemoContactWorld;

namespace SurgSim
{
    // Installed only by the isolated launch overlay. Ordinary input, peg, task, replay and the
    // stock arm never enter this component. Coroutine targets are ready before this single writer.
    [DefaultExecutionOrder(1800)]
    public sealed class DemoContactHost : MonoBehaviour
    {
        const string FullSha="742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e";
        readonly ContactSolver solver=new ContactSolver();
        sealed class Hand{
            public Behaviour writer; public Grasper g; public InstrumentBase inst; public string id;
            public DemoActionSurface jawA,jawB; public Renderer[] requiredRenderers;public ToolShape shape; public ToolModel model; public bool needsShape=true, placed, exchange;
            public ToolPose pose, neutral; public Permit active, desired;
            public Vector3 command,filtered; public Transform patchBody; public Vector3 localPatch;
            public Result frame; public float error, maxError;
            public Vector3 Port {get{return g!=null?g.Pivot:inst.Pivot;}}
        }
        Hand left,right; DemoContactWorld world; CholeCvsTask task; Transform body; Vector3 priorBody; Quaternion priorRot;
        readonly Dictionary<Behaviour,bool> writers=new Dictionary<Behaviour,bool>();
        readonly HashSet<string> noted=new HashSet<string>();
        Action<string> refuse; bool ready, trace, debug; int lastFrame=-1;
        public int AppliedFrames {get;private set;} public int LimitedFrames {get;private set;} public int HeldFrames {get;private set;}
        public int MissedMarks {get;private set;} public int AnatomyRollbacks {get;private set;}
        public bool Manual {get;private set;} Vector3 manualOffset;
        public string LastMark {get;private set;} public string LastFailure {get;private set;}
        public bool BothPlaced {get{return ready && left!=null&&right!=null&&left.placed&&right.placed;}}
        public bool TraceRequested {get{return trace;}}
        public void Begin(CholeCvsTask chole,Grasper g,InstrumentBase instrument,Action<string> onFail){
            task=chole;refuse=onFail;trace=RepoPaths.HasFlag("-contactTrace");debug=trace||RepoPaths.HasFlag("-contactDebug");
            if(g==null||instrument==null)throw new InvalidOperationException("two visible instruments required; rack not ready");
            if(!chole.PartsPaused)throw new InvalidOperationException("refusing to replace active task input");
            world=new DemoContactWorld(chole);body=chole.Scene.GallbladderBody;priorBody=body.position;priorRot=body.rotation;
            left=Bind(g,null);right=Bind(instrument,null);ToolModelLoader.ModelLoaded+=NewModel;ready=true;
            Debug.Log("[ContactCompare] active on #188 home case_001; single writer; tau=18ms, measures target vs drawn, not a task. -stockDemoContact = baseline.");
            if(trace)Debug.Log("[ContactCompare-layout] L="+Fmt(g.Pivot)+" R="+Fmt(instrument.Pivot)+" leftHome="+Fmt(g.Home)+" rightHome="+Fmt(instrument.Home)+" fundus="+Fmt(chole.Scene.FundusEnd)+" neck="+Fmt(chole.Scene.NeckPivot));
        }
        static string Fmt(Vector3 p){return string.Format(CultureInfo.InvariantCulture,"({0:F6},{1:F6},{2:F6})",p.x,p.y,p.z);}
        Hand Bind(Behaviour w,Hand prev){
            if(w==null||!w.gameObject.activeInHierarchy)throw new InvalidOperationException("candidate tool not shown");
            if(!writers.ContainsKey(w))writers.Add(w,w.enabled);w.enabled=false; // renderers stay on; no legacy ApplyPose competes
            var h=new Hand{writer=w,g=w as Grasper,inst=w as InstrumentBase};
            h.id=h.g!=null?h.g.ToolId:h.inst.ToolId;
            h.command=h.g!=null?h.g.TargetPosition:h.inst.TargetPosition;
            h.filtered=h.command;
            if(prev!=null&&prev.placed){h.pose=prev.pose;h.exchange=true;h.filtered=U(prev.pose.Tip);h.command=prev.command;}
            return h;
        }
        void NewModel(Transform root,string id){if(left!=null && left.id==id)left.needsShape=true;if(right!=null && right.id==id)right.needsShape=true;}
        public void Equip(InstrumentBase i){if(right!=null && right.writer==i)return;right=Bind(i,right);}
        public void SetGoal(Behaviour w,Vector3 p){Find(w).command=p;}
        public Vector3 Goal(Behaviour w){return Find(w).command;}
        Hand Find(Behaviour w){if(w!=null&&left!=null&&w==left.writer)return left;if(w!=null&&right!=null&&w==right.writer)return right;throw new InvalidOperationException("intent not for an equipped visible tool");}
        public void Patch(Behaviour tool,string role,Vector3 p,Transform moving=null){
            Hand h=Find(tool);int id=world.Id(role);if(id<0 && role!=null)throw new InvalidOperationException("missing intended structure "+role);
            h.desired=id<0?Permit.None:new Permit(id,N(p),DemoToolShapes.PatchRadius,DemoToolShapes.Allowance);
            h.patchBody=moving;if(moving!=null)h.localPatch=moving.InverseTransformPoint(p);
        }
        void Shape(Hand h){
            if(h.writer==null||!h.writer.gameObject.activeInHierarchy||h.writer.enabled)throw new InvalidOperationException("lost exclusive tool writer: "+h.id);
            if(h.writer.transform.parent!=null || (h.writer.transform.lossyScale-Vector3.one).sqrMagnitude>1e-10f)throw new InvalidOperationException("unexpected transformed tool root: "+h.id);
            // The pinned entry has no tool.json overrides. Reject a nonstandard loaded GLB/profile,
            // don't silently simulate the smaller primitives underneath an unmeasured visual.
            var m=h.writer.GetComponentInChildren<ToolModel>();
            if(h.needsShape || h.model!=m){
                bool full=m!=null;
                if(full){
                    if((h.id!="grasper_L" && h.id!="grasper_R")||m.Spec==null||m.Spec.VisualPath==null||m.Spec.Jaws!=null || m.TipNode==null || m.TipNode.name!="tip_ref_closed" || m.JawCount!=2)throw new InvalidOperationException("unvalidated loaded tool model "+h.id);
                    using(var sha=SHA256.Create())using(var file=File.OpenRead(m.Spec.VisualPath))if(BitConverter.ToString(sha.ComputeHash(file)).Replace("-","").ToLowerInvariant()!=FullSha)throw new InvalidOperationException("unvalidated grasper model hash");
                    if(m.transform.parent!=h.writer.transform || m.transform.localPosition.sqrMagnitude>1e-12f || Quaternion.Angle(m.transform.localRotation,Quaternion.identity)>.01f || (m.transform.localScale-Vector3.one).sqrMagnitude>1e-9f || (m.Content.localPosition-new Vector3(0,0,-.3532f)).sqrMagnitude>1e-10f || Quaternion.Angle(m.Content.localRotation,Quaternion.identity)>.01f || (m.Content.localScale-Vector3.one).sqrMagnitude>1e-9f) throw new InvalidOperationException("unexpected grasper tip alignment");
                    m.SetJaw(1f);
                }else{
                    if(h.g!=null){SetIdle(h.writer.transform,"JawUpper",-28);SetIdle(h.writer.transform,"JawLower",28);}
                    else if(h.id=="clip_applier"){SetIdle(h.writer.transform,"Visual/JawA",-14);SetIdle(h.writer.transform,"Visual/JawB",14);}
                    else if(h.id=="scissors"){SetIdle(h.writer.transform,"Visual/BladeA",-24);SetIdle(h.writer.transform,"Visual/BladeB",24);}
                    var shaft=h.writer.transform.Find(h.g!=null?"Shaft":"Visual/Shaft");var sr=shaft!=null?shaft.GetComponent<Renderer>():null;
                    if(sr==null||!sr.enabled||!sr.gameObject.activeInHierarchy)throw new InvalidOperationException("no drawn procedural shaft: "+h.id);
                }
                var rendered=full?m.Content:h.g!=null?h.writer.transform:h.writer.transform.Find("Visual");var enabledNow=new List<Renderer>();foreach(var vis in rendered.GetComponentsInChildren<Renderer>())if(vis.enabled && vis.gameObject.activeInHierarchy)enabledNow.Add(vis);
                if(enabledNow.Count==0)throw new InvalidOperationException("no drawn instrument geometry: "+h.id);h.requiredRenderers=enabledNow.ToArray();
                if(h.id!="hook"){
                    Transform a,b;if(full){a=m.JawNode(0);b=m.JawNode(1);}else if(h.g!=null){a=h.writer.transform.Find("JawUpper");b=h.writer.transform.Find("JawLower");}else if(h.id=="clip_applier"){a=h.writer.transform.Find("Visual/JawA");b=h.writer.transform.Find("Visual/JawB");}else{a=h.writer.transform.Find("Visual/BladeA");b=h.writer.transform.Find("Visual/BladeB");}
                    h.jawA=Material(h.writer.transform,a);h.jawB=Material(h.writer.transform,b);
                }
                h.model=m;h.shape=DemoToolShapes.Build(h.id,full);h.needsShape=false;
                Debug.Log("[ContactCompare-shape] "+h.id+" = "+(full?"pinned GLB (capsule enclosure)":"#188 procedural (capsule enclosure)")+" parts="+h.shape.Count);
            }
            foreach(var vis in h.requiredRenderers)if(vis==null || !vis.enabled || !vis.gameObject.activeInHierarchy)throw new InvalidOperationException("tool body no longer rendered: "+h.id);
            // All modes here are passive. Do not trade a jaw action for collision clearance.
            if(Mathf.Abs((h.g!=null?h.g.Jaw:h.inst.Jaw)-1)>.0001f || (h.model!=null && Mathf.Abs(h.model.JawOpen-1f)>.0001f))throw new InvalidOperationException("unexpected jaw action during scripted placement");
        }
        static DemoActionSurface Material(Transform root,Transform jaw){
            if(jaw==null)return null;var v=new List<System.Numerics.Vector3>();var tri=new List<int>();foreach(var mf in jaw.GetComponentsInChildren<MeshFilter>()){
                var renderer=mf.GetComponent<Renderer>();if(renderer==null||!renderer.enabled||!renderer.gameObject.activeInHierarchy)continue;
                var mesh=mf.sharedMesh;if(mesh==null||!mesh.isReadable)return null;var rel=root.worldToLocalMatrix*mf.transform.localToWorldMatrix;int start=v.Count;foreach(var p in mesh.vertices)v.Add(N(rel.MultiplyPoint3x4(p)));foreach(var i in mesh.triangles)tri.Add(i+start);
            }return tri.Count==0?null:new DemoActionSurface(v.ToArray(),tri.ToArray());
        }
        bool Paired(Hand h,ToolPose pose,Permit permit,Vector3 mark,out DemoActionSurface.Evidence e){if(!world.Paired(h.shape,pose,permit,mark,out e))return false;if(DemoActionSurface.MaterialPair(h.jawA,h.jawB,pose,e))return true;e.Reason="no two distinct drawn material faces at the tissue witnesses";return false;}
        static void SetIdle(Transform root,string path,float degrees){var t=root.Find(path);if(t==null)throw new InvalidOperationException("missing #188 primitive: "+path);t.localRotation=Quaternion.Euler(degrees,0,0);}
        static bool Neutral(Permit p){return p.PatchRadius<=0;}
        Result Trial(Hand h,Obstacle[] field,float dt,bool isRight,out Vector3 filtered,out Permit used){
            Shape(h);Vector3 raw=h.command+(isRight && Manual?manualOffset:Vector3.zero);
            if(h.patchBody!=null)h.desired=new Permit(h.desired.ObstacleId,N(h.patchBody.TransformPoint(h.localPatch)),DemoToolShapes.PatchRadius,DemoToolShapes.Allowance);
            var tick=DemoPoseDriver.Evaluate(solver,h.shape,field,N(h.Port),N(raw),N(h.filtered),h.pose,h.neutral,h.placed,h.exchange,h.active,h.desired,dt);
            filtered=U(tick.Filtered);used=tick.Used;
            if(tick.SpawnRetracted)Note(h.id+" stock home unsafe; validated 3 mm initial insertion instead");
            if(tick.LimitHold){Note(h.id+" query limit; holding separately verified pose");HeldFrames++;}
            return tick.Result;
        }
        void Apply(Hand h,Result r,Vector3 filtered,Permit used,bool isRight){
            if(!r.Safe)throw new InvalidOperationException("uncertified render request");
            h.pose=r.Pose;h.frame=r;h.placed=true;h.exchange=false;h.active=used;if(Neutral(used))h.neutral=h.pose;
            var p=U(h.pose.Tip);h.filtered=filtered;
            h.writer.transform.SetPositionAndRotation(p,U(h.pose.Rotation));
            if(h.g!=null)h.g.TargetPosition=p;else h.inst.TargetPosition=p;
            Vector3 raw=h.command+(isRight && Manual?manualOffset:Vector3.zero);h.error=Vector3.Distance(raw,h.writer.transform.position);h.maxError=Mathf.Max(h.maxError,h.error);
            if(trace)Debug.Log("[ContactCompare-pose] frame="+Time.frameCount+" phase="+demoPart+" tool="+h.id+" raw="+Fmt(raw)+" filtered="+Fmt(filtered)+" drawn="+Fmt(h.writer.transform.position)+" q="+h.writer.transform.rotation.ToString("F6")+" port="+Fmt(h.Port)+" dt_s="+Time.unscaledDeltaTime.ToString("F6",CultureInfo.InvariantCulture)+" error_mm="+(h.error*1000f).ToString("F3",CultureInfo.InvariantCulture)+" safe="+r.Safe+" rate_limit="+r.RateLimited+" slide="+r.Slid+" insertion_m="+h.pose.Insertion.ToString("F6",CultureInfo.InvariantCulture)+" status="+r.Status+" queries="+r.Queries+" role="+world.Role(r.ObstacleId)+" part="+r.PartId);
        }
        public int demoPart;
        // Editor-only (checked at use), matched input diagnostic. Never affects a normal Home launch.
        public float ReplayDeltaSeconds {get;set;}
        // A rack swap changes the envelope instantly, not the pose. If the wider next tool would
        // overlap at the old position, RETRACT the old visible tool by ordinary certified steps
        // before swapping. If even that is impossible, refuse the equip: never teleport/hide it.
        public bool ExchangeReady {get;private set;}
        public System.Collections.IEnumerator PrepareExchange(string toolId){
            ExchangeReady=false;if(!BothPlaced || right==null)yield break;
            if(right.id==toolId){ExchangeReady=true;yield break;}
            var next=DemoToolShapes.Build(toolId);bool retracting=false;float elapsed=0;
            while(ready && elapsed<2.0f){
                var f=world.Snapshot();var candidate=solver.Step(next,right.pose,right.pose,f,Permit.None,0f);
                if(candidate.Safe){ExchangeReady=true;right.command=U(right.pose.Tip);right.filtered=right.command;yield break;}
                if(!retracting){retracting=true;right.filtered=U(right.pose.Tip);Patch(right.writer,null,right.filtered);Note("retracting visibly for safe swap to "+toolId);}
                right.command=U(right.pose.Port)+U(right.pose.Tip-right.pose.Port).normalized*.003f;
                elapsed+=Time.unscaledDeltaTime;yield return null;
            }
            if(ready){right.command=U(right.pose.Tip);right.filtered=right.command;Miss("out of reach: no collision-free swap to "+toolId+"; previous tool retained");}
        }
        void LateUpdate(){
            if(!ready || Time.frameCount==lastFrame)return; lastFrame=Time.frameCount;
            try{
                if(task==null||!task.Active||!task.PartsPaused)throw new InvalidOperationException("demo no longer owns the scene");
                world.Retracting=demoPart==1;var f=world.Snapshot();float dt=ReplayDeltaSeconds>0f && Application.isBatchMode && RepoPaths.HasFlag("-contactMatchedTape") ? ReplayDeltaSeconds : Time.unscaledDeltaTime;
                Vector3 lf,rf;Permit lp,rp;var l=Trial(left,f,dt,false,out lf,out lp);var r=Trial(right,f,dt,true,out rf,out rp);
                bool moved=body!=null && ((body.position-priorBody).sqrMagnitude>1e-16f || Math.Abs(Quaternion.Dot(body.rotation,priorRot))<.99999999 || body.rotation.x!=priorRot.x || body.rotation.y!=priorRot.y || body.rotation.z!=priorRot.z || body.rotation.w!=priorRot.w);
                if((!l.Safe||!r.Safe || (moved && left.patchBody==body && !Paired(left,l.Pose,lp,body.TransformPoint(left.localPatch),out _))) && moved){
                    // Body animation is a proposal too. Roll back BEFORE writing either hand; both are
                    // re-evaluated in the real restored world. Cameras do not enter tool kinematics.
                    body.SetPositionAndRotation(priorBody,priorRot);Physics.SyncTransforms();AnatomyRollbacks++;
                    if(left.patchBody==body)left.command=body.TransformPoint(left.localPatch);
                    f=world.Snapshot();l=Trial(left,f,dt,false,out lf,out lp);r=Trial(right,f,dt,true,out rf,out rp);Note("anatomy motion limited by finite-tool clearance/landmark reach");
                }
                if(!l.Safe||!r.Safe){var bad=!l.Safe?l:r;throw new InvalidOperationException((!l.Safe?left.id:right.id)+" "+bad.Status+" on "+world.Role(bad.ObstacleId)+" part="+bad.PartId+"; no validated pose");}
                Apply(left,l,lf,lp,false);Apply(right,r,rf,rp,true);world.Commit();if(body!=null){priorBody=body.position;priorRot=body.rotation;}
                if(l.Status!=ContactStatus.Clear||r.Status!=ContactStatus.Clear)LimitedFrames++;AppliedFrames++;
            }catch(Exception ex){LastFailure=ex.Message;ready=false;refuse?.Invoke(ex.Message);}
        }
        bool Current(Hand h){return BothPlaced&&h!=null&&h.placed&&h.frame.Safe&&Time.frameCount-lastFrame<=1 && h.writer!=null&&!h.writer.enabled && h.writer.gameObject.activeInHierarchy && (h.writer.transform.position-U(h.pose.Tip)).sqrMagnitude<1e-12f && Quaternion.Angle(h.writer.transform.rotation,U(h.pose.Rotation))<.05f;}
        public bool PairedAt(Behaviour w,Vector3 pos,string role,string landmark){
            Hand h=w==null?null:Find(w);var e=new DemoActionSurface.Evidence{Reason="no current accepted tool"};bool ok=Current(h)&&h.active.ObstacleId==world.Id(role) && Paired(h,h.pose,h.active,pos,out e);
            LastMark=landmark+": "+(ok?"opposed lands reached":"not shown — "+e.Reason);if(!ok)MissedMarks++;
            Debug.Log("[ContactCompare-mark] "+LastMark+" target="+Fmt(pos)+" drawn="+(h!=null?Fmt(h.writer.transform.position):"none")+" lands="+e.Lands+" gaps_mm="+(e.GapA*1000).ToString("F3",CultureInfo.InvariantCulture)+","+(e.GapB*1000).ToString("F3",CultureInfo.InvariantCulture)+" opposition="+e.Opposition.ToString("F3",CultureInfo.InvariantCulture));return ok;
        }
        public bool AtPatch(Behaviour w,Transform p,string mark,bool report=true){
            Hand h=w==null?null:Find(w);var trigger=p!=null?p.GetComponent<SphereCollider>():null;Vector3 pos=p!=null?p.position:Vector3.zero;
            bool ok=Current(h)&&h.id=="hook"&&trigger!=null&&trigger.enabled&&trigger.isTrigger&&trigger.gameObject.activeInHierarchy && DemoActionSurface.HookPatch(h.shape,h.pose,N(trigger.transform.TransformPoint(trigger.center)),trigger.radius*Mathf.Abs(trigger.transform.lossyScale.x));
            if(report){LastMark=mark+": "+(ok?"hook land reached authored trigger":"patch retained — hook out of reach");if(!ok)MissedMarks++;Debug.Log("[ContactCompare-mark] "+LastMark+" target="+Fmt(pos)+" drawn="+(h!=null?Fmt(h.writer.transform.position):"none"));}return ok;}
        public void Miss(string message){MissedMarks++;LastMark=message;Note(message);}
        void Note(string s){if(noted.Add(s))Debug.LogWarning("[ContactCompare] "+s);}
        public bool OwnsMesh(MeshFilter f,string role){return world.OwnsMesh(f,role);}
        public void Split(MeshFilter old,MeshFilter stump,string role){world.Split(old,stump,role);}
        public void SpecimenRemoved(){world.SpecimenRemoved=true;}
        public void ManualKeys(Camera cam,bool waiting){
            if(!waiting){Manual=false;manualOffset=Vector3.zero;return;}
            if(Input.GetKeyDown(KeyCode.J)){Manual=!Manual;manualOffset=Vector3.zero;}
            if(!Manual||cam==null||!Application.isFocused||right==null||!right.placed)return;
            float x=(Input.GetKey(KeyCode.RightArrow)?1:0)-(Input.GetKey(KeyCode.LeftArrow)?1:0),y=(Input.GetKey(KeyCode.UpArrow)?1:0)-(Input.GetKey(KeyCode.DownArrow)?1:0),z=(Input.GetKey(KeyCode.PageUp)?1:0)-(Input.GetKey(KeyCode.PageDown)?1:0);
            var d=cam.transform.right*x+cam.transform.up*y+U(right.pose.Tip-right.pose.Port).normalized*z;
            manualOffset=Vector3.ClampMagnitude(manualOffset+Vector3.ClampMagnitude(d,1)*.035f*Mathf.Min(Time.unscaledDeltaTime,solver.MaxSeconds),.045f);
        }
        public string Hud(){return string.Format(CultureInfo.InvariantCulture,"Finite contact · {0} · missed {1}{2}",Manual?"J: exit nudge; arrows / PgUp / PgDn":"J at pause: nudge right tool",MissedMarks,debug&&BothPlaced?"   L/R target error mm: "+(left.error*1000).ToString("F1",CultureInfo.InvariantCulture)+" / "+(right.error*1000).ToString("F1",CultureInfo.InvariantCulture)+"   limited "+LimitedFrames+" / "+AppliedFrames+"   holds "+HeldFrames+"   anatomy holds "+AnatomyRollbacks:"");}
        public void Release(){
            bool report=left!=null;ready=false;ToolModelLoader.ModelLoaded-=NewModel;
            foreach(var e in writers)if(e.Key!=null){TipBlocker.Forget(e.Key.transform);e.Key.enabled=e.Value;}
            writers.Clear();left=right=null;world=null;task=null;Manual=false;refuse=null;
            if(report)Debug.Log("[ContactCompare-summary] frames="+AppliedFrames+" limited="+LimitedFrames+" missed="+MissedMarks+" holds="+HeldFrames+" anatomyRollbacks="+AnatomyRollbacks+" failure="+(LastFailure??"none"));
        }
        void OnDestroy(){Release();}
    }
}
