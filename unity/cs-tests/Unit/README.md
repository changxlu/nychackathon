# Unit tests for B's Unity scripts, without opening Unity (WORK IN PROGRESS)

Status on 2026-12-05 00:20: **not finished**. The runner and the framework work. The Unity stand-in is about a third written, so only `--core-only` runs today. No test of B's scripts exists yet.

## Run

    ./unit-tests.sh --core-only        # works now: 6 framework self-checks, about 2 s
    ./unit-tests.sh                    # everything; fails to compile until Shim/ is complete
    ./unit-tests.sh --help             # --only FILE, --filter TEXT, --scripts DIR, --rules FILE.md, --list, --quiet, --out DIR

It compiles the real scripts under `unity/Assets/Scripts` with `Shim/` (a stand-in for the Unity API), `Framework/` and `Tests/` into one program and runs it on the Mono that ships inside the Unity editor. No project is opened. `--scripts DIR` points it at another checkout's `Assets/Scripts`.

## What is here

| Path | State |
|---|---|
| `unit-tests.sh` | done, tested |
| `Framework/TestFramework.cs` | done: `[Test]`, `[Rule(source, text)]`, `[KnownGap(reason)]`, `Check.*`, `SetUp`/`TearDown`, `[BeforeEachTest]`, `--rules` table |
| `Tests/Framework/FrameworkSelfTests.cs` | done, 6 pass |
| `Shim/API-SURFACE.md` | done: the 325 Unity and glTFast members B's scripts call, from the compiled assembly |
| `Shim/Environment.cs`, `Events.cs`, `Input.cs`, `Physics.cs` | written by agents that were stopped mid-run: not yet compiled (they need the missing Math and Objects shims), nobody has reviewed or run them |
| `Shim/` Math, Objects, World, Attributes, Rendering, ImGui, Ui, Json, GltFast | **missing** (408 compile errors, all "type not found") |
| `Tests/Core`, `Tests/Runtime`, `Tests/Playback`, `Tests/Instruments`, `Tests/Overlay` | **missing** |

## Rules agreed for this suite

- The stand-in stays thin: data holders and no-ops. Real behaviour only where B's logic reads the result (vector maths, Transform hierarchy, GameObject and Component bookkeeping, `JsonUtility.FromJson`) or where a test sets it (time, input, physics query results). Test controls live in namespace `UnityShim`, never on Unity types.
- Every test has a `// Checks:` comment naming the real behaviour of B's code it would catch. The suite tests B's logic, never the stand-in.
- A script whose logic lives mostly in Unity callbacks is skipped, not faked.
- `[Rule]` only cites rules that are written down (AGENTS.md section, contract, decision log).
- New files only, all under `unity/cs-tests/Unit/` (not `Tests/`: `Tests/SurgSim.Core.Tests.csproj` compiles every .cs below it).
- Do not copy Unity's C# source into the stand-in.

## Before calling this done

- Finish `Shim/`, write the tests, delete this WIP notice.
- Rebase on `b/instruments-physics` first: the main B session is rewriting `cs-tests/Tests/Program.cs`. No file here may define a second `Main` used by that project or reuse its test names.
