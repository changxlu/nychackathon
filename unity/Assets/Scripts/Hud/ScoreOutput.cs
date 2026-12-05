// ScoreOutput: the model of the "Score output (C to UI)" block in AGENTS.md section 3 (owner B, namespace SurgSim.Hud).
//
//   {"schema_version":1,"session_id":"s_0001","task_id":"fls_peg_transfer",
//    "metrics":{"time_s":52.1,"drops":0,"path_m":1.84},
//    "mode":"practice","assists":2,"quiz":{"asked":3,"correct":2},
//    "pass":false,"entrustment_level":2,"flags":[],"feedback":["..."]}
//
// Rules this class helps the UI keep (AGENTS.md 2.6):
//   * Nothing is computed here. Every value is copied verbatim from the file written by C's scorer.
//   * A field that is missing, JSON null or the wrong type is NOT turned into a zero or a false. The matching
//     Has* flag stays false (or the string stays null) so the UI can print "not available".
//   * A metric whose value is not a number (null, text, bool) is kept in Metrics with a null value, in file order,
//     so the UI can still show its name with "not available".
//   * Unknown fields are ignored (forward compatible within schema_version 1).
//   * schema_version must be the number 1, otherwise TryParse fails with a clear error.
//   * Anything odd but not fatal is described in Warnings (for a log line, not for the learner).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SurgSim.Hud
{
    public sealed class ScoreOutput
    {
        public const int SupportedSchemaVersion = 1;
        const int MaxWarnings = 50;

        public int SchemaVersion;
        public string SessionId;   // null when missing or blank
        public string TaskId;      // null when missing or blank
        public string Mode;        // verbatim ("practice" or "assessed" expected); null when missing or blank

        public bool HasAssists;
        public int Assists;

        public bool HasQuiz;       // true only when both asked and correct are present and valid
        public int QuizAsked;
        public int QuizCorrect;
        public bool HasQuizAsked;
        public bool HasQuizCorrect;

        public bool HasPass;
        public bool Pass;

        public bool HasEntrustment;
        public int EntrustmentLevel;

        /// <summary>True when "metrics" was a JSON object (it may still be empty).</summary>
        public bool HasMetrics;
        /// <summary>Metric name to value, in file order. A null value means "not a number in the file". Never null itself.</summary>
        public List<KeyValuePair<string, double?>> Metrics = new List<KeyValuePair<string, double?>>();

        public bool HasFlags;
        public List<string> Flags = new List<string>();

        public bool HasFeedback;
        public List<string> Feedback = new List<string>();

        /// <summary>Non-fatal oddities found while parsing (capped). For logs; never shown as scores.</summary>
        public List<string> Warnings = new List<string>();

        // ---------------------------------------------------------------- parse

        /// <summary>
        /// Parse a score JSON document. Never throws. On failure result is null and error is a one-line reason.
        /// </summary>
        public static bool TryParse(string json, out ScoreOutput result, out string error)
        {
            result = null;
            error = null;
            try
            {
                object root;
                string parseError;
                if (!MiniJson.TryParse(json, out root, out parseError))
                {
                    error = "score file is not valid JSON. " + parseError;
                    return false;
                }
                var obj = MiniJson.AsObject(root);
                if (obj == null)
                {
                    error = "score file must be a JSON object at the top level, not " + TypeName(root);
                    return false;
                }

                object sv;
                if (!obj.TryGetValue("schema_version", out sv) || sv == null)
                {
                    error = "schema_version is missing; this reader supports schema_version " + SupportedSchemaVersion;
                    return false;
                }
                double svd;
                if (!MiniJson.TryNumber(sv, out svd))
                {
                    error = "schema_version must be the number " + SupportedSchemaVersion + ", found " + TypeName(sv);
                    return false;
                }
                if (svd != SupportedSchemaVersion)
                {
                    error = "unsupported schema_version " + svd.ToString("R", CultureInfo.InvariantCulture) +
                            "; this reader supports schema_version " + SupportedSchemaVersion;
                    return false;
                }

                var r = new ScoreOutput();
                r.SchemaVersion = SupportedSchemaVersion;

                r.SessionId = ReadText(obj, "session_id", r);
                r.TaskId = ReadText(obj, "task_id", r);
                r.Mode = ReadText(obj, "mode", r);

                int n;
                if (ReadCount(obj, "assists", "assists", r, out n))
                {
                    r.HasAssists = true;
                    r.Assists = n;
                }

                object quizObj;
                if (obj.TryGetValue("quiz", out quizObj) && quizObj != null)
                {
                    var q = MiniJson.AsObject(quizObj);
                    if (q == null)
                    {
                        r.Warn("quiz must be an object, found " + TypeName(quizObj) + "; ignored");
                    }
                    else
                    {
                        if (ReadCount(q, "asked", "quiz.asked", r, out n))
                        {
                            r.HasQuizAsked = true;
                            r.QuizAsked = n;
                        }
                        if (ReadCount(q, "correct", "quiz.correct", r, out n))
                        {
                            r.HasQuizCorrect = true;
                            r.QuizCorrect = n;
                        }
                        r.HasQuiz = r.HasQuizAsked && r.HasQuizCorrect;
                        if (r.HasQuiz && r.QuizCorrect > r.QuizAsked)
                        {
                            r.Warn("quiz.correct (" + r.QuizCorrect + ") is larger than quiz.asked (" + r.QuizAsked + "); shown as written");
                        }
                    }
                }

                object passObj;
                if (obj.TryGetValue("pass", out passObj) && passObj != null)
                {
                    bool b;
                    if (MiniJson.TryBool(passObj, out b))
                    {
                        r.HasPass = true;
                        r.Pass = b;
                    }
                    else
                    {
                        r.Warn("pass must be true or false, found " + TypeName(passObj) + "; treated as not available");
                    }
                }

                if (ReadCount(obj, "entrustment_level", "entrustment_level", r, out n))
                {
                    r.HasEntrustment = true;
                    r.EntrustmentLevel = n;
                }

                ReadMetrics(obj, r);
                r.HasFlags = ReadTextList(obj, "flags", r.Flags, r);
                r.HasFeedback = ReadTextList(obj, "feedback", r.Feedback, r);

                result = r;
                return true;
            }
            catch (Exception ex)
            {
                result = null;
                error = "internal failure while reading the score file (" + ex.GetType().Name + ": " + ex.Message + ")";
                return false;
            }
        }

        // ---------------------------------------------------------------- readers

        static string ReadText(Dictionary<string, object> d, string key, ScoreOutput r)
        {
            object o;
            if (!d.TryGetValue(key, out o) || o == null) return null;
            string s = o as string;
            if (s == null)
            {
                r.Warn(key + " must be text, found " + TypeName(o) + "; treated as not available");
                return null;
            }
            return s.Trim().Length == 0 ? null : s;
        }

        // Missing or JSON null: not available, no warning. Wrong type, negative or fractional: not available, with a warning.
        static bool ReadCount(Dictionary<string, object> d, string key, string path, ScoreOutput r, out int value)
        {
            value = 0;
            object o;
            if (!d.TryGetValue(key, out o) || o == null) return false;
            double x;
            if (!MiniJson.TryNumber(o, out x))
            {
                r.Warn(path + " must be a whole number, found " + TypeName(o) + "; treated as not available");
                return false;
            }
            if (x < 0.0 || x > int.MaxValue || x != Math.Floor(x))
            {
                r.Warn(path + " must be a whole number of 0 or more, found " + x.ToString("R", CultureInfo.InvariantCulture) +
                       "; treated as not available");
                return false;
            }
            value = (int)x;
            return true;
        }

        static void ReadMetrics(Dictionary<string, object> obj, ScoreOutput r)
        {
            object mo;
            if (!obj.TryGetValue("metrics", out mo) || mo == null) return;
            var m = MiniJson.AsObject(mo);
            if (m == null)
            {
                r.Warn("metrics must be an object, found " + TypeName(mo) + "; treated as not available");
                return;
            }
            r.HasMetrics = true;
            var keys = MiniJson.OrderedKeys(m);
            for (int i = 0; i < keys.Count; i++)
            {
                string k = keys[i];
                object val;
                m.TryGetValue(k, out val);
                double x;
                if (val != null && MiniJson.TryNumber(val, out x))
                {
                    r.Metrics.Add(new KeyValuePair<string, double?>(k, x));
                }
                else
                {
                    if (val != null) r.Warn("metrics." + k + " is " + TypeName(val) + ", not a number; shown as not available");
                    r.Metrics.Add(new KeyValuePair<string, double?>(k, null));
                }
            }
        }

        static bool ReadTextList(Dictionary<string, object> obj, string key, List<string> into, ScoreOutput r)
        {
            object o;
            if (!obj.TryGetValue(key, out o) || o == null) return false;
            var arr = MiniJson.AsArray(o);
            if (arr == null)
            {
                r.Warn(key + " must be an array of text, found " + TypeName(o) + "; treated as not available");
                return false;
            }
            for (int i = 0; i < arr.Count; i++)
            {
                string s = arr[i] as string;
                if (s == null)
                {
                    r.Warn(key + "[" + i + "] must be text, found " + TypeName(arr[i]) + "; skipped");
                    continue;
                }
                into.Add(s);
            }
            return true;
        }

        void Warn(string text)
        {
            if (Warnings.Count < MaxWarnings) Warnings.Add(text);
            else if (Warnings.Count == MaxWarnings) Warnings.Add("further warnings suppressed");
        }

        static string TypeName(object o)
        {
            if (o == null) return "null";
            if (o is string) return "text";
            if (o is double || o is int || o is long || o is float) return "a number";
            if (o is bool) return "a boolean";
            if (o is List<object>) return "an array";
            if (o is Dictionary<string, object>) return "an object";
            return o.GetType().Name;
        }

        // ---------------------------------------------------------------- self check

        /// <summary>
        /// Parses the AGENTS.md sample and a set of damaged documents and checks that missing fields stay "not
        /// available" and that bad schema versions fail. Returns true when all pass. Never throws.
        /// </summary>
        public static bool SelfCheck(out string report)
        {
            int total = 0;
            var fails = new StringBuilder();
            try
            {
                Run(ref total, fails);
            }
            catch (Exception ex)
            {
                total++;
                fails.Append("FAIL: self check itself threw ").Append(ex.GetType().Name).Append(": ").Append(ex.Message).Append('\n');
            }
            int failed = 0;
            for (int i = 0; i < fails.Length; i++) if (fails[i] == '\n') failed++;
            report = fails.ToString() + "ScoreOutput.SelfCheck: " + (total - failed) + "/" + total + " passed" +
                     (failed == 0 ? "" : ", " + failed + " FAILED");
            return failed == 0;
        }

        static void Check(ref int total, StringBuilder fails, bool cond, string what)
        {
            total++;
            if (!cond) fails.Append("FAIL: ").Append(what).Append('\n');
        }

        static void Run(ref int total, StringBuilder f)
        {
            ScoreOutput s;
            string err;

            const string sample =
                "{\"schema_version\":1,\"session_id\":\"s_0001\",\"task_id\":\"fls_peg_transfer\"," +
                "\"metrics\":{\"time_s\":52.1,\"drops\":0,\"path_m\":1.84}," +
                "\"mode\":\"practice\",\"assists\":2,\"quiz\":{\"asked\":3,\"correct\":2}," +
                "\"pass\":false,\"entrustment_level\":2,\"flags\":[],\"feedback\":[\"first\",\"second\"]}";
            bool ok = TryParse(sample, out s, out err);
            Check(ref total, f, ok && err == null && s != null, "sample parses: " + err);
            if (ok && s != null)
            {
                Check(ref total, f, s.SchemaVersion == 1 && s.SessionId == "s_0001" && s.TaskId == "fls_peg_transfer" && s.Mode == "practice", "sample: ids and mode");
                Check(ref total, f, s.HasAssists && s.Assists == 2, "sample: assists 2");
                Check(ref total, f, s.HasQuiz && s.QuizAsked == 3 && s.QuizCorrect == 2 && s.HasQuizAsked && s.HasQuizCorrect, "sample: quiz 3 asked 2 correct");
                Check(ref total, f, s.HasPass && s.Pass == false, "sample: pass present and false");
                Check(ref total, f, s.HasEntrustment && s.EntrustmentLevel == 2, "sample: entrustment 2");
                Check(ref total, f, s.HasMetrics && s.Metrics.Count == 3, "sample: three metrics");
                if (s.Metrics.Count == 3)
                {
                    Check(ref total, f, s.Metrics[0].Key == "time_s" && s.Metrics[0].Value.HasValue && s.Metrics[0].Value.Value == 52.1, "sample: time_s first, 52.1");
                    Check(ref total, f, s.Metrics[1].Key == "drops" && s.Metrics[1].Value.HasValue && s.Metrics[1].Value.Value == 0.0, "sample: drops second, a real 0");
                    Check(ref total, f, s.Metrics[2].Key == "path_m" && s.Metrics[2].Value.HasValue && s.Metrics[2].Value.Value == 1.84, "sample: path_m third, 1.84");
                }
                Check(ref total, f, s.HasFlags && s.Flags.Count == 0, "sample: flags present and empty");
                Check(ref total, f, s.HasFeedback && s.Feedback.Count == 2 && s.Feedback[0] == "first" && s.Feedback[1] == "second", "sample: feedback order");
                Check(ref total, f, s.Warnings.Count == 0, "sample: no warnings");
            }

            // Only the schema version: everything else is "not available", nothing becomes zero or false.
            ok = TryParse("{\"schema_version\":1}", out s, out err);
            Check(ref total, f, ok && s != null, "minimal document parses: " + err);
            if (ok && s != null)
            {
                Check(ref total, f, s.SessionId == null && s.TaskId == null && s.Mode == null, "minimal: strings stay null");
                Check(ref total, f, !s.HasAssists && !s.HasQuiz && !s.HasPass && !s.HasEntrustment, "minimal: Has flags stay false");
                Check(ref total, f, !s.HasMetrics && s.Metrics != null && s.Metrics.Count == 0, "minimal: no metrics, list not null");
                Check(ref total, f, !s.HasFlags && !s.HasFeedback && s.Flags != null && s.Feedback != null, "minimal: no flags or feedback, lists not null");
            }

            // Schema version problems.
            Check(ref total, f, !TryParse("{\"schema_version\":2}", out s, out err) && s == null && err != null && err.Contains("unsupported schema_version 2"), "schema 2 rejected: " + err);
            Check(ref total, f, !TryParse("{\"schema_version\":0}", out s, out err) && err != null && err.Contains("unsupported"), "schema 0 rejected");
            Check(ref total, f, !TryParse("{\"schema_version\":1.5}", out s, out err) && err != null && err.Contains("1.5"), "schema 1.5 rejected");
            Check(ref total, f, !TryParse("{\"schema_version\":\"1\"}", out s, out err) && err != null && err.Contains("must be the number"), "schema \"1\" (text) rejected");
            Check(ref total, f, !TryParse("{\"schema_version\":null}", out s, out err) && err != null && err.Contains("missing"), "schema null rejected");
            Check(ref total, f, !TryParse("{\"session_id\":\"s\"}", out s, out err) && err != null && err.Contains("schema_version is missing"), "schema missing rejected");
            Check(ref total, f, TryParse("{\"schema_version\":1.0}", out s, out err) && s != null, "schema 1.0 accepted");

            // Not an object, not JSON, not text.
            Check(ref total, f, !TryParse("[1]", out s, out err) && err != null && err.Contains("object"), "array at top level rejected");
            Check(ref total, f, !TryParse("42", out s, out err) && s == null, "number at top level rejected");
            Check(ref total, f, !TryParse("{\"schema_version\":1,", out s, out err) && s == null && err != null && err.Contains("line 1"), "truncated JSON rejected with a position: " + err);
            Check(ref total, f, !TryParse("", out s, out err) && s == null && err != null, "empty text rejected");
            Check(ref total, f, !TryParse(null, out s, out err) && s == null && err != null, "null text rejected");
            Check(ref total, f, TryParse("\uFEFF{\"schema_version\":1}", out s, out err) && s != null, "BOM tolerated");

            // Unknown fields ignored.
            ok = TryParse("{\"schema_version\":1,\"future\":{\"x\":[1,2]},\"assists\":4,\"extra\":\"y\"}", out s, out err);
            Check(ref total, f, ok && s != null && s.HasAssists && s.Assists == 4 && s.Warnings.Count == 0, "unknown fields ignored without a warning");

            // Non-number metrics become null, order kept, other metrics unaffected.
            ok = TryParse("{\"schema_version\":1,\"metrics\":{\"time_s\":\"fast\",\"drops\":null,\"path_m\":2,\"ok\":true,\"nested\":{\"a\":1},\"list\":[1]}}", out s, out err);
            Check(ref total, f, ok && s != null && s.HasMetrics && s.Metrics.Count == 6, "bad metric values: all six names kept");
            if (ok && s != null && s.Metrics.Count == 6)
            {
                Check(ref total, f, s.Metrics[0].Key == "time_s" && !s.Metrics[0].Value.HasValue, "metric text value becomes null");
                Check(ref total, f, s.Metrics[1].Key == "drops" && !s.Metrics[1].Value.HasValue, "metric null stays null, not 0");
                Check(ref total, f, s.Metrics[2].Key == "path_m" && s.Metrics[2].Value.HasValue && s.Metrics[2].Value.Value == 2.0, "metric number kept");
                Check(ref total, f, !s.Metrics[3].Value.HasValue && !s.Metrics[4].Value.HasValue && !s.Metrics[5].Value.HasValue, "metric bool, object, array become null");
                Check(ref total, f, s.Warnings.Count == 4, "four warnings for the odd metric values: text, bool, object, array (null is silent): " + s.Warnings.Count);
            }

            // Metrics of the wrong shape.
            ok = TryParse("{\"schema_version\":1,\"metrics\":[1,2]}", out s, out err);
            Check(ref total, f, ok && s != null && !s.HasMetrics && s.Metrics.Count == 0 && s.Warnings.Count == 1, "metrics array: not available with a warning");
            ok = TryParse("{\"schema_version\":1,\"metrics\":{}}", out s, out err);
            Check(ref total, f, ok && s != null && s.HasMetrics && s.Metrics.Count == 0, "empty metrics object: present but empty");

            // Count fields: wrong type, negative, fractional, null.
            ok = TryParse("{\"schema_version\":1,\"assists\":-1,\"entrustment_level\":2.5,\"quiz\":{\"asked\":\"3\",\"correct\":1}}", out s, out err);
            Check(ref total, f, ok && s != null && !s.HasAssists && !s.HasEntrustment && !s.HasQuizAsked && s.HasQuizCorrect && !s.HasQuiz, "bad counts are not available, partial quiz is not HasQuiz");
            Check(ref total, f, s != null && s.Assists == 0 && s.EntrustmentLevel == 0, "bad counts leave the value at 0 with Has false");
            ok = TryParse("{\"schema_version\":1,\"assists\":null,\"pass\":null,\"quiz\":null,\"entrustment_level\":null}", out s, out err);
            Check(ref total, f, ok && s != null && !s.HasAssists && !s.HasPass && !s.HasQuiz && !s.HasEntrustment && s.Warnings.Count == 0, "explicit nulls are not available and silent");
            ok = TryParse("{\"schema_version\":1,\"assists\":0,\"quiz\":{\"asked\":0,\"correct\":0},\"pass\":true,\"entrustment_level\":0}", out s, out err);
            Check(ref total, f, ok && s != null && s.HasAssists && s.Assists == 0 && s.HasQuiz && s.HasPass && s.Pass && s.HasEntrustment && s.EntrustmentLevel == 0, "real zeros and true are present");
            ok = TryParse("{\"schema_version\":1,\"quiz\":{\"asked\":2,\"correct\":3}}", out s, out err);
            Check(ref total, f, ok && s != null && s.HasQuiz && s.QuizCorrect == 3 && s.Warnings.Count == 1, "correct > asked kept verbatim with a warning");
            ok = TryParse("{\"schema_version\":1,\"quiz\":[1]}", out s, out err);
            Check(ref total, f, ok && s != null && !s.HasQuiz && s.Warnings.Count == 1, "quiz of wrong type ignored with a warning");
            ok = TryParse("{\"schema_version\":1,\"pass\":\"true\"}", out s, out err);
            Check(ref total, f, ok && s != null && !s.HasPass && s.Pass == false && s.Warnings.Count == 1, "pass as text is not accepted");
            ok = TryParse("{\"schema_version\":1,\"pass\":1}", out s, out err);
            Check(ref total, f, ok && s != null && !s.HasPass, "pass as number is not accepted");

            // Strings of the wrong type or blank.
            ok = TryParse("{\"schema_version\":1,\"session_id\":7,\"task_id\":\"  \",\"mode\":[]}", out s, out err);
            Check(ref total, f, ok && s != null && s.SessionId == null && s.TaskId == null && s.Mode == null && s.Warnings.Count == 2, "wrong-type or blank strings are null");

            // Lists with odd items, wrong shape.
            ok = TryParse("{\"schema_version\":1,\"flags\":[\"a\",1,null,\"b\"],\"feedback\":\"one string\"}", out s, out err);
            Check(ref total, f, ok && s != null && s.HasFlags && s.Flags.Count == 2 && s.Flags[0] == "a" && s.Flags[1] == "b" && !s.HasFeedback && s.Feedback.Count == 0, "flags keep the text items, feedback of wrong shape is not available");

            // Warning cap.
            var many = new StringBuilder("{\"schema_version\":1,\"flags\":[");
            for (int i = 0; i < 200; i++)
            {
                if (i > 0) many.Append(',');
                many.Append(i);
            }
            many.Append("]}");
            ok = TryParse(many.ToString(), out s, out err);
            Check(ref total, f, ok && s != null && s.Warnings.Count == MaxWarnings + 1 && s.Warnings[MaxWarnings] == "further warnings suppressed", "warnings are capped");

            // Text is kept verbatim (no trimming, escapes decoded).
            ok = TryParse("{\"schema_version\":1,\"feedback\":[\" spaced \",\"line1\\nline2\",\"\\u00e9\"]}", out s, out err);
            Check(ref total, f, ok && s != null && s.Feedback.Count == 3 && s.Feedback[0] == " spaced " && s.Feedback[1] == "line1\nline2" && s.Feedback[2] == "\u00e9", "feedback text verbatim");

            // Duplicate key in the file is a parse error, not a silent pick.
            Check(ref total, f, !TryParse("{\"schema_version\":1,\"assists\":1,\"assists\":2}", out s, out err) && err != null && err.Contains("duplicate key"), "duplicate key rejected");
        }
    }
}
