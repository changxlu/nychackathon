// Pure C#. No UnityEngine references. AGENTS.md section 2.3 names.
// SurgSim.Core is the namespace Runtime and Overlay compile against.
namespace SurgSim.Core
{
    public static class Ids
    {
        // Tool IDs
        public const string GrasperL = "grasper_L";
        public const string GrasperR = "grasper_R";
        public const string Scissors = "scissors";
        public const string ClipApplier = "clip_applier";
        public const string Hook = "hook";
        public const string LiverRetractor = "liver_retractor";
        public const string RetrievalBag = "retrieval_bag";
        public const string SuctionIrrigator = "suction_irrigator";
        public const string Scope = "scope";

        // Task IDs
        public const string FlsPegTransfer = "fls_peg_transfer";
        public const string FlsPatternCut = "fls_pattern_cut";
        public const string CholeCvs = "chole_cvs";

        // Structure IDs: contracts/ids.json (schema_version 1). Keep this list in step with that file.
        public const string Liver = "liver";
        public const string Gallbladder = "gallbladder";
        public const string CysticDuct = "cystic_duct";
        public const string CysticArtery = "cystic_artery";
        public const string CommonBileDuct = "common_bile_duct";
        public const string CommonHepaticDuct = "common_hepatic_duct";
        public const string RightHepaticArtery = "right_hepatic_artery";
        public const string Stomach = "stomach";
        public const string Colon = "colon";
        public const string Duodenum = "duodenum";
        public const string Pancreas = "pancreas";
        public const string PortalVeinAndSplenicVein = "portal_vein_and_splenic_vein";

        public static readonly string[] Structures =
        {
            Liver, Gallbladder, CysticDuct, CysticArtery, CommonBileDuct, CommonHepaticDuct, RightHepaticArtery,
            Stomach, Colon, Duodenum, Pancreas, PortalVeinAndSplenicVein,
        };

        public static bool IsValidStructure(string id)
        {
            return !string.IsNullOrEmpty(id) && System.Array.IndexOf(Structures, id) >= 0;
        }

        // Events (closed list)
        public const string TaskStart = "task_start";
        public const string TaskEnd = "task_end";
        public const string Drop = "drop";
        public const string OverlayAnswer = "overlay_answer";
        public const string TalkStart = "talk_start";
        public const string TalkEnd = "talk_end";

        public const string StepCompletePrefix = "step_complete:";
        public const string CriticalContactPrefix = "critical_contact:";
        public const string ClipPlacedPrefix = "clip_placed:";
        public const string CutPrefix = "cut:";

        // Session modes
        public const string ModePractice = "practice";
        public const string ModeAssessed = "assessed";

        public static string StepComplete(string step) { return StepCompletePrefix + step; }
        public static string CriticalContact(string structureId) { return CriticalContactPrefix + structureId; }
        public static string ClipPlaced(string structureId) { return ClipPlacedPrefix + structureId; }
        public static string Cut(string structureId) { return CutPrefix + structureId; }

        /// <summary>
        /// True for exactly the nine tool IDs of AGENTS.md 2.3 (the tool_id enum in
        /// contracts/telemetry.schema.json and the "tools" list in contracts/ids.json). Case-sensitive,
        /// no trimming; null is false.
        /// </summary>
        public static bool IsValidTool(string tool)
        {
            return tool == GrasperL || tool == GrasperR || tool == Scissors || tool == ClipApplier || tool == Hook
                || tool == LiverRetractor || tool == RetrievalBag || tool == SuctionIrrigator || tool == Scope;
        }

        /// <summary>
        /// Structure ID as contracts/telemetry.schema.json defines it: ^[a-z][a-z0-9_]*$
        /// (AGENTS.md 2.3: lowercase with underscores). ASCII only, the whole string must match.
        /// </summary>
        public static bool IsValidStructureId(string structureId)
        {
            return structureId != null && IsLowerId(structureId, 0);
        }

        /// <summary>
        /// Step name as the schema allows it after "step_complete:": ^[a-z][a-z0-9_]*$,
        /// the same shape as a structure ID.
        /// </summary>
        public static bool IsValidStepName(string step)
        {
            return step != null && IsLowerId(step, 0);
        }

        /// <summary>
        /// Closed-list check, the same language as the "event" pattern in contracts/telemetry.schema.json:
        /// ^(task_start|task_end|drop|overlay_answer|talk_start|talk_end|step_complete:[a-z][a-z0-9_]*|
        ///   (critical_contact|clip_placed|cut):[a-z][a-z0-9_]*)$
        /// Fixed events must match exactly; parameterised events need a known prefix followed by a
        /// step name or structure ID (lowercase letter first, then lowercase letters, digits, underscores).
        /// </summary>
        public static bool IsValidEvent(string evt)
        {
            if (string.IsNullOrEmpty(evt)) return false;
            switch (evt)
            {
                case TaskStart:
                case TaskEnd:
                case Drop:
                case OverlayAnswer:
                case TalkStart:
                case TalkEnd:
                    return true;
            }
            return HasIdSuffix(evt, StepCompletePrefix)
                || HasIdSuffix(evt, CriticalContactPrefix)
                || HasIdSuffix(evt, ClipPlacedPrefix)
                || HasIdSuffix(evt, CutPrefix);
        }

        private static bool HasIdSuffix(string evt, string prefix)
        {
            return evt.StartsWith(prefix, System.StringComparison.Ordinal) && IsLowerId(evt, prefix.Length);
        }

        // s[start..] matches [a-z][a-z0-9_]* to the end of the string. No allocation.
        private static bool IsLowerId(string s, int start)
        {
            if (start >= s.Length) return false;
            char first = s[start];
            if (first < 'a' || first > 'z') return false;
            for (int i = start + 1; i < s.Length; i++)
            {
                char c = s[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_';
                if (!ok) return false;
            }
            return true;
        }
    }
}
