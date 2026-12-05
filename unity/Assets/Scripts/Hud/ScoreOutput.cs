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
    }
}
