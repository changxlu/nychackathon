// Pure C#. No UnityEngine references. AGENTS.md Contract 2 and Contract 4 (B to C) line formats.
using System;
using System.Globalization;
using System.Text;

namespace SurgSim.Core
{
    public static class TelemetryLines
    {
        public const int SchemaVersion = 1;

        public static string Header(string sessionId, string userId, string taskId, string caseId, string mode)
        {
            var sb = new StringBuilder(160);
            sb.Append("{\"schema_version\":").Append(SchemaVersion.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"session_id\":"); AppendString(sb, sessionId);
            sb.Append(",\"user_id\":"); AppendString(sb, userId);
            sb.Append(",\"task_id\":"); AppendString(sb, taskId);
            sb.Append(",\"case_id\":"); AppendString(sb, caseId);
            sb.Append(",\"mode\":"); AppendString(sb, mode);
            sb.Append('}');
            return sb.ToString();
        }

        /// <summary>
        /// t rounded to 3 decimals, pos/rot/jaw to 4, force to 4. Non-finite t/pos/rot/jaw are written as 0;
        /// a null or non-finite force is written as null.
        /// </summary>
        public static string Pose(double t, string tool, double px, double py, double pz,
            double rx, double ry, double rz, double rw, double jaw, string contactOrNull, double? force)
        {
            var sb = new StringBuilder(200);
            sb.Append("{\"t\":"); AppendNumber(sb, t, 3);
            sb.Append(",\"tool\":"); AppendString(sb, tool);
            sb.Append(",\"pos\":[");
            AppendNumber(sb, px, 4); sb.Append(',');
            AppendNumber(sb, py, 4); sb.Append(',');
            AppendNumber(sb, pz, 4);
            sb.Append("],\"rot\":[");
            AppendNumber(sb, rx, 4); sb.Append(',');
            AppendNumber(sb, ry, 4); sb.Append(',');
            AppendNumber(sb, rz, 4); sb.Append(',');
            AppendNumber(sb, rw, 4);
            sb.Append("],\"jaw\":"); AppendNumber(sb, jaw, 4);
            sb.Append(",\"contact\":"); AppendString(sb, contactOrNull);
            sb.Append(",\"force\":");
            if (force.HasValue && IsFinite(force.Value)) AppendNumber(sb, force.Value, 4);
            else sb.Append("null");
            sb.Append('}');
            return sb.ToString();
        }

        public static string Event(double t, string evt, string toolOrNull)
        {
            var sb = new StringBuilder(96);
            sb.Append("{\"t\":"); AppendNumber(sb, t, 3);
            sb.Append(",\"event\":"); AppendString(sb, evt);
            if (toolOrNull != null) { sb.Append(",\"tool\":"); AppendString(sb, toolOrNull); }
            sb.Append('}');
            return sb.ToString();
        }

        public static string OverlayAnswer(double t, string id, int choice)
        {
            var sb = new StringBuilder(96);
            sb.Append("{\"t\":"); AppendNumber(sb, t, 3);
            sb.Append(",\"event\":\"").Append(Ids.OverlayAnswer).Append("\",\"id\":"); AppendString(sb, id);
            sb.Append(",\"choice\":").Append(choice.ToString(CultureInfo.InvariantCulture));
            sb.Append('}');
            return sb.ToString();
        }

        private static bool IsFinite(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }

        private static void AppendNumber(StringBuilder sb, double v, int decimals)
        {
            if (!IsFinite(v)) { sb.Append('0'); return; }
            double r = Math.Round(v, decimals, MidpointRounding.AwayFromZero);
            if (r == 0.0) { sb.Append('0'); return; } // also removes "-0"
            // Fixed-point, never exponent notation, trailing zeros trimmed.
            string fmt = decimals == 3 ? "0.###" : "0.####";
            string s = r.ToString(fmt, CultureInfo.InvariantCulture);
            if (s == "-0") s = "0";
            sb.Append(s);
        }

        private static void AppendString(StringBuilder sb, string s)
        {
            if (s == null) { sb.Append("null"); return; }
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        bool loneSurrogate =
                            (char.IsHighSurrogate(c) && (i + 1 >= s.Length || !char.IsLowSurrogate(s[i + 1]))) ||
                            (char.IsLowSurrogate(c) && (i == 0 || !char.IsHighSurrogate(s[i - 1])));
                        // Control chars, JS line separators (0x2028, 0x2029) and unpaired surrogates are
                        // escaped so one telemetry object is always exactly one valid UTF-8 line.
                        if (c < 0x20 || c == 0x7F || c == 0x2028 || c == 0x2029 || loneSurrogate)
                        {
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
