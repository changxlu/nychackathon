// Pure C#. No UnityEngine references. Which controller(s) a cue's rumble goes to (unity/docs/feedback.md).
using System;

namespace SurgSim.Feedback
{
    public static class RumbleRouting
    {
        /// <summary>
        /// hand "both" -> both; "left"; "right"; "tool" (or null/unknown): tool id ending "_L" -> left only,
        /// ending "_R" -> right only, any other tool or null -> both. Strings are compared ordinal (exact case).
        /// </summary>
        public static void HandsFor(string hand, string toolId, out bool left, out bool right)
        {
            if (string.Equals(hand, "both", StringComparison.Ordinal)) { left = true; right = true; return; }
            if (string.Equals(hand, "left", StringComparison.Ordinal)) { left = true; right = false; return; }
            if (string.Equals(hand, "right", StringComparison.Ordinal)) { left = false; right = true; return; }

            if (toolId != null)
            {
                if (toolId.EndsWith("_L", StringComparison.Ordinal)) { left = true; right = false; return; }
                if (toolId.EndsWith("_R", StringComparison.Ordinal)) { left = false; right = true; return; }
            }
            left = true;
            right = true;
        }
    }
}
