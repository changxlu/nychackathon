using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Adds the playback object after the scene loads. Bootstrap.cs is not edited: this installs itself.
    /// Skipped with -noBootstrap, like Bootstrap. The component stays inert until TelemetryHub exists.
    /// </summary>
    public static class PlaybackInstaller
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (RepoPaths.HasFlag("-noBootstrap")) return;
            if (UnityEngine.Object.FindAnyObjectByType<SessionPlayback>() != null) return;
            var go = new GameObject("SessionPlayback");
            go.AddComponent<SessionPlayback>();
            go.AddComponent<PlaybackHud>();
        }
    }

    /// <summary>
    /// Replays a recorded sessions/&lt;id&gt;.jsonl inside the scene, so the demo survives a headset or
    /// input failure (AGENTS.md 2.4). Display only.
    ///
    /// HONESTY (AGENTS.md 2.6): a replay is never a new attempt.
    ///  - This class never calls TelemetryHub.BeginTask / LogEvent / LogOverlayAnswer / EndTask and
    ///    never opens a file for writing. The ghosts are not ITelemetryTool.
    ///  - While replaying, every component in LiveBehaviours (input, the live tasks, the anatomy view)
    ///    is disabled, every live tool is hidden AND unregistered from TelemetryHub, and all of it is
    ///    restored on exit. If a live task starts anyway (an input path this class does not know),
    ///    the replay stops at once and gives the scene back.
    ///  - Starting a replay while a live task is running needs a second F9 press and closes that
    ///    session WITHOUT task_end, exactly like the R key (PegTransferTask.Restart). From code,
    ///    Play and PlayLatest refuse while a live task is running unless abortLiveTask is passed.
    ///  - A recording that breaks the telemetry contract (unknown tool ID or event, no header, a
    ///    damaged line: SessionRecording.Errors) is REFUSED with an error; it is never shown with
    ///    the bad lines dropped (AGENTS.md 4.9).
    ///
    /// WHAT IS SHOWN: a recording holds tool poses and events only, not object poses and not the
    /// scene. The loose peg objects are therefore HIDDEN during replay (not simulated, not left on
    /// their start pegs, which would look like the tools miss them). For a recording of any task
    /// other than peg transfer the peg board is hidden too, and SceneNote says that only the
    /// instruments are shown. Everything comes back, in the start layout, when the replay exits.
    ///
    /// Start: command line "-replay &lt;path or session id&gt;" (optional "-replayLoop"), "-replay"
    /// alone or F9 at runtime for the most recent session file.
    /// Keys while replaying (none is used by another feature):
    ///   F9 exit   P pause/resume   O restart from t=0   [ ] slower/faster (0.5x 1x 2x)
    ///   J / L scrub back/forward 2 s (with Shift: 10 s)   and the slider in the HUD.
    /// </summary>
    public class SessionPlayback : MonoBehaviour
    {
        public const KeyCode ToggleKey = KeyCode.F9;
        public const KeyCode PauseKey = KeyCode.P;
        public const KeyCode RestartKey = KeyCode.O;
        public const KeyCode SlowerKey = KeyCode.LeftBracket;
        public const KeyCode FasterKey = KeyCode.RightBracket;
        public const KeyCode BackKey = KeyCode.J;
        public const KeyCode ForwardKey = KeyCode.L;

        /// <summary>
        /// Component types that are disabled for the length of a replay and re-enabled (to their
        /// previous state) when it ends: everything that reads live input or can start, score or
        /// end a live task. A new input or task component adds its type here, once, at start-up.
        /// </summary>
        public static readonly List<Type> LiveBehaviours = new List<Type>
        {
            typeof(DesktopInput),     // mouse and keys for the tools, Enter / R / M
            typeof(PegTransferTask),  // unsubscribes from grasp / seat / drop, so nothing can start a task
            typeof(CaseView),         // V key
        };

        /// <summary>
        /// Live components of features whose files may not be in the build, by full type name. Each
        /// one that exists in this assembly and is a Behaviour is added to LiveBehaviours at start-up.
        /// </summary>
        public static readonly string[] OptionalLiveBehaviours =
        {
            "SurgSim.CholeCvsTask",   // F2 opens the chole_cvs scene, Enter / R / M / V / F1 inside it
        };

        static SessionPlayback()
        {
            for (int i = 0; i < OptionalLiveBehaviours.Length; i++)
            {
                Type type = null;
                try { type = typeof(SessionPlayback).Assembly.GetType(OptionalLiveBehaviours[i], false); } catch (Exception) { }
                if (type != null && typeof(Behaviour).IsAssignableFrom(type) && !LiveBehaviours.Contains(type)) LiveBehaviours.Add(type);
            }
        }

        static readonly float[] Speeds = { 0.5f, 1f, 2f };
        const int NormalSpeed = 1; // index of 1x in Speeds

        public bool IsReplaying { get; private set; }
        public SessionRecording Recording { get; private set; }
        /// <summary>Recording time shown now, seconds since the recording's task_start.</summary>
        public double Clock { get; private set; }
        public bool Paused { get; private set; }
        /// <summary>The clock reached the end of the recording and stopped there (never set while Loop is on).</summary>
        public bool Ended { get; private set; }
        /// <summary>At the end of the recording, start again from t = 0 instead of stopping.</summary>
        public bool Loop;
        public float Speed { get { return Speeds[_speedIndex]; } }
        /// <summary>True while the loose peg objects are hidden because the recording has no object poses.</summary>
        public bool ObjectsHidden { get; private set; }
        /// <summary>True while the peg board is hidden because the recording is of another task.</summary>
        public bool BoardHidden { get; private set; }
        /// <summary>Non-null when the recording is of a task whose scene is not the one on screen.</summary>
        public string SceneNote { get; private set; }
        public IList<PlaybackGhost> Ghosts { get { return _ghosts; } }

        /// <summary>Short status text for the HUD, shown until MessageUntil (Time.unscaledTime).</summary>
        public string Message { get; private set; }
        public float MessageUntil { get; private set; }
        public bool MessageIsError { get; private set; }
        /// <summary>Why the last Play / PlayLatest call did not start a replay, or null if it started.</summary>
        public string LastError { get; private set; }

        readonly List<PlaybackGhost> _ghosts = new List<PlaybackGhost>();
        GameObject _ghostRoot;
        int _speedIndex = NormalSpeed;
        int _startFrame = -1;
        bool _flagHandled;
        float _confirmUntil = -1f;
        PegTransferTask _task;
        PegTransferSceneBuilder _board;

        // What was switched off for the replay, with its previous state.
        struct SavedBehaviour { public Behaviour B; public bool Enabled; }
        struct SavedObject { public GameObject Go; public bool Active; public Grasper Grasper; public InstrumentBase Instrument; }
        readonly List<SavedBehaviour> _savedBehaviours = new List<SavedBehaviour>();
        readonly List<SavedObject> _savedTools = new List<SavedObject>();
        readonly List<SavedObject> _savedPegObjects = new List<SavedObject>();
        readonly List<ITelemetryTool> _registered = new List<ITelemetryTool>(); // tools to give back to the hub, in its order
        bool _boardWasActive;
        static bool _warnedNoToolList;

        void Update()
        {
            TelemetryHub hub = TelemetryHub.Instance;
            if (hub == null) return; // Bootstrap has not built the scene (yet): stay inert

            if (!_flagHandled)
            {
                _flagHandled = true;
                if (RepoPaths.HasFlag("-replayLoop")) Loop = true;
                if (RepoPaths.HasFlag("-replay"))
                {
                    // "-replay" followed by another switch, or by nothing, means the latest session.
                    string arg = RepoPaths.Arg("-replay");
                    if (!string.IsNullOrEmpty(arg) && !arg.StartsWith("-", StringComparison.Ordinal)) Play(arg);
                    else PlayLatest();
                }
            }

            if (Input.GetKeyDown(ToggleKey))
            {
                if (IsReplaying) Stop("Replay closed.");
                else if (hub.TaskRunning && Time.unscaledTime > _confirmUntil)
                {
                    _confirmUntil = Time.unscaledTime + 3f;
                    Say("A live task is running. Press F9 again within 3 s to abort it (closed without task_end) and replay.", 3f, false);
                }
                else
                {
                    _confirmUntil = -1f;
                    PlayLatest(true); // no live task, or its abort was confirmed by the second press
                }
            }

            if (!IsReplaying) return;

            // A live attempt must never run under a replay: give the scene back immediately.
            if (hub.TaskRunning)
            {
                Stop("A live task started: replay closed.");
                return;
            }

            if (Input.GetKeyDown(PauseKey))
            {
                if (Ended) Seek(0.0);
                else Paused = !Paused;
            }
            if (Input.GetKeyDown(RestartKey)) Seek(0.0);
            if (Input.GetKeyDown(SlowerKey)) StepSpeed(-1);
            if (Input.GetKeyDown(FasterKey)) StepSpeed(1);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (Input.GetKeyDown(BackKey)) Seek(Clock - (shift ? 10.0 : 2.0), true);
            if (Input.GetKeyDown(ForwardKey)) Seek(Clock + (shift ? 10.0 : 2.0), true);

            // Not on the frame the replay started: that frame's delta time belongs to the time before it.
            if (!Paused && !Ended && Time.frameCount != _startFrame)
            {
                double duration = Recording.Duration;
                Clock += Time.unscaledDeltaTime * (double)Speed;
                if (Clock >= duration)
                {
                    if (Loop && duration > 0.0)
                    {
                        Clock -= duration;
                        if (Clock >= duration) Clock = 0.0; // a frame longer than the whole recording
                    }
                    else
                    {
                        Clock = duration;
                        Ended = true;
                    }
                }
            }

            // TODO(replay-restream): re-stream the recorded lines on ws://localhost:8765 here so C's
            // live scoring/overlay can run against a replay. Needs a TelemetryHub method that
            // broadcasts a raw line WITHOUT writing a session file (none exists; TelemetryHub.Emit is
            // private and always writes the file first). Until then use tools/replay_server.py.

            ApplyPoses();
        }

        void ApplyPoses()
        {
            bool disc = _board != null && _board.gameObject.activeInHierarchy;
            for (int i = 0; i < _ghosts.Count; i++)
            {
                _ghosts[i].Apply(Clock);
                _ghosts[i].SetDisc(disc);
            }
        }

        /// <summary>
        /// Jumps to a recording time, forwards or backwards, clamped to [0, Duration], and shows the
        /// poses of that time at once. keepPause = false also resumes playing.
        /// </summary>
        public void Seek(double t, bool keepPause = false)
        {
            if (!IsReplaying) return;
            if (double.IsNaN(t)) t = 0.0;
            Clock = Math.Max(0.0, Math.Min(Recording.Duration, t));
            Ended = false;
            if (!keepPause) Paused = false;
            ApplyPoses();
        }

        public void SetPaused(bool paused) { if (IsReplaying) Paused = paused; }

        /// <summary>Picks the playback speed nearest to the wanted one (0.5, 1 or 2) and returns it.</summary>
        public float SetSpeed(float speed)
        {
            int best = NormalSpeed;
            for (int i = 0; i < Speeds.Length; i++)
                if (Mathf.Abs(Speeds[i] - speed) < Mathf.Abs(Speeds[best] - speed)) best = i;
            _speedIndex = best;
            return Speeds[best];
        }

        /// <summary>One step slower (-1) or faster (+1) through 0.5x, 1x, 2x.</summary>
        public void StepSpeed(int direction)
        {
            _speedIndex = Mathf.Clamp(_speedIndex + (direction < 0 ? -1 : 1), 0, Speeds.Length - 1);
        }

        /// <summary>
        /// Replays the newest file in the sessions folder (falls back to unity/tools/samples).
        /// abortLiveTask: see Play.
        /// </summary>
        public bool PlayLatest(bool abortLiveTask = false)
        {
            string path = FindLatest();
            if (path == null) return Refuse("No recorded session found in " + RepoPaths.SessionsDir + ".", false);
            return PlayFile(path, abortLiveTask);
        }

        /// <summary>
        /// Replays a file path, or a session id looked up in the sessions folder and unity/tools/samples.
        /// False (with LastError, an on-screen message and a console error) when there is no such
        /// file, it cannot be read, or it breaks the telemetry contract. Also false, without a
        /// console error, while a live task is running, unless abortLiveTask is true: then that
        /// task's session is closed without task_end (like the R key) once the file has been accepted.
        /// </summary>
        public bool Play(string pathOrId, bool abortLiveTask = false)
        {
            var tried = new List<string>();
            string path = Resolve(pathOrId, tried);
            if (path == null)
            {
                Debug.LogError("[SessionPlayback] no session file for '" + pathOrId + "'. Tried:\n  " + string.Join("\n  ", tried.ToArray()));
                return Refuse("Replay: no session file for '" + pathOrId + "'.", false);
            }
            return PlayFile(path, abortLiveTask);
        }

        bool PlayFile(string path, bool abortLiveTask)
        {
            LastError = null;
            string file = Path.GetFileName(path);

            // A live attempt is never closed as a side effect: only when the caller asked for it.
            TelemetryHub liveHub = TelemetryHub.Instance;
            if (liveHub != null && liveHub.TaskRunning && !abortLiveTask)
                return Refuse("Replay not started: a live task is running. End or restart it first, or press F9 twice to abort it.", false);

            CaseView view = FindAnyObjectByType<CaseView>();
            if (view != null && (view.Showing || view.Busy))
                return Refuse("Replay needs the peg board: leave the anatomy view or the case task first.", false);

            SessionRecording rec;
            try { rec = SessionRecording.Load(path); }
            catch (Exception e)
            {
                return Refuse("Replay: cannot read " + path + " (" + e.Message + ")", true);
            }

            if (rec.ErrorCount > 0)
            {
                // AGENTS.md 4.9: an unknown ID is an error, not something to skip and carry on.
                var sb = new StringBuilder();
                sb.Append("[SessionPlayback] REFUSED ").Append(path).Append(": ")
                  .Append(rec.ErrorCount.ToString(CultureInfo.InvariantCulture))
                  .Append(" line(s) break the telemetry contract (AGENTS.md Contract 2 / 4, section 2.3). Nothing is shown.");
                for (int i = 0; i < rec.Errors.Count; i++) sb.Append("\n  ").Append(rec.Errors[i]);
                if (rec.ErrorCount > rec.Errors.Count) sb.Append("\n  ...");
                Debug.LogError(sb.ToString());
                return Refuse("Replay refused: " + file + " breaks the telemetry contract (" +
                              rec.ErrorCount.ToString(CultureInfo.InvariantCulture) + " problem(s)). First: " + rec.Errors[0], false);
            }
            if (rec.PoseCount == 0) return Refuse("Replay: " + file + " has no pose lines.", true);
            if (rec.WarningCount > 0)
                Debug.LogWarning("[SessionPlayback] " + path + ": " + rec.WarningCount.ToString(CultureInfo.InvariantCulture) +
                                 " warning(s), shown next to the replay. First: " + rec.Warnings[0]);

            if (IsReplaying) Stop(null);

            bool pegScene = rec.TaskId == PegTransferTask.TaskId;
            try
            {
                Suspend(pegScene);
                _ghostRoot = new GameObject("ReplayGhosts");
                for (int i = 0; i < rec.Tracks.Count; i++)
                    _ghosts.Add(new PlaybackGhost(rec.Tracks[i], _ghostRoot.transform));
            }
            catch (Exception e)
            {
                DestroyGhosts();
                Resume();
                return Refuse("Replay: could not start (" + e.Message + ")", true);
            }

            Recording = rec;
            SceneNote = pegScene ? null
                : "Recording is of task '" + rec.TaskId + "' on " + rec.CaseId + ": that scene is not shown here, instruments only.";
            Clock = 0.0;
            Paused = false;
            Ended = false;
            _speedIndex = NormalSpeed;
            _startFrame = Time.frameCount;
            IsReplaying = true;
            Message = null;
            ApplyPoses();
            Debug.Log("[SessionPlayback] REPLAY of " + rec.SessionId + " from " + path + " (" +
                      rec.PoseCount.ToString(CultureInfo.InvariantCulture) + " poses, " +
                      rec.Events.Count.ToString(CultureInfo.InvariantCulture) + " events, " +
                      rec.Duration.ToString("F1", CultureInfo.InvariantCulture) + " s" + (rec.HasTaskEnd ? "" : ", no task_end") +
                      "). Display only: nothing is recorded.");
            return true;
        }

        /// <summary>Ends the replay and restores live input, the live task, the tools and the peg objects.</summary>
        public void Stop(string message = null)
        {
            if (!IsReplaying) return;
            IsReplaying = false;
            Recording = null;
            SceneNote = null;
            DestroyGhosts();
            Resume();
            Clock = 0.0;
            Paused = false;
            Ended = false;
            if (message != null) Say(message, 3f, false);
        }

        void DestroyGhosts()
        {
            for (int i = 0; i < _ghosts.Count; i++)
            {
                try { _ghosts[i].Release(); } catch (Exception) { }
            }
            _ghosts.Clear();
            if (_ghostRoot != null) Destroy(_ghostRoot);
            _ghostRoot = null;
        }

        // ---- suspend / restore the live scene ---------------------------------------------------

        void Suspend(bool showBoard)
        {
            TelemetryHub hub = TelemetryHub.Instance;
            _task = FindAnyObjectByType<PegTransferTask>();
            _board = FindAnyObjectByType<PegTransferSceneBuilder>();

            // Close whatever is live first, the same way the R key does: an unfinished session is
            // closed without task_end, objects and tools go back to the start layout, task is Idle.
            if (_task != null) _task.Restart();
            if (hub != null && hub.TaskRunning) hub.AbortTask(); // a live task that is not the peg task

            for (int i = 0; i < LiveBehaviours.Count; i++)
            {
                Type type = LiveBehaviours[i];
                if (type == null || !typeof(Behaviour).IsAssignableFrom(type)) continue;
                UnityEngine.Object[] found = FindObjectsByType(type, FindObjectsSortMode.None);
                for (int k = 0; k < found.Length; k++)
                {
                    var behaviour = found[k] as Behaviour;
                    if (behaviour == null || behaviour == this) continue;
                    var saved = new SavedBehaviour();
                    saved.B = behaviour;
                    saved.Enabled = behaviour.enabled;
                    _savedBehaviours.Add(saved);
                    behaviour.enabled = false;
                }
            }

            // Live tools, whatever their type: hide the visible ones, and leave none registered with
            // the hub, so nothing live could be sampled into a session while a recording is on screen.
            bool exact = hub != null && CopyRegisteredTools(hub, _registered);
            MonoBehaviour[] all = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                var tool = all[i] as ITelemetryTool;
                if (tool == null) continue;
                if (hub != null) hub.UnregisterTool(tool);
                if (!all[i].gameObject.activeSelf) continue; // already hidden (swapped out, or not in a hand)

                // Without the hub's own list: on the peg board with input live, the tools that are
                // visible are the ones that are registered (InstrumentRack hides what it unregisters).
                if (!exact) _registered.Add(tool);

                var saved = new SavedObject();
                saved.Go = all[i].gameObject;
                saved.Active = true;
                saved.Grasper = all[i] as Grasper;
                saved.Instrument = all[i] as InstrumentBase;
                _savedTools.Add(saved);
                if (saved.Grasper != null) saved.Grasper.SetVisible(false);            // also hides its board disc
                else if (saved.Instrument != null) saved.Instrument.SetVisible(false);  // also hides its board disc
                else saved.Go.SetActive(false);
            }
            // A registered tool that is not a MonoBehaviour was not met by the scan above.
            if (hub != null) for (int i = 0; i < _registered.Count; i++) hub.UnregisterTool(_registered[i]);
            if (!exact && hub != null && !_warnedNoToolList)
            {
                _warnedNoToolList = true;
                Debug.LogWarning("[SessionPlayback] TelemetryHub's tool list could not be read; after a replay the tools that were visible are registered again, in scene order.");
            }

            // Object poses are not in the recording: hide the loose objects rather than fake them.
            if (_board != null)
            {
                for (int i = 0; i < _board.Objects.Count; i++)
                {
                    PegObject obj = _board.Objects[i];
                    if (obj == null) continue;
                    var saved = new SavedObject();
                    saved.Go = obj.gameObject;
                    saved.Active = saved.Go.activeSelf;
                    _savedPegObjects.Add(saved);
                    saved.Go.SetActive(false);
                }
                ObjectsHidden = _savedPegObjects.Count > 0;

                // A recording of another task was not made on this board: do not show it under the tools.
                _boardWasActive = _board.gameObject.activeSelf;
                if (!showBoard && _boardWasActive)
                {
                    _board.gameObject.SetActive(false);
                    BoardHidden = true;
                }
            }
        }

        // TelemetryHub keeps its registered tools private and has no query. Its list is read here
        // (never written) so that exactly those tools, in that order (the order of pose lines in a
        // session file), are registered again after the replay. Returns false if the field is gone.
        static readonly FieldInfo HubTools = typeof(TelemetryHub).GetField("_tools", BindingFlags.Instance | BindingFlags.NonPublic);

        static bool CopyRegisteredTools(TelemetryHub hub, List<ITelemetryTool> into)
        {
            into.Clear();
            try
            {
                var tools = HubTools != null ? HubTools.GetValue(hub) as IEnumerable<ITelemetryTool> : null;
                if (tools == null) return false;
                foreach (ITelemetryTool tool in tools) if (tool != null) into.Add(tool);
                return true;
            }
            catch (Exception)
            {
                into.Clear();
                return false;
            }
        }

        void Resume()
        {
            if (BoardHidden && _board != null) _board.gameObject.SetActive(_boardWasActive);
            BoardHidden = false;

            for (int i = 0; i < _savedPegObjects.Count; i++)
                if (_savedPegObjects[i].Go != null) _savedPegObjects[i].Go.SetActive(_savedPegObjects[i].Active);
            _savedPegObjects.Clear();
            ObjectsHidden = false;

            for (int i = 0; i < _savedTools.Count; i++)
            {
                SavedObject saved = _savedTools[i];
                if (saved.Go == null) continue;
                if (saved.Grasper != null) saved.Grasper.SetVisible(saved.Active);
                else if (saved.Instrument != null) saved.Instrument.SetVisible(saved.Active);
                else saved.Go.SetActive(saved.Active);
            }
            _savedTools.Clear();

            TelemetryHub hub = TelemetryHub.Instance;
            for (int i = 0; i < _registered.Count; i++)
            {
                ITelemetryTool tool = _registered[i];
                var asObject = tool as UnityEngine.Object;
                bool destroyed = tool == null || (!ReferenceEquals(asObject, null) && asObject == null);
                if (hub != null && !destroyed) hub.RegisterTool(tool);
            }
            _registered.Clear();

            for (int i = 0; i < _savedBehaviours.Count; i++)
                if (_savedBehaviours[i].B != null) _savedBehaviours[i].B.enabled = _savedBehaviours[i].Enabled;
            _savedBehaviours.Clear();

            // Start layout again. Not while a live task is running (it started under the replay and
            // must not be aborted by us): Restart would close its session.
            if (_task != null && (hub == null || !hub.TaskRunning)) _task.Restart();
            _task = null;
            _board = null;
        }

        void OnDisable()
        {
            // Play mode stopping or this object removed: do not leave the live scene switched off.
            try { Stop(null); } catch (Exception) { }
        }

        void Say(string message, float seconds, bool isError)
        {
            Message = message;
            MessageUntil = Time.unscaledTime + seconds;
            MessageIsError = isError;
            if (isError) Debug.LogError("[SessionPlayback] " + message);
            else Debug.Log("[SessionPlayback] " + message);
        }

        // A replay that did not start: remembered in LastError, shown on screen for 8 s.
        // logError = false when the caller has already written a fuller console error, or when it
        // is the user's doing (anatomy view open, no session recorded yet) and not a fault.
        bool Refuse(string why, bool logError)
        {
            LastError = why;
            Say(why, 8f, logError);
            MessageIsError = true;
            return false;
        }

        // ---- locating files ---------------------------------------------------------------------

        static List<string> SearchDirs()
        {
            var dirs = new List<string>();
            try { dirs.Add(RepoPaths.SessionsDir); } catch (Exception) { }
            try { dirs.Add(Path.Combine(Application.persistentDataPath, "sessions")); } catch (Exception) { }
            dirs.AddRange(SampleDirs());
            return dirs;
        }

        static List<string> SampleDirs()
        {
            var dirs = new List<string>();
            try
            {
                string root = RepoPaths.RepoRoot;
                if (root != null) dirs.Add(Path.Combine(Path.Combine(Path.Combine(root, "unity"), "tools"), "samples"));
                DirectoryInfo project = Directory.GetParent(Application.dataPath); // <project>/Assets -> <project>
                if (project != null)
                {
                    string local = Path.Combine(Path.Combine(project.FullName, "tools"), "samples");
                    if (!dirs.Contains(local)) dirs.Add(local);
                }
            }
            catch (Exception) { }
            return dirs;
        }

        /// <summary>A path as given, or a session id (with or without ".jsonl") in the sessions and samples folders.</summary>
        static string Resolve(string pathOrId, List<string> tried)
        {
            if (string.IsNullOrEmpty(pathOrId)) return null;
            var names = new List<string> { pathOrId };
            if (!pathOrId.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase)) names.Add(pathOrId + ".jsonl");

            var dirs = new List<string> { "" }; // as given: absolute, or relative to the working directory
            dirs.AddRange(SearchDirs());
            try { if (RepoPaths.RepoRoot != null) dirs.Add(RepoPaths.RepoRoot); } catch (Exception) { }

            for (int d = 0; d < dirs.Count; d++)
            {
                for (int n = 0; n < names.Count; n++)
                {
                    try
                    {
                        string candidate = string.IsNullOrEmpty(dirs[d]) ? names[n] : Path.Combine(dirs[d], names[n]);
                        candidate = Path.GetFullPath(candidate);
                        if (tried != null && !tried.Contains(candidate)) tried.Add(candidate);
                        if (File.Exists(candidate)) return candidate;
                    }
                    catch (Exception) { }
                }
            }
            return null;
        }

        /// <summary>Suffix of C's overlay command logs, which share the sessions folder but are not session files.</summary>
        public const string OverlayLogSuffix = ".overlay.jsonl";

        /// <summary>Newest non-empty session .jsonl in the sessions folders (C's .overlay.jsonl logs skipped); if there is
        /// none, the newest sample.</summary>
        static string FindLatest()
        {
            var sessionDirs = new List<string>();
            try { sessionDirs.Add(RepoPaths.SessionsDir); } catch (Exception) { }
            try { sessionDirs.Add(Path.Combine(Application.persistentDataPath, "sessions")); } catch (Exception) { }
            string best = Newest(sessionDirs);
            return best ?? Newest(SampleDirs());
        }

        static string Newest(List<string> dirs)
        {
            string best = null;
            DateTime bestTime = DateTime.MinValue;
            for (int d = 0; d < dirs.Count; d++)
            {
                try
                {
                    if (string.IsNullOrEmpty(dirs[d]) || !Directory.Exists(dirs[d])) continue;
                    foreach (string file in Directory.GetFiles(dirs[d], "*.jsonl"))
                    {
                        // C's attending writes <session_id>.overlay.jsonl beside each session (edu/attending/runner.py),
                        // last at task_end, so it is often the newest file. It is not telemetry: never pick it.
                        if (file.EndsWith(OverlayLogSuffix, StringComparison.OrdinalIgnoreCase)) continue;
                        var info = new FileInfo(file);
                        if (info.Length == 0) continue;
                        DateTime time = info.LastWriteTimeUtc;
                        if (best == null || time > bestTime ||
                            (time == bestTime && string.CompareOrdinal(file, best) > 0))
                        {
                            best = file;
                            bestTime = time;
                        }
                    }
                }
                catch (Exception) { }
            }
            return best;
        }
    }
}
