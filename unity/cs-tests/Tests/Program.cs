// Test runner for SurgSim.Core. No test framework, so it restores offline.
//   dotnet run                -> unit tests (line formats, Ids, SessionWriter, WsServer lifecycle)
//   dotnet run -- serve PORT  -> WsServer driven over stdin/stdout by ../ws_test.py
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

        // stdin commands: "bcast <text>", "big <n>" (broadcast n chars), "count", "quit".
        // stdout: "READY", "RX <utf8 byte length> <sha256 hex> <first 60 chars>", "COUNT <n>", "SENT <sha256 hex>".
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
