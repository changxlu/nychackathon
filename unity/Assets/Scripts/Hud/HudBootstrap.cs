using System;
using System.Collections;
using UnityEngine;

namespace SurgSim.Hud
{
    /// <summary>
    /// Runtime start-up hook for the HUD lane. It does nothing unless a command-line flag is present, so the
    /// default build behaves exactly as before.
    ///
    ///   -hud               after one frame, if a PegTransferTask exists, adds a TaskHud fed by PegTransferHudSource
    ///                      (shown only while the peg board is the active task; F6 hides it)
    ///   -score &lt;path&gt;      after one frame, opens the score JSON file in the ScorePanel, a modal; it names the file
    ///                      and says it is not an attempt from this run ("synthetic" in the name adds the SAMPLE banner)
    ///   -scoreDemo         after one frame, opens an embedded, obviously fake sample (SAMPLE DATA banner)
    ///
    /// If both -score and -scoreDemo are given, -score wins. Bootstrap.Build also runs after the scene loads, so the
    /// work waits a frame for the scene to exist. Nothing here throws; every problem is one [HudBootstrap] warning.
    /// Desktop only. With none of the flags, nothing is added and the app runs exactly as without this folder.
    /// </summary>
    public static class HudBootstrap
    {
        const string FlagHud = "-hud";
        const string FlagScore = "-score";
        const string FlagScoreDemo = "-scoreDemo";

        /// <summary>
        /// Round, invented numbers. The text says so in the feedback line and the panel adds the
        /// "SAMPLE DATA, not a real attempt" banner because it is loaded with isSample = true.
        /// </summary>
        internal const string DemoJson =
            "{\"schema_version\":1,\"session_id\":\"s_sample\",\"task_id\":\"fls_peg_transfer\"," +
            "\"metrics\":{\"time_s\":100,\"drops\":1,\"path_m\":2},\"mode\":\"practice\"," +
            "\"assists\":1,\"quiz\":{\"asked\":4,\"correct\":3},\"pass\":false,\"entrustment_level\":2," +
            "\"flags\":[\"sample_flag\"]," +
            "\"feedback\":[\"Invented demo text. These numbers are made up to show the layout and are not from a real attempt.\"]}";

        const string DemoNote = "Built-in sample, not an attempt from this run.";

        static bool started;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            started = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            try
            {
                if (started) return;
                bool hud = SurgSim.RepoPaths.HasFlag(FlagHud);
                bool score = SurgSim.RepoPaths.HasFlag(FlagScore);
                bool demo = SurgSim.RepoPaths.HasFlag(FlagScoreDemo);
                if (!hud && !score && !demo) return;
                started = true;

                var go = new GameObject("HudBootstrapRunner");
                var runner = go.AddComponent<HudBootstrapRunner>();
                runner.StartCoroutine(runner.Run(hud, score, demo));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[HudBootstrap] could not start: " + e.Message);
            }
        }

        internal static void ShowScores(bool score, bool demo)
        {
            if (score) ShowScoreFile();
            else if (demo) ShowDemo();
        }

        // The task may be created in the same frame, so the caller polls a few frames before giving up.
        internal static bool TryStartHud()
        {
            PegTransferTask task = UnityEngine.Object.FindAnyObjectByType<PegTransferTask>();
            if (task == null) return false;
            if (UnityEngine.Object.FindAnyObjectByType<TaskHud>() != null) return true; // already added by someone else
            // Component first, then Source: works with any TaskHud that exposes the public Source field.
            var go = new GameObject("TaskHud");
            var hud = go.AddComponent<TaskHud>();
            hud.Source = new PegTransferHudSource(task);
            return true;
        }

        static void ShowScoreFile()
        {
            try
            {
                string path = SurgSim.RepoPaths.Arg(FlagScore);
                // "-score -hud" would otherwise read "-hud" as the path; treat a following flag as no path.
                if (path != null && path.StartsWith("-", StringComparison.Ordinal)) path = null;
                if (path == null) Debug.LogWarning("[HudBootstrap] -score needs a file path after it.");
                GetPanel().ShowFromFile(path); // a null path becomes on-panel text, not an exception
            }
            catch (Exception e)
            {
                Debug.LogWarning("[HudBootstrap] could not show the score file: " + e.Message);
            }
        }

        static void ShowDemo()
        {
            try
            {
                GetPanel().ShowFromJson(DemoJson, true, DemoNote);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[HudBootstrap] could not show the sample score: " + e.Message);
            }
        }

        static ScorePanel GetPanel()
        {
            ScorePanel panel = UnityEngine.Object.FindAnyObjectByType<ScorePanel>();
            if (panel == null) panel = new GameObject("ScorePanel").AddComponent<ScorePanel>();
            return panel;
        }
    }

    /// <summary>Coroutine host for HudBootstrap. Lives for a few frames, then destroys itself.</summary>
    internal sealed class HudBootstrapRunner : MonoBehaviour
    {
        const int MaxWaitFrames = 120;

        internal IEnumerator Run(bool hud, bool score, bool demo)
        {
            yield return null; // one frame: let Bootstrap and the overlay finish their own start-up
            try
            {
                HudBootstrap.ShowScores(score, demo);
                if (hud)
                {
                    // PegTransferTask is added by Bootstrap.Build; poll briefly in case something else delays it.
                    int waited = 0;
                    bool ok = false;
                    while (!ok && waited <= MaxWaitFrames)
                    {
                        try { ok = HudBootstrap.TryStartHud(); }
                        catch (Exception e)
                        {
                            Debug.LogWarning("[HudBootstrap] could not add the task HUD: " + e.Message);
                            break;
                        }
                        if (ok) break;
                        waited++;
                        yield return null;
                    }
                    if (!ok && waited > MaxWaitFrames)
                        Debug.LogWarning("[HudBootstrap] -hud given but there is no PegTransferTask in the scene; no HUD added.");
                }
            }
            finally
            {
                Destroy(gameObject);
            }
        }
    }
}
