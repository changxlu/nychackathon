using System;
using UnityEngine;

namespace SurgSim.Hud
{
    /// <summary>
    /// Static push feed of telemetry events for the HUD. Any task can call Publish; FeedHudSource listens.
    /// Event names are the closed list in AGENTS.md 2.3: task_start, task_end, step_complete:&lt;step&gt;, drop,
    /// critical_contact:&lt;id&gt;, clip_placed:&lt;id&gt;, cut:&lt;id&gt;, overlay_answer, talk_start, talk_end.
    /// Publish does not validate names (listeners ignore what they do not use). Main thread only.
    ///
    /// Hooking it to the real telemetry (NOT done here, TelemetryHub is not edited by this lane).
    /// TelemetryHub has no public event for logged lines. The one-line hook, in TelemetryHub.LogEvent, placed
    /// immediately before the existing Emit(TelemetryLines.Event(_clock, evt, toolOrNull)) call so that only
    /// events that were accepted and written reach the feed:
    ///
    ///     SurgSim.Hud.TaskHudFeed.Publish(evt, toolOrNull);
    ///
    /// task_start and task_end do not pass through LogEvent. The same one-liner goes right after the Emit that
    /// writes each of them (in BeginTask and EndTask):
    ///
    ///     SurgSim.Hud.TaskHudFeed.Publish(Ids.TaskStart, null);   // BeginTask
    ///     SurgSim.Hud.TaskHudFeed.Publish(Ids.TaskEnd, null);     // EndTask
    ///
    /// AbortTask writes no event. A FeedHudSource keeps running until the next task_start resets it, or until
    /// its Reset() is called.
    /// </summary>
    public static class TaskHudFeed
    {
        /// <summary>(event name, tool id or null). Raised synchronously by Publish on the calling thread.</summary>
        public static event Action<string, string> EventPublished;

        static bool warned;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            EventPublished = null;
            warned = false;
        }

        /// <summary>Raises EventPublished. A throwing listener never stops the others or the caller. Never throws.</summary>
        public static void Publish(string evt, string toolOrNull)
        {
            if (string.IsNullOrEmpty(evt)) return;
            Action<string, string> handlers = EventPublished;
            if (handlers == null) return;
            try
            {
                Delegate[] list = handlers.GetInvocationList();
                for (int i = 0; i < list.Length; i++)
                {
                    try { ((Action<string, string>)list[i])(evt, toolOrNull); }
                    catch (Exception e)
                    {
                        if (!warned)
                        {
                            warned = true;
                            Debug.LogWarning("[TaskHudFeed] a listener threw on '" + evt + "': " + e.Message);
                        }
                    }
                }
            }
            catch (Exception e)
            {
                if (!warned)
                {
                    warned = true;
                    Debug.LogWarning("[TaskHudFeed] publish failed: " + e.Message);
                }
            }
        }
    }
}
