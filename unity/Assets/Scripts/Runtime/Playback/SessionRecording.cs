using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SurgSim.Core;

namespace SurgSim
{
    /// <summary>One event line of a recorded session (Contract 2 / Contract 4, B to C).</summary>
    public sealed class RecordedEvent
    {
        public double T;
        public string Name;     // "task_start", "drop", "step_complete:transfer_out", ...
        public string Tool;     // tool ID or null
        public string Id;       // overlay_answer card id, or null
        public int Choice = -1; // overlay_answer choice, or -1
        public int LineNumber;  // 1-based line in the file
    }

    /// <summary>All pose samples of one tool, sorted by t after parsing (ties keep file order).</summary>
    public sealed class ToolTrack
    {
        /// <summary>
        /// A tool counts as absent (not in a port: swapped out for another instrument) between two of
        /// its own samples when they are further apart than this AND other tools have pose lines in
        /// between. A pause with no pose line from any tool (a frame hitch) is not an absence.
        /// </summary>
        public const double AbsentGapSeconds = 0.25;
        const double TimeEps = 1e-6;

        public string ToolId;
        public readonly List<double> T = new List<double>();
        public readonly List<double> Px = new List<double>(), Py = new List<double>(), Pz = new List<double>();
        public readonly List<double> Qx = new List<double>(), Qy = new List<double>(), Qz = new List<double>(), Qw = new List<double>();
        public readonly List<double> Jaw = new List<double>();
        public readonly List<string> Contact = new List<string>(); // structure ID or null

        /// <summary>GapAfter[i]: the tool was absent between sample i and sample i + 1 (see AbsentGapSeconds).</summary>
        public readonly List<bool> GapAfter = new List<bool>();
        /// <summary>Other tools have pose lines well before this tool's first one: absent until then.</summary>
        public bool StartsLate { get; internal set; }
        /// <summary>Other tools have pose lines well after this tool's last one: absent from then on.</summary>
        public bool EndsEarly { get; internal set; }

        public int Count { get { return T.Count; } }

        /// <summary>
        /// Samples i and i+1 bracket t; u in [0,1) is the blend between them. Never extrapolates:
        /// before the first sample i = 0, u = 0; at or after the last i = Count-1, u = 0. Inside an
        /// absence (GapAfter[i]) u = 0, so two poses either side of a swap are never blended.
        /// Returns false when the track is empty.
        /// </summary>
        public bool FindSegment(double t, out int i, out double u)
        {
            i = 0; u = 0.0;
            int n = T.Count;
            if (n == 0) return false;
            if (t <= T[0]) return true;
            if (t >= T[n - 1]) { i = n - 1; return true; }
            int lo = 0, hi = n - 1; // T[lo] <= t < T[hi]
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (T[mid] <= t) lo = mid; else hi = mid;
            }
            i = lo;
            if (lo < GapAfter.Count && GapAfter[lo]) return true;
            double span = T[hi] - T[lo];
            u = span > 1e-9 ? (t - T[lo]) / span : 0.0;
            return true;
        }

        /// <summary>
        /// False when the recording shows the tool was not in use at t: the track is empty, t falls in
        /// an absence between two samples, or before a late start / after an early end. Before the
        /// first pose line of the whole recording and after its last one, a tool that was there at
        /// that end is present (held at that pose).
        /// </summary>
        public bool PresentAt(double t)
        {
            int n = T.Count;
            if (n == 0) return false;
            if (t < T[0] - TimeEps) return !StartsLate;
            if (t > T[n - 1] + TimeEps) return !EndsEarly;
            int i;
            double u;
            FindSegment(t, out i, out u);
            return !(i < GapAfter.Count && GapAfter[i] && t > T[i] + TimeEps);
        }

        /// <summary>allPoseTimes: the t of every pose line of the recording, any tool, sorted ascending.</summary>
        internal void MarkAbsences(List<double> allPoseTimes)
        {
            GapAfter.Clear();
            StartsLate = false;
            EndsEarly = false;
            int n = T.Count, m = allPoseTimes.Count;
            if (n == 0 || m == 0) return;
            StartsLate = T[0] - allPoseTimes[0] > AbsentGapSeconds;
            EndsEarly = allPoseTimes[m - 1] - T[n - 1] > AbsentGapSeconds;
            for (int i = 0; i < n; i++)
            {
                bool gap = false;
                if (i + 1 < n && T[i + 1] - T[i] > AbsentGapSeconds)
                {
                    // First pose time of the recording after this sample. If it is before this tool's
                    // next sample it belongs to another tool, which was sampled while this one was not.
                    double after = T[i] + TimeEps;
                    int lo = 0, hi = m; // first index with allPoseTimes[index] > after
                    while (lo < hi)
                    {
                        int mid = (lo + hi) >> 1;
                        if (allPoseTimes[mid] <= after) lo = mid + 1; else hi = mid;
                    }
                    gap = lo < m && allPoseTimes[lo] < T[i + 1] - TimeEps;
                }
                GapAfter.Add(gap);
            }
        }

        internal void SortByTime()
        {
            bool sorted = true;
            for (int k = 1; k < T.Count; k++) if (T[k] < T[k - 1]) { sorted = false; break; }
            if (sorted) return;
            int n = T.Count;
            var order = new int[n];
            for (int k = 0; k < n; k++) order[k] = k;
            var keys = T.ToArray();
            // Stable: ties keep file order.
            Array.Sort(order, delegate (int a, int b) { int c = keys[a].CompareTo(keys[b]); return c != 0 ? c : a.CompareTo(b); });
            Permute(T, order); Permute(Px, order); Permute(Py, order); Permute(Pz, order);
            Permute(Qx, order); Permute(Qy, order); Permute(Qz, order); Permute(Qw, order);
            Permute(Jaw, order); Permute(Contact, order);
        }

        static void Permute<TItem>(List<TItem> list, int[] order)
        {
            var copy = list.ToArray();
            for (int k = 0; k < order.Length; k++) list[k] = copy[order[k]];
        }
    }

    /// <summary>
    /// A recorded sessions/&lt;id&gt;.jsonl parsed for playback. Pure C# (no UnityEngine; only
    /// SurgSim.Core.Ids and TelemetryLines) so it can be tested outside Unity. READ ONLY: nothing in
    /// this class writes a file or emits telemetry. Parsing never throws.
    ///
    /// STRICT (AGENTS.md 4.9, IDs must match exactly): anything that breaks Contract 2 / Contract 4
    /// is an ERROR, listed in Errors with its line number, and a recording with errors must not be
    /// played (IsPlayable is false). Errors: no header on line 1, unsupported schema_version, a
    /// missing header field, a mode other than practice / assessed, a tool ID or event outside the
    /// closed lists of AGENTS.md 2.3, a malformed structure ID in "contact", a pose line without
    /// numeric t / pos[3] / rot[4] / jaw, an overlay_answer without id and choice, and any line that
    /// is not valid JSON unless it is the last one.
    ///
    /// TOLERATED, listed in Warnings and still playable: a last line cut off in the middle (the
    /// session was still being written, or the app died), no task_end (aborted attempt), no
    /// task_start (a capture that began late), t going backwards (lines are sorted), a rot that is
    /// not unit length (normalised) or zero (shown unrotated), a jaw outside [0,1] (clamped), a pose
    /// line without the "contact" key (treated as null). "contact" and "force" may be null; force
    /// is not used for playback.
    ///
    /// Not checked here (validate_session.py and C's scorer do): that structure IDs and step names
    /// exist in the case manifest and task file, the pose rate, extra keys.
    /// </summary>
    public sealed class SessionRecording
    {
        /// <summary>At most this many messages are kept in Errors and in Warnings; the counts are exact.</summary>
        public const int MaxMessages = 20;

        public string SourcePath;      // file it came from, or null
        public bool HasHeader;
        public int SchemaVersion;
        public string SessionId, UserId, TaskId, CaseId, Mode;

        /// <summary>Tool tracks in order of first appearance.</summary>
        public readonly List<ToolTrack> Tracks = new List<ToolTrack>();
        /// <summary>Events sorted by t (ties keep file order).</summary>
        public readonly List<RecordedEvent> Events = new List<RecordedEvent>();

        /// <summary>Contract violations, "line N: what". Any entry means the recording must not be played.</summary>
        public readonly List<string> Errors = new List<string>();
        /// <summary>Tolerated oddities, "line N: what". Shown next to the replay.</summary>
        public readonly List<string> Warnings = new List<string>();
        public int ErrorCount { get; private set; }
        public int WarningCount { get; private set; }

        public int LineCount;      // non-empty lines read
        public int PoseCount;
        public int SkippedLines;   // lines that are neither a usable header, pose nor event
        public bool HasTaskStart, HasTaskEnd;
        /// <summary>The last line was cut off in the middle and ignored (tolerated, see Warnings).</summary>
        public bool TruncatedLastLine;
        public double Duration;     // largest t in the file, seconds since task_start
        /// <summary>t of the first and last pose line of any tool; 0 when there is none.</summary>
        public double FirstPoseTime, LastPoseTime;

        /// <summary>No contract violation and at least one pose line.</summary>
        public bool IsPlayable { get { return ErrorCount == 0 && PoseCount > 0; } }

        double _lastT = -1.0;
        bool _warnedOrder, _warnedRotNorm, _warnedRotZero, _warnedJaw, _warnedContact;

        public ToolTrack FindTrack(string toolId)
        {
            for (int i = 0; i < Tracks.Count; i++) if (Tracks[i].ToolId == toolId) return Tracks[i];
            return null;
        }

        /// <summary>Number of events with T &lt;= t (events are sorted, so these are Events[0 .. n-1]).</summary>
        public int EventsUpTo(double t)
        {
            int lo = 0, hi = Events.Count; // first index with T > t
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (Events[mid].T <= t) lo = mid + 1; else hi = mid;
            }
            return lo;
        }

        /// <summary>
        /// Reads a .jsonl file, read-only. Throws only for IO errors (missing file, no permission);
        /// what is wrong inside the file is reported in Errors and Warnings.
        /// </summary>
        public static SessionRecording Load(string path)
        {
            var lines = new List<string>();
            // Read access only. ReadWrite share: the file may still be open for writing by a live session.
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(fs, Encoding.UTF8))
            {
                string line;
                while ((line = reader.ReadLine()) != null) lines.Add(line);
            }
            SessionRecording rec = Parse(lines);
            rec.SourcePath = path;
            return rec;
        }

        /// <summary>Never throws.</summary>
        public static SessionRecording Parse(IEnumerable<string> lines)
        {
            var rec = new SessionRecording();
            int lineNumber = 0;
            int badJsonLine = 0;       // latest line that is not valid JSON; an error unless it is the last line
            string badJsonWhy = null;
            if (lines != null)
            {
                foreach (string raw in lines)
                {
                    lineNumber++;
                    if (raw == null) continue;
                    string line = raw.Trim();
                    if (line.Length > 0 && line[0] == '﻿') line = line.Substring(1).Trim(); // byte order mark
                    if (line.Length == 0) continue;
                    rec.LineCount++;

                    if (badJsonLine != 0)
                    {
                        // More lines follow the unreadable one: the file is damaged, not just cut short.
                        rec.AddError(badJsonLine, badJsonWhy);
                        badJsonLine = 0;
                    }

                    object value;
                    try { value = MiniJson.Parse(line); }
                    catch (Exception e)
                    {
                        rec.SkippedLines++;
                        badJsonLine = lineNumber;
                        badJsonWhy = "not valid JSON (" + e.Message + ")";
                        continue;
                    }

                    string why;
                    try { why = rec.Accept(value, lineNumber, rec.LineCount == 1); }
                    catch (Exception e) { why = "could not be read (" + e.Message + ")"; }
                    if (why != null)
                    {
                        rec.SkippedLines++;
                        rec.AddError(lineNumber, why);
                    }
                }
            }
            if (badJsonLine != 0)
            {
                rec.TruncatedLastLine = true;
                rec.AddWarning(badJsonLine, "last line is cut off and was ignored: " + badJsonWhy +
                                            ". The session was still being written or was not closed cleanly.");
            }

            if (!rec.HasHeader)
                rec.AddError(1, "no session header (line 1 must be {\"schema_version\":..,\"session_id\":..,\"user_id\":..,\"task_id\":..,\"case_id\":..,\"mode\":..}); session, task and mode are unknown");
            if (rec.LineCount > 0)
            {
                if (!rec.HasTaskStart) rec.AddWarning(lineNumber, "no task_start event: the capture began after the task started");
                if (!rec.HasTaskEnd) rec.AddWarning(lineNumber, "no task_end event: the attempt was aborted or not finished");
            }

            var allPoseTimes = new List<double>(rec.PoseCount);
            for (int i = 0; i < rec.Tracks.Count; i++)
            {
                rec.Tracks[i].SortByTime();
                allPoseTimes.AddRange(rec.Tracks[i].T);
            }
            allPoseTimes.Sort();
            if (allPoseTimes.Count > 0)
            {
                rec.FirstPoseTime = allPoseTimes[0];
                rec.LastPoseTime = allPoseTimes[allPoseTimes.Count - 1];
            }
            for (int i = 0; i < rec.Tracks.Count; i++) rec.Tracks[i].MarkAbsences(allPoseTimes);
            SortEvents(rec.Events);
            return rec;
        }

        void AddError(int lineNumber, string what)
        {
            ErrorCount++;
            if (Errors.Count < MaxMessages) Errors.Add("line " + lineNumber.ToString(CultureInfo.InvariantCulture) + ": " + what);
        }

        void AddWarning(int lineNumber, string what)
        {
            WarningCount++;
            if (Warnings.Count < MaxMessages) Warnings.Add("line " + lineNumber.ToString(CultureInfo.InvariantCulture) + ": " + what);
        }

        static void SortEvents(List<RecordedEvent> events)
        {
            bool sorted = true;
            for (int k = 1; k < events.Count; k++) if (events[k].T < events[k - 1].T) { sorted = false; break; }
            if (sorted) return;
            events.Sort(delegate (RecordedEvent a, RecordedEvent b)
            {
                int c = a.T.CompareTo(b.T);
                return c != 0 ? c : a.LineNumber.CompareTo(b.LineNumber);
            });
        }

        // Returns null when the line was used (it may have added its own errors), else why it is an error.
        string Accept(object value, int lineNumber, bool firstLine)
        {
            var obj = value as Dictionary<string, object>;
            if (obj == null) return "not a JSON object";

            object v;
            if (!obj.ContainsKey("t") && (obj.ContainsKey("schema_version") || obj.ContainsKey("session_id")))
            {
                if (HasHeader) return "second header line";
                HasHeader = true;
                ReadHeader(obj, lineNumber);
                if (!firstLine) AddError(lineNumber, "header is not the first line");
                return null;
            }

            double t;
            if (!obj.TryGetValue("t", out v)) return "no \"t\" (not a header, pose or event line)";
            if (!TryNumber(v, out t)) return "\"t\" is not a finite number";
            if (t < 0.0) return "\"t\" is negative; t is seconds since task_start";
            if (t < _lastT && !_warnedOrder)
            {
                _warnedOrder = true;
                AddWarning(lineNumber, "t goes backwards (" + Num(t) + " after " + Num(_lastT) + "); lines are sorted by t for playback");
            }
            if (t > _lastT) _lastT = t;

            if (obj.ContainsKey("event")) return AcceptEvent(obj, t, lineNumber);
            if (obj.ContainsKey("tool") || obj.ContainsKey("pos")) return AcceptPose(obj, t, lineNumber);
            return "neither a pose line (\"tool\", \"pos\") nor an event line (\"event\")";
        }

        void ReadHeader(Dictionary<string, object> obj, int lineNumber)
        {
            object v;
            double sv;
            if (!obj.TryGetValue("schema_version", out v) || !TryNumber(v, out sv) || sv != Math.Floor(sv))
                AddError(lineNumber, "header has no integer \"schema_version\"");
            else
            {
                SchemaVersion = (int)sv;
                if (SchemaVersion != TelemetryLines.SchemaVersion)
                    AddError(lineNumber, "schema_version " + SchemaVersion.ToString(CultureInfo.InvariantCulture) + " is not supported; this build reads " +
                                         TelemetryLines.SchemaVersion.ToString(CultureInfo.InvariantCulture));
            }
            SessionId = HeaderString(obj, "session_id", lineNumber);
            UserId = HeaderString(obj, "user_id", lineNumber);
            TaskId = HeaderString(obj, "task_id", lineNumber);
            CaseId = HeaderString(obj, "case_id", lineNumber);
            Mode = HeaderString(obj, "mode", lineNumber);
            if (Mode != null && Mode != Ids.ModePractice && Mode != Ids.ModeAssessed)
                AddError(lineNumber, "mode '" + Mode + "' is neither '" + Ids.ModePractice + "' nor '" + Ids.ModeAssessed + "'");
        }

        string HeaderString(Dictionary<string, object> obj, string key, int lineNumber)
        {
            string s = Str(obj, key);
            if (string.IsNullOrEmpty(s))
            {
                AddError(lineNumber, "header \"" + key + "\" is missing or not a non-empty string");
                return null;
            }
            return s;
        }

        string AcceptEvent(Dictionary<string, object> obj, double t, int lineNumber)
        {
            if (obj.ContainsKey("pos") || obj.ContainsKey("rot")) return "line has both \"event\" and pose fields";
            string evt = Str(obj, "event");
            if (string.IsNullOrEmpty(evt)) return "\"event\" is not a non-empty string";
            if (!Ids.IsValidEvent(evt)) return "unknown event '" + evt + "' (closed list, AGENTS.md 2.3)";

            object v;
            string tool = null;
            if (obj.TryGetValue("tool", out v) && v != null)
            {
                tool = v as string;
                if (!Ids.IsValidTool(tool)) return "unknown tool ID " + Show(v) + " on event " + evt + " (AGENTS.md 2.3)";
            }

            var e = new RecordedEvent();
            e.T = t;
            e.Name = evt;
            e.Tool = tool;
            e.LineNumber = lineNumber;
            if (evt == Ids.OverlayAnswer)
            {
                e.Id = Str(obj, "id");
                double choice;
                if (string.IsNullOrEmpty(e.Id)) return "overlay_answer without a string \"id\"";
                if (!obj.TryGetValue("choice", out v) || !TryNumber(v, out choice) || choice < 0 || choice != Math.Floor(choice) || choice > int.MaxValue)
                    return "overlay_answer without an integer \"choice\" >= 0";
                e.Choice = (int)choice;
            }
            Events.Add(e);
            if (evt == Ids.TaskStart) HasTaskStart = true;
            if (evt == Ids.TaskEnd) HasTaskEnd = true;
            if (t > Duration) Duration = t;
            return null;
        }

        string AcceptPose(Dictionary<string, object> obj, double t, int lineNumber)
        {
            object v;
            obj.TryGetValue("tool", out v);
            string tool = v as string;
            if (!Ids.IsValidTool(tool)) return "unknown tool ID " + Show(v) + " (AGENTS.md 2.3)";

            double[] pos = Numbers(obj, "pos", 3);
            if (pos == null) return "pose line without a \"pos\" of 3 finite numbers";
            double[] rot = Numbers(obj, "rot", 4);
            if (rot == null) return "pose line without a \"rot\" of 4 finite numbers [x,y,z,w]";
            double jaw;
            if (!obj.TryGetValue("jaw", out v) || !TryNumber(v, out jaw)) return "pose line without a numeric \"jaw\"";

            string contact = null;
            if (!obj.TryGetValue("contact", out v))
            {
                if (!_warnedContact)
                {
                    _warnedContact = true;
                    AddWarning(lineNumber, "pose line has no \"contact\" key; treated as null (reported once)");
                }
            }
            else if (v != null)
            {
                contact = v as string;
                // Same shape rule as the structure ID inside an event (Ids has the one definition).
                if (string.IsNullOrEmpty(contact) || !Ids.IsValidEvent(Ids.CriticalContact(contact)))
                    return "\"contact\" " + Show(v) + " is not a structure ID or null";
            }

            double qx = 0, qy = 0, qz = 0, qw = 1;
            double len = Math.Sqrt(rot[0] * rot[0] + rot[1] * rot[1] + rot[2] * rot[2] + rot[3] * rot[3]);
            if (len > 1e-6)
            {
                qx = rot[0] / len; qy = rot[1] / len; qz = rot[2] / len; qw = rot[3] / len;
                if (Math.Abs(len - 1.0) > 0.01 && !_warnedRotNorm)
                {
                    _warnedRotNorm = true;
                    AddWarning(lineNumber, "rot is not unit length (norm " + Num(len) + "); normalised (reported once)");
                }
            }
            else if (!_warnedRotZero)
            {
                _warnedRotZero = true;
                AddWarning(lineNumber, "rot is zero; the tool is shown unrotated there (reported once)");
            }

            if ((jaw < 0.0 || jaw > 1.0) && !_warnedJaw)
            {
                _warnedJaw = true;
                AddWarning(lineNumber, "jaw " + Num(jaw) + " is outside [0,1]; clamped (reported once)");
            }
            jaw = jaw < 0.0 ? 0.0 : (jaw > 1.0 ? 1.0 : jaw);

            ToolTrack track = FindTrack(tool);
            if (track == null) { track = new ToolTrack(); track.ToolId = tool; Tracks.Add(track); }
            track.T.Add(t);
            track.Px.Add(pos[0]); track.Py.Add(pos[1]); track.Pz.Add(pos[2]);
            track.Qx.Add(qx); track.Qy.Add(qy); track.Qz.Add(qz); track.Qw.Add(qw);
            track.Jaw.Add(jaw);
            track.Contact.Add(contact); // "force" is not needed for playback
            PoseCount++;
            if (t > Duration) Duration = t;
            return null;
        }

        static string Num(double d) { return d.ToString("0.####", CultureInfo.InvariantCulture); }

        // A value from the file, for an error message.
        static string Show(object v)
        {
            if (v == null) return "null";
            var s = v as string;
            if (s != null) return "'" + (s.Length > 40 ? s.Substring(0, 40) + "..." : s) + "'";
            if (v is double) return ((double)v).ToString("R", CultureInfo.InvariantCulture);
            if (v is bool) return (bool)v ? "true" : "false";
            return "(not a string)";
        }

        static string Str(Dictionary<string, object> obj, string key)
        {
            object v;
            return obj.TryGetValue(key, out v) ? v as string : null;
        }

        static bool TryNumber(object v, out double d)
        {
            if (v is double)
            {
                d = (double)v;
                return !double.IsNaN(d) && !double.IsInfinity(d);
            }
            d = 0.0;
            return false;
        }

        static double[] Numbers(Dictionary<string, object> obj, string key, int count)
        {
            object v;
            if (!obj.TryGetValue(key, out v)) return null;
            var list = v as List<object>;
            if (list == null || list.Count != count) return null;
            var result = new double[count];
            for (int i = 0; i < count; i++)
                if (!TryNumber(list[i], out result[i])) return null;
            return result;
        }
    }

    /// <summary>
    /// Minimal JSON reader: objects become Dictionary&lt;string, object&gt;, arrays List&lt;object&gt;,
    /// numbers double, strings string, true/false bool, null null. Throws FormatException on bad input.
    /// (JsonUtility cannot represent "contact":null / "force":null vs absent, and is not available outside Unity.)
    /// </summary>
    internal static class MiniJson
    {
        public static object Parse(string text)
        {
            int i = 0;
            object value = ReadValue(text, ref i, 0);
            SkipWs(text, ref i);
            if (i != text.Length) throw new FormatException("trailing characters after JSON value");
            return value;
        }

        static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n')) i++;
        }

        static object ReadValue(string s, ref int i, int depth)
        {
            if (depth > 32) throw new FormatException("JSON nested too deep");
            SkipWs(s, ref i);
            if (i >= s.Length) throw new FormatException("unexpected end of JSON");
            char c = s[i];
            if (c == '{')
            {
                i++;
                var obj = new Dictionary<string, object>();
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == '}') { i++; return obj; }
                while (true)
                {
                    SkipWs(s, ref i);
                    if (i >= s.Length || s[i] != '"') throw new FormatException("expected a string key");
                    string key = ReadString(s, ref i);
                    SkipWs(s, ref i);
                    if (i >= s.Length || s[i] != ':') throw new FormatException("expected ':'");
                    i++;
                    if (obj.ContainsKey(key)) throw new FormatException("duplicate key \"" + key + "\"");
                    obj[key] = ReadValue(s, ref i, depth + 1);
                    SkipWs(s, ref i);
                    if (i >= s.Length) throw new FormatException("unterminated object");
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == '}') { i++; return obj; }
                    throw new FormatException("expected ',' or '}'");
                }
            }
            if (c == '[')
            {
                i++;
                var list = new List<object>();
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ']') { i++; return list; }
                while (true)
                {
                    list.Add(ReadValue(s, ref i, depth + 1));
                    SkipWs(s, ref i);
                    if (i >= s.Length) throw new FormatException("unterminated array");
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == ']') { i++; return list; }
                    throw new FormatException("expected ',' or ']'");
                }
            }
            if (c == '"') return ReadString(s, ref i);
            if (Literal(s, ref i, "true")) return true;
            if (Literal(s, ref i, "false")) return false;
            if (Literal(s, ref i, "null")) return null;

            int start = i;
            while (i < s.Length)
            {
                char d = s[i];
                if ((d >= '0' && d <= '9') || d == '-' || d == '+' || d == '.' || d == 'e' || d == 'E') i++;
                else break;
            }
            if (i == start) throw new FormatException("unexpected character '" + c + "'");
            double number;
            if (!double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out number))
                throw new FormatException("bad number '" + s.Substring(start, i - start) + "'");
            return number;
        }

        static bool Literal(string s, ref int i, string word)
        {
            if (string.CompareOrdinal(s, i, word, 0, word.Length) != 0) return false;
            i += word.Length;
            return true;
        }

        static string ReadString(string s, ref int i)
        {
            i++; // opening quote
            StringBuilder sb = null;
            int start = i;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '"')
                {
                    string tail = s.Substring(start, i - start);
                    i++;
                    return sb == null ? tail : sb.Append(tail).ToString();
                }
                if (c == '\\')
                {
                    if (sb == null) sb = new StringBuilder();
                    sb.Append(s, start, i - start);
                    i++;
                    if (i >= s.Length) break;
                    char e = s[i];
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 't': sb.Append('\t'); break;
                        case 'r': sb.Append('\r'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'u':
                            if (i + 4 >= s.Length) throw new FormatException("bad \\u escape");
                            sb.Append((char)int.Parse(s.Substring(i + 1, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture));
                            i += 4;
                            break;
                        case '"': case '\\': case '/': sb.Append(e); break;
                        default: throw new FormatException("bad escape '\\" + e + "'");
                    }
                    i++;
                    start = i;
                    continue;
                }
                i++;
            }
            throw new FormatException("unterminated string");
        }
    }
}
