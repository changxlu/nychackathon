// Pure C#. No UnityEngine references. Reads one recorded telemetry line (AGENTS.md Contract 2 and 4)
// for the contact feedback (unity/docs/feedback.md). Training only, not for clinical use.
using System;
using System.Collections.Generic;

namespace SurgSim.Feedback
{
    public enum LineKind { Unknown, Header, Pose, Event }

    /// <summary>
    /// The fields of one session .jsonl line that the feedback needs. Everything else in the line is ignored.
    /// </summary>
    public struct TelemetryLine
    {
        public LineKind Kind;
        public double T;             // pose and event; 0 for header
        public string Tool;          // pose: tool id; event: tool id or null
        public string Contact;       // pose: structure id or null
        public string Event;         // event: full text, e.g. "critical_contact:cystic_duct"
        public string Mode;          // header
        public string TaskId;        // header
        public string SessionId;     // header

        /// <summary>
        /// False for null, blank, invalid JSON, non-object, or an unrecognised shape. Never throws.
        /// Header = has string "session_id" and string "mode" and no "t". Event = number "t" and string "event".
        /// Pose = number "t", string "tool" and a "pos" key. Checked in that order.
        /// </summary>
        public static bool TryParse(string line, out TelemetryLine parsed)
        {
            parsed = default(TelemetryLine);
            try
            {
                if (string.IsNullOrWhiteSpace(line)) return false;

                object value;
                string error;
                if (!MiniJson.TryParse(line, out value, out error)) return false;
                Dictionary<string, object> o = MiniJson.AsObject(value);
                if (o == null) return false;

                bool hasT = o.ContainsKey("t");
                if (!hasT)
                {
                    string sessionId = MiniJson.GetString(o, "session_id");
                    string mode = MiniJson.GetString(o, "mode");
                    if (sessionId == null || mode == null) return false;
                    parsed.Kind = LineKind.Header;
                    parsed.SessionId = sessionId;
                    parsed.Mode = mode;
                    parsed.TaskId = MiniJson.GetString(o, "task_id");
                    return true;
                }

                double t;
                if (!MiniJson.TryGetNumber(o, "t", out t)) return false;

                string evt = MiniJson.GetString(o, "event");
                if (evt != null)
                {
                    parsed.Kind = LineKind.Event;
                    parsed.T = t;
                    parsed.Event = evt;
                    parsed.Tool = MiniJson.GetString(o, "tool");
                    return true;
                }

                string tool = MiniJson.GetString(o, "tool");
                if (tool != null && o.ContainsKey("pos"))
                {
                    parsed.Kind = LineKind.Pose;
                    parsed.T = t;
                    parsed.Tool = tool;
                    parsed.Contact = MiniJson.GetString(o, "contact");
                    return true;
                }
                return false;
            }
            catch (Exception)
            {
                parsed = default(TelemetryLine);
                return false;
            }
        }

        /// <summary>
        /// "critical_contact:cystic_duct" -> key "critical_contact", arg "cystic_duct"; "drop" -> key "drop", arg null;
        /// null or "" -> key null, arg null. Splits at the FIRST ':'. An empty part (":x", "x:") is returned as null.
        /// </summary>
        public static void SplitEvent(string evt, out string key, out string arg)
        {
            key = null;
            arg = null;
            if (string.IsNullOrEmpty(evt)) return;
            int colon = evt.IndexOf(':');
            if (colon < 0) { key = evt; return; }
            if (colon > 0) key = evt.Substring(0, colon);
            if (colon < evt.Length - 1) arg = evt.Substring(colon + 1);
        }
    }
}
