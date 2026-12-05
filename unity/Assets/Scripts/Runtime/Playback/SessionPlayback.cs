using System;
using System.Collections.Generic;
using System.IO;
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
    ///  - This class never calls TelemetryHub.BeginTask / LogEvent / EndTask and never opens a session
    ///    file for writing. The ghosts are not ITelemetryTool and are not registered with the hub.
    ///  - While replaying, DesktopInput, PegTransferTask and CaseView are disabled and every live
    ///    ITelemetryTool object is hidden; all are restored on exit. If a live task starts anyway
    ///    (an input path this class does not know), the replay stops at once and gives the scene back.
    ///  - Starting a replay while a live task is running needs a second F9 press and closes that
    ///    session WITHOUT task_end, exactly like the R key (PegTransferTask.Restart).
    ///
    /// PEG OBJECTS: a recording holds tool poses and events only, not object poses. The loose peg
    /// objects are therefore HIDDEN during replay (not simulated, not left on their start pegs, which
    /// would look like the tools miss them). They come back on their start pegs when the replay exits.
    ///
    /// Start: command line "-replay &lt;path or session id&gt;" (optional "-replayLoop"), or F9 at
    /// runtime for the most recent session file.
    /// Keys while replaying (none are in the README controls table):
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

        static readonly float[] Speeds = { 0.5f, 1f, 2f };

        public bool IsReplaying { get; private set; }
        public SessionRecording Recording { get; private set; }
        /// <summary>Recording time shown now, seconds since the recording's task_start.</summary>
        public double Clock { get; private set; }
        public bool Paused { get; private set; }
        public bool Ended { get; private set; }
        public bool Loop;
        public float Speed { get { return Speeds[_speedIndex]; } }
        /// <summary>True while the loose peg objects are hidden because the recording has no object poses.</summary>
        public bool ObjectsHidden { get; private set; }
        /// <summary>Non-null when the recording is of a task whose scene is not the one on screen.</summary>
        public string SceneNote { get; private set; }
        public IList<PlaybackGhost> Ghosts { get { return _ghosts; } }

        /// <summary>Short status text for the HUD, shown until MessageUntil (Time.unscaledTime).</summary>
        public string Message { get; private set; }
        public float MessageUntil { get; private set; }

        readonly List<PlaybackGhost> _ghosts = new List<PlaybackGhost>();
        GameObject _ghostRoot;
        int _speedIndex = 1;
        bool _flagHandled;
        float _confirmUntil = -1f;
        PegTransferTask _task;
        PegTransferSceneBuilder _board;

        // What was switched off for the replay, with its previous state.
        struct SavedBehaviour { public Behaviour B; public bool Enabled; }
        struct SavedObject { public GameObject Go; public bool Active; public Grasper Grasper; }
        readonly List<SavedBehaviour> _savedBehaviours = new List<SavedBehaviour>();
        readonly List<SavedObject> _savedTools = new List<SavedObject>();
        readonly List<SavedObject> _savedPegObjects = new List<SavedObject>();

        void Update()
        {
            TelemetryHub hub = TelemetryHub.Instance;
            if (hub == null) return; // Bootstrap has not built the scene (yet): stay inert

            if (!_flagHandled)
            {
                _flagHandled = true;
                Loop = RepoPaths.HasFlag("-replayLoop");
                string arg = RepoPaths.Arg("-replay");
                if (!string.IsNullOrEmpty(arg)) Play(arg);
                else if (RepoPaths.HasFlag("-replay")) PlayLatest();
            }

            if (Input.GetKeyDown(ToggleKey))
            {
                if (IsReplaying) Stop("Replay closed.");
                else if (hub.TaskRunning && Time.unscaledTime > _confirmUntil)
                {
                    _confirmUntil = Time.unscaledTime + 3f;
                    Say("A live task is running. Press F9 again within 3 s to abort it (closed without task_end) and replay.", 3f);
                }
                else
                {
                    _confirmUntil = -1f;
                    PlayLatest();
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
            if (Input.GetKeyDown(SlowerKey)) _speedIndex = Mathf.Max(0, _speedIndex - 1);
            if (Input.GetKeyDown(FasterKey)) _speedIndex = Mathf.Min(Speeds.Length - 1, _speedIndex + 1);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (Input.GetKeyDown(BackKey)) Seek(Clock - (shift ? 10.0 : 2.0), true);
            if (Input.GetKeyDown(ForwardKey)) Seek(Clock + (shift ? 10.0 : 2.0), true);

            if (!Paused && !Ended)
            {
                Clock += Time.unscaledDeltaTime * (double)Speed;
                if (Clock >= Recording.Duration)
                {
                    if (Loop && Recording.Duration > 0.0) Clock = 0.0;
                    else { Clock = Recording.Duration; Ended = true; }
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

        /// <summary>Jumps to a recording time. keepPause = false also resumes from the "ended" state.</summary>
        public void Seek(double t, bool keepPause = false)
        {
            if (!IsReplaying) return;
            Clock = Math.Max(0.0, Math.Min(Recording.Duration, t));
            Ended = false;
            if (!keepPause) Paused = false;
            ApplyPoses();
        }

        public void SetPaused(bool paused) { if (IsReplaying) Paused = paused; }

        /// <summary>Replays the newest file in the sessions folder (falls back to unity/tools/samples).</summary>
        public bool PlayLatest()
        {
            string path = FindLatest();
            if (path == null)
            {
                Say("No recorded session found in " + RepoPaths.SessionsDir + ".", 5f);
                return false;
            }
            return PlayFile(path);
        }

        /// <summary>Replays a file path, or a session id looked up in the sessions folder and unity/tools/samples.</summary>
        public bool Play(string pathOrId)
        {
            var tried = new List<string>();
            string path = Resolve(pathOrId, tried);
            if (path == null)
            {
                Say("Replay: no session file for '" + pathOrId + "'.", 8f);
                Debug.LogError("[SessionPlayback] no session file for '" + pathOrId + "'. Tried:\n  " + string.Join("\n  ", tried.ToArray()));
                return false;
            }
            return PlayFile(path);
        }

        bool PlayFile(string path)
        {
            CaseView view = FindAnyObjectByType<CaseView>();
            if (view != null && (view.Showing || view.Busy))
            {
                Say("Replay needs the peg board: leave the anatomy view first (V).", 5f);
                return false;
            }

            SessionRecording rec;
            try { rec = SessionRecording.Load(path); }
            catch (Exception e)
            {
                Say("Replay: cannot read " + path, 8f);
                Debug.LogError("[SessionPlayback] cannot read " + path + ": " + e.Message);
                return false;
            }
            if (rec.SkippedLines > 0)
                Debug.LogWarning("[SessionPlayback] " + path + ": skipped " + rec.SkippedLines + " line(s) that are not a header, pose or event. First: " + rec.FirstWarning);
            if (rec.PoseCount == 0)
            {
                Say("Replay: " + Path.GetFileName(path) + " has no pose lines.", 8f);
                return false;
            }

            if (IsReplaying) Stop(null);
            Suspend();

            Recording = rec;
            _ghostRoot = new GameObject("ReplayGhosts");
            for (int i = 0; i < rec.Tracks.Count; i++)
                _ghosts.Add(new PlaybackGhost(rec.Tracks[i], _ghostRoot.transform));

            SceneNote = !string.IsNullOrEmpty(rec.TaskId) && rec.TaskId != PegTransferTask.TaskId
                ? "Recording is of task '" + rec.TaskId + "': its scene is not loaded, instruments only."
                : null;
            Clock = 0.0;
            Paused = false;
            Ended = false;
            IsReplaying = true;
            Message = null;
            ApplyPoses();
            Debug.Log("[SessionPlayback] REPLAY of " + rec.SessionId + " from " + path + " (" + rec.PoseCount + " poses, " +
                      rec.Events.Count + " events, " + rec.Duration.ToString("F1") + " s" + (rec.HasTaskEnd ? "" : ", no task_end") +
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
            _ghosts.Clear();
            if (_ghostRoot != null) Destroy(_ghostRoot);
            _ghostRoot = null;
            Resume();
            if (message != null) Say(message, 3f);
        }

        // ---- suspend / restore the live scene ---------------------------------------------------

        void Suspend()
        {
            TelemetryHub hub = TelemetryHub.Instance;
            _task = FindAnyObjectByType<PegTransferTask>();
            _board = FindAnyObjectByType<PegTransferSceneBuilder>();

            // Close whatever is live first, the same way the R key does: an unfinished session is
            // closed without task_end, objects and tools go back to the start layout, task is Idle.
            if (_task != null) _task.Restart();
            else if (hub != null) hub.AbortTask();

            DisableAll(FindObjectsByType<DesktopInput>(FindObjectsSortMode.None));
            DisableAll(FindObjectsByType<PegTransferTask>(FindObjectsSortMode.None)); // unsubscribes from grasp/seat/drop
            DisableAll(FindObjectsByType<CaseView>(FindObjectsSortMode.None));        // V key

            // Hide every live instrument, whatever its type (Grasper today, others later).
            MonoBehaviour[] all = FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null || !(all[i] is ITelemetryTool)) continue;
                var saved = new SavedObject();
                saved.Go = all[i].gameObject;
                saved.Active = saved.Go.activeSelf;
                saved.Grasper = all[i] as Grasper;
                _savedTools.Add(saved);
                if (saved.Grasper != null) saved.Grasper.SetVisible(false); // also hides its board disc
                else saved.Go.SetActive(false);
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
            }
        }

        void DisableAll<T>(T[] behaviours) where T : Behaviour
        {
            for (int i = 0; i < behaviours.Length; i++)
            {
                if (behaviours[i] == null) continue;
                var saved = new SavedBehaviour();
                saved.B = behaviours[i];
                saved.Enabled = behaviours[i].enabled;
                _savedBehaviours.Add(saved);
                behaviours[i].enabled = false;
            }
        }

        void Resume()
        {
            for (int i = 0; i < _savedPegObjects.Count; i++)
                if (_savedPegObjects[i].Go != null) _savedPegObjects[i].Go.SetActive(_savedPegObjects[i].Active);
            _savedPegObjects.Clear();
            ObjectsHidden = false;

            for (int i = 0; i < _savedTools.Count; i++)
            {
                SavedObject saved = _savedTools[i];
                if (saved.Go == null) continue;
                if (saved.Grasper != null) saved.Grasper.SetVisible(saved.Active);
                else saved.Go.SetActive(saved.Active);
            }
            _savedTools.Clear();

            for (int i = 0; i < _savedBehaviours.Count; i++)
                if (_savedBehaviours[i].B != null) _savedBehaviours[i].B.enabled = _savedBehaviours[i].Enabled;
            _savedBehaviours.Clear();

            // Start layout again. Not while a live task is running (it started under the replay and
            // must not be aborted by us): Restart would close its session.
            TelemetryHub hub = TelemetryHub.Instance;
            if (_task != null && (hub == null || !hub.TaskRunning)) _task.Restart();
            _task = null;
            _board = null;
        }

        void OnDisable()
        {
            // Play mode stopping or this object removed: do not leave the live scene switched off.
            try { Stop(null); } catch (Exception) { }
        }

        void Say(string message, float seconds)
        {
            Message = message;
            MessageUntil = Time.unscaledTime + seconds;
            Debug.Log("[SessionPlayback] " + message);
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
                        string candidate = dirs[d].Length == 0 ? names[n] : Path.Combine(dirs[d], names[n]);
                        candidate = Path.GetFullPath(candidate);
                        if (tried != null && !tried.Contains(candidate)) tried.Add(candidate);
                        if (File.Exists(candidate)) return candidate;
                    }
                    catch (Exception) { }
                }
            }
            return null;
        }

        /// <summary>Newest non-empty .jsonl in the sessions folders; if there is none, the newest sample.</summary>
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
