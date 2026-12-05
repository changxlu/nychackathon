using System;
using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim.Hud
{
    /// <summary>
    /// HUD source driven by TaskHudFeed, for any task. Give it the task id, the ordered step names (for example
    /// from TaskStepsFile.TryLoadSteps) and the mode. It then follows the closed event list of AGENTS.md 2.3:
    /// task_start resets and starts the clock, step_complete:&lt;step&gt; ticks that step, drop counts a drop while
    /// running, task_end stops the clock. Every other event, and any step name not in the list, is ignored.
    /// Time is Time.unscaledTimeAsDouble, the clock TelemetryHub uses, so a paused sim does not freeze it.
    /// If step_complete arrives before task_start the attempt is started implicitly at that moment.
    /// Call Dispose when the HUD no longer needs it (it unsubscribes from the static feed).
    /// </summary>
    public sealed class FeedHudSource : ITaskHudSource, ITaskHudStepStates, IDisposable
    {
        readonly string taskId;
        readonly string mode;
        readonly string[] steps;
        readonly bool[] done;

        bool running, finished, disposed, warnedUnknownStep;
        double startTime, endTime;
        int drops, assists = -1, current = -1;

        public FeedHudSource(string taskId, IReadOnlyList<string> steps, string mode)
        {
            this.taskId = taskId;
            this.mode = mode;
            int n = steps != null ? steps.Count : 0;
            this.steps = new string[n];
            for (int i = 0; i < n; i++) this.steps[i] = steps[i] ?? "";
            done = new bool[n];
            TaskHudFeed.EventPublished += OnEvent;
        }

        public string TaskId { get { return taskId; } }
        public string Mode { get { return mode; } }
        public IReadOnlyList<string> Steps { get { return steps; } }
        public int CurrentStep { get { return current; } }
        public bool Running { get { return running; } }
        public bool Done { get { return finished; } }
        public int Drops { get { return drops; } }
        public int Assists { get { return assists; } }

        public double ElapsedSeconds
        {
            get
            {
                if (running)
                {
                    double t = Time.unscaledTimeAsDouble - startTime;
                    return t > 0.0 ? t : 0.0;
                }
                if (finished)
                {
                    double t = endTime - startTime;
                    return t > 0.0 ? t : 0.0;
                }
                return 0.0;
            }
        }

        public bool IsStepDone(int index)
        {
            return index >= 0 && index < done.Length && done[index];
        }

        /// <summary>For a task whose assist count is computed elsewhere. Pass -1 for "not reported". Shown verbatim, never computed here.</summary>
        public void SetAssists(int count)
        {
            assists = count < 0 ? -1 : count;
        }

        /// <summary>Back to the idle state (no clock, no ticks). An aborted attempt writes no event, so call this on restart.</summary>
        public void Reset()
        {
            running = false;
            finished = false;
            startTime = endTime = 0.0;
            drops = 0;
            for (int i = 0; i < done.Length; i++) done[i] = false;
            current = -1;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            TaskHudFeed.EventPublished -= OnEvent;
        }

        void BeginRun()
        {
            Reset();
            running = true;
            startTime = Time.unscaledTimeAsDouble;
            RefreshCurrent();
        }

        void OnEvent(string evt, string tool)
        {
            if (disposed || string.IsNullOrEmpty(evt)) return;

            if (evt == Ids.TaskStart)
            {
                BeginRun();
                return;
            }
            if (evt == Ids.TaskEnd)
            {
                if (running)
                {
                    endTime = Time.unscaledTimeAsDouble;
                    running = false;
                    finished = true;
                    current = -1;
                }
                return;
            }
            if (evt == Ids.Drop)
            {
                if (running) drops++;
                return;
            }
            if (evt.StartsWith(Ids.StepCompletePrefix, StringComparison.Ordinal))
            {
                if (finished) return;
                string step = evt.Substring(Ids.StepCompletePrefix.Length);
                int index = Array.IndexOf(steps, step);
                if (index < 0)
                {
                    if (!warnedUnknownStep)
                    {
                        warnedUnknownStep = true;
                        Debug.LogWarning("[FeedHudSource] '" + evt + "' is not a step of " + taskId + "; ignored.");
                    }
                    return;
                }
                if (!running) BeginRun();
                done[index] = true;
                RefreshCurrent();
            }
            // Everything else (critical_contact, clip_placed, cut, overlay_answer, talk_*) is not shown by the HUD.
        }

        void RefreshCurrent()
        {
            current = -1;
            if (!running) return;
            for (int i = 0; i < done.Length; i++)
            {
                if (!done[i]) { current = i; return; }
            }
        }
    }
}
