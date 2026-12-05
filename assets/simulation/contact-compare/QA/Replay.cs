// Console adapter only: builds production engine source, never reads its depth/witness as oracle.
using System; using System.IO; using System.Collections.Generic; using System.Linq; using System.Numerics; using System.Text.Json; using System.Reflection; using System.Globalization; using Nych.ContactCompare; using Nych.ContactCompare.Demo;
class Replay {
 static Vector3 V(JsonElement a)=>new Vector3(a[0].GetSingle(),a[1].GetSingle(),a[2].GetSingle());
 static Quaternion Q(JsonElement a)=>new Quaternion(a[0].GetSingle(),a[1].GetSingle(),a[2].GetSingle(),a[3].GetSingle());
 static RigidPose Rig(JsonElement a)=>new RigidPose(V(a[0]),Q(a[1]));
 static int Main(string[] args){
  if(args[0]=="shapes"){var all=new Dictionary<string,object>();foreach(var k in new[]{"scissors","clip_applier","hook","grasper_L","full_grasper"}){var t=DemoToolShapes.Build(k=="full_grasper"?"grasper_L":k,k=="full_grasper");var ps=new List<object>();foreach(var i in Enumerable.Range(0,t.Count)){Part pp=t[i];float[] arr(Vector3 v)=>new[]{v.X,v.Y,v.Z};ps.Add(new {a=arr(pp.A),b=arr(pp.B),r=pp.Radius,id=pp.Id,land=pp.Land,h=arr(pp.Hinge),ang=pp.RadiansAtFullOpen});}all.Add(k,ps);}File.WriteAllText(args[1],JsonSerializer.Serialize(all));return 0;}
  var doc=JsonDocument.Parse(File.ReadAllText(args[0])).RootElement;string root=Path.GetDirectoryName(Path.GetFullPath(args[0]));var meshes=new Dictionary<string,ObstacleMesh>();
  foreach(var f in doc.GetProperty("meshes").EnumerateArray()){string n=f.GetString();using var br=new BinaryReader(File.OpenRead(Path.Combine(root,n+".bin")));int nv=br.ReadInt32(),nf=br.ReadInt32();var v=new Vector3[nv];var tri=new int[nf*3];for(int i=0;i<nv;i++)v[i]=new Vector3(br.ReadSingle(),br.ReadSingle(),br.ReadSingle());for(int i=0;i<tri.Length;i++)tri[i]=br.ReadInt32();meshes.Add(n,new ObstacleMesh(v,tri,true));}
  using var wr=new StreamWriter(args[1]);wr.WriteLine("trial,frame,kind,safe,status,slid,lim,qx,qy,qz,qw,insertion,jaw,tipx,tipy,tipz,path");
  foreach(var t in doc.GetProperty("trials").EnumerateArray()){
   var tk=t.GetProperty("tool").GetString();var shape=DemoToolShapes.Build(tk=="full_grasper"?"grasper_L":tk,tk=="full_grasper");var names=t.GetProperty("obstacles").EnumerateArray().Select(e=>e.GetString()).ToArray();var id=t.GetProperty("name").GetString();var port=V(t.GetProperty("port"));
   foreach(string mode in new[]{"filtered","raw_engine"}){
    // Counterfactual bypass: previous filter = current raw goal means zero filter lag, same production solver.
    var solver=new ContactSolver();var path=new MotionPath();Vector3 filter=default;
    int k=0;ToolPose from=default,neutral=default;Permit active=Permit.None;bool placed=false;var obs=new Obstacle[names.Length];var last=new RigidPose[names.Length];
    foreach(var f in t.GetProperty("frames").EnumerateArray()){
     float dt=f.GetProperty("dt").GetSingle();var raw=V(f.GetProperty("tip"));if(k==0)filter=raw;
     bool articulated=id.StartsWith("intent_");float jaw=f.GetProperty("jaw").GetSingle();
     for(int j=0;j<obs.Length;j++){var curr=Rig(f.GetProperty("obs")[j]);obs[j]=names[j]=="gallbladder" && t.TryGetProperty("pivot",out var pivot) && pivot.ValueKind==JsonValueKind.Array ? new Obstacle(j,meshes[names[j]],k==0?curr:last[j],curr,V(pivot)) : new Obstacle(j,meshes[names[j]],k==0?curr:last[j],curr);last[j]=curr;}
     var pp=f.GetProperty("permit");int oid=Array.IndexOf(names,pp[0].GetString());var desired=oid<0?Permit.None:new Permit(oid,V(pp[1]),pp[2].GetSingle(),pp[3].GetSingle());var used=desired;var prev=mode=="filtered"?filter:raw;Result r;string flag;Vector3 input;
     if(!articulated){
      var ev=DemoPoseDriver.Evaluate(solver,shape,obs,port,raw,prev,from,neutral,placed,false,active,desired,dt);r=ev.Result;used=ev.Used;input=ev.Filtered;flag=ev.LimitHold?"CheckedHold":(ev.SpawnRetracted?"SpawnRetracted":r.Status.ToString());
      // Same stateless solve again, collecting optional certified knots ONLY. This is never the collision oracle.
      if(r.Safe){var begin=placed?from:r.Pose;var end=(!placed||ev.LimitHold)?begin:DemoPoseDriver.Aim(port,input);
       if(placed && used.PatchRadius>0 && (used.ObstacleId!=desired.ObstacleId || used.Center!=desired.Center))end=neutral;
       var check=solver.Step(shape,begin,end,obs,used,dt,path);if(!check.Safe || Vector3.Distance(r.Pose.Tip,check.Pose.Tip)>1e-6f || Math.Abs(r.Pose.Jaw-check.Pose.Jaw)>1e-6f || Math.Abs(Quaternion.Dot(r.Pose.Rotation,check.Pose.Rotation))<.999999f)throw new Exception("cannot reconstruct accepted production sublegs " +id+" frame="+k);}
     }else{
      // Supplemental moving-jaw jig only: actual solver/shape, actual demo filter formula; scripted host deliberately never closes its jaws.
      input=PresentedCommand.Filter(prev,raw,dt,solver.MaxSeconds);var target=PresentedCommand.Aim(port,input,jaw);if(!placed){from=target;used=Permit.None;}r=solver.Step(shape,from,target,obs,used,dt,path);flag=r.Status.ToString();
     }
     if(r.Safe){placed=true;active=used;if(used.PatchRadius<=0)neutral=r.Pose;}
     if(r.Safe)filter=input;string knots="";if(r.Safe&&path.SegmentCount>1){var field=BindingFlags.Instance|BindingFlags.NonPublic;var poses=(ToolPose[])typeof(MotionPath).GetField("_poses",field).GetValue(path);var times=(double[])typeof(MotionPath).GetField("_time",field).GetValue(path);var buf=new List<string>();for(int u=1;u<path.SegmentCount;u++){var a=poses[u];buf.Add(FormattableString.Invariant($"{times[u]:R}:{a.Rotation.X:R}:{a.Rotation.Y:R}:{a.Rotation.Z:R}:{a.Rotation.W:R}:{a.Insertion:R}:{a.Jaw:R}"));}knots=string.Join("|",buf);}
     // Unsafe is NOT drawn or counted as a success. Last actually accepted state remains distinct.
     if(r.Safe)from=r.Pose;var q=from.Rotation;var x=from.Tip;wr.WriteLine(FormattableString.Invariant($"{id},{k},{mode},{r.Safe},{flag},{r.Slid},{r.RateLimited},{q.X:R},{q.Y:R},{q.Z:R},{q.W:R},{from.Insertion:R},{from.Jaw:R},{x.X:R},{x.Y:R},{x.Z:R},{knots}"));k++;
    }
   }
  }return 0;
 }
}
