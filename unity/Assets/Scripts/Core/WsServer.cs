// Pure C#. No UnityEngine references.
// Hand-written RFC 6455 WebSocket server on TcpListener, because HttpListener WebSockets are not
// implemented in Unity's Mono. Text frames only (binary frames are ignored), no extensions, no TLS.
// AGENTS.md 2.4 / Contract 4: ws://localhost:8765, B is the server, two-way.
//
// Late join (BeginSession / EndSession). While a session is open, a client that connects is sent the
// session's header line as its first text frame and then every line broadcast from that moment on.
// Lines broadcast before it connected are not replayed. Why this cannot go wrong, with a connection
// thread registering a client while another thread broadcasts:
//
//   - Every text frame is put into a client's outgoing queue inside lock (_lock), and nowhere else:
//     in Register (the header for a late joiner), Broadcast, BeginSession and EndSession. The client list
//     and the current session header are read and written only inside the same lock. So these four
//     operations happen one after another in a single order, and none sees another half done.
//   - A client's queue is first-in first-out and is drained by exactly one writer thread, which starts
//     only after Register returned. Wire order is queue order, and the HTTP 101 reply (written directly
//     by the connection thread before Register) is always ahead of the first frame.
//
//   Take a client whose Register ran at point R of that order.
//   Header first:   if a session is open at R, Register queues the header in the same locked step that
//                   adds the client to the list. The queue was empty until then (no broadcast could see
//                   the client, its read loop has not started), so the header is frame one and every
//                   later line is queued behind it.
//   Nothing lost:   Broadcast queues a line to every client in the list at that moment. The client is in
//                   the list for every broadcast after R, so it gets each of those lines.
//   Nothing early:  a broadcast before R did not see the client, so no line older than its header arrives.
//   Nothing twice:  each locked step queues its frame once per listed client. The header comes from
//                   Register (session already open at R, so BeginSession ran before R and did not see the
//                   client) or from BeginSession (client already listed, so its Register ran before and
//                   found no open session), never from both.
//   Before a task:  a client registered while no session is open is queued nothing; the next BeginSession
//                   queues the header to it once, like to every other listed client.
//   After the end:  EndSession queues the final line and forgets the header in one locked step. A client
//                   registered after it finds no header and receives nothing until the next BeginSession.
//
// A client that cannot keep up (outgoing queue full) is sealed in the same locked step in which a frame
// did not fit, so nothing can be queued behind the gap: it sees a clean prefix and then a closed socket.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace SurgSim.Core
{
    public sealed class WsServer : IDisposable
    {
        private const string WsGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
        // Browsers send every cookie they hold for the host in the upgrade request, and cookies ignore
        // the port: a dev machine's localhost cookies (web app on :3000, notebooks, auth tokens) all arrive here.
        private const int MaxHandshakeBytes = 64 * 1024;
        private const int MaxMessageBytes = 16 * 1024 * 1024;
        private const int MaxIncomingQueued = 10000;   // oldest dropped beyond this
        private const int MaxOutgoingQueued = 4096;    // per client; a slower client is disconnected
        private const int HandshakeTimeoutMs = 5000;
        private const int SendTimeoutMs = 5000;

        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        private readonly int _port;
        private readonly bool _loopbackOnly;
        private readonly object _lock = new object();
        private readonly List<Client> _clients = new List<Client>();
        private readonly List<TcpListener> _listeners = new List<TcpListener>();
        private readonly ConcurrentQueue<string> _incoming = new ConcurrentQueue<string>();
        private int _incomingCount;
        private string _sessionHeader;        // guarded by _lock; null while no session is open
        private byte[] _sessionHeaderFrame;   // guarded by _lock; the same line as a ready text frame
        private volatile bool _started;
        private volatile bool _disposed;

        /// <summary>Listens on loopback only (127.0.0.1 and, when available, ::1), per the contract URL.</summary>
        public WsServer(int port = 8765) : this(port, true) { }

        /// <summary>Pass loopbackOnly=false to accept connections from other machines (all IPv4 interfaces).</summary>
        public WsServer(int port, bool loopbackOnly)
        {
            _port = port;
            _loopbackOnly = loopbackOnly;
        }

        public int ClientCount
        {
            get { lock (_lock) { return _clients.Count; } }
        }

        /// <summary>Header line of the open session (the first frame a client connecting now would get), or null.</summary>
        public string SessionHeader
        {
            get { lock (_lock) { return _sessionHeader; } }
        }

        /// <summary>Starts listening. Throws SocketException if the port cannot be bound. Second call is a no-op.</summary>
        public void Start()
        {
            lock (_lock)
            {
                if (_disposed) throw new ObjectDisposedException("WsServer");
                if (_started) return;

                var primary = new TcpListener(_loopbackOnly ? IPAddress.Loopback : IPAddress.Any, _port);
                // No ReuseAddress: on Unix it also sets SO_REUSEPORT, which would let a second server
                // silently share the port. A port still held by an undisposed server must fail loudly.
                primary.Start();
                _listeners.Add(primary);

                if (_loopbackOnly)
                {
                    // "localhost" resolves to ::1 first on some systems. Best effort.
                    try
                    {
                        var v6 = new TcpListener(IPAddress.IPv6Loopback, _port);
                        v6.Start();
                        _listeners.Add(v6);
                    }
                    catch (Exception) { }
                }

                _started = true;
                foreach (var l in _listeners)
                {
                    var listener = l;
                    var th = new Thread(() => AcceptLoop(listener));
                    th.IsBackground = true;
                    th.Name = "WsServer.Accept";
                    th.Start();
                }
            }
        }

        /// <summary>
        /// Sends one text frame to every connected client. Thread-safe, non-blocking, never throws.
        /// Works with or without an open session; a client that connects later does not get this line.
        /// </summary>
        public void Broadcast(string textLine)
        {
            if (textLine == null) return;
            SendToAll(textLine, SessionChange.None);
        }

        /// <summary>
        /// Opens a session: headerLine goes to every connected client now, and until EndSession it is also
        /// the first frame of every client that connects, ahead of any line broadcast after it joined.
        /// Each client receives it exactly once (see the argument at the top of this file).
        /// A session that is still open is replaced. Thread-safe, non-blocking, never throws.
        /// </summary>
        public void BeginSession(string headerLine)
        {
            if (headerLine == null) return;
            SendToAll(headerLine, SessionChange.Begin);
        }

        /// <summary>
        /// Closes the session: finalLineOrNull (task_end, or nothing for an aborted task) goes to every
        /// connected client and, in the same step, late joiners stop being sent the header. A client that
        /// connects afterwards receives nothing until the next BeginSession. No-op when no session is open
        /// and there is no final line. Thread-safe, non-blocking, never throws.
        /// </summary>
        public void EndSession(string finalLineOrNull = null)
        {
            SendToAll(finalLineOrNull, SessionChange.End);
        }

        private enum SessionChange { None, Begin, End }

        // The one place lines are queued to clients. Everything that decides who gets a frame happens
        // inside the lock; only closing the sockets of clients that could not take it happens outside.
        private void SendToAll(string textLineOrNull, SessionChange change)
        {
            List<Client> tooSlow = null;
            try
            {
                lock (_lock)
                {
                    if (_disposed) return;
                    byte[] frame = null;
                    if (textLineOrNull != null && (_clients.Count > 0 || change == SessionChange.Begin))
                        frame = BuildFrame(0x1, Utf8.GetBytes(textLineOrNull));

                    if (change == SessionChange.Begin)
                    {
                        _sessionHeader = textLineOrNull;
                        _sessionHeaderFrame = frame;
                    }
                    else if (change == SessionChange.End)
                    {
                        _sessionHeader = null;
                        _sessionHeaderFrame = null;
                    }

                    if (frame != null)
                    {
                        for (int i = _clients.Count - 1; i >= 0; i--)
                        {
                            Client c = _clients[i];
                            if (c.Enqueue(frame)) continue;
                            // Queue full or already closing. Seal it here, under the lock, so that no later
                            // frame can be queued behind the one that did not fit.
                            c.Seal();
                            _clients.RemoveAt(i);
                            if (tooSlow == null) tooSlow = new List<Client>();
                            tooSlow.Add(c);
                        }
                    }
                }
            }
            catch (Exception) { }
            if (tooSlow == null) return;
            for (int i = 0; i < tooSlow.Count; i++)
            {
                try { tooSlow[i].Abort(); } catch (Exception) { }
            }
        }

        /// <summary>Next incoming text message from any client, in arrival order.</summary>
        public bool TryDequeue(out string message)
        {
            if (_incoming.TryDequeue(out message))
            {
                Interlocked.Decrement(ref _incomingCount);
                return true;
            }
            message = null;
            return false;
        }

        public void Dispose()
        {
            Client[] snapshot;
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;
                foreach (var l in _listeners) { try { l.Stop(); } catch (Exception) { } }
                _listeners.Clear();
                snapshot = _clients.ToArray();
                _clients.Clear();
                _sessionHeader = null;
                _sessionHeaderFrame = null;
            }
            for (int i = 0; i < snapshot.Length; i++) snapshot[i].CloseGracefully(1001);
        }

        // ---------------------------------------------------------------- accept / handshake

        private void AcceptLoop(TcpListener listener)
        {
            while (!_disposed)
            {
                TcpClient tcp;
                try { tcp = listener.AcceptTcpClient(); }
                catch (Exception)
                {
                    if (_disposed) return;
                    Thread.Sleep(50); // transient accept failure
                    continue;
                }
                try
                {
                    var client = new Client(this, tcp);
                    var th = new Thread(client.Run);
                    th.IsBackground = true;
                    th.Name = "WsServer.Client";
                    th.Start();
                }
                catch (Exception)
                {
                    try { tcp.Close(); } catch (Exception) { }
                }
            }
        }

        // Adds the client and, if a session is open, queues its header as the client's first frame.
        // Both in one locked step: this is what puts the header ahead of every later line (top of file).
        private bool Register(Client c)
        {
            lock (_lock)
            {
                if (_disposed) return false;
                if (_sessionHeaderFrame != null && !c.Enqueue(_sessionHeaderFrame)) return false; // already closing
                _clients.Add(c);
                return true;
            }
        }

        private void Unregister(Client c)
        {
            lock (_lock) { _clients.Remove(c); }
        }

        private void EnqueueIncoming(string text)
        {
            _incoming.Enqueue(text);
            if (Interlocked.Increment(ref _incomingCount) > MaxIncomingQueued)
            {
                string dropped;
                if (_incoming.TryDequeue(out dropped)) Interlocked.Decrement(ref _incomingCount);
            }
        }

        // ---------------------------------------------------------------- framing helpers

        private static byte[] BuildFrame(int opcode, byte[] payload)
        {
            int len = payload.Length;
            int headerLen = len < 126 ? 2 : (len <= 0xFFFF ? 4 : 10);
            var frame = new byte[headerLen + len];
            frame[0] = (byte)(0x80 | opcode); // FIN, server frames are never masked
            if (len < 126)
            {
                frame[1] = (byte)len;
            }
            else if (len <= 0xFFFF)
            {
                frame[1] = 126;
                frame[2] = (byte)(len >> 8);
                frame[3] = (byte)len;
            }
            else
            {
                frame[1] = 127;
                ulong l = (ulong)len;
                for (int i = 0; i < 8; i++) frame[2 + i] = (byte)(l >> (8 * (7 - i)));
            }
            Buffer.BlockCopy(payload, 0, frame, headerLen, len);
            return frame;
        }

        private static byte[] BuildCloseFrame(int code)
        {
            return BuildFrame(0x8, new[] { (byte)(code >> 8), (byte)code });
        }

        private static bool ReadExact(Stream s, byte[] buf, int offset, int count)
        {
            while (count > 0)
            {
                int n = s.Read(buf, offset, count);
                if (n <= 0) return false;
                offset += n;
                count -= n;
            }
            return true;
        }

        // ---------------------------------------------------------------- one connection

        private sealed class Client
        {
            private readonly WsServer _server;
            private readonly TcpClient _tcp;
            private readonly BlockingCollection<byte[]> _outgoing =
                new BlockingCollection<byte[]>(new ConcurrentQueue<byte[]>(), MaxOutgoingQueued);
            private NetworkStream _stream;
            private int _closed;

            public Client(WsServer server, TcpClient tcp)
            {
                _server = server;
                _tcp = tcp;
            }

            /// <summary>False when the queue is full or the client is closing.</summary>
            public bool Enqueue(byte[] frame)
            {
                try { return _outgoing.TryAdd(frame); }
                catch (Exception) { return false; } // completed or disposed
            }

            /// <summary>Refuses every later Enqueue. Frames already queued may still be written.</summary>
            public void Seal()
            {
                try { _outgoing.CompleteAdding(); } catch (Exception) { }
            }

            public void Abort()
            {
                if (Interlocked.Exchange(ref _closed, 1) != 0) return;
                _server.Unregister(this);
                try { _outgoing.CompleteAdding(); } catch (Exception) { }
                try { _tcp.Close(); } catch (Exception) { }
            }

            /// <summary>Queues a close frame; the writer thread sends what is pending and then closes the socket.</summary>
            public void CloseGracefully(int code)
            {
                _server.Unregister(this);
                try
                {
                    _outgoing.TryAdd(BuildCloseFrame(code));
                    _outgoing.CompleteAdding();
                }
                catch (Exception) { Abort(); }
            }

            public void Run()
            {
                try
                {
                    _tcp.NoDelay = true;
                    _tcp.SendTimeout = SendTimeoutMs;
                    _tcp.ReceiveTimeout = HandshakeTimeoutMs;
                    _stream = _tcp.GetStream();

                    if (!Handshake()) { Abort(); return; }
                    _tcp.ReceiveTimeout = 0; // infinite once upgraded

                    if (!_server.Register(this)) { Abort(); return; }

                    var writer = new Thread(WriteLoop);
                    writer.IsBackground = true;
                    writer.Name = "WsServer.Write";
                    writer.Start();

                    ReadLoop();
                }
                catch (Exception) { }
                finally
                {
                    // If a close frame is queued, give the writer a moment to flush it.
                    if (_outgoing.IsAddingCompleted && Volatile.Read(ref _closed) == 0)
                    {
                        for (int i = 0; i < 50 && Volatile.Read(ref _closed) == 0; i++) Thread.Sleep(10);
                    }
                    Abort();
                }
            }

            private void WriteLoop()
            {
                try
                {
                    foreach (byte[] frame in _outgoing.GetConsumingEnumerable())
                    {
                        _stream.Write(frame, 0, frame.Length);
                    }
                }
                catch (Exception) { }
                finally { Abort(); }
            }

            private bool Handshake()
            {
                var buf = new byte[4096];
                int len = 0;
                int end = -1;
                while (end < 0)
                {
                    if (len == buf.Length)
                    {
                        if (len >= MaxHandshakeBytes)
                        {
                            // Say why instead of just dropping: a silent close looks like "server down" in a browser.
                            WriteStatusOnly("431 Request Header Fields Too Large");
                            return false;
                        }
                        Array.Resize(ref buf, Math.Min(buf.Length * 2, MaxHandshakeBytes));
                    }
                    int n = _stream.Read(buf, len, buf.Length - len);
                    if (n <= 0) return false;
                    int from = Math.Max(0, len - 3);
                    len += n;
                    for (int i = from; i + 3 < len; i++)
                    {
                        if (buf[i] == 13 && buf[i + 1] == 10 && buf[i + 2] == 13 && buf[i + 3] == 10) { end = i; break; }
                    }
                }

                string head = Encoding.ASCII.GetString(buf, 0, end);
                string[] lines = head.Split(new[] { "\r\n" }, StringSplitOptions.None);
                string key = null;
                bool upgrade = false;
                bool isGet = lines.Length > 0 && lines[0].StartsWith("GET ", StringComparison.Ordinal);
                for (int i = 1; i < lines.Length; i++)
                {
                    int colon = lines[i].IndexOf(':');
                    if (colon <= 0) continue;
                    string name = lines[i].Substring(0, colon).Trim();
                    string value = lines[i].Substring(colon + 1).Trim();
                    if (name.Equals("Sec-WebSocket-Key", StringComparison.OrdinalIgnoreCase)) key = value;
                    else if (name.Equals("Upgrade", StringComparison.OrdinalIgnoreCase))
                        upgrade = value.IndexOf("websocket", StringComparison.OrdinalIgnoreCase) >= 0;
                }

                if (!isGet || !upgrade || string.IsNullOrEmpty(key))
                {
                    WriteStatusOnly("400 Bad Request");
                    return false;
                }

                string accept;
                using (var sha1 = SHA1.Create())
                {
                    accept = Convert.ToBase64String(sha1.ComputeHash(Encoding.ASCII.GetBytes(key + WsGuid)));
                }
                byte[] resp = Encoding.ASCII.GetBytes(
                    "HTTP/1.1 101 Switching Protocols\r\n" +
                    "Upgrade: websocket\r\n" +
                    "Connection: Upgrade\r\n" +
                    "Sec-WebSocket-Accept: " + accept + "\r\n\r\n");
                _stream.Write(resp, 0, resp.Length);
                // Bytes after the header terminator would be an early frame. Clients wait for the 101
                // before sending, so anything pipelined here is dropped with the connection.
                return end + 4 == len;
            }

            private void WriteStatusOnly(string status)
            {
                byte[] bytes = Encoding.ASCII.GetBytes(
                    "HTTP/1.1 " + status + "\r\nConnection: close\r\nContent-Length: 0\r\n\r\n");
                try { _stream.Write(bytes, 0, bytes.Length); } catch (Exception) { }
            }

            private void ReadLoop()
            {
                var header = new byte[8];
                var mask = new byte[4];
                MemoryStream fragments = null;
                int fragmentOpcode = 0;

                while (true)
                {
                    if (!ReadExact(_stream, header, 0, 2)) return;
                    bool fin = (header[0] & 0x80) != 0;
                    bool rsv = (header[0] & 0x70) != 0;
                    int opcode = header[0] & 0x0F;
                    bool masked = (header[1] & 0x80) != 0;
                    long len = header[1] & 0x7F;

                    if (rsv || !masked) { CloseGracefully(1002); return; } // client frames must be masked

                    if (len == 126)
                    {
                        if (!ReadExact(_stream, header, 0, 2)) return;
                        len = (header[0] << 8) | header[1];
                    }
                    else if (len == 127)
                    {
                        if (!ReadExact(_stream, header, 0, 8)) return;
                        ulong l = 0;
                        for (int i = 0; i < 8; i++) l = (l << 8) | header[i];
                        if (l > MaxMessageBytes) { CloseGracefully(1009); return; }
                        len = (long)l;
                    }

                    bool control = opcode >= 0x8;
                    if (control && (len > 125 || !fin)) { CloseGracefully(1002); return; }
                    if (len > MaxMessageBytes) { CloseGracefully(1009); return; }

                    if (!ReadExact(_stream, mask, 0, 4)) return;
                    var payload = new byte[len];
                    if (!ReadExact(_stream, payload, 0, (int)len)) return;
                    for (int i = 0; i < payload.Length; i++) payload[i] ^= mask[i & 3];

                    switch (opcode)
                    {
                        case 0x9: // ping
                            if (!Enqueue(BuildFrame(0xA, payload))) return;
                            continue;
                        case 0xA: // pong
                            continue;
                        case 0x8: // close: echo the status code, then drop
                            CloseGracefully(payload.Length >= 2 ? ((payload[0] << 8) | payload[1]) : 1000);
                            return;
                        case 0x1:
                        case 0x2:
                            if (fragments != null) { CloseGracefully(1002); return; }
                            if (fin) { Deliver(opcode, payload, payload.Length); continue; }
                            fragments = new MemoryStream();
                            fragments.Write(payload, 0, payload.Length);
                            fragmentOpcode = opcode;
                            continue;
                        case 0x0: // continuation
                            if (fragments == null) { CloseGracefully(1002); return; }
                            if (fragments.Length + payload.Length > MaxMessageBytes) { CloseGracefully(1009); return; }
                            fragments.Write(payload, 0, payload.Length);
                            if (fin)
                            {
                                Deliver(fragmentOpcode, fragments.GetBuffer(), (int)fragments.Length);
                                fragments = null;
                            }
                            continue;
                        default:
                            CloseGracefully(1002);
                            return;
                    }
                }
            }

            private void Deliver(int opcode, byte[] data, int count)
            {
                if (opcode != 0x1) return; // binary messages are ignored
                _server.EnqueueIncoming(Utf8.GetString(data, 0, count));
            }
        }
    }
}
