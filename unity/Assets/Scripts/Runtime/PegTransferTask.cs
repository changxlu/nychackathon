using System;
using System.IO;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// FLS peg transfer state machine. Emits only events from the closed vocabulary:
    /// task_start (via TelemetryHub.BeginTask), step_complete:&lt;step&gt;, drop, task_end.
    /// Step names come from contracts/tasks/fls_peg_transfer.json (Contract 3) when present.
    /// No scoring here: C computes every number from the telemetry.
    ///
    /// Start (owner B decision 4c). The task starts at the first successful grasp and at no other
    /// moment; no key or button starts it. Grasper raises Grasped inside the call that closes the
    /// jaw, OnGrasped calls StartTask in that same call, and TelemetryHub.BeginTask writes the
    /// header and task_start there with t = 0. Pose lines are only written while a task is running,
    /// so task_start is always in the file before the first pose line of that grasp, and the first
    /// pose line carries t = 0.
    ///
    /// Drop (owner B decision 4b). `drop` is written for PegObject.Dropped only: a released object
    /// that left the field the tips can reach, or fell past the table, and had to be put back. An
    /// object released in mid-air that lands on the board or table inside the field is retrievable
    /// (PegObject.Landed): nothing is written and the learner picks it up again.
    ///
    /// The mode ("practice" or "assessed") only goes into the session header. The start rule, the
    /// drop rule and the seating of objects are identical in both modes.
    /// </summary>
    public class PegTransferTask : MonoBehaviour
    {
        // Everything specific to this task is here and in PegTransferSceneBuilder (board geometry).
        public const string TaskId = Ids.FlsPegTransfer;
        public const string CaseId = "case_000"; // peg board, no scan
        /// <summary>Step names used when contracts/tasks/fls_peg_transfer.json is missing or unusable.</summary>
        static readonly string[] DefaultSteps = { "transfer_out", "transfer_back" };

        public enum Phase { Idle, TransferOut, TransferBack, Done }

        public Phase Current { get; private set; }
        /// <summary>"practice" or "assessed". Only changeable while Idle. "-mode assessed" on the command line sets the initial value.</summary>
        public string Mode { get; private set; }
        /// <summary>
        /// Number of `drop` lines written to the current session. It is incremented only together
        /// with the write, so it always equals the count of drop lines in the session file.
        /// </summary>
        public int Drops { get; private set; }
        /// <summary>
        /// Releases of the current session that ended off a peg but inside the reachable field
        /// (PegObject.Landed). Not in telemetry, so it is not a metric and must not be shown to a
        /// learner as a number (AGENTS.md 2.6). For tests and for a "pick it up again" cue.
        /// </summary>
        public int Landings { get; private set; }
        public string[] Steps { get; private set; }

        public PegTransferSceneBuilder Board;
        public Grasper[] Tools;

        [Serializable]
        class TaskFile
        {
            public string task_id;
            public string[] steps;
        }

        void Awake()
        {
            Mode = Ids.ModePractice;
            string arg = RepoPaths.Arg("-mode");
            if (arg == Ids.ModePractice || arg == Ids.ModeAssessed) Mode = arg;
            else if (!string.IsNullOrEmpty(arg))
                Debug.LogError("[PegTransferTask] -mode must be 'practice' or 'assessed', got '" + arg + "'. Using practice.");

            Current = Phase.Idle;
            Steps = LoadSteps();
        }

        void OnEnable()
        {
            Grasper.Grasped += OnGrasped;
            PegObject.Seated += OnSeated;
            PegObject.Landed += OnLanded;
            PegObject.Dropped += OnDropped;
        }

        void OnDisable()
        {
            Grasper.Grasped -= OnGrasped;
            PegObject.Seated -= OnSeated;
            PegObject.Landed -= OnLanded;
            PegObject.Dropped -= OnDropped;
        }

        static string[] LoadSteps()
        {
            string[] defaults = { DefaultSteps[0], DefaultSteps[1] };
            try
            {
                string root = RepoPaths.RepoRoot;
                if (root == null) return defaults;
                string path = Path.Combine(Path.Combine(Path.Combine(root, "contracts"), "tasks"), TaskId + ".json");
                if (!File.Exists(path)) return defaults;
                TaskFile file = JsonUtility.FromJson<TaskFile>(File.ReadAllText(path));
                if (file == null || file.steps == null || file.steps.Length != 2
                    || string.IsNullOrEmpty(file.steps[0]) || string.IsNullOrEmpty(file.steps[1])
                    || file.steps[0] == file.steps[1])
                {
                    Debug.LogError("[PegTransferTask] " + path + " does not list exactly 2 distinct steps; using " + defaults[0] + " / " + defaults[1] + ". Tell C.");
                    return defaults;
                }
                if (!string.IsNullOrEmpty(file.task_id) && file.task_id != TaskId)
                {
                    Debug.LogError("[PegTransferTask] " + path + " has task_id '" + file.task_id + "', expected '" + TaskId + "'; using " + defaults[0] + " / " + defaults[1] + ". Tell C.");
                    return defaults;
                }
                // TelemetryHub refuses events outside the closed vocabulary, so a step name the
                // vocabulary check rejects would silently lose both step_complete events.
                if (!Ids.IsValidEvent(Ids.StepComplete(file.steps[0])) || !Ids.IsValidEvent(Ids.StepComplete(file.steps[1])))
                {
                    Debug.LogError("[PegTransferTask] " + path + " has a step name that is not lowercase letters, digits and '_', starting with a letter; using " + defaults[0] + " / " + defaults[1] + ". Tell C.");
                    return defaults;
                }
                return new[] { file.steps[0], file.steps[1] };
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PegTransferTask] could not read task file, using default steps: " + e.Message);
                return defaults;
            }
        }

        /// <summary>Sets practice or assessed, only before the task starts. False when refused.</summary>
        public bool SetMode(string mode)
        {
            if (Current != Phase.Idle || (mode != Ids.ModePractice && mode != Ids.ModeAssessed)) return false;
            Mode = mode;
            return true;
        }

        public void ToggleMode()
        {
            if (Current != Phase.Idle) return;
            Mode = Mode == Ids.ModePractice ? Ids.ModeAssessed : Ids.ModePractice;
        }

        /// <summary>
        /// Starts the clock and the session: header and task_start at t = 0, phase TransferOut.
        /// The product calls it from one place only, OnGrasped at the first successful grasp
        /// (decision 4c: there is no start key). It is public for tests only; do not bind it to a
        /// key, a button or a socket command. Does nothing unless the phase is Idle.
        /// </summary>
        public void StartTask()
        {
            if (Current != Phase.Idle) return;
            Drops = 0;
            Landings = 0;
            Current = Phase.TransferOut;
            if (TelemetryHub.Instance != null) TelemetryHub.Instance.BeginTask(TaskId, CaseId, Mode);
        }

        /// <summary>Back to the start layout. An unfinished session is closed without task_end.</summary>
        public void Restart()
        {
            if (TelemetryHub.Instance != null) TelemetryHub.Instance.AbortTask();
            if (Tools != null)
                foreach (Grasper g in Tools) if (g != null) g.ResetTool();
            if (Board != null) Board.ResetObjects();
            Drops = 0;
            Landings = 0;
            Current = Phase.Idle;
        }

        // The one start of the task (decision 4c). Runs inside Grasper.SetClosed(true), after the
        // object is in the jaw and before any pose line of the new session exists.
        void OnGrasped(Grasper g, PegObject obj)
        {
            if (Current == Phase.Idle) StartTask();
        }

        // Released off a peg, came to rest inside the reachable field: retrievable, not a drop.
        void OnLanded(PegObject obj, string toolId)
        {
            if (Current != Phase.TransferOut && Current != Phase.TransferBack) return;
            Landings++;
        }

        // The object left the reachable field and was put back: the only case written as `drop`.
        void OnDropped(PegObject obj, string toolId)
        {
            if (Current != Phase.TransferOut && Current != Phase.TransferBack) return;
            TelemetryHub hub = TelemetryHub.Instance;
            // Count only what is written, so Drops equals the number of drop lines in the file.
            if (hub == null || !hub.TaskRunning) return;
            hub.LogEvent(Ids.Drop, toolId);
            Drops++;
        }

        void OnSeated(PegObject obj)
        {
            if (Board == null || Steps == null || Steps.Length < 2) return;
            TelemetryHub hub = TelemetryHub.Instance;
            if (Current == Phase.TransferOut && Board.AllOn(false))
            {
                if (hub != null) hub.LogEvent(Ids.StepComplete(Steps[0]));
                Current = Phase.TransferBack;
            }
            else if (Current == Phase.TransferBack && Board.AllOn(true))
            {
                if (hub != null)
                {
                    hub.LogEvent(Ids.StepComplete(Steps[1]));
                    hub.EndTask(); // writes task_end and closes the session file
                }
                Current = Phase.Done;
            }
        }
    }
}
