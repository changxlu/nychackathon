using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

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

    /// <summary>All pose samples of one tool, in file order (sorted by t after parsing).</summary>
    public sealed class ToolTrack
    {
        public string ToolId;
        public readonly List<double> T = new List<double>();
        public readonly List<double> Px = new List<double>(), Py = new List<double>(), Pz = new List<double>();
        public readonly List<double> Qx = new List<double>(), Qy = new List<double>(), Qz = new List<double>(), Qw = new List<double>();
        public readonly List<double> Jaw = new List<double>();
        public readonly List<string> Contact = new List<string>(); // structure ID or null

        public int Count { get { return T.Count; } }

        /// <summary>
        /// Samples i and i+1 bracket t; u in [0,1] is the blend between them.
        /// Before the first sample: i = 0, u = 0. After the last: i = Count-1, u = 0. Returns false when empty.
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
            double span = T[hi] - T[lo];
            u = span > 1e-9 ? (t - T[lo]) / span : 0.0;
            return true;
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
    /// A recorded sessions/&lt;id&gt;.jsonl parsed for playback. Pure C# (no UnityEngine) so it can be
    /// tested outside Unity. READ ONLY: nothing in this class writes a file or emits telemetry.
    ///
    /// Tolerant by design: a line that is not valid JSON, or is neither a header, a pose nor an
    /// event, is counted in SkippedLines and reported once in FirstWarning; it never throws.
    /// "contact" and "force" may be null. A file without task_end (aborted attempt) still plays.
    /// </summary>
    public sealed class SessionRecording
    {
        public string SourcePath;      // file it came from, or null
        public bool HasHeader;
        public int SchemaVersion;
        public string SessionId, UserId, TaskId, CaseId, Mode;

        /// <summary>Tool tracks in order of first appearance.</summary>
        public readonly List<ToolTrack> Tracks = new List<ToolTrack>();
        /// <summary>Events sorted by t (ties keep file order).</summary>
        public readonly List<RecordedEvent> Events = new List<RecordedEvent>();

        public int LineCount;      // non-empty lines read
        public int PoseCount;
        public int SkippedLines;
        public string FirstWarning; // first skipped line, with its line number, or null
        public bool HasTaskEnd;
        public double Duration;     // largest t in the file, seconds since task_start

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

        /// <summary>Reads a .jsonl file. Throws only for IO errors (missing file, no permission).</summary>
        public static SessionRecording Load(string path)
        {
            var lines = new List<string>();
            // ReadWrite share: the file may still be open for writing by a live session.
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(fs, Encoding.UTF8))
            {
                string line;
                while ((line = reader.ReadLine()) != null) lines.Add(line);
            }
            SessionRecording rec = Parse(lines);
            rec.SourcePath = path;
            if (string.IsNullOrEmpty(rec.SessionId)) rec.SessionId = Path.GetFileNameWithoutExtension(path);
            return rec;
        }

        /// <summary>Never throws.</summary>
        public static SessionRecording Parse(IEnumerable<string> lines)
        {
            var rec = new SessionRecording();
            int lineNumber = 0;
            if (lines != null)
            {
                foreach (string raw in lines)
                {
                    lineNumber++;
                    if (raw == null) continue;
                    string line = raw.Trim();
                    if (line.Length == 0) continue;
                    if (line[0] == '﻿') line = line.Substring(1); // byte order mark
                    if (line.Length == 0) continue;
                    rec.LineCount++;

                    string why = null;
                    try { why = rec.Accept(line, lineNumber); }
                    catch (Exception e) { why = e.Message; }
                    if (why != null)
                    {
                        rec.SkippedLines++;
                        if (rec.FirstWarning == null) rec.FirstWarning = "line " + lineNumber.ToString(CultureInfo.InvariantCulture) + ": " + why;
                    }
                }
            }

            for (int i = 0; i < rec.Tracks.Count; i++) rec.Tracks[i].SortByTime();
            SortEvents(rec.Events);
            return rec;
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

        // Returns null when the line was used, else the reason it was skipped.
        string Accept(string line, int lineNumber)
        {
            var obj = MiniJson.Parse(line) as Dictionary<string, object>;
            if (obj == null) return "not a JSON object";

            object v;
            double t = 0.0;
            bool hasT = obj.TryGetValue("t", out v) && TryNumber(v, out t);

            if (!hasT)
            {
                // Header: {"schema_version":1,"session_id":..,"user_id":..,"task_id":..,"case_id":..,"mode":..}
                if (obj.ContainsKey("session_id") || obj.ContainsKey("schema_version"))
                {
                    if (HasHeader) return "second header line ignored";
                    HasHeader = true;
                    double sv;
                    if (obj.TryGetValue("schema_version", out v) && TryNumber(v, out sv)) SchemaVersion = (int)sv;
                    SessionId = Str(obj, "session_id");
                    UserId = Str(obj, "user_id");
                    TaskId = Str(obj, "task_id");
                    CaseId = Str(obj, "case_id");
                    Mode = Str(obj, "mode");
                    return null;
                }
                return "no numeric \"t\" and not a header";
            }
            if (t < 0.0) return "negative t";

            string evt = Str(obj, "event");
            if (evt != null)
            {
                var e = new RecordedEvent();
                e.T = t;
                e.Name = evt;
                e.Tool = Str(obj, "tool");
                e.Id = Str(obj, "id");
                double choice;
                if (obj.TryGetValue("choice", out v) && TryNumber(v, out choice)) e.Choice = (int)choice;
                e.LineNumber = lineNumber;
                Events.Add(e);
                if (evt == "task_end") HasTaskEnd = true;
                if (t > Duration) Duration = t;
                return null;
            }

            string tool = Str(obj, "tool");
            if (tool != null)
            {
                double[] pos = Numbers(obj, "pos", 3);
                if (pos == null) return "pose line without a 3-number \"pos\"";

                // rot and jaw are tolerated missing: identity and fully open.
                double[] rot = Numbers(obj, "rot", 4);
                double qx = 0, qy = 0, qz = 0, qw = 1;
                if (rot != null)
                {
                    double len = Math.Sqrt(rot[0] * rot[0] + rot[1] * rot[1] + rot[2] * rot[2] + rot[3] * rot[3]);
                    if (len > 1e-6) { qx = rot[0] / len; qy = rot[1] / len; qz = rot[2] / len; qw = rot[3] / len; }
                }
                double jaw = 1.0;
                if (obj.TryGetValue("jaw", out v) && TryNumber(v, out jaw)) jaw = jaw < 0 ? 0 : (jaw > 1 ? 1 : jaw);
                else jaw = 1.0;

                ToolTrack track = FindTrack(tool);
                if (track == null) { track = new ToolTrack(); track.ToolId = tool; Tracks.Add(track); }
                track.T.Add(t);
                track.Px.Add(pos[0]); track.Py.Add(pos[1]); track.Pz.Add(pos[2]);
                track.Qx.Add(qx); track.Qy.Add(qy); track.Qz.Add(qz); track.Qw.Add(qw);
                track.Jaw.Add(jaw);
                track.Contact.Add(Str(obj, "contact")); // null stays null; "force" is not needed for playback
                PoseCount++;
                if (t > Duration) Duration = t;
                return null;
            }

            return "neither a pose (\"tool\") nor an event (\"event\")";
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
            double number;
            if (i == start || !double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out number))
                throw new FormatException("unexpected character '" + c + "'");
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
                            sb.Append((char)int.Parse(s.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            i += 4;
                            break;
                        default: sb.Append(e); break; // \" \\ \/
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
