// Mounted only in the new staging project's Assets/Editor. No scene, task, or score edits.
using System;
using System.IO;
using System.Collections;
using System.Reflection;
using SurgSim;
using SurgSim.Room;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class ContactCompareAcceptance
{
    const string Key = "ContactCompareAcceptance/active";
    const BindingFlags InstancePrivate = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly FieldInfo State = typeof(DemoFlow).GetField("_phase", InstancePrivate);
    static readonly MethodInfo Play = typeof(DemoFlow).GetMethod("Play", InstancePrivate);
    static readonly MethodInfo RunRoutine = typeof(DemoFlow).GetMethod("Run", InstancePrivate);
    static bool started, ending, probeStarted;
    static bool RequireReach { get { return RepoPaths.HasFlag("-contactRequireReach"); } }
    static int sent;
    static string lastError;
    static DateTime since;

    [Serializable] class Receipt
    {
        public bool passed;
        public string stage, mode, editor, reason, caseId;
        public int phaseCount, triangles, structureCount, tapeRows, appliedContactFrames, missedMarks, anatomyRollbacks;
        public string inputHash, sceneHash, initialPose;
        public bool roomPlaced, taskRunning, sessionOpened, reachChecked, reachedAllAuthoredMarks;
    }

    static ContactCompareAcceptance()
    {
        if (!SessionState.GetBool(Key, false)) return;
        since = DateTime.UtcNow;
        Application.logMessageReceived += OnLog;
        EditorApplication.update += Tick;
    }

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Use only in the disposable batch project.");
        if (Application.unityVersion != "6000.3.30f1") { Debug.LogError("Wrong Editor version: " + Application.unityVersion); EditorApplication.Exit(2); return; }
        EditorSceneManager.OpenScene("Assets/Scenes/PegTransfer.unity");
        SessionState.SetBool(Key, true);
        since = DateTime.UtcNow;
        // Install here as well: projects may skip domain reload on Play.
        EditorApplication.update -= Tick; EditorApplication.update += Tick;
        Application.logMessageReceived -= OnLog; Application.logMessageReceived += OnLog;
        EditorApplication.EnterPlaymode();
    }

    static void OnLog(string message, string stack, LogType kind)
    {
        if (lastError == null && (kind == LogType.Exception || kind == LogType.Error || kind == LogType.Assert)) lastError = message;
    }

    static void Tick()
    {
        if (ending || !SessionState.GetBool(Key, false)) return;
        DemoFlow demo = null;
        try
        {
            if ((DateTime.UtcNow - since).TotalMinutes > 8) { End(null,false,"Timed out waiting for native scene/phase."); return; }
            if (!EditorApplication.isPlaying || !Application.isPlaying) return;
            EditorApplication.QueuePlayerLoopUpdate();
            demo = UnityEngine.Object.FindAnyObjectByType<DemoFlow>();
            if (TelemetryHub.Instance != null && !string.IsNullOrEmpty(TelemetryHub.Instance.SessionId)) { End(demo,false,"Unexpected session opened in unscored demo (including any fallback writer)."); return; }
            if (lastError != null) { End(demo,false,lastError); return; }
            if (demo == null || Time.frameCount < 3) return;
            if (State == null || Play == null || RunRoutine == null) { End(demo,false,"Pinned native harness methods not found."); return; }
            if (!started) { started = true; demo.Simulate(); return; }
            string phase = State.GetValue(demo).ToString();
            if (phase == "Home" || phase == "Off" || (TelemetryHub.Instance != null && TelemetryHub.Instance.TaskRunning)) { End(demo,false,"Unexpected phase or scored task: " + phase); return; }
            if (phase != "Waiting" && phase != "Finished") return;
            var scene = demo.Chole != null ? demo.Chole.Scene : null;
            if (scene == null || scene.Case == null || scene.Case.CaseId != "case_001" || !scene.Case.Loaded || scene.Case.Triangles <= 0 || scene.Case.Structures.Count != 12 || !demo.Chole.PartsPaused) { End(demo,false,"Missing pinned originals, incomplete case or unpaused task."); return; }
            var stage = SiteRoomStage.Instance;
            if (stage == null || stage.SiteId != "charite_or" || stage.Error != null || !stage.Placed.ContainsKey(scene.Case) || stage.Placed[scene.Case] == null) { End(demo,false,"Charité room not placed."); return; }
            if (RepoPaths.HasFlag("-contactMatchedTape")) {
                if (ContactMatchedTape.Complete) { End(demo,true,"Matched inputs through the actual production pose writers; compare two receipts before interpreting pose metrics."); return; }
                if (!probeStarted) { probeStarted=true; demo.StartCoroutine(ContactMatchedTape.Sample(demo)); }
                return;
            }
            if (!RepoPaths.HasFlag("-stockDemoContact")) {
                var host=UnityEngine.Object.FindAnyObjectByType<DemoContactHost>();
                if (host == null || !host.BothPlaced || host.AppliedFrames <= 0 || host.LastFailure!=null) { End(demo,false,"Finite production host not placed/active at phase boundary."); return; }
            }
            if (phase == "Finished") {
                bool five=demo.PartsDone==5 && sent==5;
                End(demo, five && (!RequireReach || (demo.ComparisonContact!=null && demo.ComparisonContact.MissedMarks==0 && demo.ComparisonContact.LastFailure==null)),RequireReach?"Strict five-part finite reach gate: any missed mark, rejected fixture or absent hand is a failure; no clinical claim.":"Five-part playback smoke only; see missedMarks. Not a task-reach or collision-clearance pass."); return;
            }
            if (demo.PartsDone != sent || sent >= 5) { End(demo,false,"Skipped, repeated or out-of-order part."); return; }
            // The exact Run(Play(PartsDone)) call made by the real Space-key handler; no synthetic tool motion.
            var part = (IEnumerator)Play.Invoke(demo,new object[]{sent++});
            RunRoutine.Invoke(demo,new object[]{part});
        }
        catch (Exception ex) { End(demo,false,ex.ToString()); }
    }

    static void End(DemoFlow demo,bool ok,string reason)
    {
        if (ending) return;
        ending = true; SessionState.EraseBool(Key);
        var scene = demo != null && demo.Chole != null ? demo.Chole.Scene : null;
        var c = scene != null ? scene.Case : null;
        var host=UnityEngine.Object.FindAnyObjectByType<DemoContactHost>();
        var rec = new Receipt { passed=ok, stage=RepoPaths.HasFlag("-contactMatchedTape")?"native neutral case_001 matched input":"native five-part launch smoke only", reason=reason, editor=Application.unityVersion,
            reachChecked=RequireReach,reachedAllAuthoredMarks=RequireReach && ok && host!=null && host.MissedMarks==0,
            initialPose=ContactMatchedTape.InitialPose,tapeRows=ContactMatchedTape.Rows,inputHash=ContactMatchedTape.InputHash,sceneHash=ContactMatchedTape.SceneHash,
            appliedContactFrames=host!=null?host.AppliedFrames:0,missedMarks=host!=null?host.MissedMarks:0,anatomyRollbacks=host!=null?host.AnatomyRollbacks:0,
            mode=RepoPaths.HasFlag("-stockDemoContact")?"stock":"finite", phaseCount=demo==null ? 0 : demo.PartsDone,
            caseId=c==null?null:c.CaseId, triangles=c==null?0:c.Triangles, structureCount=c==null?0:c.Structures.Count,
            roomPlaced=SiteRoomStage.Instance!=null && SiteRoomStage.Instance.Placed.Count>0,
            sessionOpened=TelemetryHub.Instance!=null && !string.IsNullOrEmpty(TelemetryHub.Instance.SessionId),taskRunning=TelemetryHub.Instance!=null && TelemetryHub.Instance.TaskRunning };
        try { string p=Path.Combine(Directory.GetParent(Application.dataPath).Parent.FullName,"native-smoke.json"); File.WriteAllText(p,JsonUtility.ToJson(rec,true)); }
        finally { EditorApplication.Exit(ok?0:1); }
    }
}
