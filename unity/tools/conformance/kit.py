"""Case framework for the overlay and voice conformance kit (AGENTS.md Contract 4, 2.4, 4.18).

Usage (from a case module):

    from conformance import kit

    @kit.case("my_case", group="overlay", timeout=10.0)
    async def my_case(ctx):
        "One line saying what the case proves."
        conn = await ctx.connect()
        await conn.send_json({"cmd": "overlay_clear", "id": ctx.new_id("q")})
        ctx.check(await conn.alive(), "connection dropped")
        return "wire only"

Run cases with conformance/run.py. From Python: load_cases() then run_cases(url, ...).
Contract 4 has no acknowledgement: against Unity only "the connection is still alive" can be
seen on the wire. Against the in-process replay (RecordingReplay) ctx.server_saw() also shows
what the server received.
"""
import asyncio
import importlib
import inspect
import json
import logging
import sys
import threading
import time
import traceback
from contextlib import asynccontextmanager, suppress
from dataclasses import dataclass, field
from pathlib import Path
from queue import Empty, Queue
from typing import Callable

TOOLS = Path(__file__).resolve().parents[1]
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))

from websockets.asyncio.client import connect as ws_connect  # noqa: E402
from websockets.asyncio.server import serve  # noqa: E402
from websockets.exceptions import ConnectionClosed, WebSocketException  # noqa: E402

import overlay_contract  # noqa: E402
import replay_server  # noqa: E402

SAMPLE = TOOLS / "samples" / "s_sample_peg.jsonl"
STATUSES = ("pass", "fail", "skip", "manual")
CASE_MODULES = ("conformance.cases_overlay", "conformance.cases_robustness", "conformance.cases_events")
FIRST_ID = 901
# --interactive: a case may wait for a person (Ctx.confirm, 120 s), so its timeout grows by this much.
INTERACTIVE_EXTRA_S = 150.0


class CaseFail(AssertionError):
    """The case found a contract violation or an unmet expectation."""


class CaseSkip(Exception):
    """The case cannot run here (for example no telemetry is flowing)."""


class CaseManual(Exception):
    """Only a person looking at the headset or screen can decide this case."""


@dataclass
class CaseInfo:
    name: str
    group: str
    func: Callable
    timeout: float
    doc: str


@dataclass
class Result:
    name: str
    group: str
    status: str
    seconds: float
    detail: str


CASES: dict[str, CaseInfo] = {}


def case(name, *, group, timeout=10.0):
    """Register `async def f(ctx) -> str | None` as a case. The returned string is the detail."""
    def deco(func):
        if name in CASES:
            raise ValueError(f"duplicate case name {name!r}")
        if not inspect.iscoroutinefunction(func):
            raise ValueError(f"case {name!r} must be an async def")
        doc = (func.__doc__ or "").strip().splitlines()
        CASES[name] = CaseInfo(name, group, func, float(timeout), doc[0].strip() if doc else "")
        return func
    return deco


def _parse(frame):
    if not isinstance(frame, str):
        return None
    try:
        o = json.loads(frame)
    except (ValueError, RecursionError):
        return None
    return o if isinstance(o, dict) else None


def _describe(pred, what):
    if what:
        return what
    doc = getattr(pred, "__doc__", None)
    name = getattr(pred, "__name__", "")
    if doc and name != "<lambda>":
        return doc.strip().splitlines()[0]
    return "a matching message" if name in ("", "<lambda>") else name


class Conn:
    """One client connection. A background reader appends every received frame to .frames."""

    def __init__(self, ws, structure_ids=None):
        self.ws = ws
        self.structure_ids = structure_ids
        self.frames: list = []
        self._objs: list = []          # parsed JSON object per frame, or None
        self.closed = False
        self.close_reason: str | None = None
        self._changed = asyncio.Event()
        self._reader = asyncio.create_task(self._read())

    def _wake(self):
        self._changed.set()
        self._changed = asyncio.Event()

    async def _read(self):
        try:
            async for msg in self.ws:
                self.frames.append(msg)
                self._objs.append(_parse(msg))
                self._wake()
        except ConnectionClosed:
            pass
        except asyncio.CancelledError:
            raise
        except Exception as e:  # never let the reader die silently
            self.close_reason = f"reader error {type(e).__name__}: {e}"
        finally:
            self.closed = True
            if self.close_reason is None:
                code = getattr(self.ws, "close_code", None)
                reason = getattr(self.ws, "close_reason", None) or ""
                self.close_reason = f"close code {code}" + (f" {reason}" if reason else "")
            self._wake()

    def mark(self) -> int:
        return len(self.frames)

    def objs(self, since=0) -> list:
        return [o for o in self._objs[since:] if o is not None]

    async def send_json(self, obj, *, validate=True) -> str:
        if validate:
            overlay_contract.check_command(obj, self.structure_ids)
        text = overlay_contract.dumps(obj)
        await self.send_text(text)
        return text

    async def send_text(self, text_or_bytes):
        try:
            await self.ws.send(text_or_bytes)
        except ConnectionClosed as e:
            raise CaseFail(f"connection closed before send ({e})") from None

    async def wait_for(self, pred, timeout, since=0, *, what=None) -> dict:
        """First JSON object at index >= since with pred(obj) true. CaseFail on timeout or close."""
        what = _describe(pred, what)
        deadline = time.monotonic() + timeout
        i = since
        while True:
            while i < len(self._objs):
                o = self._objs[i]
                i += 1
                if o is None:
                    continue
                try:
                    hit = pred(o)
                except Exception:
                    hit = False
                if hit:
                    return o
            if self.closed:
                raise CaseFail(f"connection closed ({self.close_reason}) while waiting for {what}")
            left = deadline - time.monotonic()
            if left <= 0:
                raise CaseFail(f"timed out after {timeout:g} s waiting for {what}")
            with suppress(asyncio.TimeoutError):
                await asyncio.wait_for(self._changed.wait(), left)

    async def wait_any(self, timeout, since=0) -> bool:
        """True when this connection has received any frame past index `since` within timeout."""
        deadline = time.monotonic() + timeout
        while len(self.frames) <= since:
            left = deadline - time.monotonic()
            if self.closed or left <= 0:
                return False
            with suppress(asyncio.TimeoutError):
                await asyncio.wait_for(self._changed.wait(), left)
        return True

    async def alive(self, timeout=2.0) -> bool:
        """Not closed and a ping gets its pong within timeout."""
        if self.closed:
            return False
        try:
            pong_waiter = await self.ws.ping()
            await asyncio.wait_for(pong_waiter, timeout)
            return not self.closed
        except (ConnectionClosed, asyncio.TimeoutError, RuntimeError):
            return False

    async def close(self):
        with suppress(Exception):
            await self.ws.close()
        if not self._reader.done():
            self._reader.cancel()
        with suppress(asyncio.CancelledError, Exception):
            await self._reader
        self.closed = True


# ---- stdin for --interactive (one reader thread for the whole run) -------------------------------

_stdin_queue: Queue = Queue()
_stdin_thread = None


def _start_stdin():
    global _stdin_thread
    if _stdin_thread is not None:
        return

    def reader():
        try:
            for line in sys.stdin:
                _stdin_queue.put(line)
        except (ValueError, OSError):
            pass
        _stdin_queue.put(None)

    _stdin_thread = threading.Thread(target=reader, name="kit-stdin", daemon=True)
    _stdin_thread.start()


class _Run:
    def __init__(self):
        self.next_id = FIRST_ID


class Ctx:
    """What a case gets: the URL, the target, helpers to connect and to decide the outcome."""

    def __init__(self, url, *, target="unity", interactive=False, duration=5.0,
                 structure_ids=None, server=None, run=None):
        self.url = url
        self.target = target
        self.interactive = interactive
        self.duration = duration
        self.structure_ids = (structure_ids if structure_ids is not None
                              else overlay_contract.default_structure_ids())
        self.server = server
        self._run = run or _Run()
        self._conns: list[Conn] = []

    async def connect(self) -> Conn:
        try:
            ws = await ws_connect(self.url, max_queue=None, close_timeout=3, open_timeout=5)
        except (OSError, WebSocketException, asyncio.TimeoutError) as e:
            raise CaseFail(f"cannot connect to {self.url}: {e}") from None
        conn = Conn(ws, self.structure_ids)
        self._conns.append(conn)
        return conn

    async def close_all(self):
        conns, self._conns = self._conns, []
        await asyncio.gather(*(c.close() for c in conns), return_exceptions=True)

    def new_id(self, prefix) -> str:
        n = self._run.next_id
        self._run.next_id += 1
        return f"{prefix}_{n}"

    def fail(self, msg):
        raise CaseFail(msg)

    def skip(self, msg):
        raise CaseSkip(msg)

    def manual(self, msg):
        raise CaseManual(msg)

    def check(self, cond, msg):
        if not cond:
            raise CaseFail(msg)

    async def server_saw(self, pred, timeout=2.0, since=0):
        """Raw frame the in-process replay received with pred(frame) true; None on Unity (no ack)."""
        if self.server is None:
            return None
        deadline = time.monotonic() + timeout
        i = since
        while True:
            frames = self.server.frames
            while i < len(frames):
                f = frames[i]
                i += 1
                try:
                    hit = pred(f)
                except Exception:
                    hit = False
                if hit:
                    return f
            if time.monotonic() >= deadline:
                raise CaseFail(f"replay server did not receive {_describe(pred, None)} within {timeout:g} s")
            await asyncio.sleep(0.02)

    async def need_stream(self, conn, timeout=3.0):
        if not await conn.wait_any(timeout):
            raise CaseSkip("no telemetry: start a task in Unity")

    async def confirm(self, question, timeout=120.0):
        """Ask the person at the screen. None when not interactive or no answer in time."""
        if not self.interactive:
            return None
        _start_stdin()
        print(f"ACTION: {question} [y/n]", file=sys.stderr, flush=True)
        deadline = time.monotonic() + timeout
        while time.monotonic() < deadline:
            try:
                line = _stdin_queue.get_nowait()
            except Empty:
                await asyncio.sleep(0.05)
                continue
            if line is None:  # stdin closed: every later question gets None at once
                _stdin_queue.put(None)
                return None
            return line.strip().lower() in ("y", "yes")
        return None


# ---- scenarios -----------------------------------------------------------------------------------

def scenario(name) -> dict:
    return overlay_contract.load_scenario(Path(overlay_contract.SCENARIOS_DIR) / f"{name}.json")


def scenario_command(name, id) -> dict:
    for step in scenario(name)["steps"]:
        send = step.get("send")
        if isinstance(send, dict) and send.get("id") == id:
            return dict(send)
    raise KeyError(f"no send with id {id!r} in scenario {name!r}")


# ---- in-process replay ---------------------------------------------------------------------------

class RecordingReplay(replay_server.Replay):
    """replay_server.Replay that also keeps every raw frame it received, in order."""

    def __init__(self, *args, **kwargs):
        super().__init__(*args, **kwargs)
        self.frames: list = []

    def on_message(self, msg):
        self.frames.append(msg)
        super().on_message(msg)


@dataclass
class ReplayHandle:
    url: str
    replay: RecordingReplay
    log: list = field(default_factory=list)


@asynccontextmanager
async def replay_in_process(session=SAMPLE, *, speed=10.0, loop=True, auto_answer=True,
                            late_header=True, host="127.0.0.1", port=0, quiet=True):
    header, timed = replay_server.load_session(session)
    if not timed:
        raise ValueError("session has no pose or event lines")
    logs: list = []
    old_log = replay_server.log
    ws_logger = logging.getLogger("websockets.server")
    old_level = ws_logger.level
    if quiet:
        replay_server.log = logs.append
    ws_logger.setLevel(logging.CRITICAL)
    rp = RecordingReplay(header, timed, speed, loop, auto_answer, False)
    rp.late_header = late_header
    play = None
    try:
        async with serve(rp.handler, host, port) as server:
            real_port = server.sockets[0].getsockname()[1]
            play = asyncio.create_task(rp.play(wait_for_client=True))
            try:
                yield ReplayHandle(f"ws://{host}:{real_port}", rp, logs)
            finally:
                play.cancel()
                with suppress(asyncio.CancelledError, Exception):
                    await play
                for handle in list(rp.pending_answers.values()):
                    handle.cancel()
                rp.pending_answers.clear()
    finally:
        replay_server.log = old_log
        ws_logger.setLevel(old_level)


# ---- running -------------------------------------------------------------------------------------

def load_cases() -> list[Result]:
    """Import every case module. A module that fails to import becomes a fail row."""
    failures = []
    for mod in CASE_MODULES:
        try:
            importlib.import_module(mod)
        except Exception as e:
            failures.append(Result(f"import:{mod}", "import", "fail", 0.0,
                                   f"{type(e).__name__}: {e}"))
    return failures


def select(names=None, skip=()) -> list[CaseInfo]:
    """Cases matching names (case or group, exactly), minus skip. ValueError on an unknown name."""
    known = set(CASES) | {c.group for c in CASES.values()}
    unknown = [n for n in list(names or ()) + list(skip or ()) if n not in known]
    if unknown:
        raise ValueError(f"unknown case or group: {', '.join(unknown)}")
    chosen = [c for c in CASES.values() if not names or c.name in names or c.group in names]
    skip = set(skip or ())
    return [c for c in chosen if c.name not in skip and c.group not in skip]


async def run_cases(url, *, names=None, skip=(), target="unity", interactive=False, duration=5.0,
                    structure_ids=None, server=None) -> list[Result]:
    load_cases()
    if structure_ids is None:
        structure_ids = overlay_contract.default_structure_ids()
    run = _Run()
    results = []
    for info in select(names, skip):
        ctx = Ctx(url, target=target, interactive=interactive, duration=duration,
                  structure_ids=structure_ids, server=server, run=run)
        limit = info.timeout + (INTERACTIVE_EXTRA_S if interactive else 0.0)
        start = time.monotonic()
        status, detail = "pass", ""
        try:
            out = await asyncio.wait_for(info.func(ctx), limit)
            detail = "" if out is None else str(out)
        except asyncio.TimeoutError:
            status, detail = "fail", f"timed out after {limit:g}s"
        except CaseFail as e:
            status, detail = "fail", str(e)
        except CaseSkip as e:
            status, detail = "skip", str(e)
        except CaseManual as e:
            status, detail = "manual", str(e)
        except Exception as e:
            status, detail = "fail", f"{type(e).__name__}: {e}"
            if getattr(sys.flags, "dev_mode", False):
                traceback.print_exc()
        finally:
            await ctx.close_all()
        results.append(Result(info.name, info.group, status, round(time.monotonic() - start, 3), detail))
    return results


def counts(results) -> dict:
    out = {s: 0 for s in STATUSES}
    for r in results:
        out[r.status] = out.get(r.status, 0) + 1
    return out
