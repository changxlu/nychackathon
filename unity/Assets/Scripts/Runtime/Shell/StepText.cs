using System.Collections.Generic;
using SurgSim.Core;

namespace SurgSim.Shell
{
    /// <summary>
    /// Fixed one-line instructions per step and the display names of tasks (spec section 3.2). Facts only:
    /// no numbers, no praise. Step order comes from the task file (CholeCvsTask.Steps, PegTransferTask.Steps);
    /// DefaultSteps is only the fallback when a task is not in the scene.
    /// </summary>
    public static class StepText
    {
        public const string BeginChole = "Begin when ready";
        public const string BeginPeg = "Grasp a peg to begin";
        public const string AllDone = "All steps done. End task when ready.";

        static readonly Dictionary<string, string> Lines = new Dictionary<string, string>
        {
            { "retract_gallbladder", "Retract the fundus up and over the liver" },
            { "clear_triangle", "Clear fat from the hepatocystic triangle" },
            { "expose_cystic_plate", "Expose the lower cystic plate" },
            { "critical_view", "Show two structures entering the gallbladder" },
            { "clip_duct", "Clip the cystic duct" },
            { "clip_artery", "Clip the cystic artery" },
            { "divide_duct", "Divide the duct between clips" },
            { "divide_artery", "Divide the artery between clips" },
            { "transfer_out", "Move all six pegs across" },
            { "transfer_back", "Move them back" },
        };

        static readonly string[] CholeSteps =
        {
            "retract_gallbladder", "clear_triangle", "expose_cystic_plate", "critical_view",
            "clip_duct", "clip_artery", "divide_duct", "divide_artery",
        };

        static readonly string[] PegSteps = { "transfer_out", "transfer_back" };

        /// <summary>The one-liner for a step; an unknown step shows its name with spaces.</summary>
        public static string For(string step)
        {
            if (string.IsNullOrEmpty(step)) return "";
            string line;
            return Lines.TryGetValue(step, out line) ? line : Humanize(step);
        }

        /// <summary>"Lap chole" / "Peg transfer"; anything else is the task id with spaces.</summary>
        public static string TaskName(string taskId)
        {
            if (taskId == Ids.CholeCvs) return "Lap chole";
            if (taskId == Ids.FlsPegTransfer) return "Peg transfer";
            return Humanize(taskId);
        }

        /// <summary>"Practice" / "Assessed".</summary>
        public static string ModeName(string mode)
        {
            if (mode == Ids.ModeAssessed) return "Assessed";
            if (mode == Ids.ModePractice) return "Practice";
            return string.IsNullOrEmpty(mode) ? "" : Humanize(mode);
        }

        /// <summary>The published step list for a task id (fallback only).</summary>
        public static string[] DefaultSteps(string taskId)
        {
            if (taskId == Ids.CholeCvs) return (string[])CholeSteps.Clone();
            if (taskId == Ids.FlsPegTransfer) return (string[])PegSteps.Clone();
            return new string[0];
        }

        /// <summary>"cystic_duct" -> "cystic duct".</summary>
        public static string Humanize(string id)
        {
            return string.IsNullOrEmpty(id) ? "" : id.Replace('_', ' ');
        }
    }
}
