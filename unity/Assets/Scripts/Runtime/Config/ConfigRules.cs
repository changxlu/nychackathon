// Pure C#. No UnityEngine. Compiled by Unity and by the dotnet config tests.
using SurgSim.Core;

namespace SurgSim.Config
{
    /// <summary>Shared ID and value checks for config files (AGENTS.md 2.3).</summary>
    public static class ConfigRules
    {
        /// <summary>AGENTS.md 2.3 closed task list.</summary>
        public static readonly string[] KnownTaskIds = { Ids.FlsPegTransfer, Ids.FlsPatternCut, Ids.CholeCvs };

        /// <summary>Tasks that run in the box trainer, not on scan anatomy.</summary>
        public static readonly string[] BoxTrainerTaskIds = { Ids.FlsPegTransfer, Ids.FlsPatternCut };

        /// <summary>Case ID used for the box trainer (no anatomy, no manifest).</summary>
        public const string BoxTrainerCaseId = "case_000";

        /// <summary>Non-empty, only a-z, 0-9 and '_'.</summary>
        public static bool IsSnakeId(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_';
                if (!ok) return false;
            }
            return true;
        }

        /// <summary>case_ followed by exactly three digits.</summary>
        public static bool IsCaseId(string s)
        {
            if (s == null || s.Length != 8 || !s.StartsWith("case_", System.StringComparison.Ordinal)) return false;
            for (int i = 5; i < 8; i++)
                if (s[i] < '0' || s[i] > '9') return false;
            return true;
        }

        /// <summary>"practice" or "assessed".</summary>
        public static bool IsMode(string s)
        {
            return s == Ids.ModePractice || s == Ids.ModeAssessed;
        }

        /// <summary>True if the task ID is in AGENTS.md 2.3.</summary>
        public static bool IsKnownTaskId(string s)
        {
            return System.Array.IndexOf(KnownTaskIds, s) >= 0;
        }

        /// <summary>True for a box-trainer task.</summary>
        public static bool IsBoxTrainerTask(string s)
        {
            return System.Array.IndexOf(BoxTrainerTaskIds, s) >= 0;
        }
    }
}
