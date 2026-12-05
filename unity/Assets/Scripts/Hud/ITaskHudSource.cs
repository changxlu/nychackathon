using System.Collections.Generic;

namespace SurgSim.Hud
{
    /// <summary>
    /// What the in-task HUD reads. Pull model: the HUD asks every frame, the source answers from its own
    /// state. Nothing here is a score. Every member must be cheap and must not allocate.
    /// Implemented by PegTransferHudSource (reads PegTransferTask).
    /// </summary>
    public interface ITaskHudSource
    {
        /// <summary>Task ID from AGENTS.md 2.3 (for example fls_peg_transfer, chole_cvs), or null.</summary>
        string TaskId { get; }

        /// <summary>"practice" or "assessed" (Contract 2 header), or null when unknown.</summary>
        string Mode { get; }

        /// <summary>Step names in order, as in contracts/tasks/&lt;task_id&gt;.json. Never null.</summary>
        IReadOnlyList<string> Steps { get; }

        /// <summary>Index into Steps of the step being worked on, or -1 when none (idle, finished).</summary>
        int CurrentStep { get; }

        /// <summary>True between task_start and task_end.</summary>
        bool Running { get; }

        /// <summary>True once task_end was seen. Stays true until the next task starts.</summary>
        bool Done { get; }

        /// <summary>Seconds since task_start. Holds the final value after the task ends, 0 before it starts.</summary>
        double ElapsedSeconds { get; }

        /// <summary>Count of drop events in this attempt.</summary>
        int Drops { get; }

        /// <summary>Count of hints, quiz helps and spoken answers as reported by the source, or -1 when it does not report them.</summary>
        int Assists { get; }
    }

    /// <summary>
    /// Optional. A source that can finish steps out of order implements this so the checklist ticks the right
    /// rows. Without it the HUD ticks every step before CurrentStep (and all of them once Done).
    /// </summary>
    public interface ITaskHudStepStates
    {
        bool IsStepDone(int index);
    }

    /// <summary>
    /// Optional. A short factual note for a row, such as "3/6". Return null for no note. Polled about ten
    /// times a second. Must be a count or a name, never a score, a pass or fail, or a grade.
    /// </summary>
    public interface ITaskHudStepDetail
    {
        string GetStepDetail(int index);
    }

    /// <summary>
    /// Optional. A source that is only valid in some scene states implements this. The HUD hides the card while
    /// Showable is false. Polled every frame: must be cheap.
    /// </summary>
    public interface ITaskHudGate
    {
        bool Showable { get; }
    }
}
