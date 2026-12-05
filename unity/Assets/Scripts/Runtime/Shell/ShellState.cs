using System;
using UnityEngine;

namespace SurgSim.Shell
{
    /// <summary>
    /// Global switches the Dextra shell shares with the older scripts (spec sections 1, 2 and 6).
    ///
    /// Active: the shell owns the screen. DesktopInput, CaseView, CholeHud, InstrumentRack, PlaybackHud and
    /// SiteRoomStage return early from OnGUI while it is true. Set by AppShell, false with -legacyHud.
    ///
    /// BlockWorldInput: a screen that needs the keyboard and mouse is open (Home, Esc menu, Debrief, Controls
    /// sheet). DesktopInput, InstrumentRack and CholeCvsTask skip world input while it reads true. It also reads
    /// true while any UiKit.InlineConfirm is showing (OpenConfirms > 0), whatever was last assigned, so a
    /// half-confirmed "Restart?" cannot be answered by a stray key in the scene.
    ///
    /// ReduceMotion and SeenTip are stored in PlayerPrefs ("dextra.reduceMotion", "dextra.seenTip").
    /// Nothing here touches telemetry.
    /// </summary>
    public static class ShellState
    {
        public const string ReduceMotionPref = "dextra.reduceMotion";
        public const string SeenTipPref = "dextra.seenTip";

        /// <summary>True while the shell UI is installed and the legacy IMGUI text must stay hidden.</summary>
        public static bool Active;

        static bool blockRequested;

        /// <summary>
        /// True while a modal screen or an inline confirm is open. Assign it from the shell (modal open or not);
        /// read it from input code. Reads true while OpenConfirms > 0 even after false was assigned.
        /// </summary>
        public static bool BlockWorldInput
        {
            get { return blockRequested || OpenConfirms > 0; }
            set { blockRequested = value; }
        }

        /// <summary>Number of UiKit.InlineConfirm rows showing right now. Maintained by UiKit only.</summary>
        public static int OpenConfirms { get; internal set; }

        static int reduceMotionCache = -1; // -1 unread, 0 off, 1 on

        /// <summary>Raised after ReduceMotion changes.</summary>
        public static event Action ReduceMotionChanged;

        /// <summary>
        /// Removes scale animations and the Dex bob, and caps fades at 0.1 s (spec section 2, Motion).
        /// Persisted in PlayerPrefs "dextra.reduceMotion".
        /// </summary>
        public static bool ReduceMotion
        {
            get
            {
                if (reduceMotionCache < 0) reduceMotionCache = PlayerPrefs.GetInt(ReduceMotionPref, 0) != 0 ? 1 : 0;
                return reduceMotionCache == 1;
            }
            set
            {
                int v = value ? 1 : 0;
                if (v == reduceMotionCache) return;
                reduceMotionCache = v;
                PlayerPrefs.SetInt(ReduceMotionPref, v);
                PlayerPrefs.Save();
                var handler = ReduceMotionChanged;
                if (handler != null) handler();
            }
        }

        /// <summary>The first-run Dex tip was dismissed ("Got it"). "Show tips again" sets it false.</summary>
        public const string InstructorPref = "dextra.instructorView";
        public const string InstructorSwitch = "-instructor";

        /// <summary>Educator or instructor view: the debrief offers C's rubric and liability estimate. Off = student
        /// view, which never requests or shows them. On with "-instructor", or F8 on Home (kept in PlayerPrefs).</summary>
        public static bool InstructorView
        {
            get { return RepoPaths.HasFlag(InstructorSwitch) || PlayerPrefs.GetInt(InstructorPref, 0) != 0; }
            set { PlayerPrefs.SetInt(InstructorPref, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        public static bool SeenTip
        {
            get { return PlayerPrefs.GetInt(SeenTipPref, 0) != 0; }
            set
            {
                if (value) PlayerPrefs.SetInt(SeenTipPref, 1);
                else PlayerPrefs.DeleteKey(SeenTipPref);
                PlayerPrefs.Save();
            }
        }

        // Statics survive Play mode when domain reload is off; start each run clean.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Active = false;
            blockRequested = false;
            OpenConfirms = 0;
            reduceMotionCache = -1;
            ReduceMotionChanged = null;
        }
    }
}
