// Tests for the contact-feedback pure code in unity/Assets/Scripts/Runtime/Feedback/Core/.
// Written from the binding design in unity/docs/feedback.md, NOT from the code: a FAIL means code and spec disagree.
// No test framework, so it restores offline. Runs under a comma-decimal culture (de-DE) like ../Tests/Program.cs.
//   unity/cs-tests/feedback/run.sh
// Output: one "ok   name" or "FAIL name" line per check, last line "passed=N failed=M". Exit code 0 or 1.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace SurgSim.Feedback.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;
        private static string _root;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        private const string PegSample = "unity/tools/samples/s_sample_peg.jsonl";
        private const string PegRecorded = "unity/tools/samples/s_20261205_052700.jsonl";
        private const string CholeClipCut = "unity/tools/samples/s_chole_clip_then_cut_synthetic.jsonl";
        private const string CholeCritical = "unity/tools/samples/s_chole_critical_contacts_synthetic.jsonl.gz";
        private const string CholeAssessed = "unity/tools/samples/s_chole_assessed_synthetic.jsonl.gz";
        private const string Manifest001 = "assets/case_001/manifest.json";
        private const string ShippedConfig = "unity/Assets/Scripts/Runtime/Feedback/Resources/SurgSimFeedback/feedback.json";
        private const string DesignDoc = "unity/docs/feedback.md";
        private const string PegSummary = "drop=1 step_done=2 task_end=1 task_start=1";
        // Expected cue counts for the chole samples come from an independent Python replay of rules 1-5 of CueEngine.Feed
        // (doc) with the case_001 manifest tissues.
        private const string ClipCutSummary = "clip=2 cut=1 step_done=2 task_end=1 task_start=1 touch_duct=2 touch_soft=1";

        private static int Main()
        {
            // A comma-decimal culture would break naive number parsing and formatting.
            var de = new CultureInfo("de-DE");
            CultureInfo.DefaultThreadCurrentCulture = de;
            CultureInfo.CurrentCulture = de;
            Thread.CurrentThread.CurrentCulture = de;

            _root = FindRepoRoot();
            True("repo root found by walking up to AGENTS.md", _root != null, AppContext.BaseDirectory);

            Group("MiniJson", TestMiniJson);
            Group("TelemetryLine", TestTelemetryLine);
            Group("FeedbackConfig constants", TestConfigConstants);
            Group("FeedbackConfig Defaults vs doc", TestDefaultsMatchDoc);
            Group("FeedbackConfig shipped file", TestShippedConfig);
            Group("FeedbackConfig Parse", TestParse);
            Group("FeedbackConfig lookups", TestLookups);
            Group("RumbleRouting", TestRumble);
            Group("ToneSynth", TestToneSynth);
            Group("CueEngine basics", TestEngineBasics);
            Group("CueEngine synthetic chole", TestEngineSyntheticChole);
            Group("CueEngine real samples", TestEngineSamples);
            Group("SessionTail", TestSessionTail);
            Group("SessionTail + CueEngine", TestTailIntegration);
            // Last: a recursive parser without a working depth limit would crash the process here.
            Group("deep nesting", TestDeepNesting);

            Console.WriteLine();
            Console.WriteLine("passed=" + _passed + " failed=" + _failed);
            return _failed == 0 ? 0 : 1;
        }

        // ---------------------------------------------------------------- MiniJson

        private static void TestMiniJson()
        {
            True("MiniJson.MaxLength == 1048576", MiniJson.MaxLength == 1048576);
            True("MiniJson.MaxDepth == 32", MiniJson.MaxDepth == 32);

            Group("MiniJson value types", () =>
            {
                bool ok; string err;
                object v = Json("{\"a\":1,\"b\":\"x\",\"c\":true,\"d\":null,\"e\":[1,2.5,\"s\",false,null,{}],\"f\":{\"g\":false}}", out ok, out err);
                True("MiniJson parses an object holding every value type", ok, err);
                var o = v as Dictionary<string, object>;
                True("MiniJson object -> Dictionary<string,object>", o != null, TypeOf(v));
                Check("MiniJson number -> double", () => G(o, "a") is double && (double)G(o, "a") == 1.0);
                Eq("MiniJson string -> string", "x", G(o, "b") as string);
                Check("MiniJson true -> bool true", () => G(o, "c") is bool && (bool)G(o, "c"));
                Check("MiniJson null -> null value, key kept", () => o.ContainsKey("d") && G(o, "d") == null);
                Check("MiniJson array -> List<object>, in order, element types", () =>
                {
                    var e = G(o, "e") as List<object>;
                    return e != null && e.Count == 6 && (double)e[0] == 1 && (double)e[1] == 2.5 && (string)e[2] == "s" &&
                           e[3] is bool && !(bool)e[3] && e[4] == null && e[5] is Dictionary<string, object>;
                });
                Check("MiniJson nested object, false -> bool false", () =>
                {
                    var f = G(o, "f") as Dictionary<string, object>;
                    return f != null && f["g"] is bool && !(bool)f["g"];
                });

                v = Json("42", out ok, out err);
                Check("MiniJson top-level number", () => ok && v is double && (double)v == 42);
                v = Json("\"s\"", out ok, out err);
                Check("MiniJson top-level string", () => ok && (string)v == "s");
                v = Json("true", out ok, out err);
                Check("MiniJson top-level true", () => ok && v is bool && (bool)v);
                v = Json("false", out ok, out err);
                Check("MiniJson top-level false", () => ok && v is bool && !(bool)v);
                v = Json("null", out ok, out err);
                Check("MiniJson top-level null -> true with null value", () => ok && v == null);
                v = Json("[]", out ok, out err);
                Check("MiniJson empty array", () => ok && v is List<object> && ((List<object>)v).Count == 0);
                v = Json("{}", out ok, out err);
                Check("MiniJson empty object", () => ok && v is Dictionary<string, object> && ((Dictionary<string, object>)v).Count == 0);
                v = Json(" \t\r\n{ \"a\" : [ 1 , 2 ] }\r\n\t ", out ok, out err);
                True("MiniJson allows JSON whitespace around and inside the value", ok && v is Dictionary<string, object>, err);
            });

            Group("MiniJson numbers", () =>
            {
                foreach (string n in new[] { "0", "-0", "1.5", "-12.25", "1e3", "1E+3", "2.5e-3", "123456.789", "0.1", "16.063",
                                             "1.7976931348623157e308", "5e-324", "12345678901234567890" })
                {
                    double want = double.Parse(n, NumberStyles.Float, CultureInfo.InvariantCulture);
                    bool ok; string err;
                    object v = Json(n, out ok, out err);
                    Check("MiniJson number " + n + " equals InvariantCulture double.Parse (under de-DE)", () => ok && v is double && (double)v == want);
                }
            });

            Group("MiniJson strings", () =>
            {
                bool ok; string err;
                object v = Json("\"\\\"\\\\\\/\\b\\f\\n\\r\\t\\u00e9\\u6F22\"", out ok, out err);
                Eq("MiniJson escapes \\\" \\\\ \\/ \\b \\f \\n \\r \\t \\uXXXX", Esc("\"\\/\b\f\n\r\t\u00e9\u6f22"), ok ? Esc(v as string) : "rejected: " + err);
                v = Json("\"\\ud83d\\ude00\"", out ok, out err);
                Eq("MiniJson keeps an escaped surrogate pair", "\U0001F600", ok ? v as string : "rejected: " + err);
                v = Json("\"a\\u0041\u00e9\U0001F600\"", out ok, out err);
                Eq("MiniJson keeps raw non-ASCII characters", "aA\u00e9\U0001F600", ok ? v as string : "rejected: " + err);
                v = Json("{\"a\\u0062\":1}", out ok, out err);
                Check("MiniJson unescapes object keys", () => ok && ((Dictionary<string, object>)v).ContainsKey("ab"));
            });

            Group("MiniJson keys", () =>
            {
                bool ok; string err;
                object v = Json("{\"a\":1,\"a\":2}", out ok, out err);
                Check("MiniJson duplicate key: last wins", () => ok && ((Dictionary<string, object>)v).Count == 1 && (double)((Dictionary<string, object>)v)["a"] == 2);
                v = Json("{\"A\":1,\"a\":2}", out ok, out err);
                Check("MiniJson keys are ordinal (A and a are different keys)", () =>
                {
                    var o = (Dictionary<string, object>)v;
                    return ok && o.Count == 2 && (double)o["A"] == 1 && (double)o["a"] == 2;
                });
            });

            Group("MiniJson rejects", () =>
            {
                string[] bad =
                {
                    "NaN", "-NaN", "Infinity", "-Infinity", "[NaN]", "{\"a\":Infinity}", "1e400", "-1e400", "[1e999]",
                    "01", "-01", "00", "[01]", "{\"a\":012}",
                    "[1,]", "{\"a\":1,}", "[,1]", "{,}", "[1,,2]",
                    "// c\n{}", "{} // c", "/* c */ {}", "{\"a\":1 /* c */}", "# c\n{}",
                    "{", "[", "[1", "{\"a\"", "{\"a\":", "{\"a\":1", "\"abc", "\"abc\\", "\"\\u00", "tru", "nul", "fals",
                    "", " ", "\n\t ",
                    "{}{}", "1 2", "[1 2]", "{\"a\" 1}", "{\"a\":1 \"b\":2}", "{a:1}", "{'a':1}", "'a'", "True", "NULL",
                    "1.", ".5", "1e", "1e+", "+1", "-", "0x10", "1.5.5", "--1",
                    "\"\\x41\"", "\"\\u12\"", "\"\\u12G4\"", "\"\\U0041\"", "\"\\'\"",
                    "]", "}", ",", ":", "{\"a\":1}]", "[1]}",
                };
                foreach (string b in bad)
                {
                    int r = ParseResult(b);
                    True("MiniJson rejects " + Esc(b), r == 0, r < 0 ? "threw" : "accepted");
                }
                True("MiniJson rejects null input without throwing", ParseResult(null) == 0);
                foreach (string b in new[] { "\"a\u0001b\"", "\"line\nbreak\"", "\"tab\there\"" })
                    True("MiniJson rejects an unescaped control character in a string (strict JSON, RFC 8259 s7): " + Esc(b), ParseResult(b) == 0);

                bool ok; string err;
                Json("[1,]", out ok, out err);
                True("MiniJson error is a short message with the character offset ([1,])", !ok && !string.IsNullOrEmpty(err) && HasDigit(err), Show(err));
                Json("{\"a\":tru}", out ok, out err);
                True("MiniJson error is a short message with the character offset ({\"a\":tru})", !ok && !string.IsNullOrEmpty(err) && HasDigit(err), Show(err));
            });

            Group("MiniJson limits", () =>
            {
                string atMax = "\"" + new string('a', MiniJson.MaxLength - 2) + "\"";
                True("MiniJson accepts input of exactly MaxLength chars", ParseResult(atMax) == 1);
                string overMax = "\"" + new string('a', MiniJson.MaxLength - 1) + "\"";
                True("MiniJson rejects input longer than MaxLength", ParseResult(overMax) == 0);
                True("MiniJson rejects MaxLength+1 chars even when the extra is whitespace", ParseResult("1" + new string(' ', MiniJson.MaxLength)) == 0);
                True("MiniJson accepts arrays nested MaxDepth (32) deep", ParseResult(Nest("[", "]", 32, "1")) == 1);
                True("MiniJson rejects arrays nested 33 deep", ParseResult(Nest("[", "]", 33, "1")) == 0);
                True("MiniJson accepts objects nested 32 deep", ParseResult(Nest("{\"a\":", "}", 32, "1")) == 1);
                True("MiniJson rejects objects nested 33 deep", ParseResult(Nest("{\"a\":", "}", 33, "1")) == 0);
            });

            Group("MiniJson helpers", () =>
            {
                var list = new List<object>();
                var dict = new Dictionary<string, object>
                {
                    { "s", "x" }, { "n", 2.5 }, { "b", true }, { "f", false }, { "z", null }, { "l", list }, { "o", new Dictionary<string, object>() },
                };
                Check("AsObject(object) returns it", () => ReferenceEquals(MiniJson.AsObject(dict), dict));
                Check("AsObject(array) is null", () => MiniJson.AsObject(list) == null);
                Check("AsObject(string) is null", () => MiniJson.AsObject("x") == null);
                Check("AsObject(null) is null", () => MiniJson.AsObject(null) == null);
                Check("AsArray(array) returns it", () => ReferenceEquals(MiniJson.AsArray(list), list));
                Check("AsArray(object) is null", () => MiniJson.AsArray(dict) == null);
                Check("AsArray(number) is null", () => MiniJson.AsArray(2.5) == null);
                Check("AsArray(null) is null", () => MiniJson.AsArray(null) == null);
                EqF("GetString of a string", "x", () => MiniJson.GetString(dict, "s"));
                EqF("GetString of a number is null", null, () => MiniJson.GetString(dict, "n"));
                EqF("GetString of a null value is null", null, () => MiniJson.GetString(dict, "z"));
                EqF("GetString of an absent key is null", null, () => MiniJson.GetString(dict, "missing"));
                EqF("GetString on a null object is null", null, () => MiniJson.GetString(null, "s"));
                double num; bool flag;
                Check("TryGetNumber of a number", () => MiniJson.TryGetNumber(dict, "n", out num) && num == 2.5);
                Check("TryGetNumber of a string is false", () => !MiniJson.TryGetNumber(dict, "s", out num));
                Check("TryGetNumber of a bool is false", () => !MiniJson.TryGetNumber(dict, "b", out num));
                Check("TryGetNumber of a null value is false", () => !MiniJson.TryGetNumber(dict, "z", out num));
                Check("TryGetNumber of an absent key is false", () => !MiniJson.TryGetNumber(dict, "missing", out num));
                Check("TryGetNumber on a null object is false", () => !MiniJson.TryGetNumber(null, "n", out num));
                Check("TryGetBool of true", () => MiniJson.TryGetBool(dict, "b", out flag) && flag);
                Check("TryGetBool of false", () => MiniJson.TryGetBool(dict, "f", out flag) && !flag);
                Check("TryGetBool of a number is false", () => !MiniJson.TryGetBool(dict, "n", out flag));
                Check("TryGetBool of a string is false", () => !MiniJson.TryGetBool(dict, "s", out flag));
                Check("TryGetBool of an absent key is false", () => !MiniJson.TryGetBool(dict, "missing", out flag));
                Check("TryGetBool on a null object is false", () => !MiniJson.TryGetBool(null, "b", out flag));
            });

            Group("MiniJson real samples", () =>
            {
                foreach (string rel in new[] { PegSample, PegRecorded, CholeClipCut })
                {
                    int bad = 0, n = 0; string first = null;
                    foreach (string line in ReadLines(rel))
                    {
                        n++;
                        if (ParseResult(line) != 1 && bad++ == 0) first = line;
                    }
                    True("MiniJson parses every line of " + Path.GetFileName(rel) + " (" + I(n) + " lines)", bad == 0 && n > 0, I(bad) + " failed, first: " + Esc(first));
                }
            });
        }

        private static void TestDeepNesting()
        {
            True("MiniJson rejects 100000 unclosed nested arrays without crashing", ParseResult(new string('[', 100000)) == 0);
            True("MiniJson rejects 100000 closed nested arrays without crashing", ParseResult(new string('[', 100000) + new string(']', 100000)) == 0);
            True("MiniJson rejects 50000 nested objects without crashing", ParseResult(Nest("{\"a\":", "}", 50000, "1")) == 0);
            NoThrow("FeedbackConfig.Parse on 100000 nested arrays does not throw", () => FeedbackConfig.Parse(new string('[', 100000), new List<string>()));
            NoThrow("TelemetryLine.TryParse on 100000 nested arrays does not throw", () =>
            {
                TelemetryLine tl;
                TelemetryLine.TryParse("{\"t\":" + new string('[', 100000), out tl);
            });
            NoThrow("CueEngine.Feed on 100000 nested arrays does not throw", () =>
                new CueEngine(FeedbackConfig.Defaults(), null).Feed("{\"t\":1,\"event\":" + new string('[', 100000), new List<CueRequest>()));
        }

        // ---------------------------------------------------------------- TelemetryLine

        private static void TestTelemetryLine()
        {
            bool ok;
            TelemetryLine p = TL("{\"schema_version\":1,\"session_id\":\"s_0001\",\"user_id\":\"u_01\",\"task_id\":\"chole_cvs\",\"case_id\":\"case_001\",\"mode\":\"assessed\"}", out ok);
            True("TelemetryLine header parses", ok);
            Eq("TelemetryLine header Kind", "Header", p.Kind.ToString());
            Eq("TelemetryLine header SessionId", "s_0001", p.SessionId);
            Eq("TelemetryLine header TaskId", "chole_cvs", p.TaskId);
            Eq("TelemetryLine header Mode", "assessed", p.Mode);
            True("TelemetryLine header T is 0", p.T == 0, D(p.T));

            p = TL("{\"t\":12.34,\"tool\":\"grasper_L\",\"pos\":[0.01,0.12,-0.03],\"rot\":[0,0,0,1],\"jaw\":0.8,\"contact\":\"gallbladder\",\"force\":1.2}", out ok);
            True("TelemetryLine pose (contract example) parses", ok);
            Eq("TelemetryLine pose Kind", "Pose", p.Kind.ToString());
            True("TelemetryLine pose T is 12.34 under de-DE", p.T == 12.34, D(p.T));
            Eq("TelemetryLine pose Tool", "grasper_L", p.Tool);
            Eq("TelemetryLine pose Contact", "gallbladder", p.Contact);
            p = TL(PoseLine(0.5, "hook", null), out ok);
            True("TelemetryLine pose with contact null parses", ok && p.Kind == LineKind.Pose);
            Eq("TelemetryLine pose contact null -> Contact null", null, p.Contact);

            p = TL("{\"t\":12.4,\"event\":\"critical_contact:cystic_duct\",\"tool\":\"hook\"}", out ok);
            True("TelemetryLine event (contract example) parses", ok);
            Eq("TelemetryLine event Kind", "Event", p.Kind.ToString());
            Eq("TelemetryLine event full text", "critical_contact:cystic_duct", p.Event);
            Eq("TelemetryLine event Tool", "hook", p.Tool);
            True("TelemetryLine event T", p.T == 12.4, D(p.T));
            p = TL("{\"t\":40,\"event\":\"talk_start\"}", out ok);
            True("TelemetryLine event without tool parses", ok && p.Kind == LineKind.Event && p.Event == "talk_start");
            Eq("TelemetryLine event without tool -> Tool null", null, p.Tool);
            p = TL("{\"t\":31.2,\"event\":\"overlay_answer\",\"id\":\"q_014\",\"choice\":0}", out ok);
            True("TelemetryLine overlay answer is an Event", ok && p.Kind == LineKind.Event && p.Event == "overlay_answer" && p.T == 31.2);
            p = TL("{\"t\":3,\"tool\":\"hook\",\"pos\":[0,0,0],\"event\":\"drop\"}", out ok);
            True("TelemetryLine: Event is checked before Pose", ok && p.Kind == LineKind.Event && p.Event == "drop");
            p = TL("{\"session_id\":\"s\",\"mode\":\"practice\",\"t\":1,\"event\":\"drop\"}", out ok);
            True("TelemetryLine: a line with \"t\" is not a Header (falls through to Event)", ok && p.Kind == LineKind.Event);

            string[] rejects =
            {
                "{\"session_id\":\"s\",\"mode\":\"practice\",\"t\":1}",
                "{\"session_id\":\"s\"}",
                "{\"session_id\":\"s\",\"mode\":1}",
                "{\"session_id\":5,\"mode\":\"practice\"}",
                "{\"mode\":\"practice\"}",
                "{\"t\":\"1\",\"event\":\"drop\"}",
                "{\"t\":1,\"event\":5}",
                "{\"t\":null,\"event\":\"drop\"}",
                "{\"event\":\"drop\"}",
                "{\"t\":1,\"tool\":\"hook\"}",
                "{\"t\":1,\"pos\":[0,0,0]}",
                "{\"t\":1,\"tool\":null,\"pos\":[0,0,0]}",
                "{\"tool\":\"hook\",\"pos\":[0,0,0]}",
                null, "", "   ", "{", "nope", "[1,2]", "42", "\"s\"", "{}", "null",
                "{\"t\":1.0,\"tool\":\"hook\",\"pos\":[0,",
            };
            int notUnknown = 0;
            foreach (string r in rejects)
            {
                int res; TelemetryLine q;
                try { res = TelemetryLine.TryParse(r, out q) ? 1 : 0; if (res == 0 && q.Kind != LineKind.Unknown) notUnknown++; }
                catch (Exception) { res = -1; }
                True("TelemetryLine rejects " + Esc(r), res == 0, res < 0 ? "threw" : "accepted");
            }
            EqI("TelemetryLine: a failed parse leaves Kind Unknown", 0, notUnknown);

            Group("TelemetryLine real samples", () =>
            {
                SampleShape(PegSample, 3450, 8, 0);
                SampleShape(PegRecorded, 2564, 8, 0);
                SampleShape(CholeClipCut, 3245, 7, 928);
            });

            Split("critical_contact:cystic_duct", "critical_contact", "cystic_duct");
            Split("step_complete:transfer_out", "step_complete", "transfer_out");
            Split("drop", "drop", null);
            Split("a:b:c", "a", "b:c");
            Split(null, null, null);
            Split("", null, null);
        }

        private static void SampleShape(string rel, int poses, int events, int contacts)
        {
            int h = 0, po = 0, ev = 0, unk = 0, con = 0;
            foreach (string line in ReadLines(rel))
            {
                TelemetryLine p;
                if (!TelemetryLine.TryParse(line, out p)) { unk++; continue; }
                if (p.Kind == LineKind.Header) h++;
                else if (p.Kind == LineKind.Pose) { po++; if (p.Contact != null) con++; }
                else if (p.Kind == LineKind.Event) ev++;
                else unk++;
            }
            Eq("TelemetryLine kinds in " + Path.GetFileName(rel) + " (header, pose, event, unparsed, pose with contact)",
                "1 " + I(poses) + " " + I(events) + " 0 " + I(contacts),
                I(h) + " " + I(po) + " " + I(ev) + " " + I(unk) + " " + I(con));
        }

        private static void Split(string evt, string key, string arg)
        {
            EqF("TelemetryLine.SplitEvent(" + Show(evt) + ")", Show(key) + " " + Show(arg), () =>
            {
                string k, a;
                TelemetryLine.SplitEvent(evt, out k, out a);
                return Show(k) + " " + Show(a);
            });
        }

        private static TelemetryLine TL(string line, out bool ok)
        {
            TelemetryLine p;
            ok = TelemetryLine.TryParse(line, out p);
            return p;
        }

        // ---------------------------------------------------------------- FeedbackConfig

        private static void TestConfigConstants()
        {
            True("FeedbackConfig.SchemaVersion == 1", FeedbackConfig.SchemaVersion == 1);
            True("FeedbackConfig.MinFlashIntervalFloorS == 0.34", FeedbackConfig.MinFlashIntervalFloorS == 0.34);
            Eq("FeedbackConfig.EventKeys", "task_start,task_end,drop,step_complete,critical_contact,clip_placed,cut", string.Join(",", FeedbackConfig.EventKeys));
            Eq("FeedbackConfig.TissueKeys", "soft,duct,vessel,bone,rigid,default", string.Join(",", FeedbackConfig.TissueKeys));
            Eq("enum CueClass", "Neutral,Coaching", string.Join(",", Enum.GetNames(typeof(CueClass))));
            Eq("enum Waveform", "Sine,Triangle,Square,Noise", string.Join(",", Enum.GetNames(typeof(Waveform))));
            Eq("enum LineKind", "Unknown,Header,Pose,Event", string.Join(",", Enum.GetNames(typeof(LineKind))));
            True("CueEngine.CriticalMaskS == 0.5", CueEngine.CriticalMaskS == 0.5);
            True("ToneSynth.MaxSamples == 288000", ToneSynth.MaxSamples == 288000);
            True("SessionTail.MaxLineBytes == 65536", SessionTail.MaxLineBytes == 65536);

            var t = new ToneSpec();
            Eq("ToneSpec initialisers", "Sine 440 0 0.08 0.3 0.005 0.03 1 0.06",
                t.Wave + " " + D(t.FreqHz) + " " + D(t.FreqEndHz) + " " + D(t.DurationS) + " " + D(t.Volume) + " " + D(t.AttackS) + " " + D(t.ReleaseS) + " " + I(t.Repeats) + " " + D(t.GapS));
            var r = new RumbleSpec();
            Eq("RumbleSpec initialisers", "0.3 0.05 tool", D(r.Amplitude) + " " + D(r.DurationS) + " " + r.Hand);
            var f = new FlashSpec();
            Eq("FlashSpec initialisers", "1 0 0 0.6 0.35", D(f.R) + " " + D(f.G) + " " + D(f.B) + " " + D(f.A) + " " + D(f.DurationS));
            var c = new CueSpec();
            Eq("CueSpec initialisers", "(null) Coaching True 0.15 True True True",
                Show(c.Name) + " " + c.Class + " " + c.Enabled + " " + D(c.CooldownS) + " " + (c.Tone == null) + " " + (c.Rumble == null) + " " + (c.Flash == null));
            var fc = new FeedbackConfig();
            Eq("FeedbackConfig initialisers", "0.6 1 True 0.5 True False 0 0 0",
                D(fc.MasterVolume) + " " + D(fc.MasterRumble) + " " + fc.FlashEnabled + " " + D(fc.MinFlashIntervalS) + " " + fc.AssessedNeutral + " " +
                fc.AssessedCoaching + " " + I(fc.Cues.Count) + " " + I(fc.EventCues.Count) + " " + I(fc.ContactCues.Count));
        }

        private static void TestDefaultsMatchDoc()
        {
            FeedbackConfig d = FeedbackConfig.Defaults();
            True("Defaults() is not null", d != null);
            NoDiffs("Defaults() matches the config block in feedback.md, field by field", DiffFromDoc(d));

            string block = DocConfigBlock();
            True("(setup) feedback.md has a json config block under \"Config format\"", block != null);
            if (block == null) return;
            var p = new List<string>();
            FeedbackConfig fromDoc = FeedbackConfig.Parse(block, p);
            True("the doc's config block parses with zero problems", p.Count == 0, string.Join("\n", p));
            NoDiffs("the doc's config block equals Defaults() field by field (A=doc block, B=Defaults)", DiffConfigs(fromDoc, d));

            FeedbackConfig d1 = FeedbackConfig.Defaults(), d2 = FeedbackConfig.Defaults();
            True("Defaults() returns a new instance on each call", !ReferenceEquals(d1, d2));
            CueSpec drop;
            if (d1.Cues.TryGetValue("drop", out drop) && drop != null)
            {
                double old = drop.CooldownS;
                drop.CooldownS = 9;
                try { Check("changing one Defaults() result does not change the next one", () => FeedbackConfig.Defaults().Cues["drop"].CooldownS == 0.3); }
                finally { drop.CooldownS = old; }
            }
        }

        private static void TestShippedConfig()
        {
            string path = RepoFile(ShippedConfig);
            bool exists = File.Exists(path);
            True("shipped config exists at " + ShippedConfig, exists);
            if (!exists) return;
            string text = File.ReadAllText(path, Utf8);
            object v; string err;
            bool ok = MiniJson.TryParse(text, out v, out err);
            True("shipped feedback.json is valid JSON (MiniJson)", ok, err);
            var o = MiniJson.AsObject(v);
            if (o != null)
                Eq("shipped feedback.json top-level keys", "assessed,contact,cues,events,flash,master_rumble,master_volume,schema_version", string.Join(",", SortedKeys(o)));
            var problems = new List<string>();
            FeedbackConfig parsed = FeedbackConfig.Parse(text, problems);
            True("shipped feedback.json parses with ZERO problems", problems.Count == 0, string.Join("\n", problems));
            NoDiffs("shipped feedback.json equals Defaults() field by field (A=shipped, B=Defaults)", DiffConfigs(parsed, FeedbackConfig.Defaults()));
            NoDiffs("shipped feedback.json matches the config block in feedback.md, field by field", DiffFromDoc(parsed));
        }

        private static string DocConfigBlock()
        {
            string md = File.ReadAllText(RepoFile(DesignDoc), Utf8);
            int sec = md.IndexOf("## Config format", StringComparison.Ordinal);
            int a = sec < 0 ? -1 : md.IndexOf("```json", sec, StringComparison.Ordinal);
            int b = a < 0 ? -1 : md.IndexOf("```", a + 7, StringComparison.Ordinal);
            return a >= 0 && b > a ? md.Substring(a + 7, b - a - 7) : null;
        }

        // The config block of feedback.md, typed out. Keys absent from the doc JSON keep the class initialisers
        // (freq_end_hz 0, repeats 1, gap_s 0.06, cut's freq_hz 440, enabled true).
        private static List<string> DiffFromDoc(FeedbackConfig c)
        {
            var d = new List<string>();
            if (c == null) { d.Add("config is null"); return d; }
            Num(d, "master_volume", 0.6, c.MasterVolume);
            Num(d, "master_rumble", 1.0, c.MasterRumble);
            Flag(d, "flash.enabled", true, c.FlashEnabled);
            Num(d, "flash.min_interval_s", 0.5, c.MinFlashIntervalS);
            Flag(d, "assessed.neutral", true, c.AssessedNeutral);
            Flag(d, "assessed.coaching", false, c.AssessedCoaching);
            MapDoc(d, "events", c.EventCues, "task_start=task_start,task_end=task_end,drop=drop,step_complete=step_done,critical_contact=critical_warning,clip_placed=clip,cut=cut");
            MapDoc(d, "contact", c.ContactCues, "soft=touch_soft,duct=touch_duct,vessel=touch_vessel,bone=touch_hard,rigid=touch_hard,default=touch_soft");
            if (c.Cues.Count != 11) d.Add("cues: expected 11, got " + I(c.Cues.Count) + " (" + string.Join(",", SortedKeys(c.Cues)) + ")");
            // tone: freq_hz, freq_end_hz, duration_s, volume, attack_s, release_s, repeats, gap_s; rumble: amplitude, duration_s; flash: r, g, b, a, duration_s
            CueDoc(d, c, "touch_soft", CueClass.Neutral, 0.15, Waveform.Sine, new[] { 170, 0, 0.06, 0.22, 0.005, 0.04, 1, 0.06 }, new[] { 0.18, 0.04 }, "tool", null);
            CueDoc(d, c, "touch_duct", CueClass.Neutral, 0.15, Waveform.Sine, new[] { 260, 0, 0.05, 0.22, 0.005, 0.035, 1, 0.06 }, new[] { 0.22, 0.04 }, "tool", null);
            CueDoc(d, c, "touch_vessel", CueClass.Neutral, 0.15, Waveform.Sine, new[] { 220, 0, 0.06, 0.22, 0.005, 0.04, 1, 0.06 }, new[] { 0.22, 0.05 }, "tool", null);
            CueDoc(d, c, "touch_hard", CueClass.Neutral, 0.15, Waveform.Triangle, new[] { 520, 0, 0.03, 0.25, 0.002, 0.02, 1, 0.06 }, new[] { 0.35, 0.03 }, "tool", null);
            CueDoc(d, c, "clip", CueClass.Neutral, 0.2, Waveform.Triangle, new[] { 1400, 0, 0.02, 0.3, 0.001, 0.012, 1, 0.06 }, new[] { 0.6, 0.03 }, "tool", null);
            CueDoc(d, c, "cut", CueClass.Neutral, 0.2, Waveform.Noise, new[] { 440, 0, 0.045, 0.25, 0.002, 0.03, 1, 0.06 }, new[] { 0.45, 0.04 }, "tool", null);
            CueDoc(d, c, "task_start", CueClass.Neutral, 1.0, Waveform.Sine, new[] { 440, 0, 0.1, 0.2, 0.01, 0.06, 1, 0.06 }, null, null, null);
            CueDoc(d, c, "task_end", CueClass.Neutral, 1.0, Waveform.Sine, new[] { 660, 880, 0.25, 0.25, 0.01, 0.1, 1, 0.06 }, new[] { 0.3, 0.15 }, "both", null);
            CueDoc(d, c, "drop", CueClass.Coaching, 0.3, Waveform.Sine, new[] { 330, 165, 0.18, 0.35, 0.005, 0.08, 1, 0.06 }, new[] { 0.5, 0.12 }, "tool", null);
            CueDoc(d, c, "step_done", CueClass.Coaching, 0.5, Waveform.Sine, new[] { 520, 780, 0.16, 0.25, 0.01, 0.07, 1, 0.06 }, null, null, null);
            CueDoc(d, c, "critical_warning", CueClass.Coaching, 1.0, Waveform.Square, new[] { 620, 440, 0.13, 0.4, 0.005, 0.04, 2, 0.07 }, new[] { 0.9, 0.3 }, "both",
                new[] { 1, 0.15, 0.1, 0.55, 0.4 });
            return d;
        }

        private static void CueDoc(List<string> d, FeedbackConfig c, string name, CueClass cls, double cooldown, Waveform wave, double[] tone,
            double[] rumble, string hand, double[] flash)
        {
            CueSpec s;
            if (!c.Cues.TryGetValue(name, out s) || s == null) { d.Add("cue " + name + ": missing"); return; }
            Str(d, name + ".Name", name, s.Name);
            if (s.Class != cls) d.Add(name + ".class: expected " + cls + ", got " + s.Class);
            Flag(d, name + ".Enabled", true, s.Enabled);
            Num(d, name + ".cooldown_s", cooldown, s.CooldownS);
            if (s.Tone == null) d.Add(name + ".tone: missing");
            else
            {
                if (s.Tone.Wave != wave) d.Add(name + ".tone.wave: expected " + wave + ", got " + s.Tone.Wave);
                Num(d, name + ".tone.freq_hz", tone[0], s.Tone.FreqHz);
                Num(d, name + ".tone.freq_end_hz", tone[1], s.Tone.FreqEndHz);
                Num(d, name + ".tone.duration_s", tone[2], s.Tone.DurationS);
                Num(d, name + ".tone.volume", tone[3], s.Tone.Volume);
                Num(d, name + ".tone.attack_s", tone[4], s.Tone.AttackS);
                Num(d, name + ".tone.release_s", tone[5], s.Tone.ReleaseS);
                if (s.Tone.Repeats != (int)tone[6]) d.Add(name + ".tone.repeats: expected " + I((int)tone[6]) + ", got " + I(s.Tone.Repeats));
                Num(d, name + ".tone.gap_s", tone[7], s.Tone.GapS);
            }
            if (rumble == null) { if (s.Rumble != null) d.Add(name + ".rumble: expected none"); }
            else if (s.Rumble == null) d.Add(name + ".rumble: missing");
            else
            {
                Num(d, name + ".rumble.amplitude", rumble[0], s.Rumble.Amplitude);
                Num(d, name + ".rumble.duration_s", rumble[1], s.Rumble.DurationS);
                Str(d, name + ".rumble.hand", hand, s.Rumble.Hand);
            }
            if (flash == null) { if (s.Flash != null) d.Add(name + ".flash: expected none"); }
            else if (s.Flash == null) d.Add(name + ".flash: missing");
            else
            {
                Num(d, name + ".flash.color[0]", flash[0], s.Flash.R);
                Num(d, name + ".flash.color[1]", flash[1], s.Flash.G);
                Num(d, name + ".flash.color[2]", flash[2], s.Flash.B);
                Num(d, name + ".flash.color[3]", flash[3], s.Flash.A);
                Num(d, name + ".flash.duration_s", flash[4], s.Flash.DurationS);
            }
        }

        private static void MapDoc(List<string> d, string label, Dictionary<string, string> actual, string spec)
        {
            string[] pairs = spec.Split(',');
            if (actual.Count != pairs.Length) d.Add(label + ": expected " + I(pairs.Length) + " entries, got " + I(actual.Count) + " (" + MapText(actual) + ")");
            foreach (string pair in pairs)
            {
                int eq = pair.IndexOf('=');
                string k = pair.Substring(0, eq), want = pair.Substring(eq + 1), got;
                if (!actual.TryGetValue(k, out got)) d.Add(label + "." + k + ": missing");
                else Str(d, label + "." + k, want, got);
            }
        }

        // Field-by-field comparison of two configs. Every difference is one line "field: A x, B y".
        private static List<string> DiffConfigs(FeedbackConfig a, FeedbackConfig b)
        {
            var d = new List<string>();
            if (a == null || b == null) { d.Add("config is null: A " + (a == null) + ", B " + (b == null)); return d; }
            DN(d, "MasterVolume", a.MasterVolume, b.MasterVolume);
            DN(d, "MasterRumble", a.MasterRumble, b.MasterRumble);
            DB(d, "FlashEnabled", a.FlashEnabled, b.FlashEnabled);
            DN(d, "MinFlashIntervalS", a.MinFlashIntervalS, b.MinFlashIntervalS);
            DB(d, "AssessedNeutral", a.AssessedNeutral, b.AssessedNeutral);
            DB(d, "AssessedCoaching", a.AssessedCoaching, b.AssessedCoaching);
            DMap(d, "EventCues", a.EventCues, b.EventCues);
            DMap(d, "ContactCues", a.ContactCues, b.ContactCues);
            var keys = SortedKeys(a.Cues);
            foreach (string k in SortedKeys(b.Cues)) if (!a.Cues.ContainsKey(k)) keys.Add(k);
            foreach (string k in keys)
            {
                CueSpec x, y;
                a.Cues.TryGetValue(k, out x);
                b.Cues.TryGetValue(k, out y);
                string c = "Cues[" + k + "].";
                if (x == null || y == null) { d.Add(c + ": A " + (x == null ? "missing" : "present") + ", B " + (y == null ? "missing" : "present")); continue; }
                DS(d, c + "Name", x.Name, y.Name);
                if (x.Class != y.Class) d.Add(c + "Class: A " + x.Class + ", B " + y.Class);
                DB(d, c + "Enabled", x.Enabled, y.Enabled);
                DN(d, c + "CooldownS", x.CooldownS, y.CooldownS);
                if ((x.Tone == null) != (y.Tone == null)) d.Add(c + "Tone: A " + (x.Tone == null ? "null" : "set") + ", B " + (y.Tone == null ? "null" : "set"));
                else if (x.Tone != null)
                {
                    if (x.Tone.Wave != y.Tone.Wave) d.Add(c + "Tone.Wave: A " + x.Tone.Wave + ", B " + y.Tone.Wave);
                    DN(d, c + "Tone.FreqHz", x.Tone.FreqHz, y.Tone.FreqHz);
                    DN(d, c + "Tone.FreqEndHz", x.Tone.FreqEndHz, y.Tone.FreqEndHz);
                    DN(d, c + "Tone.DurationS", x.Tone.DurationS, y.Tone.DurationS);
                    DN(d, c + "Tone.Volume", x.Tone.Volume, y.Tone.Volume);
                    DN(d, c + "Tone.AttackS", x.Tone.AttackS, y.Tone.AttackS);
                    DN(d, c + "Tone.ReleaseS", x.Tone.ReleaseS, y.Tone.ReleaseS);
                    DN(d, c + "Tone.Repeats", x.Tone.Repeats, y.Tone.Repeats);
                    DN(d, c + "Tone.GapS", x.Tone.GapS, y.Tone.GapS);
                }
                if ((x.Rumble == null) != (y.Rumble == null)) d.Add(c + "Rumble: A " + (x.Rumble == null ? "null" : "set") + ", B " + (y.Rumble == null ? "null" : "set"));
                else if (x.Rumble != null)
                {
                    DN(d, c + "Rumble.Amplitude", x.Rumble.Amplitude, y.Rumble.Amplitude);
                    DN(d, c + "Rumble.DurationS", x.Rumble.DurationS, y.Rumble.DurationS);
                    DS(d, c + "Rumble.Hand", x.Rumble.Hand, y.Rumble.Hand);
                }
                if ((x.Flash == null) != (y.Flash == null)) d.Add(c + "Flash: A " + (x.Flash == null ? "null" : "set") + ", B " + (y.Flash == null ? "null" : "set"));
                else if (x.Flash != null)
                {
                    DN(d, c + "Flash.R", x.Flash.R, y.Flash.R);
                    DN(d, c + "Flash.G", x.Flash.G, y.Flash.G);
                    DN(d, c + "Flash.B", x.Flash.B, y.Flash.B);
                    DN(d, c + "Flash.A", x.Flash.A, y.Flash.A);
                    DN(d, c + "Flash.DurationS", x.Flash.DurationS, y.Flash.DurationS);
                }
            }
            return d;
        }

        private static void DMap(List<string> d, string label, Dictionary<string, string> a, Dictionary<string, string> b)
        {
            var keys = SortedKeys(a);
            foreach (string k in SortedKeys(b)) if (!a.ContainsKey(k)) keys.Add(k);
            foreach (string k in keys)
            {
                string x, y;
                bool hx = a.TryGetValue(k, out x), hy = b.TryGetValue(k, out y);
                if (!hx || !hy || !string.Equals(x, y, StringComparison.Ordinal))
                    d.Add(label + "[" + k + "]: A " + (hx ? Show(x) : "missing") + ", B " + (hy ? Show(y) : "missing"));
            }
        }

        private static void TestParse()
        {
            // Baseline: the building blocks below parse cleanly, so a problem in a case below comes from its one change.
            FeedbackConfig b = Clean("baseline one-cue config", OneCue(CueJ(rumble: RumbleJ(), flash: FlashJ())));
            Check("baseline cue values are read", () =>
            {
                CueSpec x = X(b);
                return x.Name == "x" && x.Class == CueClass.Coaching && x.CooldownS == 0.25 && x.Enabled && x.Tone.Wave == Waveform.Sine &&
                       x.Tone.FreqHz == 300 && x.Tone.FreqEndHz == 0 && x.Tone.DurationS == 0.1 && x.Tone.Volume == 0.2 &&
                       x.Tone.AttackS == 0.01 && x.Tone.ReleaseS == 0.02 && x.Tone.Repeats == 1 && x.Tone.GapS == 0.06 &&
                       x.Rumble.Amplitude == 0.3 && x.Rumble.DurationS == 0.05 && x.Rumble.Hand == "tool" &&
                       x.Flash.R == 1 && x.Flash.G == 0 && x.Flash.B == 0 && x.Flash.A == 0.5 && x.Flash.DurationS == 0.3;
            });
            EqF("baseline event mapping drop -> x", "x", () => NameOf(b.CueForEvent("drop")));
            FeedbackConfig full = Clean("tone with every field", OneCue(CueJ(cls: "\"neutral\"",
                tone: ToneJ(wave: "\"square\"", freq: "620", fend: "440", dur: "0.13", vol: "0.4", att: "0.005", rel: "0.04", rep: "2", gap: "0.07"))));
            EqF("tone with every field is read", "Neutral Square 620 440 0.13 0.4 0.005 0.04 2 0.07", () =>
            {
                CueSpec x = X(full);
                ToneSpec t = x.Tone;
                return x.Class + " " + t.Wave + " " + D(t.FreqHz) + " " + D(t.FreqEndHz) + " " + D(t.DurationS) + " " + D(t.Volume) + " " +
                       D(t.AttackS) + " " + D(t.ReleaseS) + " " + I(t.Repeats) + " " + D(t.GapS);
            });
            Clean("noise tone without freq_hz (as the doc's cut cue)", OneCue(CueJ(tone: ToneJ(wave: "\"noise\"", freq: null))));
            Clean("cue with only a rumble", OneCue(CueJ(tone: null, rumble: RumbleJ())));
            Clean("cue with only a flash", OneCue(CueJ(tone: null, flash: FlashJ())));
            string[] waveNames = { "sine", "triangle", "square", "noise" };
            Waveform[] waves = { Waveform.Sine, Waveform.Triangle, Waveform.Square, Waveform.Noise };
            for (int i = 0; i < waves.Length; i++)
            {
                FeedbackConfig w = Clean("wave " + waveNames[i], OneCue(CueJ(tone: ToneJ(wave: "\"" + waveNames[i] + "\""))));
                Waveform want = waves[i];
                EqF("wave \"" + waveNames[i] + "\" -> " + want, want.ToString(), () => X(w).Tone.Wave.ToString());
            }
            foreach (string hand in new[] { "tool", "both", "left", "right" })
            {
                FeedbackConfig h = Clean("hand " + hand, OneCue(CueJ(rumble: RumbleJ(hand: "\"" + hand + "\""))));
                EqF("hand \"" + hand + "\" is kept", hand, () => X(h).Rumble.Hand);
            }
            FeedbackConfig nc = Clean("class neutral", OneCue(CueJ(cls: "\"neutral\"")));
            EqF("class \"neutral\" -> Neutral", "Neutral", () => X(nc).Class.ToString());

            // schema_version
            Problem("schema_version missing", "{\"master_volume\":0.5}");
            Problem("schema_version 2", "{\"schema_version\":2}");
            Problem("schema_version is a string", "{\"schema_version\":\"1\"}");
            // unknown keys
            Problem("unknown top-level key", Cfg("\"volume\":0.5"));
            Problem("unknown key in a cue", OneCue(CueJ(extra: "\"colour\":1")));
            Problem("unknown key in a tone", OneCue(CueJ(tone: ToneJ(extra: "\"pitch\":3"))));
            Problem("unknown key in a rumble", OneCue(CueJ(rumble: RumbleJ(extra: "\"strength\":1"))));
            Problem("unknown key in a cue flash", OneCue(CueJ(flash: FlashJ(extra: "\"alpha\":1"))));
            Problem("unknown key in flash settings", Cfg("\"flash\":{\"enabled\":true,\"min_interval_s\":0.5,\"rate\":2}"));
            Problem("unknown key in assessed", Cfg("\"assessed\":{\"neutral\":true,\"coaching\":false,\"hints\":true}"));
            // mappings
            string cueX = "\"cues\":{\"x\":" + CueJ() + "}";
            Problem("unknown event key \"grab\"", Cfg(cueX + ",\"events\":{\"grab\":\"x\"}"), c => c.EventCues.ContainsKey("grab") ? "kept" : "ignored", "ignored");
            Problem("event key overlay_answer (not in EventKeys)", Cfg(cueX + ",\"events\":{\"overlay_answer\":\"x\"}"), c => c.EventCues.ContainsKey("overlay_answer") ? "kept" : "ignored", "ignored");
            Problem("full event text as key \"step_complete:clip_duct\"", Cfg(cueX + ",\"events\":{\"step_complete:clip_duct\":\"x\"}"));
            Problem("unknown tissue key \"cartilage\"", Cfg(cueX + ",\"contact\":{\"cartilage\":\"x\"}"), c => c.ContactCues.ContainsKey("cartilage") ? "kept" : "ignored", "ignored");
            Problem("event mapping names a missing cue", Cfg(cueX + ",\"events\":{\"drop\":\"nope\"}"), c => NameOf(c.CueForEvent("drop")), "(null)");
            Problem("contact mapping names a missing cue", Cfg(cueX + ",\"contact\":{\"soft\":\"nope\"}"), c => NameOf(c.CueForContact("soft")), "(null)");
            // numbers out of range: clamped and reported
            Problem("master_volume 1.5", Cfg("\"master_volume\":1.5"), c => Dn(c.MasterVolume), "1");
            Problem("master_volume -0.2", Cfg("\"master_volume\":-0.2"), c => Dn(c.MasterVolume), "0");
            Problem("master_rumble 3", Cfg("\"master_rumble\":3"), c => Dn(c.MasterRumble), "1");
            Problem("min_interval_s 0.1 (below the floor)", Cfg("\"flash\":{\"enabled\":true,\"min_interval_s\":0.1}"), c => Dn(c.MinFlashIntervalS), "0.34");
            Problem("min_interval_s 0", Cfg("\"flash\":{\"enabled\":true,\"min_interval_s\":0}"), c => Dn(c.MinFlashIntervalS), "0.34");
            Problem("min_interval_s 60", Cfg("\"flash\":{\"enabled\":true,\"min_interval_s\":60}"), c => Dn(c.MinFlashIntervalS), "10");
            Problem("cooldown_s 11", OneCue(CueJ(cooldown: "11")), c => Dn(X(c).CooldownS), "10");
            Problem("cooldown_s -1", OneCue(CueJ(cooldown: "-1")), c => Dn(X(c).CooldownS), "0");
            Problem("freq_hz 20", OneCue(CueJ(tone: ToneJ(freq: "20"))), c => Dn(X(c).Tone.FreqHz), "40");
            Problem("freq_hz 9000", OneCue(CueJ(tone: ToneJ(freq: "9000"))), c => Dn(X(c).Tone.FreqHz), "8000");
            Problem("freq_end_hz 9000", OneCue(CueJ(tone: ToneJ(fend: "9000"))), c => Dn(X(c).Tone.FreqEndHz), "8000");
            Problem("freq_end_hz 10 (0 = no sweep, else 40..8000)", OneCue(CueJ(tone: ToneJ(fend: "10"))),
                c => { double f = X(c).Tone.FreqEndHz; return f == 0 || (f >= 40 && f <= 8000) ? "0 or 40..8000" : Dn(f); }, "0 or 40..8000");
            Problem("duration_s 0.001", OneCue(CueJ(tone: ToneJ(dur: "0.001", att: "0", rel: "0"))), c => Dn(X(c).Tone.DurationS), "0.005");
            Problem("duration_s 2", OneCue(CueJ(tone: ToneJ(dur: "2"))), c => Dn(X(c).Tone.DurationS), "1");
            Problem("volume 1.2", OneCue(CueJ(tone: ToneJ(vol: "1.2"))), c => Dn(X(c).Tone.Volume), "1");
            Problem("volume -1", OneCue(CueJ(tone: ToneJ(vol: "-1"))), c => Dn(X(c).Tone.Volume), "0");
            Problem("repeats 0", OneCue(CueJ(tone: ToneJ(rep: "0"))), c => I(X(c).Tone.Repeats), "1");
            Problem("repeats 9", OneCue(CueJ(tone: ToneJ(rep: "9"))), c => I(X(c).Tone.Repeats), "4");
            Problem("gap_s 0.9", OneCue(CueJ(tone: ToneJ(gap: "0.9"))), c => Dn(X(c).Tone.GapS), "0.5");
            Problem("gap_s -0.1", OneCue(CueJ(tone: ToneJ(gap: "-0.1"))), c => Dn(X(c).Tone.GapS), "0");
            Problem("attack_s -0.1", OneCue(CueJ(tone: ToneJ(att: "-0.1"))), c => Dn(X(c).Tone.AttackS), "0");
            Problem("release_s -0.1", OneCue(CueJ(tone: ToneJ(rel: "-0.1"))), c => Dn(X(c).Tone.ReleaseS), "0");
            Problem("attack_s 0.2 > duration_s 0.1", OneCue(CueJ(tone: ToneJ(att: "0.2", rel: "0"))),
                c => X(c).Tone.AttackS <= X(c).Tone.DurationS + 1e-12 ? "attack fits in duration" : Dn(X(c).Tone.AttackS), "attack fits in duration");
            Problem("rumble amplitude 1.5", OneCue(CueJ(rumble: RumbleJ(amp: "1.5"))), c => Dn(X(c).Rumble.Amplitude), "1");
            Problem("rumble duration_s 0", OneCue(CueJ(rumble: RumbleJ(dur: "0"))), c => Dn(X(c).Rumble.DurationS), "0.01");
            Problem("rumble duration_s 3", OneCue(CueJ(rumble: RumbleJ(dur: "3"))), c => Dn(X(c).Rumble.DurationS), "1");
            Problem("flash duration_s 0.01", OneCue(CueJ(flash: FlashJ(dur: "0.01"))), c => Dn(X(c).Flash.DurationS), "0.05");
            Problem("flash duration_s 2", OneCue(CueJ(flash: FlashJ(dur: "2"))), c => Dn(X(c).Flash.DurationS), "1");
            Problem("flash color red 2", OneCue(CueJ(flash: FlashJ(color: "[2,0,0,0.5]"))), c => Dn(X(c).Flash.R), "1");
            Problem("flash color green -1", OneCue(CueJ(flash: FlashJ(color: "[0,-1,0,0.5]"))), c => Dn(X(c).Flash.G), "0");
            Problem("flash color alpha 1.5", OneCue(CueJ(flash: FlashJ(color: "[0,0,0,1.5]"))), c => Dn(X(c).Flash.A), "1");
            // wrong types: reported, initialiser kept
            Problem("master_volume is a string", Cfg("\"master_volume\":\"loud\""), c => Dn(c.MasterVolume), "0.6");
            Problem("flash.enabled is a string", Cfg("\"flash\":{\"enabled\":\"yes\",\"min_interval_s\":0.5}"), c => c.FlashEnabled.ToString(), "True");
            Problem("assessed.coaching is a number", Cfg("\"assessed\":{\"neutral\":true,\"coaching\":1}"), c => c.AssessedCoaching.ToString(), "False");
            Problem("cooldown_s is a string", OneCue(CueJ(cooldown: "\"fast\"")), c => Dn(X(c).CooldownS), "0.15");
            Problem("freq_hz is a string", OneCue(CueJ(tone: ToneJ(freq: "\"500\""))), c => Dn(X(c).Tone.FreqHz), "440");
            Problem("repeats is a string", OneCue(CueJ(tone: ToneJ(rep: "\"2\""))), c => I(X(c).Tone.Repeats), "1");
            Problem("class is a number", OneCue(CueJ(cls: "1")), c => X(c).Class.ToString(), "Coaching");
            Problem("wave is a number", OneCue(CueJ(tone: ToneJ(wave: "3"))), c => X(c).Tone.Wave.ToString(), "Sine");
            Problem("hand is a number", OneCue(CueJ(rumble: RumbleJ(hand: "1"))), c => X(c).Rumble.Hand, "tool");
            Problem("enabled is a string", OneCue(CueJ(extra: "\"enabled\":\"no\"")), c => X(c).Enabled.ToString(), "True");
            Problem("rumble is a string", OneCue(CueJ(rumble: "\"strong\"")), c => X(c).Rumble == null ? "none" : "set", "none");
            Problem("tone is a number", OneCue(CueJ(tone: "5", rumble: RumbleJ())), c => X(c).Tone == null ? "none" : "set", "none");
            Problem("cues is an array", Cfg("\"cues\":[]"), c => I(c.Cues.Count), "0");
            Problem("a cue is a string", Cfg("\"cues\":{\"x\":\"loud\"}"));
            Problem("events is a string", Cfg(cueX + ",\"events\":\"drop\""), c => I(c.EventCues.Count), "0");
            Problem("contact is an array", Cfg(cueX + ",\"contact\":[\"x\"]"), c => I(c.ContactCues.Count), "0");
            Problem("event mapping value is a number", Cfg(cueX + ",\"events\":{\"drop\":5}"), c => NameOf(c.CueForEvent("drop")), "(null)");
            // unknown strings: reported, default kept
            Problem("unknown wave \"sawtooth\"", OneCue(CueJ(tone: ToneJ(wave: "\"sawtooth\""))), c => X(c).Tone.Wave.ToString(), "Sine");
            Problem("unknown class \"loud\"", OneCue(CueJ(cls: "\"loud\"")), c => X(c).Class.ToString(), "Coaching");
            Problem("unknown hand \"foot\"", OneCue(CueJ(rumble: RumbleJ(hand: "\"foot\""))), c => X(c).Rumble.Hand, "tool");
            // a cue that does nothing
            Problem("cue with no tone, no rumble and no flash", OneCue(CueJ(tone: null)));
            // attack + release longer than the pulse (each one inside its own 0..duration_s range, so only the sum rule applies)
            FeedbackConfig ar = Problem("attack_s 0.03 + release_s 0.09 > duration_s 0.1", OneCue(CueJ(tone: ToneJ(dur: "0.1", att: "0.03", rel: "0.09"))));
            if (ar != null)
            {
                Check("attack_s + release_s scaled down to fit duration_s", () => { ToneSpec t = X(ar).Tone; return t.AttackS + t.ReleaseS <= t.DurationS + 1e-9 && t.AttackS > 0 && t.ReleaseS > 0; });
                Check("attack_s and release_s both scaled by the same factor (1:3 kept)", () => { ToneSpec t = X(ar).Tone; return Math.Abs(t.AttackS * 3 - t.ReleaseS) < 1e-9; });
                Check("duration_s unchanged when attack/release are scaled", () => X(ar).Tone.DurationS == 0.1);
            }
            // color
            foreach (string col in new[] { "[1,0]", "[1,0,0,0,1]", "\"red\"", "[1,\"a\",0]", "[]", "{\"r\":1}" })
                Problem("flash color " + col + " (not 3 or 4 numbers)", OneCue(CueJ(flash: FlashJ(color: col))));
            FeedbackConfig c3 = Clean("flash color with 3 numbers", OneCue(CueJ(flash: FlashJ(color: "[0.25,0.5,0.75]"))));
            Check("3-number color sets R, G and B", () => X(c3).Flash.R == 0.25 && X(c3).Flash.G == 0.5 && X(c3).Flash.B == 0.75);

            // not a JSON object -> a problem and Defaults()
            foreach (string notObj in new[] { "[]", "garbage", null, "", "42", "\"s\"", "{\"schema_version\":1" })
            {
                var p = new List<string>();
                FeedbackConfig c;
                try { c = FeedbackConfig.Parse(notObj, p); }
                catch (Exception ex) { Fail("Parse(" + Esc(notObj) + ") does not throw", Threw(ex)); continue; }
                True("Parse(" + Esc(notObj) + "): not a JSON object -> a problem", p.Count >= 1 && NoBlank(p));
                NoDiffs("Parse(" + Esc(notObj) + "): not a JSON object -> returns Defaults()", DiffConfigs(c, FeedbackConfig.Defaults()));
            }
            Check("Parse(\"garbage\", problems: null) returns a config", () => FeedbackConfig.Parse("garbage", null) != null);
            Check("Parse(config with problems, problems: null) returns a config", () =>
                FeedbackConfig.Parse(OneCue(CueJ(tone: ToneJ(freq: "20"), extra: "\"bogus\":1")), null) != null);

            // starts from an EMPTY config, scalars keep the initialisers
            FeedbackConfig empty = Clean("{\"schema_version\":1} only", "{\"schema_version\":1}");
            Check("Parse starts from an EMPTY config, not Defaults(): no cues, no mappings", () => empty.Cues.Count == 0 && empty.EventCues.Count == 0 && empty.ContactCues.Count == 0);
            Check("Parse keeps scalar initialisers when absent (0.6, 1, flash on, 0.5, neutral on, coaching off)", () =>
                empty.MasterVolume == 0.6 && empty.MasterRumble == 1.0 && empty.FlashEnabled && empty.MinFlashIntervalS == 0.5 && empty.AssessedNeutral && !empty.AssessedCoaching);
            Check("empty config: CueForEvent and CueForContact return null", () => empty.CueForEvent("drop") == null && empty.CueForContact("soft") == null && empty.CueForContact(null) == null);
            FeedbackConfig part = Clean("only master_volume given", Cfg("\"master_volume\":0.25"));
            Check("only master_volume given: it is read, the rest keep initialisers", () =>
                part.MasterVolume == 0.25 && part.MasterRumble == 1.0 && part.FlashEnabled && part.MinFlashIntervalS == 0.5 && part.AssessedNeutral && !part.AssessedCoaching);
            FeedbackConfig set = Clean("master_rumble, flash and assessed settings", Cfg("\"master_rumble\":0.5,\"flash\":{\"enabled\":false,\"min_interval_s\":2},\"assessed\":{\"neutral\":false,\"coaching\":true}"));
            Check("master_rumble, flash and assessed settings are read", () =>
                set.MasterRumble == 0.5 && !set.FlashEnabled && set.MinFlashIntervalS == 2 && !set.AssessedNeutral && set.AssessedCoaching);
            FeedbackConfig dis = Clean("cue with \"enabled\": false", OneCue(CueJ(extra: "\"enabled\":false")));
            Check("\"enabled\": false is read into CueSpec.Enabled", () => !X(dis).Enabled);
            Check("CueForEvent returns null for a disabled cue", () => dis.CueForEvent("drop") == null);

            // hostile input never throws
            foreach (string h in new[]
            {
                "{\"schema_version\":1,\"cues\":{\"x\":null}}",
                "{\"schema_version\":1,\"cues\":{\"x\":{\"tone\":null,\"rumble\":null,\"flash\":null}}}",
                "{\"schema_version\":1,\"cues\":{\"x\":{\"tone\":{\"wave\":null,\"freq_hz\":null,\"repeats\":1e300}}}}",
                "{\"schema_version\":1,\"events\":{\"drop\":null},\"contact\":{\"soft\":5,\"default\":[]}}",
                "{\"schema_version\":1,\"master_volume\":1e308,\"master_rumble\":-1e308}",
                "{\"schema_version\":1,\"cues\":{\"\":{}},\"events\":{\"\":\"\"},\"contact\":{\"\":\"\"}}",
                "{\"schema_version\":1,\"cues\":{\"x\":{\"tone\":{\"repeats\":2.5,\"duration_s\":0.1,\"attack_s\":1e300,\"release_s\":1e300}}}}",
                "{\"schema_version\":1,\"flash\":null,\"assessed\":[],\"cues\":{\"x\":{\"flash\":{\"color\":[1e400]}}}}",
                "{\"schema_version\":1,\"cues\":{\"x\":" + Nest("{\"tone\":", "}", 31, "1") + "}}",
            })
                Check("Parse never throws and never returns null: " + Esc(h), () => FeedbackConfig.Parse(h, new List<string>()) != null);
        }

        private static void TestLookups()
        {
            FeedbackConfig c = FeedbackConfig.Defaults();
            foreach (string pair in new[] { "task_start=task_start", "task_end=task_end", "drop=drop", "step_complete=step_done",
                                            "critical_contact=critical_warning", "clip_placed=clip", "cut=cut" })
            {
                string k = pair.Substring(0, pair.IndexOf('=')), want = pair.Substring(pair.IndexOf('=') + 1);
                EqF("Defaults CueForEvent(" + k + ")", want, () => NameOf(c.CueForEvent(k)));
            }
            foreach (string k in new[] { "overlay_answer", "talk_start", "talk_end", "bogus", "" })
                EqF("Defaults CueForEvent(" + Show(k) + ") is null", "(null)", () => NameOf(c.CueForEvent(k)));
            foreach (string pair in new[] { "soft=touch_soft", "duct=touch_duct", "vessel=touch_vessel", "bone=touch_hard", "rigid=touch_hard",
                                            "default=touch_soft", "cartilage=touch_soft", "=touch_soft" })
            {
                string k = pair.Substring(0, pair.IndexOf('=')), want = pair.Substring(pair.IndexOf('=') + 1);
                EqF("Defaults CueForContact(" + Show(k) + ")", want, () => NameOf(c.CueForContact(k)));
            }
            EqF("Defaults CueForContact(null) -> the default cue", "touch_soft", () => NameOf(c.CueForContact(null)));

            CueSpec neutral = c.Cues["touch_soft"], coaching = c.Cues["drop"];
            Check("AllowsInMode(neutral, practice)", () => c.AllowsInMode(neutral, "practice"));
            Check("AllowsInMode(coaching, practice)", () => c.AllowsInMode(coaching, "practice"));
            Check("AllowsInMode(coaching, null) -> true", () => c.AllowsInMode(coaching, null));
            Check("AllowsInMode(coaching, \"exam\") -> true (only \"assessed\" gates)", () => c.AllowsInMode(coaching, "exam"));
            Check("Defaults AllowsInMode(neutral, assessed) -> true", () => c.AllowsInMode(neutral, "assessed"));
            Check("Defaults AllowsInMode(coaching, assessed) -> false", () => !c.AllowsInMode(coaching, "assessed"));
            FeedbackConfig flip = Clean("assessed neutral off, coaching on",
                Cfg("\"cues\":{\"n\":" + CueJ(cls: "\"neutral\"") + ",\"k\":" + CueJ() + "},\"assessed\":{\"neutral\":false,\"coaching\":true}"));
            Check("assessed neutral off: AllowsInMode(neutral, assessed) -> false", () => !flip.AllowsInMode(flip.Cues["n"], "assessed"));
            Check("assessed coaching on: AllowsInMode(coaching, assessed) -> true", () => flip.AllowsInMode(flip.Cues["k"], "assessed"));
            Check("assessed switches do not touch practice", () => flip.AllowsInMode(flip.Cues["n"], "practice") && flip.AllowsInMode(flip.Cues["k"], "practice"));

            FeedbackConfig two = Clean("two cues, one disabled", "{\"schema_version\":1,\"cues\":{\"a\":" + CueJ(extra: "\"enabled\":false") + ",\"b\":" + CueJ() +
                "},\"events\":{\"drop\":\"a\",\"cut\":\"b\"},\"contact\":{\"soft\":\"a\",\"default\":\"a\",\"duct\":\"b\"}}");
            EqF("CueForEvent of a disabled cue -> null", "(null)", () => NameOf(two.CueForEvent("drop")));
            EqF("CueForEvent of an enabled cue", "b", () => NameOf(two.CueForEvent("cut")));
            EqF("CueForContact: tissue's cue disabled (default is the same cue) -> null", "(null)", () => NameOf(two.CueForContact("soft")));
            EqF("CueForContact: unknown tissue, default cue disabled -> null", "(null)", () => NameOf(two.CueForContact("bone")));
            EqF("CueForContact: enabled tissue cue", "b", () => NameOf(two.CueForContact("duct")));
            FeedbackConfig nd = Clean("contact map without default", "{\"schema_version\":1,\"cues\":{\"b\":" + CueJ() + "},\"contact\":{\"duct\":\"b\"}}");
            EqF("no default: CueForContact(unknown tissue) -> null", "(null)", () => NameOf(nd.CueForContact("bone")));
            EqF("no default: CueForContact(null) -> null", "(null)", () => NameOf(nd.CueForContact(null)));
            EqF("no default: CueForContact(mapped tissue)", "b", () => NameOf(nd.CueForContact("duct")));
        }

        // ---------------------------------------------------------------- RumbleRouting

        private static void TestRumble()
        {
            Hands("both", "grasper_L", "LR"); Hands("both", "grasper_R", "LR"); Hands("both", "hook", "LR"); Hands("both", null, "LR");
            Hands("left", "grasper_R", "L-"); Hands("left", "hook", "L-"); Hands("left", null, "L-");
            Hands("right", "grasper_L", "-R"); Hands("right", "hook", "-R"); Hands("right", null, "-R");
            Hands("tool", "grasper_L", "L-"); Hands("tool", "grasper_R", "-R");
            Hands("tool", "hook", "LR"); Hands("tool", "scissors", "LR"); Hands("tool", "clip_applier", "LR"); Hands("tool", null, "LR"); Hands("tool", "", "LR");
            Hands("tool", "_L", "L-"); Hands("tool", "x_R", "-R");
            Hands(null, "grasper_L", "L-"); Hands(null, "grasper_R", "-R"); Hands(null, "hook", "LR"); Hands(null, null, "LR");
            Hands("sideways", "grasper_L", "L-"); Hands("sideways", "grasper_R", "-R"); Hands("sideways", null, "LR");
        }

        private static void Hands(string hand, string tool, string want)
        {
            EqF("RumbleRouting.HandsFor(" + Show(hand) + ", " + Show(tool) + ")", want, () =>
            {
                bool l, r;
                RumbleRouting.HandsFor(hand, tool, out l, out r);
                return (l ? "L" : "-") + (r ? "R" : "-");
            });
        }

        // ---------------------------------------------------------------- ToneSynth

        private static void TestToneSynth()
        {
            Near("ToneSynth.TotalDurationS(null) is 0", 0, ToneSynth.TotalDurationS(null), 0);
            Near("TotalDurationS: 3 pulses of 0.1 s with 0.05 s gaps = 0.4", 0.4, ToneSynth.TotalDurationS(new ToneSpec { Repeats = 3, DurationS = 0.1, GapS = 0.05 }), 1e-12);
            Near("TotalDurationS: one pulse = DurationS", 0.08, ToneSynth.TotalDurationS(new ToneSpec()), 1e-12);
            FeedbackConfig cfg = FeedbackConfig.Defaults();
            CueSpec cw;
            if (cfg.Cues.TryGetValue("critical_warning", out cw) && cw.Tone != null)
                Near("TotalDurationS(critical_warning) = 2*0.13 + 0.07", 0.33, ToneSynth.TotalDurationS(cw.Tone), 1e-12);

            foreach (string name in SortedKeys(cfg.Cues))
            {
                ToneSpec tone = cfg.Cues[name].Tone;
                if (tone == null) { Fail("ToneSynth: default cue " + name + " has a tone (every cue in the doc has one)", null); continue; }
                foreach (int rate in new[] { 8000, 44100, 48000 })
                    Group("ToneSynth " + name + " @" + I(rate), () => ToneInvariants(name, tone, rate));
            }
            foreach (string name in new[] { "task_start", "task_end", "step_done", "drop", "critical_warning" })
            {
                CueSpec s;
                if (cfg.Cues.TryGetValue(name, out s) && s.Tone != null) Group("ToneSynth sweep " + name, () => SweepCheck(name, s.Tone));
            }

            Check("Render(null) is an empty array, not null", () => { float[] a = ToneSynth.Render(null, 44100); return a != null && a.Length == 0; });
            foreach (int bad in new[] { 7999, 192001, 0, -44100, int.MaxValue, int.MinValue })
                Check("Render at sampleRate " + I(bad) + " is an empty array", () => { float[] a = ToneSynth.Render(new ToneSpec(), bad); return a != null && a.Length == 0; });
            foreach (int good in new[] { 8000, 192000 })
                Check("Render at sampleRate " + I(good) + " (limit) is round(0.08 * rate) long", () => ToneSynth.Render(new ToneSpec(), good).Length == (int)Math.Round(0.08 * good));
            var big = new ToneSpec { Repeats = 4, DurationS = 1.0, GapS = 0.5 };
            float[] capped = null;
            Check("Render is capped at MaxSamples (5.5 s at 192 kHz)", () => (capped = ToneSynth.Render(big, 192000)).Length == ToneSynth.MaxSamples);
            if (capped != null) Check("capped render stays within [-Volume, +Volume]", () => MaxAbs(capped) <= big.Volume + 1e-6 && AllFinite(capped));
            Check("Render under the cap is not cut (5.5 s at 48 kHz = 264000 samples)", () => ToneSynth.Render(big, 48000).Length == 264000);
            Check("Volume 0 renders silence of the right length", () =>
            {
                float[] a = ToneSynth.Render(new ToneSpec { Volume = 0 }, 44100);
                return a.Length == 3528 && MaxAbs(a) == 0;
            });

            var wild = new ToneSpec { Wave = (Waveform)99, FreqHz = 1e9, FreqEndHz = -5, DurationS = 100, Volume = 5, AttackS = -1, ReleaseS = 1000, Repeats = 100, GapS = 99 };
            var nan = new ToneSpec { FreqHz = double.NaN, FreqEndHz = double.NaN, DurationS = double.NaN, Volume = double.NaN, AttackS = double.NaN, ReleaseS = double.NaN, GapS = double.NaN };
            var inf = new ToneSpec { Wave = Waveform.Noise, FreqHz = double.PositiveInfinity, DurationS = double.PositiveInfinity, Volume = double.NegativeInfinity, Repeats = int.MinValue, GapS = double.NegativeInfinity };
            var zero = new ToneSpec { DurationS = 0, AttackS = 0, ReleaseS = 0, GapS = 0, Repeats = 0 };
            foreach (var pair in new[] { ("out-of-range values", wild), ("NaN values", nan), ("infinite values", inf), ("zero duration and repeats", zero) })
            {
                ToneSpec spec = pair.Item2;
                Check("Render with " + pair.Item1 + " (not through Parse): no throw, <= MaxSamples, finite, within [-1, 1]", () =>
                {
                    float[] a = ToneSynth.Render(spec, 48000);
                    return a != null && a.Length <= ToneSynth.MaxSamples && AllFinite(a) && MaxAbs(a) <= 1.000001;
                });
                NoThrow("TotalDurationS with " + pair.Item1 + " does not throw", () => ToneSynth.TotalDurationS(spec));
            }
            Check("Render does not change the spec it is given (clamps a copy)", () =>
            {
                var s = new ToneSpec { FreqHz = 1e9, Volume = 5, DurationS = 100, Repeats = 100 };
                ToneSynth.Render(s, 8000);
                return s.FreqHz == 1e9 && s.Volume == 5 && s.DurationS == 100 && s.Repeats == 100;
            });

            CueSpec cut;
            if (cfg.Cues.TryGetValue("cut", out cut) && cut.Tone != null)
            {
                float[] n1 = ToneSynth.Render(cut.Tone, 44100);
                ToneSynth.Render(new ToneSpec { Wave = Waveform.Noise, DurationS = 0.5 }, 22050);
                float[] n2 = ToneSynth.Render(cut.Tone, 44100);
                True("noise is identical on every call, even with another noise render in between (fixed seed)", Same(n1, n2));
                True("noise has both signs", HasBothSigns(n1));
            }
        }

        private static void ToneInvariants(string name, ToneSpec spec, int rate)
        {
            string pre = "ToneSynth " + name + " @" + I(rate) + ": ";
            float[] s = ToneSynth.Render(spec, rate);
            if (s == null) { Fail(pre + "Render returned null", null); return; }
            double exact = ToneSynth.TotalDurationS(spec) * rate;
            True(pre + "length = round(TotalDurationS * rate)", Math.Abs(s.Length - exact) <= 0.5 + 1e-6, "length " + I(s.Length) + ", TotalDurationS*rate " + D(exact));
            if (s.Length == 0) return;
            double v = spec.Volume, max = 0;
            int over = -1;
            for (int i = 0; i < s.Length; i++)
            {
                double a = Math.Abs(s[i]);
                if (a > max) max = a;
                if (a > v + 1e-6 && over < 0) over = i;
            }
            True(pre + "every sample finite", AllFinite(s));
            True(pre + "every sample within [-Volume, +Volume]", over < 0, over < 0 ? null : "sample " + I(over) + " = " + D(s[over]) + ", Volume " + D(v));
            True(pre + "first sample is exactly 0 (attack from 0)", s[0] == 0f, D(s[0]));
            True(pre + "last sample is exactly 0 (release to 0)", s[s.Length - 1] == 0f, D(s[s.Length - 1]));
            switch (spec.Wave)
            {
                case Waveform.Square:
                    True(pre + "square peak is 0.6 * Volume (not louder than sine)", max <= 0.6 * v + 1e-6 && max >= 0.55 * v, "peak " + D(max) + ", Volume " + D(v));
                    break;
                case Waveform.Sine:
                    True(pre + "sine reaches about full Volume", max >= 0.9 * v, "peak " + D(max) + ", Volume " + D(v));
                    break;
                case Waveform.Triangle:
                    True(pre + "triangle reaches most of Volume", max >= 0.6 * v, "peak " + D(max) + ", Volume " + D(v));
                    break;
                default:
                    True(pre + "noise is audible and has both signs", max >= 0.5 * v && HasBothSigns(s), "peak " + D(max) + ", Volume " + D(v));
                    break;
            }
            if (spec.Repeats > 1)
            {
                double period = spec.DurationS + spec.GapS;
                for (int k = 1; k < spec.Repeats; k++)
                {
                    int g0 = (int)Math.Ceiling((k * period - spec.GapS) * rate) + 2, g1 = (int)Math.Floor(k * period * rate) - 2;
                    int loud = -1;
                    for (int i = g0; i <= g1 && i < s.Length; i++) if (s[i] != 0f) { loud = i; break; }
                    True(pre + "gap " + I(k) + " between pulses is exactly 0", loud < 0, loud < 0 ? null : "sample " + I(loud) + " = " + D(s[loud]));
                    int p0 = (int)Math.Ceiling(k * period * rate) + 2, p1 = Math.Min(s.Length - 2, (int)Math.Floor((k * period + spec.DurationS) * rate) - 2);
                    double pm = 0;
                    for (int i = p0; i <= p1; i++) pm = Math.Max(pm, Math.Abs(s[i]));
                    True(pre + "pulse " + I(k + 1) + " is audible", pm >= 0.3 * v, "peak " + D(pm));
                }
            }
            True(pre + "same output on a second call", Same(s, ToneSynth.Render(spec, rate)));
            if (spec.Wave == Waveform.Sine)
            {
                // |d(env*sin)| per sample <= Volume/rampSamples + Volume*2*pi*f/rate; a phase jump would be up to 2*Volume.
                double fmax = Math.Max(spec.FreqHz, spec.FreqEndHz);
                double ramp = Math.Min(spec.AttackS, spec.ReleaseS) * rate;
                double bound = (2 * Math.PI * fmax * v / rate + (ramp >= 1 ? v / ramp : v)) * 1.1 + 1e-6;
                double worst = 0;
                int at = 0;
                for (int i = 1; i < s.Length; i++)
                {
                    double dlt = Math.Abs((double)s[i] - s[i - 1]);
                    if (dlt > worst) { worst = dlt; at = i; }
                }
                True(pre + "no jumps: largest step within the slope bound", worst <= bound, "step " + D(worst) + " at sample " + I(at) + ", bound " + D(bound));
            }
        }

        private static void SweepCheck(string name, ToneSpec spec)
        {
            const int rate = 48000;
            float[] s = ToneSynth.Render(spec, rate);
            double f1 = spec.FreqEndHz > 0 ? spec.FreqEndHz : spec.FreqHz;
            double expected = (spec.FreqHz + f1) * spec.DurationS * spec.Repeats; // 2 crossings per cycle at the mean frequency
            int all = Crossings(s, 0, s.Length);
            True("ToneSynth " + name + ": zero crossings match the mean frequency of the (linear) sweep", Math.Abs(all - expected) <= 0.1 * expected + 3,
                "crossings " + I(all) + ", expected about " + D(Math.Round(expected)));
            if (spec.Repeats == 1 && f1 != spec.FreqHz)
            {
                int first = Crossings(s, 0, s.Length / 2), second = Crossings(s, s.Length / 2, s.Length);
                bool up = f1 > spec.FreqHz;
                True("ToneSynth " + name + ": sweep goes " + (up ? "up" : "down") + " from freq_hz to freq_end_hz", up ? second > first : second < first,
                    "crossings first half " + I(first) + ", second half " + I(second));
            }
        }

        private static int Crossings(float[] s, int from, int to)
        {
            int count = 0, last = 0;
            for (int i = from; i < to; i++)
            {
                int sign = s[i] > 0 ? 1 : s[i] < 0 ? -1 : 0;
                if (sign == 0) continue;
                if (last != 0 && sign != last) count++;
                last = sign;
            }
            return count;
        }

        private static double MaxAbs(float[] a) { double m = 0; foreach (float x in a) m = Math.Max(m, Math.Abs(x)); return m; }
        private static bool AllFinite(float[] a) { foreach (float x in a) if (float.IsNaN(x) || float.IsInfinity(x)) return false; return true; }
        private static bool HasBothSigns(float[] a) { bool p = false, n = false; foreach (float x in a) { if (x > 0) p = true; if (x < 0) n = true; } return p && n; }

        private static bool Same(float[] a, float[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // ---------------------------------------------------------------- CueEngine

        private static void TestEngineBasics()
        {
            var e = new CueEngine(FeedbackConfig.Defaults(), null);
            Eq("new CueEngine: Mode is practice", "practice", e.Mode);
            Eq("new CueEngine: SessionId is null", null, e.SessionId);
            EqI("new CueEngine: LinesSeen", 0, e.LinesSeen);
            EqI("new CueEngine: CuesIssued", 0, e.CuesIssued);
            EqI("new CueEngine: CuesSuppressed", 0, e.CuesSuppressed);
            Eq("new CueEngine: Summary() is none", "none", e.Summary());
            EqI("CountOf an unknown cue name is 0", 0, e.CountOf("nope"));

            var buf = new List<CueRequest>();
            foreach (string junk in new[] { "not json", "{", "", null })
                NoThrow("CueEngine.Feed(" + Esc(junk) + ") does not throw", () => e.Feed(junk, buf));
            EqI("unparseable lines append nothing", 0, buf.Count);
            EqI("unparseable lines count in LinesSeen", 4, e.LinesSeen);
            Step(e, buf, "events work before any header (practice)", EventLine(0, "task_start", null), 0, "task_start@event:task_start/-/-");
            EqI("a parsed line also counts in LinesSeen", 5, e.LinesSeen);

            var pre = new List<CueRequest> { new CueRequest { Trigger = "prefill" } };
            new CueEngine(FeedbackConfig.Defaults(), null).Feed(EventLine(1, "drop", "grasper_R"), pre);
            Check("Feed appends to output without clearing it", () => pre.Count == 2 && pre[0].Trigger == "prefill" && pre[1].Cue != null && pre[1].Cue.Name == "drop");

            Step(new CueEngine(FeedbackConfig.Defaults(), null), buf, "tissueOf null: a contact start uses the default contact cue",
                PoseLine(0.5, "hook", "liver"), 0.5, "touch_soft@contact/hook/liver");
            var throwing = new CueEngine(FeedbackConfig.Defaults(), id => throw new InvalidOperationException("tissueOf failed"));
            NoThrow("Feed never throws, even when tissueOf throws", () => throwing.Feed(PoseLine(0.5, "hook", "liver"), new List<CueRequest>()));

            var m = new CueEngine(FeedbackConfig.Defaults(), null);
            m.Feed(Header("s_a", "assessed"), buf);
            Eq("header mode assessed -> Mode assessed", "assessed", m.Mode);
            Eq("SessionId comes from the header", "s_a", m.SessionId);
            m.Feed(Header("s_b", "practice"), buf);
            Eq("a later practice header -> Mode practice", "practice", m.Mode);
            Eq("SessionId comes from the last header", "s_b", m.SessionId);
            m.Feed(Header("s_c", "assessed"), buf);
            m.Feed(Header("s_d", "Assessed"), buf);
            Eq("Mode is assessed only if header mode == \"assessed\" (\"Assessed\" -> practice)", "practice", m.Mode);
            m.Feed(Header("s_e", "assessed"), buf);
            m.Feed(Header("s_f", "exam"), buf);
            Eq("unknown header mode -> practice", "practice", m.Mode);

            var r = new CueEngine(FeedbackConfig.Defaults(), null);
            r.Feed(EventLine(0, "task_start", null), buf);
            r.Feed(EventLine(0.1, "task_start", null), buf);
            r.Reset();
            Check("Reset() clears counters", () => r.CuesIssued == 0 && r.CuesSuppressed == 0 && r.CountOf("task_start") == 0 && r.Summary() == "none");
            Step(r, buf, "Reset() clears cooldowns", EventLine(0.2, "task_start", null), 0.2, "task_start@event:task_start/-/-");

            FeedbackConfig noDefault = Clean("(setup) config without a default contact cue", "{\"schema_version\":1,\"cues\":{\"a\":" + CueJ() + "},\"contact\":{\"soft\":\"a\"}}");
            var g = new CueEngine(noDefault, Lookup(new Dictionary<string, string> { { "liver", "soft" }, { "femur", "bone" } }));
            buf.Clear();
            g.Feed(PoseLine(1, "hook", "femur"), buf);
            g.Feed(PoseLine(1, "scissors", "mystery"), buf);
            g.Feed(EventLine(1, "drop", "hook"), buf);
            Check("no cue for an unmapped tissue or event: nothing issued, nothing counted as suppressed", () => buf.Count == 0 && g.CuesSuppressed == 0 && g.CuesIssued == 0);
            Step(g, buf, "a mapped tissue still works in that config", PoseLine(2, "grasper_L", "liver"), 2, "a@contact/grasper_L/liver");

            FeedbackConfig dis = Clean("(setup) drop mapped to a disabled cue", OneCue(CueJ(extra: "\"enabled\":false")));
            var de = new CueEngine(dis, null);
            buf.Clear();
            de.Feed(EventLine(1, "drop", "grasper_R"), buf);
            Check("a disabled cue: nothing issued, nothing counted as suppressed", () => buf.Count == 0 && de.CuesSuppressed == 0 && de.CuesIssued == 0);
        }

        // A hand-built chole session that walks every rule of CueEngine.Feed. Expected requests are written as
        // cue@trigger/tool/structure ("-" = null), one Feed call per check.
        private static void TestEngineSyntheticChole()
        {
            var tissues = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "liver", "soft" }, { "gallbladder", "soft" }, { "cystic_duct", "duct" }, { "cystic_artery", "vessel" },
                { "common_bile_duct", "duct" }, { "t12_vertebra", "bone" }, { "retractor", "rigid" },
            };
            var e = new CueEngine(FeedbackConfig.Defaults(), Lookup(tissues));
            var buf = new List<CueRequest>();
            void S(string label, string line, double t, string expected) { Step(e, buf, "chole: " + label, line, t, expected); }

            S("practice header", Header("s_syn_1", "practice"), 0, "");
            Eq("chole: Mode after practice header", "practice", e.Mode);
            Eq("chole: SessionId after header", "s_syn_1", e.SessionId);
            S("task_start", EventLine(0, "task_start", null), 0, "task_start@event:task_start/-/-");
            S("pose with no contact", PoseLine(0.1, "grasper_L", null), 0.1, "");
            S("null -> liver (soft) is a contact start", PoseLine(0.2, "grasper_L", "liver"), 0.2, "touch_soft@contact/grasper_L/liver");
            S("liver -> liver is not a start", PoseLine(0.233, "grasper_L", "liver"), 0.233, "");
            S("liver -> cystic_duct (duct) is a start", PoseLine(0.3, "grasper_L", "cystic_duct"), 0.3, "touch_duct@contact/grasper_L/cystic_duct");
            S("cystic_duct -> liver within touch_soft cooldown 0.15 s: suppressed", PoseLine(0.31, "grasper_L", "liver"), 0.31, "");
            EqI("chole: cooldown suppression counted", 1, e.CuesSuppressed);
            S("still on liver: no start (previous contact updated by the suppressed start)", PoseLine(0.33, "grasper_L", "liver"), 0.33, "");
            S("liver -> null", PoseLine(0.35, "grasper_L", null), 0.35, "");
            S("null -> liver 0.2 s after the last ISSUED touch_soft (the suppressed one does not restart cooldown)",
                PoseLine(0.40, "grasper_L", "liver"), 0.40, "touch_soft@contact/grasper_L/liver");
            S("first pose of grasper_R with a contact counts as a start; own cooldown per tool", PoseLine(0.41, "grasper_R", "liver"), 0.41, "touch_soft@contact/grasper_R/liver");
            S("bone -> touch_hard", PoseLine(1.0, "hook", "t12_vertebra"), 1.0, "touch_hard@contact/hook/t12_vertebra");
            S("rigid -> touch_hard", PoseLine(1.05, "scissors", "retractor"), 1.05, "touch_hard@contact/scissors/retractor");
            S("vessel -> touch_vessel", PoseLine(1.1, "clip_applier", "cystic_artery"), 1.1, "touch_vessel@contact/clip_applier/cystic_artery");
            S("tissueOf returns null -> the default cue", PoseLine(1.5, "grasper_R", "mystery"), 1.5, "touch_soft@contact/grasper_R/mystery");
            S("critical_contact:cystic_duct", EventLine(2.0, "critical_contact:cystic_duct", "hook"), 2.0, "critical_warning@event:critical_contact/hook/cystic_duct");
            S("contact start on cystic_duct 0 s after its critical_contact: masked", PoseLine(2.0, "hook", "cystic_duct"), 2.0, "");
            EqI("chole: a masked contact start is not counted as suppressed", 1, e.CuesSuppressed);
            S("contact start on another structure is not masked", PoseLine(2.1, "clip_applier", "liver"), 2.1, "touch_soft@contact/clip_applier/liver");
            S("critical_contact from another tool has its own cooldown", EventLine(2.2, "critical_contact:cystic_artery", "scissors"), 2.2,
                "critical_warning@event:critical_contact/scissors/cystic_artery");
            S("cystic_duct start 0.3 s after ITS critical_contact is masked, though a later critical_contact named cystic_artery",
                PoseLine(2.3, "grasper_L", "cystic_duct"), 2.3, "");
            S("critical_contact again from hook within 1.0 s: suppressed", EventLine(2.4, "critical_contact:common_bile_duct", "hook"), 2.4, "");
            EqI("chole: suppressed critical_warning counted", 2, e.CuesSuppressed);
            S("contact start exactly CriticalMaskS (0.5 s) after the critical_contact: still masked", PoseLine(2.5, "grasper_R", "cystic_duct"), 2.5, "");
            S("contact start 0.625 s after the critical_contact: not masked", PoseLine(2.625, "scissors", "cystic_duct"), 2.625, "touch_duct@contact/scissors/cystic_duct");
            S("hook stays on cystic_duct after its masked start: no new start", PoseLine(2.7, "hook", "cystic_duct"), 2.7, "");
            S("clip_placed", EventLine(3.0, "clip_placed:cystic_duct", "clip_applier"), 3.0, "clip@event:clip_placed/clip_applier/cystic_duct");
            S("clip_placed 0.1 s later: suppressed (cooldown 0.2)", EventLine(3.1, "clip_placed:cystic_duct", "clip_applier"), 3.1, "");
            S("clip_placed 0.5 s after the last issued", EventLine(3.5, "clip_placed:cystic_duct", "clip_applier"), 3.5, "clip@event:clip_placed/clip_applier/cystic_duct");
            S("cut", EventLine(4.0, "cut:cystic_duct", "scissors"), 4.0, "cut@event:cut/scissors/cystic_duct");
            S("step_complete has no StructureId", EventLine(5.0, "step_complete:clip_duct", null), 5.0, "step_done@event:step_complete/-/-");
            S("step_complete 0.25 s later: suppressed (cooldown 0.5)", EventLine(5.25, "step_complete:divide_duct", null), 5.25, "");
            S("step_complete exactly 0.5 s after the last issued: issued (cooldown is T - lastT < 0.5)", EventLine(5.5, "step_complete:divide_duct", null), 5.5,
                "step_done@event:step_complete/-/-");
            S("drop", EventLine(6.0, "drop", "grasper_R"), 6.0, "drop@event:drop/grasper_R/-");
            S("overlay_answer: no cue", "{\"t\":6.1,\"event\":\"overlay_answer\",\"id\":\"q_014\",\"choice\":0}", 6.1, "");
            S("talk_start: no cue", EventLine(6.2, "talk_start", null), 6.2, "");
            S("talk_end: no cue", EventLine(6.3, "talk_end", null), 6.3, "");
            S("event not in the closed list: no cue", EventLine(6.4, "grab:liver", "hook"), 6.4, "");
            S("event key is case-sensitive (Drop): no cue", EventLine(6.5, "Drop", "grasper_R"), 6.5, "");
            S("step_complete at 20 s", EventLine(20.0, "step_complete:x", null), 20.0, "step_done@event:step_complete/-/-");
            S("clock goes backwards without a header: issued", EventLine(19.0, "step_complete:y", null), 19.0, "step_done@event:step_complete/-/-");
            S("lastT was replaced by the backwards time: 0.25 s later is suppressed", EventLine(19.25, "step_complete:z", null), 19.25, "");
            S("task_end", EventLine(21.0, "task_end", null), 21.0, "task_end@event:task_end/-/-");
            S("garbage line", "not json", 0, "");
            EqI("chole practice: CuesIssued", 22, e.CuesIssued);
            EqI("chole practice: CuesSuppressed (contact, critical, clip, 2 step)", 5, e.CuesSuppressed);
            Eq("chole practice: Summary()", "clip=2 critical_warning=2 cut=1 drop=1 step_done=4 task_end=1 task_start=1 touch_duct=2 touch_hard=2 touch_soft=5 touch_vessel=1", e.Summary());
            EqI("chole practice: CountOf(touch_soft)", 5, e.CountOf("touch_soft"));
            EqI("chole practice: CountOf(step_done)", 4, e.CountOf("step_done"));

            // Second header: assessed. Everything resets; coaching cues are gated.
            S("second header (assessed)", Header("s_syn_2", "assessed"), 0, "");
            Check("chole assessed: counters reset by the header", () => e.CuesIssued == 0 && e.CuesSuppressed == 0 && e.CountOf("touch_soft") == 0 && e.Summary() == "none");
            Eq("chole assessed: Mode", "assessed", e.Mode);
            Eq("chole assessed: SessionId", "s_syn_2", e.SessionId);
            S("assessed: task_start (neutral) plays; cooldown was reset", EventLine(0, "task_start", null), 0, "task_start@event:task_start/-/-");
            S("assessed: per-tool contact and critical mask were reset (grasper_L was on cystic_duct)", PoseLine(2.2, "grasper_L", "cystic_duct"), 2.2,
                "touch_duct@contact/grasper_L/cystic_duct");
            S("assessed: drop (coaching) gated", EventLine(2.3, "drop", "grasper_R"), 2.3, "");
            S("assessed: step_complete (coaching) gated", EventLine(2.4, "step_complete:clip_duct", null), 2.4, "");
            S("assessed: critical_contact (coaching) gated", EventLine(2.5, "critical_contact:cystic_artery", "hook"), 2.5, "");
            S("assessed: clip (neutral) plays", EventLine(2.6, "clip_placed:cystic_duct", "clip_applier"), 2.6, "clip@event:clip_placed/clip_applier/cystic_duct");
            S("assessed: cut (neutral) plays", EventLine(2.7, "cut:cystic_duct", "scissors"), 2.7, "cut@event:cut/scissors/cystic_duct");
            S("assessed: task_end (neutral) plays", EventLine(3.0, "task_end", null), 3.0, "task_end@event:task_end/-/-");
            EqI("chole assessed: CuesSuppressed (mode gate)", 3, e.CuesSuppressed);
            Eq("chole assessed: Summary()", "clip=1 cut=1 task_end=1 task_start=1 touch_duct=1", e.Summary());

            S("third header (practice)", Header("s_syn_3", "practice"), 0, "");
            Eq("chole third session: Mode back to practice", "practice", e.Mode);
            S("practice again: drop plays", EventLine(0, "drop", "grasper_R"), 0, "drop@event:drop/grasper_R/-");
            Eq("chole third session: Summary()", "drop=1", e.Summary());

            FeedbackConfig flipped = FeedbackConfig.Defaults();
            flipped.AssessedNeutral = false;
            flipped.AssessedCoaching = true;
            try
            {
                var f = new CueEngine(flipped, Lookup(tissues));
                f.Feed(Header("s_flip", "assessed"), buf);
                Step(f, buf, "assessed with neutral off, coaching on: task_start gated", EventLine(0, "task_start", null), 0, "");
                Step(f, buf, "assessed with neutral off, coaching on: drop plays", EventLine(1, "drop", "grasper_R"), 1, "drop@event:drop/grasper_R/-");
                Step(f, buf, "assessed with neutral off, coaching on: contact gated", PoseLine(2, "hook", "liver"), 2, "");
                EqI("assessed with neutral off, coaching on: CuesSuppressed", 2, f.CuesSuppressed);
            }
            finally
            {
                flipped.AssessedNeutral = true;
                flipped.AssessedCoaching = false;
            }
        }

        private static void TestEngineSamples()
        {
            ReplayPeg(PegSample, "s_sample_peg", 16.063);
            ReplayPeg(PegRecorded, "s_20261205_052700", 22.02);

            Group("chole clip-then-cut sample", () =>
            {
                Dictionary<string, string> tissues = ManifestTissues(Manifest001);
                Eq("(setup) case_001 manifest: gallbladder soft, cystic_duct duct", "soft duct", tissues["gallbladder"] + " " + tissues["cystic_duct"]);
                var all = new List<CueRequest>();
                CueEngine e = null;
                NoThrow("s_chole_clip_then_cut_synthetic replays without throwing", () => e = Replay(ReadLines(CholeClipCut), Lookup(tissues), all));
                if (e == null) return;
                Eq("s_chole_clip_then_cut_synthetic: cues (manifest tissues)", ClipCutSummary, e.Summary());
                EqI("s_chole_clip_then_cut_synthetic: CuesSuppressed", 0, e.CuesSuppressed);
                Eq("s_chole_clip_then_cut_synthetic: clip, cut and step requests",
                    "clip@event:clip_placed/clip_applier/cystic_duct@6.011;clip@event:clip_placed/clip_applier/cystic_duct@9.349;" +
                    "step_done@event:step_complete/-/-@11.416;cut@event:cut/scissors/cystic_duct@16.929;step_done@event:step_complete/-/-@20.667",
                    DescWithT(all, "clip", "cut", "step_done"));
                var all2 = new List<CueRequest>();
                CueEngine e2 = Replay(ReadLines(CholeClipCut), null, all2);
                Eq("s_chole_clip_then_cut_synthetic: cues with tissueOf null (every contact -> default)",
                    "clip=2 cut=1 step_done=2 task_end=1 task_start=1 touch_soft=3", e2.Summary());
            });
            Group("chole critical-contacts sample", () =>
            {
                var all = new List<CueRequest>();
                CueEngine e = Replay(ReadLines(CholeCritical), Lookup(ManifestTissues(Manifest001)), all);
                Eq("s_chole_critical_contacts_synthetic: cues (manifest tissues)",
                    "clip=4 critical_warning=2 cut=2 step_done=8 task_end=1 task_start=1 touch_duct=4 touch_soft=7 touch_vessel=2", e.Summary());
                Eq("s_chole_critical_contacts_synthetic: critical warnings",
                    "critical_warning@event:critical_contact/hook/cystic_duct@78.6333;critical_warning@event:critical_contact/scissors/common_bile_duct@274.8667",
                    DescWithT(all, "critical_warning"));
            });
            Group("chole assessed sample", () =>
            {
                var all = new List<CueRequest>();
                CueEngine e = Replay(ReadLines(CholeAssessed), Lookup(ManifestTissues(Manifest001)), all);
                Eq("s_chole_assessed_synthetic: Mode", "assessed", e.Mode);
                Eq("s_chole_assessed_synthetic: only neutral cues", "clip=4 cut=2 task_end=1 task_start=1 touch_duct=2 touch_soft=7 touch_vessel=2", e.Summary());
                EqI("s_chole_assessed_synthetic: the 8 step_complete are suppressed by the mode gate", 8, e.CuesSuppressed);
            });
        }

        private static void ReplayPeg(string rel, string sessionId, double dropT)
        {
            string n = Path.GetFileName(rel);
            Group("replay " + n, () =>
            {
                var all = new List<CueRequest>();
                CueEngine e = Replay(ReadLines(rel), null, all);
                Eq(n + ": cues are exactly task_start=1 drop=1 step_done=2 task_end=1", PegSummary, e.Summary());
                EqI(n + ": CuesIssued", 5, e.CuesIssued);
                EqI(n + ": requests appended", 5, all.Count);
                EqI(n + ": CuesSuppressed", 0, e.CuesSuppressed);
                Eq(n + ": CountOf each cue (task_start drop step_done task_end touch_soft critical_warning)", "1 1 2 1 0 0",
                    I(e.CountOf("task_start")) + " " + I(e.CountOf("drop")) + " " + I(e.CountOf("step_done")) + " " + I(e.CountOf("task_end")) + " " +
                    I(e.CountOf("touch_soft")) + " " + I(e.CountOf("critical_warning")));
                Eq(n + ": SessionId", sessionId, e.SessionId);
                Eq(n + ": Mode", "practice", e.Mode);
                Eq(n + ": requests in order, with tool, structure and line time",
                    "task_start@event:task_start/-/-@0;drop@event:drop/grasper_R/-@" + D(dropT) + ";step_done@event:step_complete/-/-@" +
                    (rel == PegSample ? "29.442" : "23.521") + ";step_done@event:step_complete/-/-@" + (rel == PegSample ? "57.489" : "42.729") +
                    ";task_end@event:task_end/-/-@" + (rel == PegSample ? "57.489" : "42.729"),
                    DescWithT(all));
            });
        }

        private static CueEngine Replay(List<string> lines, Func<string, string> tissueOf, List<CueRequest> all)
        {
            var e = new CueEngine(FeedbackConfig.Defaults(), tissueOf);
            var buf = new List<CueRequest>();
            foreach (string line in lines)
            {
                buf.Clear();
                e.Feed(line, buf);
                all.AddRange(buf);
            }
            return e;
        }

        private static void Step(CueEngine e, List<CueRequest> buf, string label, string line, double t, string expected)
        {
            buf.Clear();
            try { e.Feed(line, buf); }
            catch (Exception ex) { Fail(label, "Feed " + Threw(ex)); return; }
            Eq(label, expected, DescAll(buf));
            foreach (CueRequest r in buf)
            {
                if (r.Cue != null && r.T == t) continue;
                Fail(label + ": every request has a Cue and T = the line's t", "Cue " + (r.Cue == null ? "null" : r.Cue.Name) + ", T " + D(r.T) + ", line t " + D(t));
                break;
            }
        }

        private static string Desc(CueRequest r)
        {
            return (r.Cue == null ? "(null cue)" : r.Cue.Name) + "@" + r.Trigger + "/" + (r.Tool ?? "-") + "/" + (r.StructureId ?? "-");
        }

        private static string DescAll(List<CueRequest> l)
        {
            var p = new List<string>();
            foreach (CueRequest r in l) p.Add(Desc(r));
            return string.Join(";", p);
        }

        private static string DescWithT(List<CueRequest> l, params string[] only)
        {
            var p = new List<string>();
            foreach (CueRequest r in l)
            {
                if (only.Length > 0 && (r.Cue == null || Array.IndexOf(only, r.Cue.Name) < 0)) continue;
                p.Add(Desc(r) + "@" + D(r.T));
            }
            return string.Join(";", p);
        }

        // ---------------------------------------------------------------- SessionTail

        private static void TestSessionTail()
        {
            string dir = TempDir();
            try
            {
                Group("SessionTail growth", () => TailGrows(dir));
                Group("SessionTail multi-byte", () => TailMultiByte(dir));
                Group("SessionTail long lines", () => TailLongLines(dir));
                Group("SessionTail maxLines", () => TailMaxLines(dir));
                Group("SessionTail blank lines", () => TailBlankAndCr(dir));
                Group("SessionTail truncation", () => TailTruncate(dir));
                Group("SessionTail deletion", () => TailDelete(dir));
                Group("SessionTail open failures", () => TailOpenFailures(dir));
                Group("SessionTail fromStart false", () => TailFromEnd(dir));
                Group("SessionTail dispose", () => TailDispose(dir));
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }

        private static void TailGrows(string dir)
        {
            string p = Path.Combine(dir, "grow.jsonl");
            string h = Header("s_tail", "practice"), l1 = EventLine(0, "task_start", null), l2 = PoseLine(0.033, "hook", "liver");
            using (FileStream w = OpenWriter(p))
            {
                W(w, h + "\n");
                using (var t = new SessionTail(p, true))
                {
                    True("SessionTail opens a file the writer holds with FileShare.Read", t.IsOpen);
                    Eq("SessionTail.Path", p, t.Path);
                    Eq("SessionTail fromStart true: first read returns the header", h, ReadJoin(t));
                    Eq("SessionTail: nothing new -> nothing", "", ReadJoin(t));
                    W(w, l1 + "\n" + l2 + "\n");
                    Eq("SessionTail: lines written since the last read, in order, without \\n", l1 + "|" + l2, ReadJoin(t));
                    W(w, "{\"t\":1.5,\"event\":\"dr");
                    Eq("SessionTail holds back a half-written last line", "", ReadJoin(t));
                    W(w, "op\",\"tool\":\"grasper_R\"");
                    Eq("SessionTail still holds it while the line is unfinished", "", ReadJoin(t));
                    W(w, "}\n" + l1 + "\n{\"t\":2");
                    Eq("SessionTail returns the finished line whole, then the next complete line", "{\"t\":1.5,\"event\":\"drop\",\"tool\":\"grasper_R\"}|" + l1, ReadJoin(t));
                    W(w, "}\n");
                    Eq("SessionTail joins a pending piece with the rest", "{\"t\":2}", ReadJoin(t));
                    True("SessionTail stays open while the file grows", t.IsOpen);
                }
            }
        }

        private static void TailMultiByte(string dir)
        {
            string p = Path.Combine(dir, "utf8.jsonl");
            string line = "{\"x\":\"\u00e9\u6f22\U0001F600 caf\u00e9\"}";
            byte[] bytes = Utf8.GetBytes(line + "\n");
            using (FileStream w = OpenWriter(p))
            using (var t = new SessionTail(p, true))
            {
                var got = new List<string>();
                int early = 0;
                for (int i = 0; i < bytes.Length; i++)
                {
                    w.Write(bytes, i, 1);
                    w.Flush();
                    int n = t.ReadNewLines(got);
                    if (i < bytes.Length - 1 && n != 0) early++;
                }
                EqI("SessionTail returns nothing before the newline (file written one byte at a time)", 0, early);
                Eq("SessionTail keeps 2-, 3- and 4-byte UTF-8 characters split across writes", line, got.Count == 1 ? got[0] : I(got.Count) + " lines: " + string.Join("|", got));
            }
        }

        private static void TailLongLines(string dir)
        {
            string p = Path.Combine(dir, "long.jsonl");
            string longLine = new string('x', SessionTail.MaxLineBytes * 2), okLine = "{\"ok\":1}";
            string big = "{\"y\":\"" + new string('y', 60000) + "\"}";
            using (FileStream w = OpenWriter(p))
            using (var t = new SessionTail(p, true))
            {
                W(w, longLine + "\n" + okLine + "\n");
                var got = new List<string>();
                t.ReadNewLines(got);
                Eq("SessionTail drops a line longer than MaxLineBytes and keeps the next (one write)", okLine, ShortJoin(got));
                byte[] b = Utf8.GetBytes(longLine + "\n" + okLine + "\n");
                got.Clear();
                for (int off = 0; off < b.Length; off += 10000)
                {
                    w.Write(b, off, Math.Min(10000, b.Length - off));
                    w.Flush();
                    t.ReadNewLines(got);
                }
                Eq("SessionTail drops an over-long line that arrives in pieces across reads", okLine, ShortJoin(got));
                got.Clear();
                W(w, big + "\n");
                t.ReadNewLines(got);
                Check("SessionTail keeps a 60000-byte line (under MaxLineBytes) intact", () => got.Count == 1 && got[0] == big);
                True("SessionTail stays open after dropping a long line", t.IsOpen);
            }
        }

        private static void TailMaxLines(string dir)
        {
            string p = Path.Combine(dir, "many.jsonl");
            var want = new List<string>();
            using (FileStream w = OpenWriter(p))
            {
                for (int i = 0; i < 10; i++) { want.Add(EventLine(i, "step_complete:s" + I(i), null)); W(w, want[i] + "\n"); }
                using (var t = new SessionTail(p, true))
                {
                    var all = new List<string>();
                    var counts = new List<string>();
                    for (int k = 0; k < 5; k++)
                    {
                        var part = new List<string>();
                        int n = t.ReadNewLines(part, 3);
                        counts.Add(I(n) + (n == part.Count ? "" : "!=" + I(part.Count)));
                        all.AddRange(part);
                    }
                    Eq("SessionTail maxLines 3 over 10 lines returns 3, 3, 3, 1, 0", "3 3 3 1 0", string.Join(" ", counts));
                    Eq("SessionTail maxLines keeps the rest for the next call, in order", string.Join("|", want), string.Join("|", all));
                }
            }
        }

        private static void TailBlankAndCr(string dir)
        {
            string p = Path.Combine(dir, "blank.jsonl");
            using (FileStream w = OpenWriter(p))
            using (var t = new SessionTail(p, true))
            {
                W(w, "\n\n{\"a\":1}\r\n\n{\"b\":2}\n\n");
                Eq("SessionTail skips empty lines and trims a trailing \\r", "{\"a\":1}|{\"b\":2}", ReadJoin(t));
                var pre = new List<string> { "keep" };
                W(w, "{\"c\":3}\n");
                int n = t.ReadNewLines(pre);
                Check("SessionTail appends to output without clearing it", () => n == 1 && pre.Count == 2 && pre[0] == "keep" && pre[1] == "{\"c\":3}");
            }
        }

        private static void TailTruncate(string dir)
        {
            string p = Path.Combine(dir, "trunc.jsonl");
            using (FileStream w = OpenWriter(p))
            using (var t = new SessionTail(p, true))
            {
                W(w, Header("s_old", "practice") + "\n" + EventLine(0, "task_start", null) + "\n" + PoseLine(0.033, "hook", "liver") + "\n");
                ReadJoin(t);
                w.SetLength(0);
                w.Position = 0;
                W(w, "{\"n\":1}\n");
                Eq("SessionTail starts again from 0 when the file became shorter than the read position", "{\"n\":1}", ReadJoin(t));
                W(w, "{\"n\":2}\n");
                Eq("SessionTail continues normally after starting again", "{\"n\":2}", ReadJoin(t));
                True("SessionTail stays open after a truncation", t.IsOpen);
            }
        }

        private static void TailDelete(string dir)
        {
            string p = Path.Combine(dir, "gone.jsonl");
            string h = Header("s_gone", "practice");
            using (FileStream w = OpenWriter(p)) W(w, h + "\n");
            using (var t = new SessionTail(p, true))
            {
                Eq("(setup) read before the file is deleted", h, ReadJoin(t));
                File.Delete(p);
                True("(setup) file deleted while the tail holds it (FileShare.Delete)", !File.Exists(p));
                NoThrow("SessionTail.ReadNewLines after the file vanished does not throw", () => t.ReadNewLines(new List<string>()));
                True("SessionTail.IsOpen becomes false when the file vanished", !t.IsOpen);
                Check("SessionTail.ReadNewLines when not open returns 0", () => t.ReadNewLines(new List<string>()) == 0);
            }
        }

        private static void TailOpenFailures(string dir)
        {
            string missing = Path.Combine(dir, "missing.jsonl");
            SessionTail t = null;
            NoThrow("SessionTail on a missing file does not throw", () => t = new SessionTail(missing, true));
            if (t != null)
            {
                True("SessionTail on a missing file: IsOpen false", !t.IsOpen);
                Eq("SessionTail on a missing file: Path kept", missing, t.Path);
                var got = new List<string>();
                Check("SessionTail on a missing file: ReadNewLines returns 0", () => t.ReadNewLines(got) == 0 && got.Count == 0);
                NoThrow("SessionTail on a missing file: Dispose does not throw", () => t.Dispose());
            }
            foreach (string bad in new[] { null, "", dir })
            {
                Check("SessionTail(" + Show(bad == dir ? "<a directory>" : bad) + "): no throw, IsOpen false, ReadNewLines 0", () =>
                {
                    using (var s = new SessionTail(bad, true)) return !s.IsOpen && s.ReadNewLines(new List<string>()) == 0;
                });
            }
        }

        private static void TailFromEnd(string dir)
        {
            string p = Path.Combine(dir, "late.jsonl");
            string h = Header("s_late", "assessed"), l1 = EventLine(0, "task_start", null), l2 = PoseLine(0.033, "hook", "liver");
            string l3 = EventLine(5, "drop", "grasper_R"), l4 = EventLine(6, "task_end", null);
            using (FileStream w = OpenWriter(p))
            {
                W(w, h + "\n" + l1 + "\n" + l2 + "\n");
                using (var t = new SessionTail(p, false))
                {
                    True("SessionTail fromStart false opens", t.IsOpen);
                    Eq("SessionTail fromStart false: first read returns only the header", h, ReadJoin(t));
                    W(w, l3 + "\n");
                    Eq("SessionTail fromStart false: then lines written after open", l3, ReadJoin(t));
                }
                using (var t2 = new SessionTail(p, false))
                {
                    W(w, l4 + "\n");
                    Eq("SessionTail fromStart false: first read = header + lines written after open (not the older lines)", h + "|" + l4, ReadJoin(t2));
                }
            }
        }

        private static void TailDispose(string dir)
        {
            string p = Path.Combine(dir, "dispose.jsonl");
            using (FileStream w = OpenWriter(p)) W(w, "{\"a\":1}\n");
            var t = new SessionTail(p, true);
            t.Dispose();
            NoThrow("SessionTail.Dispose twice does not throw", () => t.Dispose());
            Check("SessionTail.ReadNewLines after Dispose returns 0", () => t.ReadNewLines(new List<string>()) == 0);
            using (var u = new SessionTail(p, true))
                NoThrow("SessionTail.ReadNewLines(null) does not throw", () => u.ReadNewLines(null));
        }

        private static void TestTailIntegration()
        {
            string dir = TempDir();
            try
            {
                Group("tail replay peg", () => TailReplay(dir, PegSample, null, PegSummary));
                Group("tail replay chole", () => TailReplay(dir, CholeClipCut, Lookup(ManifestTissues(Manifest001)), ClipCutSummary));
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }

        // The sample file is copied into a temp file in random-size chunks (fixed seed) while a SessionTail reads
        // between chunks and feeds a CueEngine: the same path the Unity driver uses on a live session.
        private static void TailReplay(string dir, string rel, Func<string, string> tissueOf, string expected)
        {
            string name = Path.GetFileName(rel);
            byte[] bytes = File.ReadAllBytes(RepoFile(rel));
            var want = new List<string>();
            foreach (string l in ReadLines(rel)) if (l.Length > 0) want.Add(l);
            string p = Path.Combine(dir, name);
            var rng = new Random(20261205);
            var got = new List<string>();
            var engine = new CueEngine(FeedbackConfig.Defaults(), tissueOf);
            var cues = new List<CueRequest>();
            using (FileStream w = OpenWriter(p))
            using (var t = new SessionTail(p, true))
            {
                var batch = new List<string>();
                int off = 0;
                while (off < bytes.Length)
                {
                    int n = Math.Min(rng.Next(1, 4097), bytes.Length - off);
                    w.Write(bytes, off, n);
                    w.Flush();
                    off += n;
                    batch.Clear();
                    t.ReadNewLines(batch);
                    foreach (string l in batch) { got.Add(l); engine.Feed(l, cues); }
                }
            }
            bool same = got.Count == want.Count;
            int firstDiff = -1;
            for (int i = 0; same && i < want.Count; i++) if (got[i] != want[i]) { same = false; firstDiff = i; }
            True(name + " through SessionTail in random chunks: every line arrives once, in order, unchanged", same,
                "lines " + I(got.Count) + " of " + I(want.Count) + (firstDiff >= 0 ? ", first difference at line " + I(firstDiff) : ""));
            Eq(name + " through SessionTail + CueEngine: same cues as a direct replay", expected, engine.Summary());
        }

        private static FileStream OpenWriter(string path) { return new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read); }

        private static void W(FileStream fs, string s)
        {
            byte[] b = Utf8.GetBytes(s);
            fs.Write(b, 0, b.Length);
            fs.Flush();
        }

        private static string ReadJoin(SessionTail t)
        {
            var l = new List<string>();
            int n = t.ReadNewLines(l);
            string s = string.Join("|", l);
            return n == l.Count ? s : s + " <<returned " + I(n) + ", appended " + I(l.Count) + ">>";
        }

        private static string ShortJoin(List<string> l)
        {
            var p = new List<string>();
            foreach (string s in l) p.Add(s.Length > 40 ? s.Substring(0, 20) + "...(" + I(s.Length) + " chars)" : s);
            return string.Join("|", p);
        }

        private static string TempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "surgsim-feedback-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        // ---------------------------------------------------------------- config JSON builders

        private static string Cfg(string top) { return "{\"schema_version\":1" + (string.IsNullOrEmpty(top) ? "" : "," + top) + "}"; }

        // One cue named "x", mapped from the drop event.
        private static string OneCue(string cue) { return Cfg("\"cues\":{\"x\":" + cue + "},\"events\":{\"drop\":\"x\"}"); }

        // tone "" = the default ToneJ(), tone null = no tone.
        private static string CueJ(string cls = "\"coaching\"", string cooldown = "0.25", string tone = "", string rumble = null, string flash = null, string extra = null)
        {
            if (tone == "") tone = ToneJ();
            var sb = new StringBuilder("{");
            Kv(sb, "class", cls); Kv(sb, "cooldown_s", cooldown); Kv(sb, "tone", tone); Kv(sb, "rumble", rumble); Kv(sb, "flash", flash);
            return Close(sb, extra);
        }

        private static string ToneJ(string wave = "\"sine\"", string freq = "300", string fend = null, string dur = "0.1", string vol = "0.2", string att = "0.01",
            string rel = "0.02", string rep = null, string gap = null, string extra = null)
        {
            var sb = new StringBuilder("{");
            Kv(sb, "wave", wave); Kv(sb, "freq_hz", freq); Kv(sb, "freq_end_hz", fend); Kv(sb, "duration_s", dur); Kv(sb, "volume", vol);
            Kv(sb, "attack_s", att); Kv(sb, "release_s", rel); Kv(sb, "repeats", rep); Kv(sb, "gap_s", gap);
            return Close(sb, extra);
        }

        private static string RumbleJ(string amp = "0.3", string dur = "0.05", string hand = "\"tool\"", string extra = null)
        {
            var sb = new StringBuilder("{");
            Kv(sb, "amplitude", amp); Kv(sb, "duration_s", dur); Kv(sb, "hand", hand);
            return Close(sb, extra);
        }

        private static string FlashJ(string color = "[1,0,0,0.5]", string dur = "0.3", string extra = null)
        {
            var sb = new StringBuilder("{");
            Kv(sb, "color", color); Kv(sb, "duration_s", dur);
            return Close(sb, extra);
        }

        private static void Kv(StringBuilder sb, string key, string raw)
        {
            if (raw == null) return;
            if (sb.Length > 1) sb.Append(',');
            sb.Append('"').Append(key).Append("\":").Append(raw);
        }

        private static string Close(StringBuilder sb, string extra)
        {
            if (extra != null) { if (sb.Length > 1) sb.Append(','); sb.Append(extra); }
            return sb.Append('}').ToString();
        }

        private static CueSpec X(FeedbackConfig c)
        {
            CueSpec s;
            return c != null && c.Cues.TryGetValue("x", out s) ? s : null;
        }

        // Parse must report at least one problem; then optionally check one value after clamping / ignoring.
        private static FeedbackConfig Problem(string name, string json, Func<FeedbackConfig, string> get = null, string expected = null)
        {
            var p = new List<string>();
            FeedbackConfig c;
            try { c = FeedbackConfig.Parse(json, p); }
            catch (Exception ex) { Fail("Parse does not throw: " + name, Threw(ex)); return null; }
            True("Parse reports a problem: " + name, c != null && p.Count >= 1 && NoBlank(p), "json: " + json + "\nproblems: " + (p.Count == 0 ? "(none)" : string.Join(" | ", p)));
            if (get != null) EqF("Parse " + name + " -> " + expected, expected, () => get(c));
            return c;
        }

        private static FeedbackConfig Clean(string name, string json)
        {
            var p = new List<string>();
            FeedbackConfig c;
            try { c = FeedbackConfig.Parse(json, p); }
            catch (Exception ex) { Fail("Parse does not throw: " + name, Threw(ex)); return null; }
            True("Parse has zero problems: " + name, c != null && p.Count == 0, "json: " + json + "\nproblems: " + string.Join(" | ", p));
            return c;
        }

        private static string NameOf(CueSpec s) { return s == null ? "(null)" : s.Name; }

        // ---------------------------------------------------------------- telemetry line builders and files

        private static string Header(string sid, string mode)
        {
            return "{\"schema_version\":1,\"session_id\":\"" + sid + "\",\"user_id\":\"u_01\",\"task_id\":\"chole_cvs\",\"case_id\":\"case_001\",\"mode\":\"" + mode + "\"}";
        }

        private static string PoseLine(double t, string tool, string contact)
        {
            return "{\"t\":" + D(t) + ",\"tool\":\"" + tool + "\",\"pos\":[0.01,0.12,-0.03],\"rot\":[0,0,0,1],\"jaw\":0.5,\"contact\":" +
                   (contact == null ? "null" : "\"" + contact + "\"") + ",\"force\":null}";
        }

        private static string EventLine(double t, string evt, string tool)
        {
            return "{\"t\":" + D(t) + ",\"event\":\"" + evt + "\"" + (tool == null ? "" : ",\"tool\":\"" + tool + "\"") + "}";
        }

        private static string FindRepoRoot()
        {
            try
            {
                var d = new DirectoryInfo(AppContext.BaseDirectory);
                while (d != null && !File.Exists(Path.Combine(d.FullName, "AGENTS.md"))) d = d.Parent;
                return d == null ? null : d.FullName;
            }
            catch (Exception) { return null; }
        }

        private static string RepoFile(string rel) { return Path.Combine(_root ?? ".", rel.Replace('/', Path.DirectorySeparatorChar)); }

        private static List<string> ReadLines(string rel)
        {
            var lines = new List<string>();
            Stream s = File.OpenRead(RepoFile(rel));
            if (rel.EndsWith(".gz", StringComparison.Ordinal)) s = new GZipStream(s, CompressionMode.Decompress);
            using (var r = new StreamReader(s, Utf8))
            {
                string l;
                while ((l = r.ReadLine()) != null) lines.Add(l);
            }
            return lines;
        }

        // Tissues from the case manifest, read with System.Text.Json (independent of MiniJson).
        private static Dictionary<string, string> ManifestTissues(string rel)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(RepoFile(rel), Utf8)))
                foreach (JsonElement s in doc.RootElement.GetProperty("structures").EnumerateArray())
                    map[s.GetProperty("id").GetString()] = s.GetProperty("tissue").GetString();
            return map;
        }

        private static Func<string, string> Lookup(Dictionary<string, string> map)
        {
            return id => { string v; return id != null && map.TryGetValue(id, out v) ? v : null; };
        }

        // ---------------------------------------------------------------- MiniJson helpers

        private static object Json(string text, out bool ok, out string err)
        {
            object v;
            ok = MiniJson.TryParse(text, out v, out err);
            return v;
        }

        // 1 accepted, 0 rejected, -1 threw.
        private static int ParseResult(string s)
        {
            try { object v; string e; return MiniJson.TryParse(s, out v, out e) ? 1 : 0; }
            catch (Exception) { return -1; }
        }

        private static object G(Dictionary<string, object> o, string k)
        {
            object x;
            return o != null && o.TryGetValue(k, out x) ? x : null;
        }

        private static string Nest(string open, string close, int n, string inner)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < n; i++) sb.Append(open);
            sb.Append(inner);
            for (int i = 0; i < n; i++) sb.Append(close);
            return sb.ToString();
        }

        // ---------------------------------------------------------------- assertions and formatting

        private static void Pass(string name) { _passed++; Console.WriteLine("ok   " + name); }

        private static void Fail(string name, string detail)
        {
            _failed++;
            Console.WriteLine("FAIL " + name);
            if (string.IsNullOrEmpty(detail)) return;
            foreach (string l in detail.Split('\n')) Console.WriteLine("     " + (l.Length > 400 ? l.Substring(0, 400) + "..." : l));
        }

        private static void True(string name, bool cond) { if (cond) Pass(name); else Fail(name, null); }

        private static void True(string name, bool cond, string detail) { if (cond) Pass(name); else Fail(name, detail); }

        private static void Eq(string name, string expected, string actual)
        {
            if (string.Equals(expected, actual, StringComparison.Ordinal)) Pass(name);
            else Fail(name, "expected: " + Show(expected) + "\nactual:   " + Show(actual));
        }

        private static void EqI(string name, int expected, int actual) { Eq(name, I(expected), I(actual)); }

        private static void EqF(string name, string expected, Func<string> actual)
        {
            string a;
            try { a = actual(); }
            catch (Exception ex) { Fail(name, Threw(ex)); return; }
            Eq(name, expected, a);
        }

        private static void Near(string name, double expected, double actual, double tol)
        {
            if (Math.Abs(expected - actual) <= tol) Pass(name);
            else Fail(name, "expected: " + D(expected) + " (+- " + D(tol) + ")\nactual:   " + D(actual));
        }

        private static void Check(string name, Func<bool> cond)
        {
            bool ok;
            string detail = null;
            try { ok = cond(); }
            catch (Exception ex) { ok = false; detail = Threw(ex); }
            if (ok) Pass(name); else Fail(name, detail);
        }

        private static void NoThrow(string name, Action a)
        {
            try { a(); Pass(name); }
            catch (Exception ex) { Fail(name, Threw(ex)); }
        }

        private static void NoDiffs(string name, List<string> diffs)
        {
            if (diffs.Count == 0) { Pass(name); return; }
            var sb = new StringBuilder();
            for (int i = 0; i < diffs.Count && i < 30; i++) { if (i > 0) sb.Append('\n'); sb.Append(diffs[i]); }
            if (diffs.Count > 30) sb.Append("\n... ").Append(I(diffs.Count - 30)).Append(" more");
            Fail(name, sb.ToString());
        }

        private static void Group(string name, Action body)
        {
            try { body(); }
            catch (Exception ex) { Fail(name + " (group threw; its remaining checks were skipped)", Threw(ex)); }
        }

        private static string Threw(Exception ex)
        {
            string st = ex.StackTrace ?? "";
            int nl = st.IndexOf('\n');
            return "threw " + ex.GetType().Name + ": " + ex.Message + (st.Length > 0 ? "\n" + (nl < 0 ? st : st.Substring(0, nl)).Trim() : "");
        }

        private static void Num(List<string> d, string label, double expected, double actual)
        {
            if (!(expected == actual)) d.Add(label + ": expected " + D(expected) + ", got " + D(actual));
        }

        private static void Flag(List<string> d, string label, bool expected, bool actual)
        {
            if (expected != actual) d.Add(label + ": expected " + expected + ", got " + actual);
        }

        private static void Str(List<string> d, string label, string expected, string actual)
        {
            if (!string.Equals(expected, actual, StringComparison.Ordinal)) d.Add(label + ": expected " + Show(expected) + ", got " + Show(actual));
        }

        private static void DN(List<string> d, string label, double a, double b) { if (!(a == b)) d.Add(label + ": A " + D(a) + ", B " + D(b)); }
        private static void DB(List<string> d, string label, bool a, bool b) { if (a != b) d.Add(label + ": A " + a + ", B " + b); }
        private static void DS(List<string> d, string label, string a, string b) { if (!string.Equals(a, b, StringComparison.Ordinal)) d.Add(label + ": A " + Show(a) + ", B " + Show(b)); }

        private static string MapText(Dictionary<string, string> m)
        {
            var p = new List<string>();
            foreach (string k in SortedKeys(m)) p.Add(k + "=" + m[k]);
            return string.Join(",", p);
        }

        private static List<string> SortedKeys<T>(Dictionary<string, T> m)
        {
            var k = new List<string>(m.Keys);
            k.Sort(StringComparer.Ordinal);
            return k;
        }

        private static bool NoBlank(List<string> l) { foreach (string s in l) if (string.IsNullOrWhiteSpace(s)) return false; return true; }

        private static bool HasDigit(string s) { foreach (char ch in s) if (ch >= '0' && ch <= '9') return true; return false; }

        private static string D(double x) { return x.ToString("R", CultureInfo.InvariantCulture); }

        private static string Dn(double x) { return x == 0 ? "0" : D(x); } // never "-0"

        private static string I(int x) { return x.ToString(CultureInfo.InvariantCulture); }

        private static string Show(string s) { return s == null ? "(null)" : "\"" + s + "\""; }

        private static string TypeOf(object o) { return o == null ? "(null)" : o.GetType().Name; }

        private static string Esc(string s)
        {
            if (s == null) return "(null)";
            if (s.Length == 0) return "(empty)";
            var sb = new StringBuilder();
            foreach (char ch in s)
            {
                if (ch == '\n') sb.Append("\\n");
                else if (ch == '\r') sb.Append("\\r");
                else if (ch == '\t') sb.Append("\\t");
                else if (ch < 0x20) sb.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                else sb.Append(ch);
            }
            string r = sb.ToString();
            return r.Length > 70 ? r.Substring(0, 60) + "...(" + I(s.Length) + " chars)" : r;
        }
    }
}
