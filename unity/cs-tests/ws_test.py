#!/usr/bin/env python3
"""Integration test: real WebSocket client (python `websockets`) against SurgSim.Core.WsServer.

Run from unity/cs-tests:  python3 ws_test.py
Starts `dotnet run --project Tests -- serve <port>` and drives it over stdin/stdout.
The port is a free one picked by the OS, never 8765.
Set WS_TEST_SERVER_CMD to drive a prebuilt server on another runtime instead (mono-tests.sh does this).
"""
import asyncio
import hashlib
import os
import shlex
import socket
import struct
import subprocess
import sys

import websockets

HERE = os.path.dirname(os.path.abspath(__file__))
results = []


def check(name, cond, detail=""):
    results.append(bool(cond))
    print(("ok   " if cond else "FAIL ") + name + ((" :: " + str(detail)) if detail and not cond else ""), flush=True)


def sha(b):
    return hashlib.sha256(b).hexdigest()


def free_port():
    s = socket.socket()
    s.bind(("127.0.0.1", 0))
    p = s.getsockname()[1]
    s.close()
    return p


class Server:
    def __init__(self, port):
        self.port = port
        self.proc = None

    async def start(self):
        env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
        # WS_TEST_SERVER_CMD runs a prebuilt test server instead, e.g. Unity's Mono: "/path/to/mono /path/to/Tests.exe"
        # (see mono-tests.sh). "serve <port>" is appended.
        override = os.environ.get("WS_TEST_SERVER_CMD")
        argv = shlex.split(override) if override else ["dotnet", "run", "--project", os.path.join(HERE, "Tests"), "--"]
        self.proc = await asyncio.create_subprocess_exec(
            *argv, "serve", str(self.port),
            stdin=asyncio.subprocess.PIPE, stdout=asyncio.subprocess.PIPE, env=env, limit=1 << 20)
        line = await self.expect("READY", timeout=120)
        return line

    async def expect(self, prefix, timeout=10):
        while True:
            raw = await asyncio.wait_for(self.proc.stdout.readline(), timeout)
            if not raw:
                raise RuntimeError("server process ended, exit code %s" % self.proc.returncode)
            line = raw.decode("utf-8").rstrip("\r\n")
            if line.startswith(prefix):
                return line

    async def cmd(self, text, reply_prefix):
        self.proc.stdin.write((text + "\n").encode("utf-8"))
        await self.proc.stdin.drain()
        return await self.expect(reply_prefix)

    async def count(self):
        return int((await self.cmd("count", "COUNT")).split()[1])

    async def wait_count(self, n, timeout=5.0):
        loop = asyncio.get_running_loop()
        end = loop.time() + timeout
        c = -1
        while loop.time() < end:
            c = await self.count()
            if c == n:
                return c
            await asyncio.sleep(0.05)
        return c


def raw_handshake(port):
    s = socket.create_connection(("127.0.0.1", port), timeout=5)
    s.sendall(b"GET / HTTP/1.1\r\nHost: x\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n"
              b"Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\nSec-WebSocket-Version: 13\r\n\r\n")
    buf = b""
    while b"\r\n\r\n" not in buf:
        buf += s.recv(4096)
    return s, buf


def masked_frame(opcode, payload, fin=True, mask=b"\x11\x22\x33\x44"):
    n = len(payload)
    head = bytes([(0x80 if fin else 0) | opcode])
    if n < 126:
        head += bytes([0x80 | n])
    elif n <= 0xFFFF:
        head += bytes([0x80 | 126]) + struct.pack(">H", n)
    else:
        head += bytes([0x80 | 127]) + struct.pack(">Q", n)
    return head + mask + bytes(b ^ mask[i & 3] for i, b in enumerate(payload))


def recv_exact(s, n):
    buf = b""
    while len(buf) < n:
        chunk = s.recv(n - len(buf))
        if not chunk:
            break
        buf += chunk
    return buf


async def nothing_arrives(ws, seconds=0.3):
    """True when the client receives no message within `seconds`."""
    try:
        got = await asyncio.wait_for(ws.recv(), seconds)
    except asyncio.TimeoutError:
        return True
    except websockets.ConnectionClosed:
        return False
    print("     unexpected message: %r" % (got[:120],), flush=True)
    return False


async def late_join(srv, url, a):
    """Late join (WsServer.BeginSession / EndSession). `a` is connected and has nothing unread.

    A client that connects while a session is open gets the session header as its first frame, then the
    lines broadcast from then on: none earlier, none missing, none twice. Leaves `a` connected with
    nothing unread and no other client attached.
    """
    h1 = '{"schema_version":1,"session_id":"s_late_1","user_id":"u_01","task_id":"fls_peg_transfer","case_id":"case_000","mode":"practice"}'
    h2 = '{"schema_version":1,"session_id":"s_late_2","user_id":"u_01","task_id":"chole_cvs","case_id":"case_001","mode":"assessed"}'
    start = '{"t":0,"event":"task_start"}'
    end = '{"t":9.5,"event":"task_end"}'

    def connect():
        return websockets.connect(url, max_size=None, max_queue=None, compression=None)

    check("late join: only the first client is attached", await srv.wait_count(1) == 1)

    # --- connected before the task: nothing until it begins, then the header exactly once
    await srv.cmd("begin " + h1, "BEGAN")
    await srv.cmd("bcast " + start, "SENT")
    got = [await asyncio.wait_for(a.recv(), 5) for _ in range(2)]
    check("late join: client connected before the session gets header, then task_start", got == [h1, start], got)

    # --- connected mid-session, stream idle: header first, no replay
    j = await connect()
    got = await asyncio.wait_for(j.recv(), 5)
    check("late join: first frame of a mid-session client is the header", got == h1, got)
    check("late join: earlier lines are not replayed", await nothing_arrives(j))
    await srv.cmd("bcast l1", "SENT")
    ga = await asyncio.wait_for(a.recv(), 5)
    gj = await asyncio.wait_for(j.recv(), 5)
    check("late join: both get the next line, the early client no second header", ga == "l1" and gj == "l1", (ga, gj))

    # --- busy stream: clients connect between two of its lines
    n, gap_us, every = 4000, 500, 400  # two seconds of lines, a new client every 400 lines
    srv.proc.stdin.write(("busy %d %d\n" % (n, gap_us)).encode())
    await srv.proc.stdin.drain()
    seen_a = []
    joiners = []  # (client, number of stream lines `a` had received when the connect began)
    for k in range(1, n // every):
        while len(seen_a) <= k * every:
            seen_a.append(await asyncio.wait_for(a.recv(), 10))
        at = len(seen_a)
        joiners.append((await connect(), at))
    await srv.expect("BUSYDONE", timeout=60)
    await srv.cmd("end " + end, "ENDED")
    while len(seen_a) < n + 1:
        seen_a.append(await asyncio.wait_for(a.recv(), 10))
    want = ["p%d" % i for i in range(n)] + [end]
    check("late join: client connected all along gets the whole busy stream in order, then task_end", seen_a == want)
    seen_j = [await asyncio.wait_for(j.recv(), 10) for _ in range(n + 1)]
    check("late join: so does the client that joined before the stream started", seen_j == want)

    firsts = []
    all_ok = True
    for c, at in joiners:
        msgs = []
        while not msgs or msgs[-1] != end:
            try:
                msgs.append(await asyncio.wait_for(c.recv(), 10))
            except (asyncio.TimeoutError, websockets.ConnectionClosed):
                break
        ok = len(msgs) >= 3 and msgs[0] == h1 and msgs[-1] == end and msgs[1].startswith("p")
        first = int(msgs[1][1:]) if ok else -1
        # `a` had `at` lines (p0 .. p<at-1>) before this client even started to connect, so anything
        # below `at` would be a replay; the rest must run without a gap to the last line.
        ok = ok and at <= first < n and msgs[1:-1] == ["p%d" % i for i in range(first, n)]
        firsts.append(first)
        if not ok:
            all_ok = False
            print("     joiner after %d lines: %d messages, head %r, tail %r" % (at, len(msgs), msgs[:3], msgs[-2:]), flush=True)
    check("late join: %d clients joined mid-stream: header first, then every later line once, in order, then task_end"
          % len(joiners), all_ok and len(joiners) == n // every - 1, firsts)
    check("late join: each of them joined between two lines of the stream", all(0 < f < n - 1 for f in firsts), firsts)
    check("late join: no header or line after task_end", await nothing_arrives(a, 0.2) and await nothing_arrives(joiners[0][0], 0.1))

    # --- after the end: a new client gets nothing until the next session begins
    after_end = await connect()
    check("late join: client after task_end is attached", await srv.wait_count(len(joiners) + 3) == len(joiners) + 3)
    check("late join: a client that connects after task_end receives nothing", await nothing_arrives(after_end))
    await srv.cmd("begin " + h2, "BEGAN")
    await srv.cmd("bcast " + start, "SENT")
    everyone = [a, j, after_end] + [c for c, _ in joiners]
    got = [[await asyncio.wait_for(c.recv(), 5) for _ in range(2)] for c in everyone]
    check("late join: next session, every attached client gets the new header once, then its first line",
          all(g == [h2, start] for g in got), got[:3])

    # --- abort (no final line): same rule
    await srv.cmd("end", "ENDED")
    after_abort = await connect()
    check("late join: client after the abort is attached", await srv.wait_count(len(everyone) + 1) == len(everyone) + 1)
    check("late join: a client that connects after an abort receives nothing", await nothing_arrives(after_abort))
    check("late join: an abort sends nothing to the attached clients", await nothing_arrives(a, 0.2))

    for c in everyone[1:] + [after_abort]:
        await c.close()
    check("late join: extra clients closed", await srv.wait_count(1) == 1)


async def main():
    port = free_port()
    srv = Server(port)
    await srv.start()
    url = "ws://127.0.0.1:%d" % port
    try:
        check("no clients at start", await srv.count() == 0)

        # --- one client: broadcast, send, ping
        a = await websockets.connect(url, max_size=None, compression=None)
        check("ClientCount == 1 after connect", await srv.wait_count(1) == 1)

        line = '{"t":12.34,"tool":"grasper_L","pos":[0.01,0.12,-0.03],"rot":[0,0,0,1],"jaw":0.8,"contact":"gallbladder","force":1.2}'
        await srv.cmd("bcast " + line, "SENT")
        got = await asyncio.wait_for(a.recv(), 5)
        check("client receives broadcast byte-for-byte as text", isinstance(got, str) and got == line, got)

        uni = '{"cmd":"overlay_show","text":"café 漢字 \U0001F600"}'
        await srv.cmd("bcast " + uni, "SENT")
        got = await asyncio.wait_for(a.recv(), 5)
        check("non-ASCII broadcast round-trips", got == uni, got)

        cmd = '{"cmd":"overlay_show","id":"q_014","kind":"quiz","text":"Which structure is this?","anchor":"cystic_duct","ttl_s":20}'
        await a.send(cmd)
        rx = await srv.expect("RX")
        check("TryDequeue returns client text (short frame, masked)", rx.split()[2] == sha(cmd.encode()), rx)

        medium = "m" * 300  # 16-bit length path
        await a.send(medium)
        rx = await srv.expect("RX")
        check("TryDequeue 16-bit length frame (300 bytes)", rx.split()[1] == "300" and rx.split()[2] == sha(medium.encode()), rx)

        await a.send(uni)
        rx = await srv.expect("RX")
        check("TryDequeue non-ASCII text", rx.split()[2] == sha(uni.encode("utf-8")), rx)

        pong = await a.ping(b"hello")
        latency = await asyncio.wait_for(pong, 5)
        check("ping answered with pong", latency >= 0)

        # --- large frames both directions (> 65535 bytes, 64-bit length path)
        big = "".join(chr(ord("a") + (i * 5) % 26) for i in range(200_000))
        await a.send(big)
        rx = await srv.expect("RX")
        check("large client->server frame (200000 bytes)", rx.split()[1] == "200000" and rx.split()[2] == sha(big.encode()), rx[:120])

        sent = await srv.cmd("big 150000", "SENT")
        got = await asyncio.wait_for(a.recv(), 10)
        check("large server->client frame (150000 bytes)", len(got) == 150000 and sha(got.encode()) == sent.split()[1])

        # --- fragmented message from the client
        await a.send(["frag-", "men", "ted"])
        rx = await srv.expect("RX")
        check("fragmented message reassembled", rx.split()[2] == sha(b"frag-mented"), rx)

        # --- two clients
        b = await websockets.connect(url, max_size=None, compression=None)
        check("ClientCount == 2", await srv.wait_count(2) == 2)
        await srv.cmd("bcast both", "SENT")
        ga = await asyncio.wait_for(a.recv(), 5)
        gb = await asyncio.wait_for(b.recv(), 5)
        check("both clients receive the broadcast", ga == "both" and gb == "both", (ga, gb))
        await b.send("from-b")
        rx1 = await srv.expect("RX")
        await a.send("from-a")
        rx2 = await srv.expect("RX")
        check("messages from either client are dequeued", rx1.endswith("from-b") and rx2.endswith("from-a"), (rx1, rx2))

        # --- ordering under a burst (30 Hz pose lines are far below this)
        for i in range(2000):
            srv.proc.stdin.write(("bcast n%d\n" % i).encode())
        await srv.proc.stdin.drain()
        seq_a = [await asyncio.wait_for(a.recv(), 10) for _ in range(2000)]
        seq_b = [await asyncio.wait_for(b.recv(), 10) for _ in range(2000)]
        want = ["n%d" % i for i in range(2000)]
        check("2000-broadcast burst arrives complete and in order on both clients", seq_a == want and seq_b == want)

        # --- clean close of one client
        await b.close()
        check("clean close: ClientCount back to 1", await srv.wait_count(1) == 1)
        check("clean close: close code echoed", b.close_code == 1000, b.close_code)

        # --- abrupt disconnect (TCP RST, no close frame), then keep broadcasting
        s, resp = raw_handshake(port)
        check("raw handshake gets 101 and RFC 6455 sample accept key",
              resp.startswith(b"HTTP/1.1 101") and b"Sec-WebSocket-Accept: s3pPLMBiTxaQ9kYGzzhZRbK+xOo=" in resp, resp)
        check("ClientCount == 2 with raw client", await srv.wait_count(2) == 2)
        s.setsockopt(socket.SOL_SOCKET, socket.SO_LINGER, struct.pack("ii", 1, 0))
        s.close()
        for i in range(20):
            await srv.cmd("bcast after-rst-%d" % i, "SENT")
        got = [await asyncio.wait_for(a.recv(), 5) for _ in range(20)]
        check("abrupt disconnect: server alive, surviving client still gets broadcasts",
              got == ["after-rst-%d" % i for i in range(20)])
        check("abrupt disconnect: dead client removed", await srv.wait_count(1) == 1)

        # --- abrupt disconnect in the middle of a frame
        s, _ = raw_handshake(port)
        await srv.wait_count(2)
        s.sendall(masked_frame(0x1, b"x" * 1000)[:500])
        s.close()
        check("disconnect mid-frame: client removed, nothing delivered", await srv.wait_count(1) == 1)

        # --- protocol violations do not take the server down
        s, _ = raw_handshake(port)
        s.sendall(b"\x81\x05hello")  # unmasked client frame
        closing = recv_exact(s, 4)
        check("unmasked client frame is refused with close 1002", closing == b"\x88\x02\x03\xea", closing)
        s.close()

        s = socket.create_connection(("127.0.0.1", port), timeout=5)
        s.sendall(b"GET / HTTP/1.1\r\nHost: x\r\n\r\n")  # plain HTTP, no upgrade
        resp = s.recv(4096)
        check("non-WebSocket HTTP request gets 400", resp.startswith(b"HTTP/1.1 400"), resp)
        s.close()

        s = socket.create_connection(("127.0.0.1", port), timeout=5)
        s.sendall(os.urandom(64))  # garbage, never completes a handshake
        s.close()

        s, _ = raw_handshake(port)
        s.sendall(masked_frame(0x9, b"p1") + masked_frame(0x1, b"raw-text"))
        pong = recv_exact(s, 4)
        check("raw ping gets pong with same payload", pong == b"\x8a\x02p1", pong)
        rx = await srv.expect("RX")
        check("raw masked text frame dequeued", rx.endswith("raw-text"), rx)
        s.sendall(masked_frame(0x2, b"\x00\x01\x02"))  # binary: ignored
        s.sendall(masked_frame(0x8, struct.pack(">H", 1000)))
        closing = recv_exact(s, 4)
        check("raw close frame echoed (1000)", closing == b"\x88\x02\x03\xe8", closing)
        s.close()

        # --- big request headers: a browser sends every localhost cookie it has (cookies ignore the port)
        def upgrade_with(extra):
            sock = socket.create_connection(("127.0.0.1", port), timeout=5)
            try:
                sock.sendall(b"GET / HTTP/1.1\r\nHost: x\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n" + extra +
                             b"Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\nSec-WebSocket-Version: 13\r\n\r\n")
                resp = b""
                while b"\r\n\r\n" not in resp:
                    chunk = sock.recv(4096)
                    if not chunk:
                        break
                    resp += chunk
            except OSError as e:  # the server may reset while we are still sending
                resp = repr(e).encode()
            return sock, resp

        s, resp = upgrade_with(b"Cookie: session=" + b"c" * 20000 + b"\r\n")
        check("handshake with a 20 KB Cookie header is accepted", resp.startswith(b"HTTP/1.1 101"), resp[:80])
        check("big-cookie client is registered", await srv.wait_count(2) == 2)
        s.sendall(masked_frame(0x1, b"big-cookie-text"))
        rx = await srv.expect("RX")
        check("big-cookie client can send", rx.endswith("big-cookie-text"), rx)
        s.close()
        await srv.wait_count(1)

        s, resp = upgrade_with(b"Cookie: session=" + b"c" * 80000 + b"\r\n")
        check("handshake with 80 KB of headers is refused, not upgraded", not resp.startswith(b"HTTP/1.1 101"), resp[:80])
        s.close()

        check("after all violations: ClientCount == 1", await srv.wait_count(1) == 1)
        await a.send("still-alive")
        rx = await srv.expect("RX")
        await srv.cmd("bcast still-alive-too", "SENT")
        got = await asyncio.wait_for(a.recv(), 5)
        check("after all violations: both directions still work", rx.endswith("still-alive") and got == "still-alive-too")

        # --- what owner C will really use: the contract URL with "localhost", and the library defaults
        # (websockets offers permessage-deflate by default; the server must decline it, not break)
        try:
            d = await websockets.connect("ws://localhost:%d" % port)
            check("ws://localhost with default client options connects", await srv.wait_count(2) == 2)
            await srv.cmd("bcast hello-default", "SENT")
            ga = await asyncio.wait_for(a.recv(), 5)
            gd = await asyncio.wait_for(d.recv(), 5)
            check("default-options client receives uncompressed text", ga == "hello-default" and gd == "hello-default", (ga, gd))
            await d.send("from-default")
            rx = await srv.expect("RX")
            check("default-options client can send", rx.endswith("from-default"), rx)
            await d.close()
            check("default-options client closes cleanly", d.close_code == 1000 and await srv.wait_count(1) == 1, d.close_code)
        except Exception as e:  # noqa: BLE001
            check("ws://localhost with default client options connects", False, repr(e))

        # --- IPv6 loopback ("localhost" may resolve to ::1 first)
        try:
            c6 = await websockets.connect("ws://[::1]:%d" % port, compression=None)
            await c6.close()
            check("IPv6 loopback (::1) accepted", True)
        except Exception as e:  # noqa: BLE001
            check("IPv6 loopback (::1) accepted", False, repr(e))

        await late_join(srv, url, a)

        # --- server shutdown closes clients
        srv.proc.stdin.write(b"quit\n")
        await srv.proc.stdin.drain()
        try:
            await asyncio.wait_for(a.recv(), 5)
            check("Dispose closes connected client", False, "got a message instead of close")
        except websockets.ConnectionClosed as e:
            check("Dispose closes connected client with 1001", a.close_code == 1001, repr(e))
        rc = await asyncio.wait_for(srv.proc.wait(), 10)
        check("server process exits cleanly (exit code 0)", rc == 0, rc)
    finally:
        if srv.proc.returncode is None:
            srv.proc.kill()

    print("\npassed=%d failed=%d" % (sum(results), len(results) - sum(results)))
    return 0 if all(results) else 1


if __name__ == "__main__":
    sys.exit(asyncio.run(main()))
