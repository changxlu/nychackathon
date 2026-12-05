// Pure C#. No UnityEngine references.
// Hand-written RFC 6455 WebSocket server on TcpListener, because HttpListener WebSockets are not
// implemented in Unity's Mono. Text frames only (binary frames are ignored), no extensions, no TLS.
// AGENTS.md 2.4 / Contract 4: ws://localhost:8765, B is the server, two-way.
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

        /// <summary>Sends one text frame to every connected client. Thread-safe, non-blocking, never throws.</summary>
        public void Broadcast(string textLine)
        {
            try
            {
                if (textLine == null || _disposed) return;
                Client[] snapshot;
                lock (_lock)
                {
                    if (_clients.Count == 0) return;
                    snapshot = _clients.ToArray();
                }
                byte[] frame = BuildFrame(0x1, Utf8.GetBytes(textLine));
                for (int i = 0; i < snapshot.Length; i++)
                {
                    if (!snapshot[i].Enqueue(frame)) snapshot[i].Abort(); // too slow or already closing
                }
            }
            catch (Exception) { }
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

        private bool Register(Client c)
        {
            lock (_lock)
            {
                if (_disposed) return false;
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
