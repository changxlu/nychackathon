using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using SurgSim.Core;
using SurgSim.Shell;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// The chole_cvs task (simulated training, design unity/docs/chole-cvs-design.md): opens one of
    /// A's cases instead of the peg board, builds the scene (CholeScene), runs the scripted
    /// retraction (GallbladderRetraction) and every registered part (ICholePart), and owns the
    /// session: task_start, step_complete, task_end.
    ///
    /// Entering and leaving (only while no task is running; with -overlayDebug F1 to F4 belong to
    /// the overlay hand-test keys and are ignored here):
    ///   F2, or "-task chole_cvs" on the command line: open the case (CholeConfig.CaseId, or
    ///   "-case &lt;id&gt;" next to "-task") as the task scene. A case that is missing, fails to load or
    ///   lacks a required structure is reported with one error and the peg board stays.
    ///   F1: back to the peg board. V: back to the peg board and on to the anatomy explore view.
    /// While the scene is shown the peg task component is disabled (its keys do nothing); while the
    /// peg board is shown this component only polls two keys.
    ///
    /// Session: Idle until the first tool action (a jaw close or an instrument action, through
    /// InstrumentBase.ActionStarted), which calls TelemetryHub.BeginTask(chole_cvs, case, mode).
    /// M toggles practice and assessed while Idle. Enter ends a running task (task_end). R restarts:
    /// a running session is aborted (no task_end), tools go home, every part is reset.
    /// If the task file gives metrics.time_s.max the task ends when it elapses; otherwise never.
    ///
    /// Steps: the "steps" array of contracts/tasks/chole_cvs.json (owner C) when the file exists,
    /// otherwise CholeSteps.Proposed with one warning. Complete(step) writes each at most once.
    ///
    /// Extension: a part registers a factory in PartFactories from its own file (see ICholePart).
    /// </summary>
    [DefaultExecutionOrder(100)] // LateUpdate after instruments moved and refreshed their contacts
    public class CholeCvsTask : MonoBehaviour
    {
        /// <summary>Session state of the task while its scene is shown.</summary>
        public enum TaskState { Idle, Running, Done }

        /// <summary>The task component (one per scene), or null.</summary>
        public static CholeCvsTask Instance { get; private set; }

        /// <summary>
        /// One factory per part. Add yours from the part's own file at SubsystemRegistration time,
        /// preferably through RegisterPart (which ignores a factory already in the list). The task
        /// calls each factory once when its scene is built; a second factory producing the same
        /// part type is skipped with a warning (statics persist when domain reload is off).
        /// </summary>
        public static readonly List<Func<ICholePart>> PartFactories = new List<Func<ICholePart>>();

        /// <summary>Adds a part factory unless an equal one (same method and target) is already registered.</summary>
        public static void RegisterPart(Func<ICholePart> factory)
        {
            if (factory == null) return;
            for (int i = 0; i < PartFactories.Count; i++)
                if (PartFactories[i] != null && PartFactories[i].Equals(factory)) return;
            PartFactories.Add(factory);
        }

        /// <summary>True when the command line asks for this task: "-task chole_cvs" (exact match).</summary>
        public static bool RequestedOnCommandLine
        {
            get { return string.Equals(RepoPaths.Arg("-task"), Ids.CholeCvs, StringComparison.Ordinal); }
        }

        // ---- wiring (Bootstrap) ----
        public CaseView View;
        public PegTransferTask PegTask;
        public DesktopInput DesktopInput;
        public Grasper Left, Right;
        public Camera Cam;
        /// <summary>Layout, keys, required structures. Change before entering.</summary>
        public CholeConfig Config = new CholeConfig();
        /// <summary>A step condition must hold this long to count, seconds (design section 3, HoldS).</summary>
        public float HoldS = 1.0f;
        /// <summary>While true no part and no retraction is ticked: DemoFlow plays the scene itself.</summary>
        public bool PartsPaused;

        // ---- read access for parts ----
        /// <summary>The scene while it is shown, else null.</summary>
        public CholeScene Scene { get; private set; }
        /// <summary>The scripted retraction while the scene is shown, else null.</summary>
        public GallbladderRetraction Retraction { get; private set; }
        /// <summary>Parts built for the current scene, in tick order (Retraction not included).</summary>
        public IReadOnlyList<ICholePart> Parts { get { return _parts; } }
        public TaskState State { get; private set; }
        /// <summary>"practice" or "assessed".</summary>
        public string Mode { get; private set; }
        /// <summary>A chole_cvs session is open and recording.</summary>
        public bool Running { get { return State == TaskState.Running; } }
        /// <summary>The chole scene is shown.</summary>
        public bool Active { get { return Scene != null; } }
        /// <summary>A case is being loaded for the task.</summary>
        public bool Busy { get; private set; }
        /// <summary>Case ID of the shown scene, or of the next one.</summary>
        public string CaseId { get; private set; }
        /// <summary>Step names in use (C's task file, or B's proposal).</summary>
        public string[] Steps { get; private set; }
        /// <summary>True when Steps came from contracts/tasks/chole_cvs.json.</summary>
        public bool StepsFromTaskFile { get; private set; }
        /// <summary>metrics.time_s.max from the task file, seconds, or 0 for no time limit.</summary>
        public float TimeLimitS { get; private set; }

        /// <summary>True once Complete wrote this step in the current session.</summary>
        public bool IsComplete(string step) { return step != null && _done.Contains(step); }

        readonly List<ICholePart> _parts = new List<ICholePart>();
        readonly HashSet<string> _done = new HashSet<string>();
        readonly HashSet<string> _refused = new HashSet<string>();
        string _sessionId;
        float _retractHeld;
        bool _equipPending;
        bool _overlayDebug;
        bool _commandLineDone;
        CholeHud _hud;

        // Peg-board values restored on leaving.
        Vector3 _pegLeftPivot, _pegLeftHome, _pegRightPivot, _pegRightHome;
        float _pegFov;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
            Mode = Ids.ModePractice;
            string arg = RepoPaths.Arg("-mode");
            if (arg == Ids.ModePractice || arg == Ids.ModeAssessed) Mode = arg;
            _overlayDebug = RepoPaths.HasFlag("-overlayDebug");
            State = TaskState.Idle;
        }

        void OnEnable() { InstrumentBase.ActionStarted += OnActionStarted; }

        void OnDisable() { InstrumentBase.ActionStarted -= OnActionStarted; }

        void Start()
        {
            if (!_commandLineDone && RequestedOnCommandLine)
            {
                _commandLineDone = true;
                var _ = Enter();
            }
        }

        void Update()
        {
            TelemetryHub hub = TelemetryHub.Instance;
            bool sessionOpen = hub != null && hub.TaskRunning;
            // A shell screen (Home, menu, debrief, controls, a confirm) has the keyboard: F1/F2/V/M/Return/R are its keys then.
            bool keysBlocked = ShellState.BlockWorldInput;

            if (!Active)
            {
                if (Busy || _overlayDebug || sessionOpen || keysBlocked) return;
                if (Input.GetKeyDown(Config.EnterSceneKey)) { var _ = Enter(); }
                else if (Input.GetKeyDown(Config.LeaveSceneKey) && View != null && View.Showing && !View.TaskMode && !View.Busy) { var _ = View.Show(null); }
                return;
            }

            // Something else closed our session (another task began, or the hub aborted it).
            if (State == TaskState.Running && (!sessionOpen || hub.SessionId != _sessionId))
            {
                Debug.LogWarning("[CholeCvsTask] the chole_cvs session was closed outside this task; state set to Done.");
                State = TaskState.Done;
            }

            if (_equipPending) TryEquipStartTool();

            if (keysBlocked) return;

            if (!sessionOpen && !Busy)
            {
                if (!_overlayDebug && Input.GetKeyDown(Config.LeaveSceneKey)) { Leave(); return; }
                if (Input.GetKeyDown(Config.ExploreKey) && View != null) { Leave(); var _ = View.Next(); return; }
            }

            // Mode is chosen before the session opens; never mid-task (spec section 6).
            if (!sessionOpen && Input.GetKeyDown(Config.ModeKey)) ToggleMode();
            if (Input.GetKeyDown(Config.EndTaskKey) || Input.GetKeyDown(KeyCode.KeypadEnter)) EndTask();
            if (Input.GetKeyDown(Config.RestartKey)) Restart();
        }

        void LateUpdate()
        {
            if (!Active || PartsPaused) return;
            float dt = Time.unscaledDeltaTime;

            if (Retraction != null)
            {
                Retraction.Tick(dt);
                // Design section 3, row 1: held and retracted at least RetractMinDeg for HoldS.
                if (Running && Retraction.IsHeld && Retraction.IsRetracted) _retractHeld += dt;
                else _retractHeld = 0f;
                if (_retractHeld >= HoldS) Complete(CholeSteps.RetractGallbladder);
            }

            for (int i = 0; i < _parts.Count; i++)
            {
                ICholePart p = _parts[i];
                if (p == null) continue;
                try { p.Tick(dt); }
                catch (Exception e)
                {
                    Debug.LogError("[CholeCvsTask] part " + p.GetType().Name + " threw in Tick and is no longer ticked: " + e);
                    _parts[i] = null;
                }
            }

            TelemetryHub hub = TelemetryHub.Instance;
            if (Running && TimeLimitS > 0f && hub != null && hub.TaskTime >= TimeLimitS)
            {
                Debug.Log("[CholeCvsTask] time limit " + TimeLimitS.ToString("F0", CultureInfo.InvariantCulture) + " s from the task file reached; task ended.");
                EndTask();
            }
        }

        // ------------------------------------------------------------------------------------------
        // Session

        /// <summary>
        /// Writes step_complete:&lt;step&gt; now. Only while running, only for a name in Steps, at most
        /// once per session. Returns true when the line was written.
        /// </summary>
        public bool Complete(string step)
        {
            TelemetryHub hub = TelemetryHub.Instance;
            if (State != TaskState.Running || hub == null || !hub.TaskRunning || string.IsNullOrEmpty(step)) return false;
            if (_done.Contains(step)) return false;
            if (Steps == null || Array.IndexOf(Steps, step) < 0)
            {
                if (_refused.Add(step))
                    Debug.LogError("[CholeCvsTask] step '" + step + "' is not in the chole_cvs step list (" + StepSource() + "); not written. Tell C or fix the part.");
                return false;
            }
            string evt = Ids.StepComplete(step);
            if (!Ids.IsValidEvent(evt))
            {
                if (_refused.Add(step)) Debug.LogError("[CholeCvsTask] step name '" + step + "' cannot be used in an event; not written.");
                return false;
            }
            hub.LogEvent(evt);
            _done.Add(step);
            return true;
        }

        /// <summary>Ends a running task normally (task_end). State becomes Done.</summary>
        public void EndTask()
        {
            if (State != TaskState.Running) return;
            TelemetryHub hub = TelemetryHub.Instance;
            if (hub != null && hub.TaskRunning && hub.SessionId == _sessionId) hub.EndTask();
            State = TaskState.Done;
        }

        /// <summary>Sets practice or assessed, only before the task starts. False when refused.</summary>
        public bool SetMode(string mode)
        {
            if (State != TaskState.Idle || (mode != Ids.ModePractice && mode != Ids.ModeAssessed)) return false;
            Mode = mode;
            ApplyModeToUi();
            return true;
        }

        /// <summary>Practice or assessed, only before the task starts.</summary>
        public void ToggleMode()
        {
            if (State != TaskState.Idle) return;
            Mode = Mode == Ids.ModePractice ? Ids.ModeAssessed : Ids.ModePractice;
            ApplyModeToUi();
        }

        /// <summary>
        /// Aborts a running session (no task_end, the record stays truthful), puts the tools home and
        /// calls ResetPart on the retraction and every part. The next tool action starts a new session.
        /// </summary>
        public void Restart()
        {
            if (!Active) return;
            TelemetryHub hub = TelemetryHub.Instance;
            if (State == TaskState.Running && hub != null && hub.TaskRunning && hub.SessionId == _sessionId) hub.AbortTask();
            State = TaskState.Idle;
            _sessionId = null;
            _done.Clear();
            _retractHeld = 0f;

            if (Left != null) Left.ResetTool();
            if (Right != null) Right.ResetTool();
            if (InstrumentRack.Instance != null) InstrumentRack.Instance.ResetHeld();

            if (Retraction != null) Retraction.ResetPart();
            for (int i = 0; i < _parts.Count; i++)
            {
                if (_parts[i] == null) continue;
                try { _parts[i].ResetPart(); }
                catch (Exception e) { Debug.LogError("[CholeCvsTask] part " + _parts[i].GetType().Name + " threw in ResetPart: " + e); }
            }
        }

        void OnActionStarted(ITelemetryTool tool)
        {
            if (!Active || Busy || State != TaskState.Idle) return;
            TelemetryHub hub = TelemetryHub.Instance;
            if (hub == null) return;
            if (hub.TaskRunning) return; // another task's session is open: never steal it
            _done.Clear();
            _retractHeld = 0f;
            hub.BeginTask(Ids.CholeCvs, CaseId, Mode);
            if (!hub.TaskRunning) { Debug.LogError("[CholeCvsTask] the hub did not open a session; task not started."); return; }
            _sessionId = hub.SessionId;
            State = TaskState.Running;
        }

        // ------------------------------------------------------------------------------------------
        // Scene

        /// <summary>
        /// Opens the task scene: loads the case through CaseView (no flip, no scale), builds the
        /// scene, moves camera, ports, homes and reach box, equips the right hand's start tool and
        /// builds every part. False (with one error logged) when it could not; the peg board stays.
        /// </summary>
        public Task<bool> Enter() { return Enter(null); }

        /// <summary>Enter on this case (task_launch); null uses "-case" with "-task chole_cvs", else CholeConfig.CaseId.</summary>
        public async Task<bool> Enter(string caseId)
        {
            if (Active || Busy) return Active;
            if (View == null) { Debug.LogError("[CholeCvsTask] no CaseView wired; chole_cvs cannot open."); return false; }
            TelemetryHub hub = TelemetryHub.Instance;
            if (hub != null && hub.TaskRunning) { Debug.LogWarning("[CholeCvsTask] a task is running; finish it before opening chole_cvs."); return false; }

            string caseArg = RequestedOnCommandLine ? RepoPaths.Arg("-case") : null;
            CaseId = !string.IsNullOrEmpty(caseId) ? caseId : !string.IsNullOrEmpty(caseArg) ? caseArg : Config.CaseId;

            Busy = true;
            try
            {
                if (PegTask != null) PegTask.enabled = false; // its keys and grasp start do nothing from here
                SavePegLayout();

                bool ok = await View.ShowForTask(CaseId);
                if (this == null) return false; // Play stopped while loading
                if (!ok)
                {
                    Debug.LogError("[CholeCvsTask] cannot open chole_cvs on " + CaseId + ": " + (View.LastError ?? "unknown error") + ". Staying on the peg board.");
                    RestorePeg(false);
                    return false;
                }

                string error;
                CholeScene scene = CholeScene.Build(View.Current, Config, Cam, out error);
                if (scene == null)
                {
                    Debug.LogError("[CholeCvsTask] cannot open chole_cvs on " + CaseId + ": " + error + ". Staying on the peg board.");
                    RestorePeg(true);
                    return false;
                }
                Scene = scene;

                LoadTaskFile();
                ApplyLayout(scene);

                State = TaskState.Idle;
                _sessionId = null;
                _done.Clear();
                _refused.Clear();
                _retractHeld = 0f;

                Retraction = new GallbladderRetraction();
                Retraction.Build(scene, this);
                BuildParts(scene);
                if (scene.ChoosePorts()) // parts may hide context organs or draw one see-through
                {
                    if (Left != null) { Left.Pivot = scene.LeftPivot; Left.ResetTool(); }
                    if (Right != null) { Right.Pivot = scene.RightPivot; Right.ResetTool(); }
                }

                if (_hud == null) _hud = gameObject.AddComponent<CholeHud>();
                _hud.Task = this;
                _hud.enabled = true;
                ApplyModeToUi();
                Debug.Log("[CholeCvsTask] chole_cvs ready on " + CaseId + " (" + _parts.Count + " part(s)). The first tool action starts the task.");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("[CholeCvsTask] opening chole_cvs threw: " + e + ". Back to the peg board.");
                if (Scene != null) Leave();
                else RestorePeg(true);
                return false;
            }
            finally
            {
                Busy = false;
            }
        }

        /// <summary>
        /// Back to the peg board: aborts a running session, disposes parts (reverse order), the
        /// retraction and the scene, gives both hands their graspers back, restores the peg-board
        /// workspace, pivots, homes and camera, and re-enables the peg task.
        /// </summary>
        public void Leave()
        {
            if (!Active) return;
            TelemetryHub hub = TelemetryHub.Instance;
            if (State == TaskState.Running && hub != null && hub.TaskRunning && hub.SessionId == _sessionId) hub.AbortTask();
            State = TaskState.Idle;
            _sessionId = null;

            for (int i = _parts.Count - 1; i >= 0; i--)
            {
                if (_parts[i] == null) continue;
                try { _parts[i].Dispose(); }
                catch (Exception e) { Debug.LogError("[CholeCvsTask] part " + _parts[i].GetType().Name + " threw in Dispose: " + e); }
            }
            _parts.Clear();
            if (Retraction != null) { Retraction.Dispose(); Retraction = null; }
            if (Scene != null) { Scene.Dispose(); Scene = null; }
            if (_hud != null) _hud.enabled = false;
            _equipPending = false;
            RestorePeg(true);
        }

        void BuildParts(CholeScene scene)
        {
            _parts.Clear();
            var types = new HashSet<Type>();
            for (int i = 0; i < PartFactories.Count; i++)
            {
                Func<ICholePart> factory = PartFactories[i];
                if (factory == null) continue;
                ICholePart part = null;
                try
                {
                    part = factory();
                    if (part == null) continue;
                    if (!types.Add(part.GetType()))
                    {
                        Debug.LogWarning("[CholeCvsTask] part " + part.GetType().Name + " is registered twice; second one skipped.");
                        continue;
                    }
                    part.Build(scene, this);
                    _parts.Add(part);
                }
                catch (Exception e)
                {
                    Debug.LogError("[CholeCvsTask] part " + (part != null ? part.GetType().Name : "factory " + i) + " failed to build and is left out: " + e);
                    if (part != null) { try { part.Dispose(); } catch (Exception) { } }
                }
            }
        }

        void SavePegLayout()
        {
            if (Left != null) { _pegLeftPivot = Left.Pivot; _pegLeftHome = Left.Home; }
            if (Right != null) { _pegRightPivot = Right.Pivot; _pegRightHome = Right.Home; }
            if (Cam != null) _pegFov = Cam.fieldOfView;
        }

        void ApplyLayout(CholeScene scene)
        {
            InstrumentRack rack = InstrumentRack.Instance;
            // Graspers back in both hands before moving ports, so nothing is parked at the old box.
            if (rack != null && rack.Ready)
            {
                if (Left != null) rack.Equip(Left, null);
                if (Right != null) rack.Equip(Right, null);
            }
            if (Left != null) { Left.Pivot = scene.LeftPivot; Left.Home = scene.LeftHome; Left.ResetTool(); Left.ShadowOnBoard = false; }
            if (Right != null) { Right.Pivot = scene.RightPivot; Right.Home = scene.RightHome; Right.ResetTool(); Right.ShadowOnBoard = false; }
            if (DesktopInput != null)
            {
                Transform ct = Cam != null ? Cam.transform : null;
                Vector3 r = ct != null ? ct.right : Vector3.right;
                Vector3 u = ct != null ? ct.up : Vector3.up;
                Vector3 f = ct != null ? ct.forward : Vector3.forward;
                DesktopInput.SetWorkspace(scene.ReachMin, scene.ReachMax, r, u, f, scene.MetersPerScreenHeight);
                DesktopInput.ShowHud = false;
            }
            _equipPending = true;
            TryEquipStartTool();
        }

        // The rack may not be ready in the first frames (command-line start): retried every frame.
        void TryEquipStartTool()
        {
            InstrumentRack rack = InstrumentRack.Instance;
            if (rack == null || !rack.Ready || Right == null) return;
            if (rack.Get(Config.RightStartTool) == null) return;
            if (rack.Equip(Right, Config.RightStartTool)) _equipPending = false;
        }

        void ApplyModeToUi()
        {
            // Assessed: no hints, so the rack does not name the structure under the tip (Contract 4).
            if (InstrumentRack.Instance != null) InstrumentRack.Instance.ShowContactName = Mode == Ids.ModePractice;
        }

        // Peg board back. showBoard false: the case view already put the board back (failed load).
        void RestorePeg(bool showBoard)
        {
            InstrumentRack rack = InstrumentRack.Instance;
            if (rack != null)
            {
                if (rack.Ready)
                {
                    if (Left != null) rack.Equip(Left, null);
                    if (Right != null) rack.Equip(Right, null);
                }
                rack.ShowContactName = true;
            }
            if (DesktopInput != null)
            {
                DesktopInput.ResetWorkspace();
                DesktopInput.ShowHud = true;
            }
            if (Left != null) { Left.Pivot = _pegLeftPivot; Left.Home = _pegLeftHome; }
            if (Right != null) { Right.Pivot = _pegRightPivot; Right.Home = _pegRightHome; }
            if (showBoard && View != null && View.Showing) { var _ = View.Show(null); }
            if (Cam != null && _pegFov > 0f) Cam.fieldOfView = _pegFov;
            if (PegTask != null)
            {
                PegTask.enabled = true;
                PegTask.Restart(); // tools home and objects back on their start pegs; no session is open
            }
        }

        // ------------------------------------------------------------------------------------------
        // Task file (Contract 3, owner C)

        [Serializable]
        class TaskFile
        {
            public string task_id;
            public string[] steps;
        }

        [Serializable]
        class TimeMetric
        {
            public float max = -1f;
        }

        void LoadTaskFile()
        {
            Steps = CholeSteps.Proposed;
            StepsFromTaskFile = false;
            TimeLimitS = 0f;
            string path = null;
            try
            {
                string root = RepoPaths.RepoRoot;
                if (root != null) path = Path.Combine(Path.Combine(Path.Combine(root, "contracts"), "tasks"), Ids.CholeCvs + ".json");
                if (path == null || !File.Exists(path))
                {
                    Debug.LogWarning("[CholeCvsTask] " + (path ?? "contracts/tasks/chole_cvs.json") + " not found; using B's proposed step names, not confirmed by C: "
                                   + string.Join(", ", CholeSteps.Proposed));
                    return;
                }
                string text = File.ReadAllText(path);
                TaskFile file = JsonUtility.FromJson<TaskFile>(text);
                if (file == null || file.steps == null || file.steps.Length == 0)
                {
                    Debug.LogError("[CholeCvsTask] " + path + " has no steps; using B's proposed step names. Tell C.");
                    return;
                }
                if (!string.IsNullOrEmpty(file.task_id) && file.task_id != Ids.CholeCvs)
                {
                    Debug.LogError("[CholeCvsTask] " + path + " has task_id '" + file.task_id + "'; using B's proposed step names. Tell C.");
                    return;
                }
                var seen = new HashSet<string>();
                for (int i = 0; i < file.steps.Length; i++)
                {
                    string s = file.steps[i];
                    if (!Ids.IsValidStepName(s) || !seen.Add(s))
                    {
                        Debug.LogError("[CholeCvsTask] " + path + " has an invalid or repeated step name '" + s + "'; using B's proposed step names. Tell C.");
                        return;
                    }
                }
                Steps = file.steps;
                StepsFromTaskFile = true;
                for (int i = 0; i < CholeSteps.Proposed.Length; i++)
                    if (!seen.Contains(CholeSteps.Proposed[i]))
                        Debug.LogWarning("[CholeCvsTask] " + path + " does not list '" + CholeSteps.Proposed[i] + "'; that step will never be written.");

                float max = ReadTimeMax(text);
                if (max > 0f) TimeLimitS = max;
            }
            catch (Exception e)
            {
                Debug.LogError("[CholeCvsTask] could not read " + (path ?? "the task file") + " (" + e.Message + "); using B's proposed step names.");
                Steps = CholeSteps.Proposed;
                StepsFromTaskFile = false;
                TimeLimitS = 0f;
            }
        }

        // metrics.time_s.max, or -1 when absent. JsonUtility cannot tell a missing number from 0, so
        // the time_s object is cut out and read alone, and only a present "max" key counts.
        static float ReadTimeMax(string json)
        {
            int metrics = json.IndexOf("\"metrics\"", StringComparison.Ordinal);
            if (metrics < 0) return -1f;
            int key = json.IndexOf("\"time_s\"", metrics, StringComparison.Ordinal);
            if (key < 0) return -1f;
            int open = json.IndexOf('{', key);
            if (open < 0) return -1f;
            int depth = 0, close = -1;
            for (int i = open; i < json.Length; i++)
            {
                if (json[i] == '{') depth++;
                else if (json[i] == '}' && --depth == 0) { close = i; break; }
            }
            if (close < 0) return -1f;
            string obj = json.Substring(open, close - open + 1);
            if (obj.IndexOf("\"max\"", StringComparison.Ordinal) < 0) return -1f;
            TimeMetric m = JsonUtility.FromJson<TimeMetric>(obj);
            return m != null ? m.max : -1f;
        }

        string StepSource()
        {
            return StepsFromTaskFile ? "contracts/tasks/chole_cvs.json" : "B's proposal, not confirmed by C";
        }

        void OnDestroy()
        {
            if (Active)
            {
                for (int i = _parts.Count - 1; i >= 0; i--)
                {
                    if (_parts[i] == null) continue;
                    try { _parts[i].Dispose(); } catch (Exception) { }
                }
                _parts.Clear();
                if (Retraction != null) Retraction.Dispose();
                if (Scene != null) Scene.Dispose();
                Scene = null;
            }
            if (Instance == this) Instance = null;
        }
    }
}
