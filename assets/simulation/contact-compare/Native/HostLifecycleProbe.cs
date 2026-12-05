// Editor-only, opt-in; run in a disposable staged project. No committed scene changes.
using System; using System.Collections.Generic; using System.IO; using System.Reflection;
using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine; using SurgSim;
[InitializeOnLoad] public static class HostLifecycleProbe
{
 const string Key="ContactCompare/HostLifecycleProbe"; const BindingFlags B=BindingFlags.NonPublic|BindingFlags.Instance;
 static DateTime started; static int stage,after,covered; static Vector3 cameraPos,toolPos,port;static Quaternion cameraRot; static bool ending,expectedFailure,sawMissing;static string error;
 [Serializable] class Receipt{public string editor,result,coverage,limitation;public int assertions;public bool expectedMissingColliderRefusal;}
 static string Phase(DemoFlow d)=>(string)typeof(DemoFlow).GetField("_phase",B).GetValue(d).ToString();
 static void Arm(){started=DateTime.UtcNow;EditorApplication.update-=Tick;EditorApplication.update+=Tick;Application.logMessageReceived-=OnLog;Application.logMessageReceived+=OnLog;}
 static HostLifecycleProbe(){if(SessionState.GetBool(Key,false))Arm();}
 public static void Run(){if(!Application.isBatchMode||Application.unityVersion!="6000.3.30f1")throw new InvalidOperationException("Run in a disposable Unity 6000.3.30f1 batch project.");EditorSceneManager.OpenScene("Assets/Scenes/PegTransfer.unity");SessionState.SetBool(Key,true);Arm();EditorApplication.EnterPlaymode();}
 static void OnLog(string message,string stack,LogType kind){if(kind!=LogType.Exception&&kind!=LogType.Error&&kind!=LogType.Assert)return;if(expectedFailure&&message.Contains("[ContactCompare-refused]")&&message.Contains("collider unavailable: liver")){sawMissing=true;return;}if(error==null)error=message;}
 static void Check(bool ok,string condition){if(!ok)throw new InvalidOperationException(condition);covered++;}
 static InstrumentBase Hook()=>InstrumentRack.Instance.Get("hook");
 static void StopHome(DemoFlow d){typeof(DemoFlow).GetMethod("Stop",B).Invoke(d,new object[]{true});}
 static void CheckRestored(DemoFlow d){Check(d.HomeShown&&!d.Chole.Active&&d.ComparisonContact==null,"did not restore Home");Check(d.Left.enabled,"left writer not restored");Check(!d.Chole.PartsPaused&&!d.Chole.enabled&&!d.DesktopInput.enabled&&!InstrumentRack.Instance.enabled,"Home lost lock or stale parts pause");Check(!TelemetryHub.Instance.TaskRunning,"scoring/session opened");Check(GameObject.Find("DemoClip")==null&&GameObject.Find("DemoStump_cystic_duct")==null&&GameObject.Find("DemoStump_cystic_artery")==null,"stale illustrated artifact");}
 static void Tick(){if(ending||!SessionState.GetBool(Key,false))return;try{
  if((DateTime.UtcNow-started).TotalMinutes>8)throw new TimeoutException("Timeout in lifecycle stage "+stage);if(error!=null)throw new Exception(error);if(!EditorApplication.isPlaying||!Application.isPlaying)return;EditorApplication.QueuePlayerLoopUpdate();if(Time.frameCount<4||Time.frameCount==after)return;
  var d=UnityEngine.Object.FindAnyObjectByType<DemoFlow>();if(!d)return;
  switch(stage){case 0:Check(!RepoPaths.HasFlag("-stockDemoContact"),"start in finite mode");d.Simulate();stage++;break;
   case 1:if(!d.WaitingForNext)return;var h=d.ComparisonContact;Check(h!=null&&h.BothPlaced&&h.AppliedFrames>0,"not both certified and drawn");Check(!d.Left.enabled&&!Hook().enabled&&!d.DesktopInput.enabled&&!d.Chole.enabled&&!InstrumentRack.Instance.enabled&&d.Chole.PartsPaused,"double writer/input not paused");Check(Hook().gameObject.activeInHierarchy&&d.Left.gameObject.activeInHierarchy&&!d.Right.gameObject.activeInHierarchy,"unexpected visible tool");toolPos=Hook().transform.position;port=Hook().Pivot;cameraPos=d.Cam.transform.position;cameraRot=d.Cam.transform.rotation;d.Cam.transform.SetPositionAndRotation(cameraPos+new Vector3(.02f,.035f,-.011f),Quaternion.Euler(13,11,6)*cameraRot);after=Time.frameCount;stage++;break;
   case 2:Check(Vector3.Distance(toolPos,Hook().transform.position)<.0001f&&port==Hook().Pivot,"camera changed tool/port");d.Cam.transform.SetPositionAndRotation(cameraPos,cameraRot);var original=d.Chole.Scene.Case.Find("liver").GetComponentInChildren<MeshCollider>();Check(original!=null&&original.enabled,"cannot inject real liver-collider outage");expectedFailure=true;original.enabled=false;after=Time.frameCount;stage++;break;
   case 3:if(!d.HomeShown)return;Check(sawMissing,"missing collider silently bypassed");expectedFailure=false;CheckRestored(d);d.Simulate();Check(Phase(d)=="Loading","async load not reserved");d.enabled=false;d.enabled=true;after=Time.frameCount;stage++;break;
   case 4:if(!d.HomeShown)return;CheckRestored(d);d.Simulate();stage++;break;
   case 5:if(!d.WaitingForNext)return;Check(d.ComparisonContact!=null&&d.ComparisonContact.MissedMarks==0&&d.ComparisonContact.BothPlaced,"fresh launch did not reinitialize contact");StopHome(d);after=Time.frameCount;stage++;break;
   case 6:CheckRestored(d);typeof(DemoFlow).GetField("_stock",B).SetValue(d,true);d.Simulate();stage++;break;
   case 7:if(!d.WaitingForNext)return;Check(d.ComparisonContact==null&&d.Left.enabled&&d.Chole.PartsPaused,"stock opt-out still has contact binding or missing original writer");StopHome(d);after=Time.frameCount;stage++;break;
   case 8:CheckRestored(d);End(true,"passed");break;}
 }catch(Exception e){End(false,e.ToString());}}
 static void End(bool ok,string result){if(ending)return;ending=true;SessionState.EraseBool(Key);var receipt=new Receipt{editor=Application.unityVersion,result=result,assertions=covered,expectedMissingColliderRefusal=sawMissing,coverage="real Home.Simulate, both drawn transforms, active writer ownership, camera-only motion, forced missing liver collider fail-closed, asynchronous cancel, reentry, Escape's actual Stop routine and stock A/B",limitation="no physical key injection, user input latency or visual inspection; compare five-phase smoke and replay separately"};try{File.WriteAllText(Path.Combine(Directory.GetParent(Application.dataPath).Parent.FullName,"native-lifecycle.json"),JsonUtility.ToJson(receipt,true));}finally{EditorApplication.Exit(ok?0:1);}}
}
