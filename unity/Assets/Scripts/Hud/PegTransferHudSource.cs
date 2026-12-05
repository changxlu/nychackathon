using System.Collections.Generic;
using SurgSim.Core;

namespace SurgSim.Hud
{
    /// <summary>
    /// Adapts PegTransferTask to the HUD. Reads public members only: Mode, Current, Drops, Steps and the board's
    /// peg counts. Steps are transfer_out then transfer_back. Elapsed time is TelemetryHub.TaskTime, so it is the
    /// same clock the session file uses. Assists are not reported (-1): the peg task has none.
    /// Safe if the task is destroyed: every member then returns an idle value.
    /// </summary>
    public sealed class PegTransferHudSource : ITaskHudSource, ITaskHudStepStates, ITaskHudStepDetail
    {
        static readonly string[] DefaultSteps = { "transfer_out", "transfer_back" };

        readonly PegTransferTask task;

        int cacheA = -1, cacheB = -1;
        string cacheText;

        public PegTransferHudSource(PegTransferTask task)
        {
            this.task = task;
        }

        public string TaskId { get { return PegTransferTask.TaskId; } }

        public string Mode
        {
            get { return task != null ? task.Mode : null; }
        }

        public IReadOnlyList<string> Steps
        {
            get
            {
                if (task == null) return DefaultSteps;
                string[] s = task.Steps;
                return s != null && s.Length > 0 ? s : DefaultSteps;
            }
        }

        public int CurrentStep
        {
            get
            {
                if (task == null) return -1;
                switch (task.Current)
                {
                    case PegTransferTask.Phase.TransferOut: return 0;
                    case PegTransferTask.Phase.TransferBack: return 1;
                    default: return -1;
                }
            }
        }

        public bool Running
        {
            get
            {
                if (task == null) return false;
                PegTransferTask.Phase p = task.Current;
                return p == PegTransferTask.Phase.TransferOut || p == PegTransferTask.Phase.TransferBack;
            }
        }

        public bool Done
        {
            get { return task != null && task.Current == PegTransferTask.Phase.Done; }
        }

        public double ElapsedSeconds
        {
            get
            {
                if (task == null || task.Current == PegTransferTask.Phase.Idle) return 0.0;
                TelemetryHub hub = TelemetryHub.Instance;
                if (hub == null) return 0.0;
                double t = hub.TaskTime;
                return t > 0.0 ? t : 0.0;
            }
        }

        public int Drops
        {
            get { return task != null ? task.Drops : 0; }
        }

        public int Assists
        {
            get { return -1; }
        }

        public bool IsStepDone(int index)
        {
            if (task == null) return false;
            PegTransferTask.Phase p = task.Current;
            if (p == PegTransferTask.Phase.Done) return index == 0 || index == 1;
            return index == 0 && p == PegTransferTask.Phase.TransferBack;
        }

        /// <summary>"seated/total" pegs for the step being worked on, "total/total" for a finished step, null for the rest.</summary>
        public string GetStepDetail(int index)
        {
            if (task == null || task.Board == null) return null;
            int total = task.Board.Objects.Count;
            if (total <= 0) return null;
            int a;
            if (IsStepDone(index)) a = total;
            else if (index == CurrentStep)
            {
                // transfer_out ends with every object on the right-hand pegs, transfer_back with every one on the left.
                a = task.Board.CountOn(index != 0);
            }
            else return null;

            if (a != cacheA || total != cacheB || cacheText == null)
            {
                cacheA = a;
                cacheB = total;
                cacheText = a + "/" + total;
            }
            return cacheText;
        }
    }
}
