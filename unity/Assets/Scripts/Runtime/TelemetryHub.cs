using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Single owner of the telemetry stream (Contract 2) and the two-way socket (Contract 4).
    /// Every line goes to sessions/&lt;session_id&gt;.jsonl and then to WsServer.Broadcast, in that order.
    ///
    /// Clock: t is UNSCALED real time (Time.unscaledTimeAsDouble) since task_start. It keeps
    /// advancing if an overlay command pauses physics through Time.timeScale, so a learner
    /// cannot stall the clock and the recorded stream matches wall-clock playback.
    ///
    /// The clock is read once per frame, here in Update (this script runs before the others).
    /// Every line written until the next frame carries that value, so t never decreases in the
    /// file, whatever phase of the frame an event comes from (physics callbacks report an older
    /// clock than the frame that already wrote its pose lines).
    ///
    /// Events are only recorded while a task is running (t is undefined otherwise).
    /// </summary>
    [DefaultExecutionOrder(-100)] // pose lines for a frame are written before that frame's events
    public class TelemetryHub : MonoBehaviour
    {
        public const int Port = 8765;

        /// <summary>
        /// Port the server listens on: 8765 (AGENTS.md 4.11) unless the command line has -wsPort N.
        /// The switch exists only so a test editor can run beside another one on the same machine;
        /// the demo and every other owner always use 8765.
        /// </summary>
        public static int ListenPort
        {
            get
            {
                int port;
                string arg = RepoPaths.Arg("-wsPort");
                if (arg != null && int.TryParse(arg, System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out port) && port > 0 && port < 65536)
                    return port;
                return Port;
            }
        }
        public const double PoseHz = 30.0;
        const string UserId = "u_01";

        public static TelemetryHub Instance;

        /// <summary>Raw JSON received from a socket client, raised on the main thread.</summary>
        public event Action<string> CommandReceived;

        public bool TaskRunning { get; private set; }

        /// <summary>Seconds since task_start as of the current frame. Holds the final value after the task ends.</summary>
        public double TaskTime
        {
            get { return TaskRunning ? _clock : _lastTaskTime; }
        }

        public string SessionId { get; private set; }
        public string SessionPath { get; private set; }

        /// <summary>Header line of the latest session, or null. A client that connects mid-session does not receive it.</summary>
        public string HeaderLine { get; private set; }

        public int ClientCount { get { try { return _ws != null ? _ws.ClientCount : 0; } catch { return 0; } } }

        readonly List<ITelemetryTool> _tools = new List<ITelemetryTool>();
        WsServer _ws;
        SessionWriter _writer;
        double _t0;
        double _clock;        // seconds since task_start, refreshed once per frame, never decreases
        double _lastTaskTime;
        long _poseTick;       // next pose line is at t = _poseTick / 30
        bool _talkOpen;       // a talk_start was written and its talk_end was not yet
        string _lastSessionId;
        bool _poseErrorLogged;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
            try
            {
                _ws = new WsServer(ListenPort);
                _ws.Start();
            }
            catch (Exception e)
            {
                if (_ws != null) { try { _ws.Dispose(); } catch { } }
                _ws = null;
                Debug.LogError("[TelemetryHub] WebSocket server failed to start on port " + ListenPort +
                               " (already in use?). Telemetry goes to the session file only. " + e.Message);
            }
        }

        public void RegisterTool(ITelemetryTool tool)
        {
            if (tool == null || _tools.Contains(tool)) return;
            string id = tool.ToolId;
            if (!Ids.IsValidTool(id))
            {
                Debug.LogError("[TelemetryHub] tool ID not in AGENTS.md 2.3, tool not registered: " + id);
                return;
            }
            for (int i = 0; i < _tools.Count; i++)
            {
                if (!IsDestroyed(_tools[i]) && _tools[i].ToolId == id)
                {
                    Debug.LogError("[TelemetryHub] tool ID registered twice, second one ignored: " + id);
                    return;
                }
            }
            _tools.Add(tool);
        }

        public void UnregisterTool(ITelemetryTool tool)
        {
            if (tool != null) _tools.Remove(tool);
        }

        /// <summary>
        /// Opens a new session file, writes the header line and task_start at t = 0.
        /// mode must be "practice" or "assessed". Never throws.
        /// </summary>
        public void BeginTask(string taskId, string caseId, string mode)
        {
            try
            {
                if (TaskRunning) AbortTask();

                if (mode != Ids.ModePractice && mode != Ids.ModeAssessed)
                {
                    Debug.LogError("[TelemetryHub] mode must be 'practice' or 'assessed', got '" + mode + "'. Recording as practice.");
                    mode = Ids.ModePractice;
                }
                if (string.IsNullOrEmpty(caseId))
                    Debug.LogError("[TelemetryHub] case_id is empty; box-trainer tasks use \"case_000\".");

                string primary = RepoPaths.SessionsDir;
                string fallback = Path.Combine(Application.persistentDataPath, "sessions");
                SessionId = NewSessionId(primary, fallback);
                SessionPath = null;
                _writer = OpenWriter(primary, SessionId);
                if (_writer == null && fallback != primary) _writer = OpenWriter(fallback, SessionId);
                if (_writer != null) { try { SessionPath = _writer.Path; } catch { } }
                else Debug.LogError("[TelemetryHub] no session file could be opened; this session goes to the socket only.");

                _t0 = Time.unscaledTimeAsDouble;
                _clock = 0.0;
                _poseTick = 0;
                _talkOpen = false;
                _poseErrorLogged = false;
                TaskRunning = true;

                HeaderLine = TelemetryLines.Header(SessionId, UserId, taskId, caseId, mode);
                Emit(HeaderLine);
                Emit(TelemetryLines.Event(0.0, Ids.TaskStart, null));
                Debug.Log("[TelemetryHub] session " + SessionId + " -> " + (SessionPath ?? "(no file)"));
            }
            catch (Exception e)
            {
                Debug.LogError("[TelemetryHub] BeginTask failed: " + e);
            }
        }

        /// <summary>Normal completion: writes task_end, then closes the session file.</summary>
        public void EndTask()
        {
            if (!TaskRunning) return;
            try
            {
                CloseTalk();
                Emit(TelemetryLines.Event(_clock, Ids.TaskEnd, null));
            }
            catch (Exception e)
            {
                Debug.LogError("[TelemetryHub] EndTask failed: " + e);
            }
            CloseSession();
        }

        /// <summary>Restart or quit mid-task: closes the session file WITHOUT task_end, so the record stays truthful.</summary>
        public void AbortTask()
        {
            if (!TaskRunning) return;
            try { CloseTalk(); } // a client that received talk_start must also get talk_end
            catch (Exception e) { Debug.LogError("[TelemetryHub] AbortTask failed: " + e); }
            CloseSession();
        }

        /// <summary>
        /// Writes an event line now. The event must be in the closed vocabulary (AGENTS.md 2.3).
        /// task_start, task_end and overlay_answer have their own methods and are refused here.
        /// Ignored while no task is running. Never throws.
        /// </summary>
        public void LogEvent(string evt, string toolOrNull = null)
        {
            try
            {
                if (string.IsNullOrEmpty(evt)) return;
                if (!TaskRunning)
                {
                    if (evt == Ids.TalkStart)
                        Debug.Log("[TelemetryHub] talk_start not sent: no task is running, so t is undefined (Contract 2).");
                    return;
                }
                if (evt == Ids.TaskStart || evt == Ids.TaskEnd || evt == Ids.OverlayAnswer)
                {
                    Debug.LogError("[TelemetryHub] '" + evt + "' is written by BeginTask / EndTask / LogOverlayAnswer, not LogEvent.");
                    return;
                }
                if (!Ids.IsValidEvent(evt))
                {
                    Debug.LogError("[TelemetryHub] event not in the closed vocabulary, not written: " + evt);
                    return;
                }
                if (toolOrNull != null && !Ids.IsValidTool(toolOrNull))
                {
                    Debug.LogError("[TelemetryHub] unknown tool ID '" + toolOrNull + "' on event " + evt + "; written without tool.");
                    toolOrNull = null;
                }

                // Keep talk_start / talk_end strictly paired inside one session.
                if (evt == Ids.TalkStart)
                {
                    if (_talkOpen) return;
                    _talkOpen = true;
                }
                else if (evt == Ids.TalkEnd)
                {
                    if (!_talkOpen) return; // its talk_start came before task_start and was never sent
                    _talkOpen = false;
                }

                Emit(TelemetryLines.Event(_clock, evt, toolOrNull));
            }
            catch (Exception e)
            {
                Debug.LogError("[TelemetryHub] LogEvent failed: " + e);
            }
        }

        /// <summary>Push-to-talk button state from the overlay: true = talk_start, false = talk_end.</summary>
        public void LogTalk(bool down)
        {
            LogEvent(down ? Ids.TalkStart : Ids.TalkEnd);
        }

        /// <summary>Contract 4, B to C: {"t":..,"event":"overlay_answer","id":..,"choice":n}. Ignored while no task is running.</summary>
        public void LogOverlayAnswer(string id, int choice)
        {
            try
            {
                if (!TaskRunning) return;
                if (string.IsNullOrEmpty(id) || choice < 0)
                {
                    Debug.LogError("[TelemetryHub] overlay_answer needs an id and a choice >= 0; not written.");
                    return;
                }
                Emit(TelemetryLines.OverlayAnswer(_clock, id, choice));
            }
            catch (Exception e)
            {
                Debug.LogError("[TelemetryHub] LogOverlayAnswer failed: " + e);
            }
        }

        void Update()
        {
            DrainCommands();
            if (!TaskRunning) return;

            double now = Time.unscaledTimeAsDouble - _t0;
            if (now > _clock) _clock = now;
            EmitDuePoses();
        }

        void DrainCommands()
        {
            if (_ws == null) return;
            // Bounded so a flooding client cannot stall a frame.
            for (int i = 0; i < 64; i++)
            {
                string msg;
                try { if (!_ws.TryDequeue(out msg)) break; }
                catch (Exception e) { Debug.LogWarning("[TelemetryHub] dequeue failed: " + e.Message); break; }
                if (string.IsNullOrEmpty(msg)) continue;
                var handler = CommandReceived;
                if (handler == null) continue;
                // AGENTS.md 4.18: a bad or unknown command must never take the task down.
                try { handler(msg); }
                catch (Exception e) { Debug.LogWarning("[TelemetryHub] command handler threw: " + e.Message); }
            }
        }

        // Pose timestamps sit on an exact 1/30 s grid (t = tick / 30), independent of frame rate.
        // Each grid point is sampled with the tool pose of the first frame at or after it.
        void EmitDuePoses()
        {
            double now = _clock;
            int emitted = 0;
            while (_poseTick / PoseHz <= now)
            {
                if (emitted >= 4)
                {
                    // Long hitch: skip the missed grid points instead of writing stale duplicates.
                    _poseTick = (long)Math.Floor(now * PoseHz) + 1;
                    break;
                }
                double t = _poseTick / PoseHz;
                for (int i = 0; i < _tools.Count; i++)
                {
                    ITelemetryTool tool = _tools[i];
                    if (IsDestroyed(tool)) continue;
                    try
                    {
                        Vector3 p = tool.Position;
                        Quaternion r = tool.Rotation;
                        Emit(TelemetryLines.Pose(t, tool.ToolId, p.x, p.y, p.z, r.x, r.y, r.z, r.w,
                            Mathf.Clamp01(tool.Jaw), tool.Contact, tool.Force));
                    }
                    catch (Exception e)
                    {
                        if (!_poseErrorLogged)
                        {
                            _poseErrorLogged = true;
                            Debug.LogError("[TelemetryHub] pose sample failed (logged once per session): " + e);
                        }
                    }
                }
                _poseTick++;
                emitted++;
            }
        }

        static bool IsDestroyed(ITelemetryTool tool)
        {
            if (tool == null) return true;
            var asObject = tool as UnityEngine.Object;
            return !ReferenceEquals(asObject, null) && asObject == null;
        }

        void CloseTalk()
        {
            if (!_talkOpen) return;
            _talkOpen = false;
            Emit(TelemetryLines.Event(_clock, Ids.TalkEnd, null));
        }

        // File first, then socket: both carry the same lines in the same order.
        void Emit(string line)
        {
            if (line == null) return;
            if (_writer != null)
            {
                try { _writer.WriteLine(line); }
                catch (Exception e) { Debug.LogWarning("[TelemetryHub] file write failed: " + e.Message); }
            }
            if (_ws != null)
            {
                try { _ws.Broadcast(line); }
                catch (Exception e) { Debug.LogWarning("[TelemetryHub] broadcast failed: " + e.Message); }
            }
        }

        // "s_" + UTC yyyyMMdd_HHmmss. SessionWriter overwrites a file of the same name, so a second
        // session inside the same second (restart, then start at once) gets "_2", "_3", ... appended.
        string NewSessionId(string dirA, string dirB)
        {
            string stamp = "s_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string id = stamp;
            for (int n = 2; n < 100 && (id == _lastSessionId || SessionFileExists(dirA, id) || SessionFileExists(dirB, id)); n++)
                id = stamp + "_" + n.ToString(CultureInfo.InvariantCulture);
            _lastSessionId = id;
            return id;
        }

        static bool SessionFileExists(string dir, string sessionId)
        {
            try { return !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, sessionId + ".jsonl")); }
            catch (Exception) { return false; }
        }

        static SessionWriter OpenWriter(string dir, string sessionId)
        {
            try
            {
                Directory.CreateDirectory(dir);
                return new SessionWriter(dir, sessionId);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[TelemetryHub] cannot open session file in " + dir + ": " + e.Message);
                return null;
            }
        }

        void CloseSession()
        {
            _lastTaskTime = _clock;
            TaskRunning = false;
            _talkOpen = false;
            if (_writer != null)
            {
                try { _writer.Dispose(); } catch { }
                _writer = null;
            }
        }

        void OnApplicationQuit() { Shutdown(); }
        void OnDestroy() { if (Instance == this) { Shutdown(); Instance = null; } }

        void Shutdown()
        {
            AbortTask();
            if (_ws != null)
            {
                try { _ws.Dispose(); } catch { }
                _ws = null;
            }
        }
    }
}
