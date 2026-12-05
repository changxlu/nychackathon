// Headless regression of the *production* command/pose decision and #188 desired schedule.
// NOT a Unity GameObject/PhysX/native renderer or a replacement for the Play Mode gate.
using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Numerics; using System.Text.Json;
using Nych.ContactCompare; using Nych.ContactCompare.Demo;
class HostReplay {
 static Vector3 V(JsonElement x)=>new Vector3(x[0].GetSingle(),x[1].GetSingle(),x[2].GetSingle());
 static void Check(bool b,string why){if(!b)throw new Exception(why);} static float E(float t){t=Math.Clamp(t,0,1);return t*t*(3-2*t);}
 class H {public string id; public ToolShape shape;public ToolPose pose,neutral;public Vector3 filtered,raw,port;public Permit active,desired;public bool placed,exchange;public float maxErr;}
 readonly ContactSolver solver=new ContactSolver();JsonElement d;string[] names;ObstacleMesh[] solids;DemoActionSurface[] actions;Obstacle[] f;H l,r;RigidPose gb=RigidPose.Identity;int hz,n,miss,at,roll,held,startRet,exch;bool spike;float maxDt;string phase;Vector3 neck,axis,fundus;float deg;List<object> marks=new List<object>(); HashSet<string> ids=new HashSet<string>();
 public static void Main(string[] a){ActionRegressions();var m=new List<object>();foreach(int hz in new[]{30,60,90,-60})m.Add(new HostReplay().Run(a[0],a[1],hz));Console.WriteLine(JsonSerializer.Serialize(m,new JsonSerializerOptions{WriteIndented=true}));}
 object Run(string trace,string dir,int rate){d=JsonDocument.Parse(File.ReadAllText(trace)).RootElement;hz=Math.Abs(rate);spike=rate<0;names=new[]{"liver","gallbladder","cystic_duct","cystic_artery","common_bile_duct","common_hepatic_duct","right_hepatic_artery"};solids=new ObstacleMesh[names.Length];actions=new DemoActionSurface[names.Length];f=new Obstacle[names.Length];for(int j=0;j<names.Length;j++){
 using var br=new BinaryReader(File.OpenRead(Path.Combine(dir,names[j]+".bin")));int nv=br.ReadInt32(),nf=br.ReadInt32();var v=new Vector3[nv];var tri=new int[nf*3];for(int i=0;i<nv;i++)v[i]=new Vector3(br.ReadSingle(),br.ReadSingle(),br.ReadSingle());for(int i=0;i<tri.Length;i++)tri[i]=br.ReadInt32();solids[j]=new ObstacleMesh(v,tri,true);if(j>=1 && j<=3)actions[j]=new DemoActionSurface(v,tri);}
 Vector3 D(string k)=>V(d.GetProperty(k));neck=D("neck_pivot");axis=D("turn_axis");fundus=D("fundus");deg=d.GetProperty("turn_deg").GetSingle();l=new H{id="grasper_L",shape=DemoToolShapes.Build("grasper_L",true),port=D("port_left"),raw=D("home_left"),filtered=D("home_left")};r=new H{id="hook",shape=DemoToolShapes.Build("hook"),port=D("port_right"),raw=D("home_right"),filtered=D("home_right")};
 phase="intro"; Hold(.25f);phase="1/retract";l.desired=P("gallbladder",fundus);Move(l,fundus,2);Hold(.5f);bool grab=Mark(l,fundus,"fundus");Check(!grab,"a near tip alone must not rotate the fundus");
 if(grab){Vector3 local=fundus;FrameLoop(3.5f,(t,dt)=>{var q=Quaternion.CreateFromAxisAngle(axis,E(t)*deg*(float)Math.PI/180f);var goal=new RigidPose(neck-Vector3.Transform(neck,q),q);l.raw=Transform(local,goal);l.desired=P("gallbladder",l.raw);Tick(dt,goal,true);});}else l.desired=Permit.None;
 phase="2/clear";foreach(var mark in d.GetProperty("patches").EnumerateArray()){string role=mark.GetProperty("role").GetString();Vector3 to=mark.TryGetProperty("rest",out var rest)?Transform(V(rest),gb):V(mark.GetProperty("target"));r.desired=P(role,to);Move(r,to,1);Hold(1f/hz);if(Mark(r,to,mark.GetProperty("name").GetString()))Hold(.7f);}
 r.desired=Permit.None;Move(r,D("home_right"),1.2f);phase="3/camera";Hold(6.5f);
 phase="4/clip";Swap("clip_applier");int clips=0;foreach(var m in d.GetProperty("clips").EnumerateArray()){string role=m.GetProperty("role").GetString();var to=V(m.GetProperty("pos"));r.desired=P(role,to);Move(r,to,1.3f);Hold(.35f);if(Mark(r,to,"clip/"+role))clips++;Hold(.35f);}r.desired=Permit.None;Move(r,D("home_right"),1.2f);
 phase="5/divide";Swap("scissors");int cuts=0;foreach(var m in d.GetProperty("cuts").EnumerateArray()){string role=m.GetProperty("role").GetString();var to=V(m.GetProperty("pos"));r.desired=P(role,to);Move(r,to,1.6f);Hold(.5f);if(Mark(r,to,"cut/"+role))cuts++;Hold(.6f);}r.desired=Permit.None;Move(r,D("home_right"),1.2f);
 Check(clips==0&&cuts==0,"original-port clip/cut may not claim success");Check(ids.SetEquals(new[]{"grasper_L","hook","clip_applier","scissors"}),"all real tools exercised");Check(maxDt>=1f/hz,"clock");
 return new{hz,spike,frames=n,maxDt,geometry=names,source="managed reconstruction through production DemoPoseDriver, not native Unity",liveToolIds=ids.OrderBy(x=>x).ToArray(),initialRetracted=startRet,exchanges=exch,anatomyRollbacks=roll,limitHolds=held,marksReached=at,marksMissed=miss,clipIllustrations=clips,cutIllustrations=cuts,specimenRetained=true,leftMaxGoalErrorMm=l.maxErr*1000,rightMaxGoalErrorMm=r.maxErr*1000,marks};}
 static Vector3 Transform(Vector3 p,RigidPose rig)=>rig.Position+Vector3.Transform(p,rig.Rotation);
 Permit P(string role,Vector3 goal)=>new Permit(1+Array.IndexOf(names,role),goal,DemoToolShapes.PatchRadius,DemoToolShapes.Allowance);
 void FrameLoop(float dur,Action<float,float> step){float t=0;while(t+1e-6f<dur){float dt=spike && n==211?.115f:1f/hz;dt=Math.Min(dur-t,dt);step(t/dur,dt);t+=dt;}}
 void Move(H h,Vector3 dest,float dur){var from=h.raw;FrameLoop(dur,(t,dt)=>{h.raw=Vector3.Lerp(from,dest,E(t));Tick(dt,gb,false);});h.raw=dest;}
 void Hold(float dur){FrameLoop(dur,(t,dt)=>Tick(dt,gb,false));}
 bool Mark(H h,Vector3 dest,string id){float mm=Vector3.Distance(h.pose.Tip,dest)*1000;string why="hook outside authored trigger";int j=Array.IndexOf(names,id=="fundus"?"gallbladder":id.Split('/').Last());bool hit;
 if(h.id=="hook")hit=DemoActionSurface.HookPatch(h.shape,h.pose,dest,.006f);else {Check(j>=0,"unrecognised action "+id);hit=actions[j].Paired(h.shape,h.pose,j==1?gb:RigidPose.Identity,dest,out var e);why=e.Reason;}
 if(hit)at++;else miss++;marks.Add(new{phase,id,mm,reached=hit,reason=why});return hit;}
 void Snap(RigidPose next,bool arc){for(int j=0;j<f.Length;j++){var a=j==1?gb:RigidPose.Identity;var b=j==1?next:RigidPose.Identity;f[j]=arc&&j==1?new Obstacle(j+1,solids[j],a,b,neck):new Obstacle(j+1,solids[j],a,b);}}
 DemoPoseDriver.Tick Trial(H h,float dt)=>DemoPoseDriver.Evaluate(solver,h.shape,f,h.port,h.raw,h.filtered,h.pose,h.neutral,h.placed,h.exchange,h.active,h.desired,dt);
 void Tick(float dt,RigidPose next,bool arc){Snap(next,arc);var a=Trial(l,dt);var b=Trial(r,dt);
 if(arc && (!a.Result.Safe||!b.Result.Safe||!actions[1].Paired(l.shape,a.Result.Pose,next,l.raw,out _))){roll++;next=gb;l.raw=Transform(fundus,next);l.desired=P("gallbladder",l.raw);Snap(next,arc);a=Trial(l,dt);b=Trial(r,dt);}
 void Commit(H h,DemoPoseDriver.Tick t){Check(t.Result.Safe,$"{phase} {h.id} frame {n}: no safe pose {t.Result.Status} {t.Result.ObstacleId}/{t.Result.PartId}");h.pose=t.Result.Pose;Check(h.pose.Port==h.port,"port");Check(h.pose.Jaw==1,"unrequested action");if(t.Used.PatchRadius==0)h.neutral=h.pose;h.active=t.Used;h.filtered=t.Filtered;h.placed=true;h.exchange=false;ids.Add(h.id);if(t.LimitHold)held++;if(t.SpawnRetracted)startRet++;h.maxErr=Math.Max(h.maxErr,Vector3.Distance(h.pose.Tip,h.raw));}
 Commit(l,a);Commit(r,b);gb=next;n++;maxDt=Math.Max(maxDt,dt);}
 static void ActionRegressions(){
   const float r=.0018f;var v=new Vector3[]{new Vector3(-r,-.006f,-.006f),new Vector3(-r,-.006f,.006f),new Vector3(-r,.006f,.006f),new Vector3(-r,.006f,-.006f),new Vector3(r,-.006f,-.006f),new Vector3(r,-.006f,.006f),new Vector3(r,.006f,.006f),new Vector3(r,.006f,-.006f)};
   var ix=new[]{0,1,2,0,2,3,4,7,6,4,6,5,0,4,5,0,5,1,3,2,6,3,6,7,1,5,6,1,6,2,0,3,7,0,7,4};
   Part Land(float x,int id)=>new Part(new Vector3(x,0,-.001f),new Vector3(x,0,.001f),.001f,id,true);
   var S=new DemoActionSurface(v,ix);var shape=new ToolShape(new[]{Land(-.003f,11),Land(.003f,21)});var mesh=new ObstacleMesh(v,ix,true);var pose=new ToolPose(new Vector3(0,0,-.1f),Quaternion.Identity,.1f,1);var scene=new[]{new Obstacle(1,mesh,RigidPose.Identity,RigidPose.Identity)};var permit=new Permit(1,Vector3.Zero,.006f,.0006f);var solver=new ContactSolver();var accepted=solver.Step(shape,pose,pose,scene,permit,0);Check(accepted.Safe,"paired fixture physical exclusion");
   Check(S.Paired(shape,accepted.Pose,RigidPose.Identity,Vector3.Zero,out var good)&&good.Lands==2&&good.Opposition<-.99f,"genuine opposed contact");
   DemoActionSurface Face(float x,float y){var vertices=new[]{new Vector3(x,y-.003f,-.003f),new Vector3(x,y+.003f,-.003f),new Vector3(x,y+.003f,.003f),new Vector3(x,y-.003f,.003f)};return new DemoActionSurface(vertices,new[]{0,1,2,0,2,3});}
   Check(DemoActionSurface.MaterialPair(Face(-.002f,0),Face(.002f,0),accepted.Pose,good),"two actual material faces required");
   Check(!DemoActionSurface.MaterialPair(Face(-.002f,0),Face(-.002f,0),accepted.Pose,good),"two identical jaw sides must reject");
   Check(!DemoActionSurface.MaterialPair(Face(-.002f,.010f),Face(.002f,0),accepted.Pose,good),"capsule over an empty window must reject");
   Check(!S.Paired(new ToolShape(new[]{Land(.003f,11),Land(.0032f,21)}),pose,RigidPose.Identity,Vector3.Zero,out _),"same side false success");
   Check(!S.Paired(new ToolShape(new[]{Land(.003f,11)}),pose,RigidPose.Identity,Vector3.Zero,out _),"one land false success");
   Check(!S.Paired(shape,pose,RigidPose.Identity,new Vector3(0,.011f,0),out _),"far mark false success");
   var hook=DemoToolShapes.Build("hook");Check(DemoActionSurface.HookPatch(hook,pose,pose.Tip,.006f)&&!DemoActionSurface.HookPatch(hook,pose,pose.Tip+new Vector3(.009f,0,0),.006f),"hook patch retention");
   bool Refuses(Action step){try{step();return false;}catch(ArgumentException){return true;}}
   Check(Refuses(()=>DemoPoseDriver.Evaluate(solver,shape,Array.Empty<Obstacle>(),pose.Port,pose.Tip,pose.Tip,pose,pose,true,false,permit,permit,.016f)),"no geometry cannot draw");
   Check(Refuses(()=>DemoPoseDriver.Evaluate(solver,shape,scene,pose.Port+Vector3.UnitX,pose.Tip,pose.Tip,pose,pose,true,false,permit,permit,.016f)),"port must not move");
   Check(Refuses(()=>DemoPoseDriver.Evaluate(solver,shape,scene,pose.Port,pose.Tip,pose.Tip,pose,pose,true,false,permit,permit,float.NaN)),"nonfinite tick");
   Console.Error.WriteLine("PASS 12 focused gates: actual material pair; duplicate jaw; empty window; solver-accepted fixture; opposed contacts; same-side; one-land; far mark; hook trigger; absent field; changed port; nonfinite clock.");}
 void Swap(string id){var next=DemoToolShapes.Build(id);bool ok=false;for(int i=0;i<2*hz;i++){Snap(gb,false);if(solver.Step(next,r.pose,r.pose,f,Permit.None,0).Safe){ok=true;break;}if(i==0){r.filtered=r.pose.Tip;r.desired=Permit.None;}r.raw=r.port+Vector3.Normalize(r.pose.Tip-r.port)*.003f;Tick(1f/hz,gb,false);}Check(ok,"could not safely swap "+id);r.id=id;r.shape=next;r.raw=r.filtered=r.pose.Tip;r.desired=r.active=Permit.None;r.exchange=true;r.placed=false;exch++;Tick(1f/hz,gb,false);}
}
