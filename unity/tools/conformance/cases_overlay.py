"""Overlay cases (AGENTS.md Contract 4, C to B): show and clear of each kind,
anchors, highlight, ttl expiry, pause, and the Contract 4 examples.

Contract 4 has no acknowledgement. Against Unity only "the connection is still
alive" is observable on the wire, so these cases report "wire only; visual
check in Unity" unless --interactive, where a person confirms what they see.
Against the in-process replay the server records every frame, so each sent
command is checked to arrive byte for byte.

Usage (through the runner):
    python3 unity/tools/conformance/run.py --replay -k overlay
    python3 unity/tools/conformance/run.py --url ws://localhost:8765 -k overlay --interactive
"""
import asyncio

from conformance import kit
from conformance.kit import case

GROUP = "overlay"
CASE_TIMEOUT = 15.0


async def _send(ctx, conn, cmd, tally):
    """Send one validated command; on replay, wait until the server saw it intact."""
    text = await conn.send_json(cmd)
    seen = await ctx.server_saw(lambda f, t=text: f == t)
    if seen is not None:
        tally.append(text)
    return text


async def _alive(ctx, conn, after):
    ctx.check(await conn.alive(), f"connection dropped after {after}")


async def _ask(ctx, question):
    """Ask a person on Unity with --interactive; fail on 'n'. No-op otherwise."""
    if ctx.target != "unity" or not ctx.interactive:
        return
    answer = await ctx.confirm(question)
    if answer is False:
        ctx.fail(f"visual check failed: {question}")


def _detail(ctx, tally):
    if ctx.server is not None:
        n = len(tally)
        return f"server received {n} frame{'' if n == 1 else 's'} intact"
    if ctx.target == "unity" and ctx.interactive:
        return "wire ok; visual check confirmed"
    return "wire only; visual check in Unity"


async def _show_then_clear(ctx, scenario, ids, question):
    """Show each id from a scenario, check alive, optional visual check, clear each, alive again."""
    conn = await ctx.connect()
    tally = []
    for cid in ids:
        await _send(ctx, conn, kit.scenario_command(scenario, cid), tally)
    await _alive(ctx, conn, "show " + ", ".join(ids))
    await _ask(ctx, question)
    for cid in ids:
        await _send(ctx, conn, {"cmd": "overlay_clear", "id": cid}, tally)
    await _alive(ctx, conn, "clear " + ", ".join(ids))
    return _detail(ctx, tally)


@case("overlay_show_clear_quiz", group=GROUP, timeout=CASE_TIMEOUT)
async def overlay_show_clear_quiz(ctx):
    """Quiz card q_101 (anchor null) is accepted and cleared by id without a disconnect."""
    return await _show_then_clear(ctx, "kinds", ["q_101"],
                                  "Is quiz card q_101 with three numbered options shown in the top-right corner?")


@case("overlay_show_clear_hint", group=GROUP, timeout=CASE_TIMEOUT)
async def overlay_show_clear_hint(ctx):
    """Hint card h_101 (anchor null) is accepted and cleared by id without a disconnect."""
    return await _show_then_clear(ctx, "kinds", ["h_101"],
                                  "Is a hint card reading 'Sample hint text.' in the top-right corner?")


@case("overlay_show_clear_label", group=GROUP, timeout=CASE_TIMEOUT)
async def overlay_show_clear_label(ctx):
    """Label l_101 anchored to gallbladder with a highlight is accepted and cleared by id."""
    return await _show_then_clear(ctx, "kinds", ["l_101"],
                                  "Is a label 'gallbladder' shown (near the gallbladder if the case has it, "
                                  "else in the top-right stack)?")


@case("overlay_show_clear_caption", group=GROUP, timeout=CASE_TIMEOUT)
async def overlay_show_clear_caption(ctx):
    """Caption c_101 is accepted and cleared by id without a disconnect."""
    return await _show_then_clear(ctx, "kinds", ["c_101"],
                                  "Is caption c_101 shown as bold text near the bottom center, "
                                  "clear of the center of the field?")


@case("overlay_anchor_null", group=GROUP, timeout=CASE_TIMEOUT)
async def overlay_anchor_null(ctx):
    """Hint h_201 with anchor null (screen corner) is accepted and cleared."""
    return await _show_then_clear(ctx, "anchors_highlight", ["h_201"],
                                  "Is hint h_201 in a screen corner (top-right stack)?")


@case("overlay_anchor_structure", group=GROUP, timeout=CASE_TIMEOUT)
async def overlay_anchor_structure(ctx):
    """Hint h_202 anchored to cystic_duct is accepted and cleared (unresolved anchors stack top-right)."""
    return await _show_then_clear(ctx, "anchors_highlight", ["h_202"],
                                  "Is hint h_202 pinned near the cystic duct (or in the top-right stack "
                                  "if this case has no cystic_duct, e.g. the peg task)?")


@case("overlay_highlight_list", group=GROUP, timeout=CASE_TIMEOUT)
async def overlay_highlight_list(ctx):
    """Label l_203 with highlight [cystic_duct, gallbladder] is accepted and cleared."""
    return await _show_then_clear(ctx, "anchors_highlight", ["l_203"],
                                  "Are both the cystic duct and the gallbladder outlined while l_203 "
                                  "is shown (nothing to outline in the peg task)?")


@case("overlay_ttl_expiry", group=GROUP, timeout=CASE_TIMEOUT)
async def overlay_ttl_expiry(ctx):
    """Caption c_301 with ttl_s 2 expires on its own; connection alive afterwards, no clear sent."""
    conn = await ctx.connect()
    tally = []
    await _send(ctx, conn, kit.scenario_command("ttl_pause", "c_301"), tally)
    await asyncio.sleep(2.5)
    await _alive(ctx, conn, "ttl expiry of c_301")
    await _ask(ctx, "Did caption c_301 vanish after about 2 s?")
    return _detail(ctx, tally)


@case("overlay_pause_true", group=GROUP, timeout=CASE_TIMEOUT)
async def overlay_pause_true(ctx):
    """Quiz q_302 with pause true is accepted and cleared by id without a disconnect."""
    conn = await ctx.connect()
    tally = []
    await _send(ctx, conn, kit.scenario_command("ttl_pause", "q_302"), tally)
    await _alive(ctx, conn, "show q_302 (pause true)")
    await _ask(ctx, "Is physics paused (pegs and tools frozen) while q_302 is shown?")
    await _send(ctx, conn, {"cmd": "overlay_clear", "id": "q_302"}, tally)
    await _alive(ctx, conn, "clear q_302")
    await _ask(ctx, "Did physics resume after q_302 cleared?")
    return _detail(ctx, tally)


@case("overlay_contract_examples", group=GROUP, timeout=CASE_TIMEOUT)
async def overlay_contract_examples(ctx):
    """The three AGENTS.md Contract 4 example commands, in order, are accepted without a disconnect."""
    conn = await ctx.connect()
    tally = []
    steps = kit.scenario("contract4_examples")["steps"]
    for i, step in enumerate(steps):
        if "send" in step:
            await _send(ctx, conn, step["send"], tally)
            await _alive(ctx, conn, f"step {i} ({step['send'].get('cmd')} {step['send'].get('id')})")
        elif "wait_s" in step:
            await asyncio.sleep(float(step["wait_s"]))
        else:
            ctx.fail(f"step {i}: contract4_examples uses only send and wait_s, got {sorted(step)}")
    await _ask(ctx, "Did quiz q_014 and caption c_015 appear, and q_014 disappear after about 1 s "
                    "while c_015 stayed?")
    return _detail(ctx, tally)
