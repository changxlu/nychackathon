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
    /// </summary>
    public class PegTransferTask : MonoBehaviour
    {
        public const string TaskId = Ids.FlsPegTransfer;
        public const string CaseId = "case_000"; // peg board, no scan

        public enum Phase { Idle, TransferOut, TransferBack, Done }

        public Phase Current { get; private set; }
        /// <summary>"practice" or "assessed". Only changeable while Idle. "-mode assessed" on the command line sets the initial value.</summary>
        public string Mode { get; private set; }
        public int Drops { get; private set; }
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
            PegObject.Dropped += OnDropped;
        }

        void OnDisable()
        {
            Grasper.Grasped -= OnGrasped;
            PegObject.Seated -= OnSeated;
            PegObject.Dropped -= OnDropped;
        }

        static string[] LoadSteps()
        {
            string[] defaults = { "transfer_out", "transfer_back" };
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
                    Debug.LogError("[PegTransferTask] " + path + " does not list exactly 2 distinct steps; using transfer_out / transfer_back. Tell C.");
                    return defaults;
                }
                if (!string.IsNullOrEmpty(file.task_id) && file.task_id != TaskId)
                {
                    Debug.LogError("[PegTransferTask] " + path + " has task_id '" + file.task_id + "', expected '" + TaskId + "'; using transfer_out / transfer_back. Tell C.");
                    return defaults;
                }
                // TelemetryHub refuses events outside the closed vocabulary, so a step name the
                // vocabulary check rejects would silently lose both step_complete events.
                if (!Ids.IsValidEvent(Ids.StepComplete(file.steps[0])) || !Ids.IsValidEvent(Ids.StepComplete(file.steps[1])))
                {
                    Debug.LogError("[PegTransferTask] " + path + " has a step name that is not letters, digits and '_'; using transfer_out / transfer_back. Tell C.");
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

        public void ToggleMode()
        {
            if (Current != Phase.Idle) return;
            Mode = Mode == Ids.ModePractice ? Ids.ModeAssessed : Ids.ModePractice;
        }

        /// <summary>Starts the clock. Called on Enter or automatically on the first grasp.</summary>
        public void StartTask()
        {
            if (Current != Phase.Idle) return;
            Drops = 0;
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
            Current = Phase.Idle;
        }

        void OnGrasped(Grasper g, PegObject obj)
        {
            if (Current == Phase.Idle) StartTask();
        }

        void OnDropped(PegObject obj, string toolId)
        {
            if (Current != Phase.TransferOut && Current != Phase.TransferBack) return;
            Drops++;
            if (TelemetryHub.Instance != null) TelemetryHub.Instance.LogEvent(Ids.Drop, toolId);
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
