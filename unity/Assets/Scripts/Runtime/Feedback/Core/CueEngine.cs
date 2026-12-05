// Pure C#. No UnityEngine references. Turns recorded telemetry lines into cue requests
// (unity/docs/feedback.md, "Rules of Feed"). A cue is requested only for a line that is in the record.
// Training only, not for clinical use.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SurgSim.Feedback
{
    public struct CueRequest
    {
        public CueSpec Cue;          // never null
        public string Trigger;       // "event:<key>" (e.g. "event:drop") or "contact"
        public string Tool;          // tool id or null
        public string StructureId;   // structure id or null
        public double T;             // telemetry time of the line
    }

    /// <summary>
    /// Feed runs once per telemetry line (pose lines at 30 Hz per tool), so it uses no LINQ and allocates
    /// nothing per line beyond the JSON parse, except the first time a tool, structure or cue is seen.
    /// Not thread-safe: call it from one thread.
    /// </summary>
    public sealed class CueEngine
    {
        public const double CriticalMaskS = 0.5;

        private const string PracticeMode = "practice";
        private const string AssessedMode = "assessed";
        private const string ContactTrigger = "contact";

        private readonly FeedbackConfig _config;
        private readonly Func<string, string> _tissueOf;
        private readonly string[] _eventTriggers;   // "event:<key>", parallel to FeedbackConfig.EventKeys

        // tool id -> contact on that tool's previous pose line (null = none)
        private readonly Dictionary<string, string> _lastContact = new Dictionary<string, string>(StringComparer.Ordinal);
        // structure id -> T of the latest critical_contact event on it
        private readonly Dictionary<string, double> _criticalT = new Dictionary<string, double>(StringComparer.Ordinal);
        // (cue name, tool id or "") -> T of the last issued cue
        private readonly Dictionary<ValueTuple<string, string>, double> _lastIssue = new Dictionary<ValueTuple<string, string>, double>();
        // cue name -> issued count
        private readonly Dictionary<string, int> _counts = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>
        /// tissueOf(structureId) returns the tissue ("soft", "duct", ...) or null; the delegate itself may be null.
        /// A null config falls back to FeedbackConfig.Defaults().
        /// </summary>
        public CueEngine(FeedbackConfig config, Func<string, string> tissueOf)
        {
            _config = config ?? FeedbackConfig.Defaults();
            _tissueOf = tissueOf;
            string[] keys = FeedbackConfig.EventKeys;
            _eventTriggers = new string[keys.Length];
            for (int i = 0; i < keys.Length; i++) _eventTriggers[i] = "event:" + keys[i];
            Mode = PracticeMode;
        }

        public string Mode { get; private set; }        // "practice" until a header says "assessed"
        public string SessionId { get; private set; }   // from the last header, or null
        public int LinesSeen { get; private set; }      // lines fed since the last header, header included
        public int CuesIssued { get; private set; }
        public int CuesSuppressed { get; private set; } // dropped by cooldown or by the assessed-mode gate

        /// <summary>Issued count for a cue name in this session.</summary>
        public int CountOf(string cueName)
        {
            int n;
            return cueName != null && _counts.TryGetValue(cueName, out n) ? n : 0;
        }

        /// <summary>"drop=1 step_done=2 task_end=1 task_start=1" (names sorted ordinal), "none" if nothing issued.</summary>
        public string Summary()
        {
            if (_counts.Count == 0) return "none";
            var names = new List<string>(_counts.Keys);
            names.Sort(StringComparer.Ordinal);
            var sb = new StringBuilder(names.Count * 16);
            for (int i = 0; i < names.Count; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(names[i]).Append('=').Append(_counts[names[i]].ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        /// <summary>Forget session state and counters.</summary>
        public void Reset()
        {
            _lastContact.Clear();
            _criticalT.Clear();
            _lastIssue.Clear();
            _counts.Clear();
            Mode = PracticeMode;
            SessionId = null;
            LinesSeen = 0;
            CuesIssued = 0;
            CuesSuppressed = 0;
        }

        /// <summary>
        /// Appends 0..n requests for one telemetry line. Never throws. If output is null the line still
        /// updates the session state and counters, but nothing can be appended.
        /// </summary>
        public void Feed(string line, List<CueRequest> output)
        {
            try
            {
                TelemetryLine parsed;
                // Rule 1: unparseable line.
                if (!TelemetryLine.TryParse(line, out parsed)) { LinesSeen++; return; }

                switch (parsed.Kind)
                {
                    case LineKind.Header:
                        // Rule 2: a header starts a new session.
                        Reset();
                        LinesSeen = 1;
                        Mode = string.Equals(parsed.Mode, AssessedMode, StringComparison.Ordinal) ? AssessedMode : PracticeMode;
                        SessionId = parsed.SessionId;
                        return;
                    case LineKind.Event:
                        LinesSeen++;
                        FeedEvent(ref parsed, output);
                        return;
                    case LineKind.Pose:
                        LinesSeen++;
                        FeedPose(ref parsed, output);
                        return;
                    default:
                        LinesSeen++;
                        return;
                }
            }
            catch (Exception)
            {
                // Never throw into the frame loop. The line is lost; the session state stays usable.
            }
        }

        // Rule 3.
        private void FeedEvent(ref TelemetryLine line, List<CueRequest> output)
        {
            string key, arg;
            TelemetryLine.SplitEvent(line.Event, out key, out arg);
            if (key == null) return;

            string[] keys = FeedbackConfig.EventKeys;
            int index = -1;
            for (int i = 0; i < keys.Length && i < _eventTriggers.Length; i++)
            {
                if (string.Equals(keys[i], key, StringComparison.Ordinal)) { index = i; break; }
            }
            if (index < 0) return;   // overlay_answer, talk_start, talk_end, anything else

            bool isCritical = string.Equals(key, "critical_contact", StringComparison.Ordinal);
            bool takesStructure = isCritical
                || string.Equals(key, "clip_placed", StringComparison.Ordinal)
                || string.Equals(key, "cut", StringComparison.Ordinal);
            string structureId = takesStructure ? arg : null;
            CueSpec cue = _config.CueForEvent(key);
            // Mask the touch cue only when the learner hears the warning. In an assessed session the warning
            // is gated, and a touch sound that went missing would itself hint that the structure is critical.
            if (isCritical && structureId != null && cue != null && _config.AllowsInMode(cue, Mode)) _criticalT[structureId] = line.T;

            Offer(cue, _eventTriggers[index], line.Tool, structureId, line.T, output);
        }

        // Rule 4.
        private void FeedPose(ref TelemetryLine line, List<CueRequest> output)
        {
            string tool = line.Tool;
            string contact = line.Contact;
            string previous;
            bool seen = _lastContact.TryGetValue(tool, out previous);
            if (!seen || !string.Equals(previous, contact, StringComparison.Ordinal)) _lastContact[tool] = contact;

            if (contact == null) return;
            if (seen && string.Equals(previous, contact, StringComparison.Ordinal)) return;

            // Contact start on `contact`. A critical_contact on it within the mask already warned.
            double tCrit;
            if (_criticalT.TryGetValue(contact, out tCrit))
            {
                double since = line.T - tCrit;
                if (since >= 0 && since <= CriticalMaskS) return;
            }

            Offer(_config.CueForContact(TissueOf(contact)), ContactTrigger, tool, contact, line.T, output);
        }

        private string TissueOf(string structureId)
        {
            if (_tissueOf == null) return null;
            try { return _tissueOf(structureId); }
            catch (Exception) { return null; }
        }

        // Rule 5: null cue, assessed-mode gate, per cue+tool cooldown, then issue.
        private void Offer(CueSpec cue, string trigger, string tool, string structureId, double t, List<CueRequest> output)
        {
            if (cue == null || !cue.Enabled) return;
            if (!_config.AllowsInMode(cue, Mode)) { CuesSuppressed++; return; }

            string name = cue.Name ?? "";
            var cooldownKey = new ValueTuple<string, string>(name, tool ?? "");
            double lastT;
            if (_lastIssue.TryGetValue(cooldownKey, out lastT))
            {
                double since = t - lastT;
                if (since >= 0 && since < cue.CooldownS) { CuesSuppressed++; return; }
                // since < 0: the clock went backwards without a header, so issue and replace lastT.
            }

            _lastIssue[cooldownKey] = t;
            int n;
            _counts.TryGetValue(name, out n);
            _counts[name] = n + 1;
            CuesIssued++;

            if (output != null)
            {
                output.Add(new CueRequest { Cue = cue, Trigger = trigger, Tool = tool, StructureId = structureId, T = t });
            }
        }
    }
}
