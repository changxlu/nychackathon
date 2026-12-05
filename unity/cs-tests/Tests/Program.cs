// Test runner for SurgSim.Core. No test framework, so it restores offline.
//   dotnet run                -> unit tests (line formats, Ids, SessionWriter, WsServer lifecycle, late join)
//   dotnet run -- serve PORT  -> WsServer driven over stdin/stdout by ../ws_test.py
// Every server here listens on a free port picked by the OS, never 8765.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using SurgSim.Core;

namespace SurgSim.Core.Tests
{
    internal static class Program
    {
        private static int _failed;
        private static int _passed;

        private static int Main(string[] args)
        {
            if (args.Length >= 2 && args[0] == "serve") return Serve(int.Parse(args[1], CultureInfo.InvariantCulture));

            // A comma-decimal culture would break naive number formatting.
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");

            TestIds();
            TestLines();
            TestSessionWriter();
            TestWsLifecycle();
            TestWsLateJoin();
            TestWsLateJoinRace();
            TestWsStalledClient();

            Console.WriteLine();
            Console.WriteLine("passed=" + _passed + " failed=" + _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static void Eq(string name, string expected, string actual)
        {
            if (string.Equals(expected, actual, StringComparison.Ordinal)) { _passed++; Console.WriteLine("ok   " + name); }
            else
            {
                _failed++;
                Console.WriteLine("FAIL " + name);
                Console.WriteLine("     expected: " + expected);
                Console.WriteLine("     actual:   " + actual);
            }
        }

        private static void True(string name, bool cond) { Eq(name, "True", cond.ToString()); }

        private static void TestIds()
        {
            Eq("tool grasper_L", "grasper_L", Ids.GrasperL);
            Eq("tool grasper_R", "grasper_R", Ids.GrasperR);
            Eq("tool scissors", "scissors", Ids.Scissors);
            Eq("tool clip_applier", "clip_applier", Ids.ClipApplier);
            Eq("tool hook", "hook", Ids.Hook);
            Eq("task peg", "fls_peg_transfer", Ids.FlsPegTransfer);
            Eq("task cut", "fls_pattern_cut", Ids.FlsPatternCut);
            Eq("task chole", "chole_cvs", Ids.CholeCvs);
            Eq("evt task_start", "task_start", Ids.TaskStart);
            Eq("evt task_end", "task_end", Ids.TaskEnd);
            Eq("evt drop", "drop", Ids.Drop);
            Eq("evt overlay_answer", "overlay_answer", Ids.OverlayAnswer);
            Eq("evt talk_start", "talk_start", Ids.TalkStart);
            Eq("evt talk_end", "talk_end", Ids.TalkEnd);
            Eq("StepComplete", "step_complete:transfer_out", Ids.StepComplete("transfer_out"));
            Eq("CriticalContact", "critical_contact:cystic_duct", Ids.CriticalContact("cystic_duct"));
            Eq("ClipPlaced", "clip_placed:cystic_artery", Ids.ClipPlaced("cystic_artery"));
            Eq("Cut", "cut:cystic_duct", Ids.Cut("cystic_duct"));

            foreach (string e in new[] { "task_start", "task_end", "drop", "overlay_answer", "talk_start", "talk_end",
                "step_complete:transfer_out", "critical_contact:cystic_duct", "clip_placed:cystic_duct", "cut:cystic_duct",
                "critical_contact:portal_vein_and_splenic_vein", "step_complete:divide_artery", "cut:t12_vertebra" })
                True("IsValidEvent(" + e + ")", Ids.IsValidEvent(e));
            foreach (string e in new[] { "", "task_started", "Task_Start", "step_complete:", "step_complete", "cut", "cut: x",
                "grab:liver", "critical_contact:cystic duct", "drop:peg", " drop",
                "cut:Cystic_duct", "cut:cystic_Duct", "step_complete:Transfer_out", "clip_placed:_duct", "cut:1duct" })
                True("!IsValidEvent(" + e + ")", !Ids.IsValidEvent(e));
            True("!IsValidEvent(null)", !Ids.IsValidEvent(null));

            // contracts/telemetry.schema.json: step names and structure IDs are ^[a-z][a-z0-9_]*$,
            // and the event pattern is anchored at both ends.
            foreach (string e in new[] { "step_complete:a", "step_complete:transfer_out", "step_complete:step_2",
                "step_complete:a__b_", "critical_contact:common_bile_duct", "clip_placed:cystic_artery", "cut:c1",
                "cut:vertebrae_l5", "step_complete:retract_gallbladder", "step_complete:critical_view" })
                True("IsValidEvent(" + e + ")", Ids.IsValidEvent(e));
            foreach (string e in new[] { "step_complete:Transfer_Out", "step_complete:transferOut", "cut:Liver", "cut:LIVER",
                "critical_contact:Cystic_duct", "clip_placed:cystic_Duct", "cut:_liver", "cut:1liver", "cut:9",
                "step_complete:_", "step_complete:2nd", "cut:liver ", "cut:liver\n", "cut:liver\r", "cut:liv\u00e9r",
                "cut:liver:x", "cut:cystic-duct", "cut:cystic.duct", "step_complete:a b", "task_start\n", "task_start ",
                "TASK_START", "talk_Start", "overlay_answer:q_014", "task_end:x", "Cut:liver", "CUT:liver",
                "step_complete:\u0430bc", "cut:\uff41bc", "critical_contact:", "clip_placed:", "cut:",
                "x step_complete:a", "step_complete:a\0" })
                True("!IsValidEvent(" + Printable(e) + ")", !Ids.IsValidEvent(e));

            foreach (string id in new[] { "liver", "gallbladder", "cystic_duct", "cystic_artery", "common_bile_duct",
                "a", "vertebrae_l5", "rib_left_12", "a_", "a__b" })
            {
                True("IsValidStructureId(" + id + ")", Ids.IsValidStructureId(id));
                True("IsValidStepName(" + id + ")", Ids.IsValidStepName(id));
                // The helpers and the event check are the same rule.
                True("event forms agree for " + id, Ids.IsValidEvent(Ids.StepComplete(id)) && Ids.IsValidEvent(Ids.CriticalContact(id))
                    && Ids.IsValidEvent(Ids.ClipPlaced(id)) && Ids.IsValidEvent(Ids.Cut(id)));
            }
            foreach (string id in new[] { "", "Liver", "cystic duct", "cystic-duct", "_liver", "1liver", "liver\n", " liver",
                "liv\u00e9r", "cut:liver", "LIVER", "liver.glb" })
            {
                True("!IsValidStructureId(" + Printable(id) + ")", !Ids.IsValidStructureId(id));
                True("!IsValidStepName(" + Printable(id) + ")", !Ids.IsValidStepName(id));
                True("event forms agree (invalid) for " + Printable(id), !Ids.IsValidEvent(Ids.StepComplete(id))
                    && !Ids.IsValidEvent(Ids.CriticalContact(id)) && !Ids.IsValidEvent(Ids.ClipPlaced(id)) && !Ids.IsValidEvent(Ids.Cut(id)));
            }
            True("!IsValidStructureId(null)", !Ids.IsValidStructureId(null));
            True("!IsValidStepName(null)", !Ids.IsValidStepName(null));

            // Tool IDs: exactly the nine strings of the schema's tool_id enum.
            foreach (string t in new[] { "grasper_L", "grasper_R", "scissors", "clip_applier", "hook",
                "liver_retractor", "retrieval_bag", "suction_irrigator", "scope" })
                True("IsValidTool(" + t + ")", Ids.IsValidTool(t));
            foreach (string t in new[] { "", "grasper_l", "grasper_r", "Grasper_L", "GRASPER_L", "grasper", "grasper_L ", " hook",
                "hook\n", "Hook", "scissor", "clip_applier_L", "clipapplier", "needle_driver", "grasper_L\0",
                "Scope", "scope ", "liver_retractor_L", "suction", "retrieval bag", "needle_driver_L", "stapler" })
                True("!IsValidTool(" + Printable(t) + ")", !Ids.IsValidTool(t));
            True("!IsValidTool(null)", !Ids.IsValidTool(null));

            // Same strings, same verdicts as the schema's own regular expressions (ECMA "$": end of input only).
            var eventPattern = new System.Text.RegularExpressions.Regex(
                "^(task_start|task_end|drop|overlay_answer|talk_start|talk_end|step_complete:[a-z][a-z0-9_]*|(critical_contact|clip_placed|cut):[a-z][a-z0-9_]*)\\z",
                System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            var idPattern = new System.Text.RegularExpressions.Regex("^[a-z][a-z0-9_]*\\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            string[] prefixes = { "", "task_start", "task_end", "drop", "overlay_answer", "talk_start", "talk_end",
                "step_complete", "critical_contact", "clip_placed", "cut", "grab", "Cut" };
            string[] seps = { "", ":", "::", " :", ": " };
            string[] tails = { "", "a", "z", "A", "Z", "0", "9", "_", "a0", "a_", "aA", "a b", "a-b", "a:b", "ab_c9", "_a", "0a",
                "a\n", "\na", "a\r", "\u00e9", "a\u00e9", "\u0131", "\u212a", "liver", "cystic_duct", "transfer_out" };
            int disagree = 0;
            string firstDisagree = "";
            foreach (string pre in prefixes)
                foreach (string sep in seps)
                    foreach (string tail in tails)
                    {
                        string e = pre + sep + tail;
                        if (Ids.IsValidEvent(e) != eventPattern.IsMatch(e)) { disagree++; if (firstDisagree == "") firstDisagree = Printable(e); }
                    }
            foreach (string tail in tails)
            {
                if (Ids.IsValidStructureId(tail) != idPattern.IsMatch(tail)) { disagree++; if (firstDisagree == "") firstDisagree = "id " + Printable(tail); }
                if (Ids.IsValidStepName(tail) != idPattern.IsMatch(tail)) { disagree++; if (firstDisagree == "") firstDisagree = "step " + Printable(tail); }
            }
            Eq("Ids checks agree with the schema patterns on " +
                (prefixes.Length * seps.Length * tails.Length + 2 * tails.Length).ToString(CultureInfo.InvariantCulture) + " generated strings",
                "0 ", disagree.ToString(CultureInfo.InvariantCulture) + " " + firstDisagree);
        }

        // Test names go to a one-line-per-test log: show control and non-ASCII characters as escapes.
        private static string Printable(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s)
            {
                if (c < 0x20 || c > 0x7E) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else sb.Append(c);
            }
            return sb.ToString();
        }

        private static void TestLines()
        {
            // Byte-for-byte against the examples in AGENTS.md section 3.
            Eq("Header contract example",
                "{\"schema_version\":1,\"session_id\":\"s_0001\",\"user_id\":\"u_01\",\"task_id\":\"chole_cvs\",\"case_id\":\"case_001\",\"mode\":\"practice\"}",
                TelemetryLines.Header("s_0001", "u_01", "chole_cvs", "case_001", "practice"));
            Eq("Pose contract example",
                "{\"t\":12.34,\"tool\":\"grasper_L\",\"pos\":[0.01,0.12,-0.03],\"rot\":[0,0,0,1],\"jaw\":0.8,\"contact\":\"gallbladder\",\"force\":1.2}",
                TelemetryLines.Pose(12.34, "grasper_L", 0.01, 0.12, -0.03, 0, 0, 0, 1, 0.8, "gallbladder", 1.2));
            Eq("Pose null contact and force",
                "{\"t\":0,\"tool\":\"hook\",\"pos\":[0,0,0],\"rot\":[0,0,0,1],\"jaw\":0,\"contact\":null,\"force\":null}",
                TelemetryLines.Pose(0, "hook", 0, 0, 0, 0, 0, 0, 1, 0, null, null));
            Eq("Pose rounding (t 3dp, pos 4dp, rot 4dp), float noise, negative zero",
                "{\"t\":1.235,\"tool\":\"scissors\",\"pos\":[0.1235,-0.1235,0],\"rot\":[0.7071,0,-0.7071,0.0001],\"jaw\":0.3333,\"contact\":null,\"force\":null}",
                TelemetryLines.Pose(1.23456, "scissors", 0.123456, -0.123456, -0.00001, 0.70710678, -0.0, -0.70710678, 0.00005001,
                    1.0 / 3.0, null, null));
            Eq("Pose NaN/Infinity never emitted",
                "{\"t\":0,\"tool\":\"hook\",\"pos\":[0,0,0],\"rot\":[0,0,0,1],\"jaw\":0,\"contact\":null,\"force\":null}",
                TelemetryLines.Pose(double.NaN, "hook", double.PositiveInfinity, double.NegativeInfinity, double.NaN, 0, 0, 0, 1,
                    double.NaN, null, double.NaN));
            Eq("Pose large and tiny values stay fixed-point",
                "{\"t\":123456.789,\"tool\":\"hook\",\"pos\":[1000000,0,-12.5],\"rot\":[0,0,0,1],\"jaw\":1,\"contact\":null,\"force\":0.5}",
                TelemetryLines.Pose(123456.789, "hook", 1e6, 1e-9, -12.5, 0, 0, 0, 1, 1, null, 0.5));
            Eq("Pose from float inputs (Unity passes floats widened to double)",
                "{\"t\":12.34,\"tool\":\"grasper_R\",\"pos\":[0.01,0.12,-0.03],\"rot\":[0,0,0,1],\"jaw\":0.8,\"contact\":null,\"force\":null}",
                TelemetryLines.Pose(12.34f, "grasper_R", 0.01f, 0.12f, -0.03f, 0f, 0f, 0f, 1f, 0.8f, null, null));

            // The contract example prints "t":12.40; the numeric value is the same, the trailing zero is not kept.
            Eq("Event with tool",
                "{\"t\":12.4,\"event\":\"critical_contact:cystic_duct\",\"tool\":\"hook\"}",
                TelemetryLines.Event(12.40, Ids.CriticalContact("cystic_duct"), "hook"));
            Eq("Event without tool",
                "{\"t\":40,\"event\":\"talk_start\"}",
                TelemetryLines.Event(40.0, Ids.TalkStart, null));
            Eq("Event t=0",
                "{\"t\":0,\"event\":\"task_start\"}",
                TelemetryLines.Event(0, Ids.TaskStart, null));
            Eq("OverlayAnswer contract example",
                "{\"t\":31.2,\"event\":\"overlay_answer\",\"id\":\"q_014\",\"choice\":0}",
                TelemetryLines.OverlayAnswer(31.2, "q_014", 0));
            Eq("OverlayAnswer negative choice",
                "{\"t\":31.2,\"event\":\"overlay_answer\",\"id\":\"q_014\",\"choice\":-1}",
                TelemetryLines.OverlayAnswer(31.2, "q_014", -1));

            Eq("String escaping",
                "{\"schema_version\":1,\"session_id\":\"a\\\"b\\\\c\",\"user_id\":\"l1\\nl2\\r\\t\",\"task_id\":\"\\u0001\\u001f\\u2028\",\"case_id\":\"\u00e9\u6f22\U0001F600\",\"mode\":null}",
                TelemetryLines.Header("a\"b\\c", "l1\nl2\r\t", "\u0001\u001f\u2028", "\u00e9\u6f22\U0001F600", null));
            Eq("Lone surrogate escaped",
                "{\"t\":1,\"event\":\"x\\ud83dy\"}",
                TelemetryLines.Event(1, "x\ud83dy", null));
        }

        private static void TestSessionWriter()
        {
            string dir = Path.Combine(Path.GetTempPath(), "surgsim-tests-" + Guid.NewGuid().ToString("N"), "nested", "sessions");
            try
            {
                string path;
                using (var w = new SessionWriter(dir, "s_0001"))
                {
                    path = w.Path;
                    Eq("SessionWriter.Path", Path.Combine(dir, "s_0001.jsonl"), path);
                    True("SessionWriter creates nested dir and file", File.Exists(path));
                    w.WriteLine(TelemetryLines.Header("s_0001", "u_01", "chole_cvs", "case_001", "practice"));

                    // Flushed per line: readable by another handle while still open.
                    string soFar;
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (var sr = new StreamReader(fs)) soFar = sr.ReadToEnd();
                    Eq("SessionWriter flushes each line",
                        "{\"schema_version\":1,\"session_id\":\"s_0001\",\"user_id\":\"u_01\",\"task_id\":\"chole_cvs\",\"case_id\":\"case_001\",\"mode\":\"practice\"}\n",
                        soFar);

                    w.WriteLine("{\"x\":\"\u00e9\u6f22\"}");

                    const int threads = 8, perThread = 500;
                    var ts = new List<Thread>();
                    for (int i = 0; i < threads; i++)
                    {
                        int id = i;
                        var th = new Thread(() =>
                        {
                            for (int j = 0; j < perThread; j++)
                                w.WriteLine(TelemetryLines.Pose(j, "hook", id, j, 0, 0, 0, 0, 1, 0, null, null));
                        });
                        ts.Add(th);
                        th.Start();
                    }
                    foreach (var th in ts) th.Join();
                }

                byte[] bytes = File.ReadAllBytes(path);
                True("SessionWriter no BOM", !(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF));
                True("SessionWriter first byte is {", bytes[0] == (byte)'{');
                True("SessionWriter ends with LF, no CR", bytes[bytes.Length - 1] == 10 && Array.IndexOf(bytes, (byte)13) < 0);
                string text = new UTF8Encoding(false, true).GetString(bytes);
                string[] lines = text.Split('\n');
                Eq("SessionWriter line count (2 + 8*500, plus trailing empty)", "4003", lines.Length.ToString(CultureInfo.InvariantCulture));
                Eq("SessionWriter UTF-8 line", "{\"x\":\"\u00e9\u6f22\"}", lines[1]);
                bool allWhole = true;
                for (int i = 2; i < lines.Length - 1; i++)
                    if (!lines[i].StartsWith("{\"t\":", StringComparison.Ordinal) || !lines[i].EndsWith("\"force\":null}", StringComparison.Ordinal)) allWhole = false;
                True("SessionWriter concurrent lines not interleaved", allWhole);

                var w2 = new SessionWriter(dir, "s_0002");
                w2.Dispose();
                w2.Dispose();
                w2.WriteLine("ignored");
                Eq("SessionWriter WriteLine after Dispose is a no-op", "0", new FileInfo(w2.Path).Length.ToString(CultureInfo.InvariantCulture));

                bool threw = false;
                try { new SessionWriter(dir, "../evil").Dispose(); } catch (ArgumentException) { threw = true; }
                True("SessionWriter rejects path separators in sessionId", threw);
            }
            finally
            {
                try { Directory.Delete(Path.GetDirectoryName(Path.GetDirectoryName(dir)), true); } catch (Exception) { }
            }
        }

        private static void TestWsLifecycle()
        {
            int port = FreePort();
            var s = new WsServer(port);
            s.Broadcast("before start"); // must not throw
            s.Start();
            s.Start();                   // idempotent
            Eq("WsServer ClientCount with no clients", "0", s.ClientCount.ToString(CultureInfo.InvariantCulture));
            s.Broadcast("no clients");
            string m;
            True("WsServer TryDequeue empty", !s.TryDequeue(out m) && m == null);

            bool inUse = false;
            var dup = new WsServer(port);
            try { dup.Start(); } catch (System.Net.Sockets.SocketException) { inUse = true; }
            dup.Dispose();
            True("WsServer second server on same port throws SocketException", inUse);

            // One live client at Dispose time, then rebind immediately.
            using (var c = new System.Net.Sockets.TcpClient())
            {
                c.Connect(System.Net.IPAddress.Loopback, port);
                byte[] req = Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\nHost: x\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n" +
                    "Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\nSec-WebSocket-Version: 13\r\n\r\n");
                c.GetStream().Write(req, 0, req.Length);
                var rb = new byte[1024];
                int rn = c.GetStream().Read(rb, 0, rb.Length);
                string resp = Encoding.ASCII.GetString(rb, 0, rn);
                // Accept value for this key is the worked example in RFC 6455 section 1.3.
                True("WsServer handshake 101 + RFC 6455 sample accept key",
                    resp.StartsWith("HTTP/1.1 101", StringComparison.Ordinal) && resp.Contains("Sec-WebSocket-Accept: s3pPLMBiTxaQ9kYGzzhZRbK+xOo=\r\n"));
                for (int i = 0; i < 100 && s.ClientCount != 1; i++) Thread.Sleep(10);
                Eq("WsServer ClientCount after handshake", "1", s.ClientCount.ToString(CultureInfo.InvariantCulture));
                s.Dispose();
                s.Dispose();
                c.ReceiveTimeout = 3000;
                rn = c.GetStream().Read(rb, 0, rb.Length);
                True("WsServer Dispose sends close frame 1001", rn == 4 && rb[0] == 0x88 && rb[1] == 2 && rb[2] == 0x03 && rb[3] == 0xE9);
            }
            s.Broadcast("after dispose"); // must not throw

            var again = new WsServer(port);
            again.Start();
            again.Dispose();
            True("WsServer port can be rebound after Dispose", true);
        }

        // Test-side WebSocket client. Unlike RawWsClient it reads the HTTP reply exactly up to the blank
        // line: with a session open, the server sends the header frame right behind the 101 and both can
        // arrive in one TCP segment. Server frames are unmasked. Text frames only.
        private sealed class WsTextClient : IDisposable
        {
            private readonly System.Net.Sockets.TcpClient _tcp;
            private readonly System.Net.Sockets.NetworkStream _stream;
            private readonly byte[] _buf = new byte[1 << 16];
            private int _pos;
            private int _len;

            /// <summary>True once the server sent a close frame or closed the connection.</summary>
            public bool Closed { get; private set; }

            public WsTextClient(int port)
            {
                _tcp = new System.Net.Sockets.TcpClient();
                _tcp.NoDelay = true;
                _tcp.Connect(System.Net.IPAddress.Loopback, port);
                _stream = _tcp.GetStream();
                byte[] req = Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\nHost: x\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n" +
                    "Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\nSec-WebSocket-Version: 13\r\n\r\n");
                _stream.Write(req, 0, req.Length);
                var head = new StringBuilder();
                while (head.Length < 4 || head.ToString(head.Length - 4, 4) != "\r\n\r\n")
                {
                    int b = NextByte(5000);
                    if (b < 0 || head.Length > 4096) { Dispose(); throw new InvalidOperationException("no handshake reply"); }
                    head.Append((char)b);
                }
                if (!head.ToString().StartsWith("HTTP/1.1 101", StringComparison.Ordinal))
                {
                    Dispose();
                    throw new InvalidOperationException("handshake refused");
                }
            }

            // -1 when the connection ended or nothing arrived within timeoutMs.
            private int NextByte(int timeoutMs)
            {
                if (_pos == _len)
                {
                    if (!_tcp.Client.Poll(timeoutMs * 1000, System.Net.Sockets.SelectMode.SelectRead)) return -1;
                    int n;
                    try { n = _stream.Read(_buf, 0, _buf.Length); }
                    catch (IOException) { n = 0; }
                    if (n <= 0) { Closed = true; return -1; }
                    _pos = 0;
                    _len = n;
                }
                return _buf[_pos++];
            }

            /// <summary>True when a byte is waiting or arrives within timeoutMs (a closed connection counts too).</summary>
            public bool AnythingWithin(int timeoutMs)
            {
                return _pos < _len || _tcp.Client.Poll(timeoutMs * 1000, System.Net.Sockets.SelectMode.SelectRead);
            }

            /// <summary>Next text frame, or null: close frame, connection ended, or nothing within timeoutMs.</summary>
            public string Read(int timeoutMs = 5000)
            {
                while (true)
                {
                    int b0 = NextByte(timeoutMs);
                    if (b0 < 0) return null;
                    int b1 = NextByte(timeoutMs);
                    if (b1 < 0) return null;
                    if ((b1 & 0x80) != 0) throw new InvalidOperationException("server frame is masked");
                    long len = b1 & 0x7F;
                    int extra = len == 126 ? 2 : (len == 127 ? 8 : 0);
                    if (extra > 0)
                    {
                        len = 0;
                        for (int i = 0; i < extra; i++)
                        {
                            int b = NextByte(timeoutMs);
                            if (b < 0) return null;
                            len = (len << 8) | (uint)b;
                        }
                    }
                    var payload = new byte[len];
                    for (int i = 0; i < payload.Length; i++)
                    {
                        int b = NextByte(timeoutMs);
                        if (b < 0) return null;
                        payload[i] = (byte)b;
                    }
                    int opcode = b0 & 0x0F;
                    if (opcode == 0x8) { Closed = true; return null; }
                    if (opcode == 0x1 && (b0 & 0x80) != 0) return new UTF8Encoding(false, true).GetString(payload);
                    if (opcode == 0x9 || opcode == 0xA) continue;
                    throw new InvalidOperationException("unexpected frame, first byte 0x" + b0.ToString("x2", CultureInfo.InvariantCulture));
                }
            }

            public void Dispose()
            {
                try { _tcp.Close(); } catch (Exception) { }
            }
        }

        private static bool WaitClients(WsServer s, int n)
        {
            for (int i = 0; i < 500 && s.ClientCount != n; i++) Thread.Sleep(10);
            return s.ClientCount == n;
        }

        // Late join, step by step on one thread: who gets the header, when, and how often.
        private static void TestWsLateJoin()
        {
            const string h1 = "{\"schema_version\":1,\"session_id\":\"s_a\",\"user_id\":\"u_01\",\"task_id\":\"fls_peg_transfer\",\"case_id\":\"case_000\",\"mode\":\"practice\"}";
            const string h2 = "{\"schema_version\":1,\"session_id\":\"s_b\",\"user_id\":\"u_01\",\"task_id\":\"chole_cvs\",\"case_id\":\"case_001\",\"mode\":\"assessed\"}";
            const string start = "{\"t\":0,\"event\":\"task_start\"}";
            const string pose = "{\"t\":1.5,\"tool\":\"grasper_L\",\"pos\":[0,0,0],\"rot\":[0,0,0,1],\"jaw\":1,\"contact\":null,\"force\":null}";
            const string end = "{\"t\":2,\"event\":\"task_end\"}";

            int port = FreePort();
            var s = new WsServer(port);
            var open = new List<WsTextClient>();
            try
            {
                // A session opened before Start() is remembered.
                s.BeginSession("early");
                Eq("late join: SessionHeader after BeginSession before Start", "early", s.SessionHeader);
                s.EndSession();
                True("late join: SessionHeader is null after EndSession", s.SessionHeader == null);
                s.Start();

                // 1. Connected before the task: nothing until it begins, then the header once.
                var before = new WsTextClient(port); open.Add(before);
                True("late join: client registered", WaitClients(s, 1));
                True("late join: a client connected before any session receives nothing", !before.AnythingWithin(250));
                s.BeginSession(h1);
                Eq("late join: SessionHeader while the session is open", h1, s.SessionHeader);
                s.Broadcast(start);
                Eq("late join: client connected before the task gets the header when it begins", h1, before.Read());
                Eq("late join: ... then task_start (header was sent once)", start, before.Read());

                // 2. Connected mid-task: header first, no replay of earlier lines, then live lines.
                var mid = new WsTextClient(port); open.Add(mid);
                Eq("late join: first frame of a client that connects mid-session is the header", h1, mid.Read());
                True("late join: earlier lines (task_start) are not replayed", !mid.AnythingWithin(250));
                True("late join: mid-session client registered", WaitClients(s, 2));
                s.Broadcast(pose);
                Eq("late join: mid-session client gets the next live line", pose, mid.Read());
                Eq("late join: early client gets the same line, no second header", pose, before.Read());

                // 3. End: final line to both, nothing for a client that connects afterwards.
                s.EndSession(end);
                True("late join: SessionHeader is null after the session ended", s.SessionHeader == null);
                Eq("late join: task_end reaches the early client", end, before.Read());
                Eq("late join: task_end reaches the mid-session client", end, mid.Read());
                var after = new WsTextClient(port); open.Add(after);
                True("late join: client after the end registered", WaitClients(s, 3));
                True("late join: a client that connects after task_end receives nothing", !after.AnythingWithin(300));

                // 4. Next task: everyone connected gets the new header exactly once, old header never again.
                s.BeginSession(h2);
                s.Broadcast(start);
                foreach (var c in open)
                {
                    Eq("late join: next session's header", h2, c.Read());
                    Eq("late join: ... followed directly by its first line", start, c.Read());
                }

                // 5. Abort: no final line. A new client gets nothing, the others nothing more.
                s.EndSession();
                var afterAbort = new WsTextClient(port); open.Add(afterAbort);
                True("late join: client after the abort registered", WaitClients(s, 4));
                True("late join: a client that connects after an abort receives nothing", !afterAbort.AnythingWithin(300));
                True("late join: an abort sends nothing to the connected clients", !before.AnythingWithin(50) && !mid.AnythingWithin(50));
                s.EndSession();          // second end is a no-op
                s.EndSession("stray");    // a final line with no session open is still delivered, like Broadcast
                Eq("late join: EndSession(line) with no session open delivers the line", "stray", afterAbort.Read());
                foreach (var c in open) if (c != afterAbort) c.Read();

                // 6. Plain Broadcast outside a session still works and carries no header.
                s.Broadcast("plain");
                Eq("late join: Broadcast with no session open is delivered as is", "plain", afterAbort.Read());
                foreach (var c in open) if (c != afterAbort) c.Read();

                // 7. A session begun while another is open replaces it.
                s.BeginSession(h1);
                s.BeginSession(h2);
                Eq("late join: replaced session, connected client sees the first header", h1, before.Read());
                Eq("late join: ... then the second", h2, before.Read());
                var replaced = new WsTextClient(port);
                Eq("late join: a new client gets only the current header", h2, replaced.Read());
                True("late join: ... and nothing else", !replaced.AnythingWithin(250));
                replaced.Dispose();

                // 8. Dispose forgets the session and nothing throws afterwards.
                s.Dispose();
                True("late join: SessionHeader is null after Dispose", s.SessionHeader == null);
                s.BeginSession(h1);
                s.EndSession(end);
                True("late join: BeginSession after Dispose is ignored", s.SessionHeader == null);
                string rest;
                while ((rest = after.Read(3000)) != null) { }
                True("late join: Dispose closes the clients", after.Closed);
            }
            catch (Exception e)
            {
                True("late join: no exception (" + e.GetType().Name + ": " + e.Message + ")", false);
            }
            finally
            {
                foreach (var c in open) c.Dispose();
                s.Dispose();
            }
        }

        // What one client saw, checked against what the broadcaster below sends:
        //   H|k            header of session k
        //   L|k|i          line i of session k, i = 0 .. lines-1
        //   E|k            final line, sent for even k only (odd sessions end like an abort)
        // Returns null when the view is one a correct server can produce, else what is wrong.
        private static string CheckLateJoinView(List<string> frames, int lines, out bool joinedMidStream, out bool crossedSessions)
        {
            joinedMidStream = false;
            crossedSessions = false;
            int session = -1;
            int lastLine = -1;       // index of the last line seen in this session, -1 = none yet
            bool ended = false;      // E|session seen
            bool joinedHere = false; // this session's header was the client's first frame
            for (int n = 0; n < frames.Count; n++)
            {
                string[] p = frames[n].Split('|');
                string where = "frame " + n.ToString(CultureInfo.InvariantCulture) + " '" + frames[n] + "': ";
                if (n == 0)
                {
                    if (p[0] != "H" || p.Length != 2) return where + "first frame is not a header";
                    session = int.Parse(p[1], CultureInfo.InvariantCulture);
                    joinedHere = true;
                    continue;
                }
                // The session is complete from this client's side when it saw the last line, or when it
                // joined after the last line was already out.
                bool complete = lastLine == lines - 1 || (lastLine == -1 && joinedHere);
                if (p[0] == "L" && p.Length == 3)
                {
                    int k = int.Parse(p[1], CultureInfo.InvariantCulture);
                    int i = int.Parse(p[2], CultureInfo.InvariantCulture);
                    if (k != session) return where + "line of session " + k + " inside session " + session + " (before its header?)";
                    if (ended) return where + "line after the final line";
                    if (lastLine >= 0 && i != lastLine + 1) return where + "expected line " + (lastLine + 1) + (i <= lastLine ? " (delivered twice)" : " (line lost)");
                    if (lastLine < 0 && !joinedHere && i != 0) return where + "client was connected when the session began but its first line is not 0 (line lost)";
                    if (lastLine < 0 && i > 0) joinedMidStream = true;
                    lastLine = i;
                }
                else if (p[0] == "E" && p.Length == 2)
                {
                    int k = int.Parse(p[1], CultureInfo.InvariantCulture);
                    if (k != session) return where + "final line of another session";
                    if ((k & 1) != 0) return where + "odd sessions have no final line";
                    if (ended) return where + "final line twice";
                    if (!complete) return where + "final line before line " + (lines - 1) + " (line lost)";
                    ended = true;
                }
                else if (p[0] == "H" && p.Length == 2)
                {
                    int k = int.Parse(p[1], CultureInfo.InvariantCulture);
                    if (k == session) return where + "header twice";
                    if (k != session + 1) return where + "expected the header of session " + (session + 1) + " (header lost)";
                    if (!complete) return where + "next session began before line " + (lines - 1) + " arrived (line lost)";
                    if ((session & 1) == 0 && !ended) return where + "final line of session " + session + " lost";
                    session = k;
                    lastLine = -1;
                    ended = false;
                    joinedHere = false;
                    crossedSessions = true;
                }
                else return where + "not a frame the broadcaster sent";
            }
            return null;
        }

        private static void SpinMicroseconds(int us)
        {
            long until = System.Diagnostics.Stopwatch.GetTimestamp() + us * System.Diagnostics.Stopwatch.Frequency / 1000000;
            while (System.Diagnostics.Stopwatch.GetTimestamp() < until) { }
        }

        // The race itself: one thread runs sessions back to back (as Unity's main thread does), while other
        // threads keep connecting at arbitrary moments, read a while, and hang up without a close frame.
        // Every client must see: header first, then consecutive lines with none missing and none repeated.
        private static void TestWsLateJoinRace()
        {
            const int lines = 200;
            const int runMs = 2500;
            const int connectors = 4;
            int port = FreePort();
            var s = new WsServer(port);
            s.Start();
            int done = 0;
            int sessions = 0;
            var gate = new object();
            int clients = 0, withFrames = 0, midStream = 0, crossed = 0, connectErrors = 0;
            string firstError = null;
            try
            {
                var broadcaster = new Thread(() =>
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    int k = 0;
                    while (sw.ElapsedMilliseconds < runMs)
                    {
                        string ks = k.ToString(CultureInfo.InvariantCulture);
                        s.BeginSession("H|" + ks);
                        for (int i = 0; i < lines; i++)
                        {
                            s.Broadcast("L|" + ks + "|" + i.ToString(CultureInfo.InvariantCulture));
                            SpinMicroseconds(10);
                        }
                        if ((k & 1) == 0) s.EndSession("E|" + ks); else s.EndSession();
                        k++;
                        Thread.Sleep(1); // no session open: clients that connect now get nothing yet
                    }
                    Volatile.Write(ref sessions, k);
                    Volatile.Write(ref done, 1);
                });
                broadcaster.IsBackground = true;

                var threads = new List<Thread>();
                for (int j = 0; j < connectors; j++)
                {
                    int seed = 1234 + j;
                    var th = new Thread(() =>
                    {
                        var rng = new Random(seed);
                        while (Volatile.Read(ref done) == 0)
                        {
                            var frames = new List<string>();
                            string err = null;
                            bool mid = false, cross = false;
                            try
                            {
                                using (var c = new WsTextClient(port))
                                {
                                    int take = rng.Next(1, 700); // up to about three sessions
                                    while (frames.Count < take)
                                    {
                                        string f = c.Read(300);  // 300 ms of silence: the broadcaster has finished
                                        if (f == null) break;
                                        frames.Add(f);
                                    }
                                }
                                err = CheckLateJoinView(frames, lines, out mid, out cross);
                            }
                            catch (InvalidOperationException e) { err = "client: " + e.Message; }
                            catch (FormatException e) { err = "client: " + e.Message; }
                            catch (Exception) { lock (gate) connectErrors++; continue; }
                            lock (gate)
                            {
                                clients++;
                                if (frames.Count > 0) withFrames++;
                                if (mid) midStream++;
                                if (cross) crossed++;
                                if (err != null && firstError == null) firstError = err;
                            }
                        }
                    });
                    th.IsBackground = true;
                    threads.Add(th);
                }

                broadcaster.Start();
                foreach (var th in threads) th.Start();
                bool finished = broadcaster.Join(runMs + 20000);
                foreach (var th in threads) finished &= th.Join(20000);

                string counts = clients.ToString(CultureInfo.InvariantCulture) + " clients, " +
                    Volatile.Read(ref sessions).ToString(CultureInfo.InvariantCulture) + " sessions, " +
                    midStream.ToString(CultureInfo.InvariantCulture) + " joined between two lines, " +
                    crossed.ToString(CultureInfo.InvariantCulture) + " stayed across a session change";
                True("late join race: all threads finished", finished);
                Eq("late join race: every client saw header first, then consecutive lines, nothing lost or repeated (" + counts + ")",
                    "", firstError ?? "");
                Eq("late join race: no client failed to connect", "0", connectErrors.ToString(CultureInfo.InvariantCulture));
                True("late join race: enough clients to mean something (" + withFrames.ToString(CultureInfo.InvariantCulture) + " received frames)", withFrames >= 20);
                True("late join race: some clients joined between two lines of a session", midStream >= 5);
                True("late join race: some clients stayed connected from one session into the next", crossed >= 5);
            }
            finally
            {
                Volatile.Write(ref done, 1);
                s.Dispose();
            }
        }

        private static System.Net.Sockets.TcpClient RawWsClient(int port)
        {
            var c = new System.Net.Sockets.TcpClient();
            c.Connect(System.Net.IPAddress.Loopback, port);
            byte[] req = Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\nHost: x\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n" +
                "Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\nSec-WebSocket-Version: 13\r\n\r\n");
            c.GetStream().Write(req, 0, req.Length);
            var rb = new byte[1024];
            int rn = c.GetStream().Read(rb, 0, rb.Length);
            if (!Encoding.ASCII.GetString(rb, 0, rn).StartsWith("HTTP/1.1 101", StringComparison.Ordinal))
                throw new InvalidOperationException("handshake refused");
            return c;
        }

        // Broadcast and Dispose are called from Unity's main thread. A client that stops reading (a paused
        // debugger, a frozen browser tab) must never make either of them wait.
        private static void TestWsStalledClient()
        {
            // 1. Stalled client, backlog under the per-client queue limit: stays attached, nothing blocks.
            int port = FreePort();
            var s = new WsServer(port);
            s.Start();
            var stalled = RawWsClient(port); // completes the handshake, then never reads
            try
            {
                for (int i = 0; i < 200 && s.ClientCount != 1; i++) Thread.Sleep(10);
                string line = new string('x', 8 * 1024);
                long worstTicks = 0;
                for (int i = 0; i < 3000; i++) // 24 MB: far more than the socket buffers hold, so the writer thread blocks
                {
                    long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                    s.Broadcast(line);
                    long dt = System.Diagnostics.Stopwatch.GetTimestamp() - t0;
                    if (dt > worstTicks) worstTicks = dt;
                }
                long worstMs = worstTicks * 1000 / System.Diagnostics.Stopwatch.Frequency;
                True("WsServer Broadcast never blocks on a stalled client (worst call " + worstMs.ToString(CultureInfo.InvariantCulture) + " ms)", worstMs < 250);
                Eq("WsServer stalled client under the queue limit stays attached", "1", s.ClientCount.ToString(CultureInfo.InvariantCulture));

                var sw = System.Diagnostics.Stopwatch.StartNew();
                s.Dispose();
                long disposeMs = sw.ElapsedMilliseconds;
                True("WsServer Dispose does not wait for a stalled client (" + disposeMs.ToString(CultureInfo.InvariantCulture) + " ms)", disposeMs < 250);

                bool rebound = true;
                var next = new WsServer(port);
                try { next.Start(); } catch (Exception) { rebound = false; }
                next.Dispose();
                True("WsServer port rebinds while the stalled client's socket is still open", rebound);

                // The writer thread gives up after its send timeout and closes the socket. Drain until then.
                stalled.ReceiveTimeout = 10000;
                bool closedByServer = false;
                var buf = new byte[1 << 16];
                sw.Restart();
                try
                {
                    while (sw.ElapsedMilliseconds < 20000)
                    {
                        if (stalled.GetStream().Read(buf, 0, buf.Length) <= 0) { closedByServer = true; break; }
                    }
                }
                catch (IOException) { closedByServer = true; } // reset also counts as closed
                True("WsServer closes a stalled client's socket after Dispose", closedByServer);
            }
            finally
            {
                stalled.Close();
                s.Dispose();
            }

            // 2. Backlog over the queue limit: the client is dropped, the caller still never waits.
            port = FreePort();
            s = new WsServer(port);
            s.Start();
            stalled = RawWsClient(port);
            try
            {
                for (int i = 0; i < 200 && s.ClientCount != 1; i++) Thread.Sleep(10);
                string line = new string('y', 64 * 1024);
                long worstTicks = 0;
                for (int i = 0; i < 4500 && s.ClientCount == 1; i++)
                {
                    long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                    s.Broadcast(line);
                    long dt = System.Diagnostics.Stopwatch.GetTimestamp() - t0;
                    if (dt > worstTicks) worstTicks = dt;
                }
                long worstMs = worstTicks * 1000 / System.Diagnostics.Stopwatch.Frequency;
                Eq("WsServer drops a client that falls a full queue behind", "0", s.ClientCount.ToString(CultureInfo.InvariantCulture));
                True("WsServer dropping a stalled client does not block Broadcast (worst call " + worstMs.ToString(CultureInfo.InvariantCulture) + " ms)", worstMs < 500);
                s.Broadcast("after drop"); // must not throw
            }
            finally
            {
                stalled.Close();
                s.Dispose();
            }
        }

        private static int FreePort()
        {
            var l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            l.Start();
            int p = ((System.Net.IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return p;
        }

        // stdin commands: "bcast <text>", "big <n>" (broadcast n chars), "count", "quit",
        //   "begin <header>" (BeginSession), "end" / "end <final line>" (EndSession),
        //   "busy <n> <gap_us>" (a second thread broadcasts "p0" .. "p<n-1>", one every gap_us microseconds).
        // stdout: "READY", "RX <utf8 byte length> <sha256 hex> <first 60 chars>", "COUNT <n>", "SENT <sha256 hex>",
        //   "BEGAN", "ENDED", "BUSYDONE <n>" (when the busy stream has sent its last line).
        private static int Serve(int port)
        {
            var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
            using (var server = new WsServer(port))
            {
                server.Start();
                bool quit = false;
                var pump = new Thread(() =>
                {
                    while (!quit)
                    {
                        string msg;
                        while (server.TryDequeue(out msg))
                        {
                            byte[] b = Encoding.UTF8.GetBytes(msg);
                            string head = msg.Length > 60 ? msg.Substring(0, 60) : msg;
                            lock (stdout) stdout.WriteLine("RX " + b.Length + " " + Sha(b) + " " + head.Replace("\n", "\\n"));
                        }
                        Thread.Sleep(5);
                    }
                });
                pump.IsBackground = true;
                pump.Start();

                lock (stdout) stdout.WriteLine("READY");
                var stdin = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
                string line;
                while ((line = stdin.ReadLine()) != null)
                {
                    if (line == "quit") break;
                    if (line == "count") { lock (stdout) stdout.WriteLine("COUNT " + server.ClientCount); }
                    else if (line.StartsWith("begin ", StringComparison.Ordinal))
                    {
                        server.BeginSession(line.Substring(6));
                        lock (stdout) stdout.WriteLine("BEGAN");
                    }
                    else if (line == "end" || line.StartsWith("end ", StringComparison.Ordinal))
                    {
                        server.EndSession(line.Length > 4 ? line.Substring(4) : null);
                        lock (stdout) stdout.WriteLine("ENDED");
                    }
                    else if (line.StartsWith("busy ", StringComparison.Ordinal))
                    {
                        string[] parts = line.Split(' ');
                        int n = int.Parse(parts[1], CultureInfo.InvariantCulture);
                        int gapUs = int.Parse(parts[2], CultureInfo.InvariantCulture);
                        var busy = new Thread(() =>
                        {
                            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                            for (int i = 0; i < n; i++)
                            {
                                // Paced against the start time, so the stream lasts n * gap_us whatever the scheduler does.
                                long due = t0 + (long)i * gapUs * System.Diagnostics.Stopwatch.Frequency / 1000000;
                                while (System.Diagnostics.Stopwatch.GetTimestamp() < due) Thread.Yield();
                                server.Broadcast("p" + i.ToString(CultureInfo.InvariantCulture));
                            }
                            lock (stdout) stdout.WriteLine("BUSYDONE " + n.ToString(CultureInfo.InvariantCulture));
                        });
                        busy.IsBackground = true;
                        busy.Start();
                    }
                    else if (line.StartsWith("bcast ", StringComparison.Ordinal))
                    {
                        string text = line.Substring(6);
                        server.Broadcast(text);
                        lock (stdout) stdout.WriteLine("SENT " + Sha(Encoding.UTF8.GetBytes(text)));
                    }
                    else if (line.StartsWith("big ", StringComparison.Ordinal))
                    {
                        int n = int.Parse(line.Substring(4), CultureInfo.InvariantCulture);
                        var sb = new StringBuilder(n);
                        for (int i = 0; i < n; i++) sb.Append((char)('a' + (i * 7 + i / 26) % 26));
                        string text = sb.ToString();
                        server.Broadcast(text);
                        lock (stdout) stdout.WriteLine("SENT " + Sha(Encoding.UTF8.GetBytes(text)));
                    }
                }
                quit = true;
            }
            return 0;
        }

        private static string Sha(byte[] b)
        {
            using (var sha = SHA256.Create())
            {
                var sb = new StringBuilder();
                foreach (byte x in sha.ComputeHash(b)) sb.Append(x.ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }
    }
}
