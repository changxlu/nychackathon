# Contact feedback

Status: implemented in `unity/Assets/Scripts/Runtime/Feedback/`, tests in `unity/cs-tests/feedback/` (`run.sh`). This file is the design and the API the code follows.


Goal: the learner HEARS, FEELS (controller rumble) and SEES (edge flash) what the telemetry record says
happened: tissue contact, critical contact, drop, clip, cut, step done, task start and end.
Everything is data-driven from one JSON file so an institution can retune or silence it without code.

## Hard rules
- NEW FILES ONLY. Never edit an existing file in the repo. Never touch TelemetryHub, Bootstrap, DesktopInput,
  Packages/manifest.json, AGENTS.md, TASKS.md, COMMUNICATION.md, /contracts.
- No downloaded audio or assets. Every sound is a generated tone.
- No new telemetry events, no new IDs, nothing written to the session file or the socket.
- No numbers shown to the learner. No scoring. No wording about certification.
- The feedback is driven ONLY by the recorded telemetry lines (the session .jsonl that TelemetryHub writes and
  flushes line by line). A cue plays if and only if the matching line is in the record. No direct physics polling.
- Nothing here may ever throw into Unity's frame loop or log an error in a normal run
  (the play test fails on any console error). Debug.LogError is only for a broken custom config.
- C# 9, .NET Standard 2.1 API surface, `#nullable` off, no implicit usings, must also compile on Unity's Mono.
  The pure files compile with TreatWarningsAsErrors: no unused variables, fields or usings that warn.
- No LINQ and no per-frame allocations in code that runs every frame.
- Namespace for everything: `SurgSim.Feedback`. Existing code: `SurgSim` (Runtime) and `SurgSim.Core` (pure).

## Files (worktree <repo root>)
Pure C# (NO `using UnityEngine`), folder unity/Assets/Scripts/Runtime/Feedback/Core/
- MiniJson.cs, FeedbackConfig.cs, TelemetryLine.cs, CueEngine.cs, RumbleRouting.cs, ToneSynth.cs, SessionTail.cs
Unity layer, folder unity/Assets/Scripts/Runtime/Feedback/
- FeedbackDriver.cs, FeedbackAudio.cs, FeedbackFlash.cs, FeedbackRumble.cs
Data
- unity/Assets/Scripts/Runtime/Feedback/Resources/SurgSimFeedback/feedback.json  (default config, loaded as a TextAsset)
Tests (new folder)
- unity/cs-tests/feedback/FeedbackTests.csproj, Program.cs, run.sh
Do NOT create .meta files or a README: the lead does that.

## Facts about the existing code (read-only, in the worktree)
- unity/Assets/Scripts/Runtime/TelemetryHub.cs: `TelemetryHub.Instance`, `bool TaskRunning`, `double TaskTime`,
  `string SessionId`, `string SessionPath` (set in BeginTask, stays set after the session closes), no event for
  emitted lines. Lines: file first, flushed after every line (Core/SessionWriter.cs opens the file with
  FileAccess.Write, FileShare.Read).
- Line formats (Core/TelemetryLines.cs), one JSON object per line:
  header `{"schema_version":1,"session_id":"s_..","user_id":"u_01","task_id":"fls_peg_transfer","case_id":"case_000","mode":"practice"}`
  pose   `{"t":12.34,"tool":"grasper_L","pos":[x,y,z],"rot":[x,y,z,w],"jaw":0.8,"contact":"gallbladder","force":null}`  (30 Hz per tool; contact is a structure ID or null)
  event  `{"t":12.4,"event":"critical_contact:cystic_duct","tool":"hook"}`  (tool is optional)
  overlay answer `{"t":31.2,"event":"overlay_answer","id":"q_014","choice":0}`
- Closed event list: task_start, task_end, step_complete:<step>, drop, critical_contact:<structure_id>,
  clip_placed:<structure_id>, cut:<structure_id>, overlay_answer, talk_start, talk_end.
- Tool IDs: grasper_L, grasper_R, scissors, clip_applier, hook. Modes: practice, assessed.
- Tissue values (Contract 1): soft, duct, vessel, bone, rigid. `SurgSim.AnatomyStructure` (MonoBehaviour) has
  public fields `string Id; bool Critical; string Tissue;`.
- `SurgSim.RepoPaths.HasFlag("-x")` and `RepoPaths.Arg("-x")` read command-line switches.
- Real recorded sessions for tests: unity/tools/samples/s_sample_peg.jsonl and s_20261205_052700.jsonl.
  Each has exactly: 1 task_start, 1 drop (with a tool), 1 talk_start, 1 talk_end, 1 overlay_answer,
  step_complete:transfer_out, step_complete:transfer_back, 1 task_end, and contact is null on every pose line.
- Existing test style to copy: unity/cs-tests/Tests/Program.cs and SurgSim.Core.Tests.csproj (console runner,
  no test framework, prints `ok   name` / `FAIL name`, last line `passed=N failed=M`, exit code 0 or 1).

## Config format (feedback.json), snake_case
```json
{
  "schema_version": 1,
  "master_volume": 0.6,
  "master_rumble": 1.0,
  "flash": {"enabled": true, "min_interval_s": 0.5},
  "assessed": {"neutral": true, "coaching": false},
  "cues": {
    "touch_soft":   {"class":"neutral","cooldown_s":0.15,
                     "tone":{"wave":"sine","freq_hz":170,"duration_s":0.06,"volume":0.22,"attack_s":0.005,"release_s":0.04},
                     "rumble":{"amplitude":0.18,"duration_s":0.04,"hand":"tool"}},
    "touch_duct":   {"class":"neutral","cooldown_s":0.15,
                     "tone":{"wave":"sine","freq_hz":260,"duration_s":0.05,"volume":0.22,"attack_s":0.005,"release_s":0.035},
                     "rumble":{"amplitude":0.22,"duration_s":0.04,"hand":"tool"}},
    "touch_vessel": {"class":"neutral","cooldown_s":0.15,
                     "tone":{"wave":"sine","freq_hz":220,"duration_s":0.06,"volume":0.22,"attack_s":0.005,"release_s":0.04},
                     "rumble":{"amplitude":0.22,"duration_s":0.05,"hand":"tool"}},
    "touch_hard":   {"class":"neutral","cooldown_s":0.15,
                     "tone":{"wave":"triangle","freq_hz":520,"duration_s":0.03,"volume":0.25,"attack_s":0.002,"release_s":0.02},
                     "rumble":{"amplitude":0.35,"duration_s":0.03,"hand":"tool"}},
    "clip":         {"class":"neutral","cooldown_s":0.2,
                     "tone":{"wave":"triangle","freq_hz":1400,"duration_s":0.02,"volume":0.3,"attack_s":0.001,"release_s":0.012},
                     "rumble":{"amplitude":0.6,"duration_s":0.03,"hand":"tool"}},
    "cut":          {"class":"neutral","cooldown_s":0.2,
                     "tone":{"wave":"noise","duration_s":0.045,"volume":0.25,"attack_s":0.002,"release_s":0.03},
                     "rumble":{"amplitude":0.45,"duration_s":0.04,"hand":"tool"}},
    "task_start":   {"class":"neutral","cooldown_s":1.0,
                     "tone":{"wave":"sine","freq_hz":440,"duration_s":0.1,"volume":0.2,"attack_s":0.01,"release_s":0.06}},
    "task_end":     {"class":"neutral","cooldown_s":1.0,
                     "tone":{"wave":"sine","freq_hz":660,"freq_end_hz":880,"duration_s":0.25,"volume":0.25,"attack_s":0.01,"release_s":0.1},
                     "rumble":{"amplitude":0.3,"duration_s":0.15,"hand":"both"}},
    "drop":         {"class":"coaching","cooldown_s":0.3,
                     "tone":{"wave":"sine","freq_hz":330,"freq_end_hz":165,"duration_s":0.18,"volume":0.35,"attack_s":0.005,"release_s":0.08},
                     "rumble":{"amplitude":0.5,"duration_s":0.12,"hand":"tool"}},
    "step_done":    {"class":"coaching","cooldown_s":0.5,
                     "tone":{"wave":"sine","freq_hz":520,"freq_end_hz":780,"duration_s":0.16,"volume":0.25,"attack_s":0.01,"release_s":0.07}},
    "critical_warning": {"class":"coaching","cooldown_s":1.0,
                     "tone":{"wave":"square","freq_hz":620,"freq_end_hz":440,"duration_s":0.13,"volume":0.4,"attack_s":0.005,"release_s":0.04,"repeats":2,"gap_s":0.07},
                     "rumble":{"amplitude":0.9,"duration_s":0.3,"hand":"both"},
                     "flash":{"color":[1,0.15,0.1,0.55],"duration_s":0.4}}
  },
  "events":  {"task_start":"task_start","task_end":"task_end","drop":"drop","step_complete":"step_done",
              "critical_contact":"critical_warning","clip_placed":"clip","cut":"cut"},
  "contact": {"soft":"touch_soft","duct":"touch_duct","vessel":"touch_vessel","bone":"touch_hard","rigid":"touch_hard","default":"touch_soft"}
}
```
Classes: `neutral` = instrument and tissue feel plus session markers; `coaching` = tells the learner an error or
a success happened. In an assessed session only the classes switched on under "assessed" play (default: neutral
only), matching Contract 4 (assessed: no hints).

## Exact public API (signatures are binding; other files are written against them in parallel)

### Core/MiniJson.cs
```csharp
namespace SurgSim.Feedback {
  public static class MiniJson {
    public const int MaxLength = 1048576; public const int MaxDepth = 32;
    // objects -> Dictionary<string,object> (ordinal keys, last duplicate wins); arrays -> List<object>;
    // strings -> string; numbers -> double (finite only); true/false -> bool; null -> null.
    // Whole input must be one JSON value (leading/trailing whitespace allowed). Never throws.
    public static bool TryParse(string json, out object value, out string error);
    public static Dictionary<string, object> AsObject(object v);   // null if v is not an object
    public static List<object> AsArray(object v);                  // null if v is not an array
    public static string GetString(Dictionary<string, object> o, string key);   // null if o null, key absent or not a string
    public static bool TryGetNumber(Dictionary<string, object> o, string key, out double n);
    public static bool TryGetBool(Dictionary<string, object> o, string key, out bool b);
  }
}
```
Strict JSON: handles \" \\ \/ \b \f \n \r \t \uXXXX (keeps surrogate pairs), numbers with InvariantCulture,
rejects NaN/Infinity, leading zeros like 01, trailing commas, comments, unterminated input, depth > MaxDepth,
length > MaxLength. `error` is a short message with the character offset.

### Core/FeedbackConfig.cs
```csharp
namespace SurgSim.Feedback {
  public enum CueClass { Neutral, Coaching }
  public enum Waveform { Sine, Triangle, Square, Noise }
  public sealed class ToneSpec {
    public Waveform Wave = Waveform.Sine;
    public double FreqHz = 440;      // 40..8000
    public double FreqEndHz = 0;     // 0 = no sweep, else 40..8000 (linear sweep across each pulse)
    public double DurationS = 0.08;  // 0.005..1.0, one pulse
    public double Volume = 0.3;      // 0..1
    public double AttackS = 0.005;   // 0..DurationS
    public double ReleaseS = 0.03;   // 0..DurationS
    public int Repeats = 1;          // 1..4
    public double GapS = 0.06;       // 0..0.5
  }
  public sealed class RumbleSpec {
    public double Amplitude = 0.3;   // 0..1
    public double DurationS = 0.05;  // 0.01..1.0
    public string Hand = "tool";     // "tool" | "both" | "left" | "right"
  }
  public sealed class FlashSpec {
    public double R = 1, G = 0, B = 0, A = 0.6;   // each 0..1
    public double DurationS = 0.35;               // 0.05..1.0
  }
  public sealed class CueSpec {
    public string Name;
    public CueClass Class = CueClass.Coaching;
    public bool Enabled = true;
    public double CooldownS = 0.15;  // 0..10, per cue and tool
    public ToneSpec Tone;            // null = silent
    public RumbleSpec Rumble;        // null = none
    public FlashSpec Flash;          // null = none
  }
  public sealed class FeedbackConfig {
    public const int SchemaVersion = 1;
    public const double MinFlashIntervalFloorS = 0.34;   // never more than 3 flashes in any second
    public static readonly string[] EventKeys = { "task_start", "task_end", "drop", "step_complete", "critical_contact", "clip_placed", "cut" };
    public static readonly string[] TissueKeys = { "soft", "duct", "vessel", "bone", "rigid", "default" };
    public double MasterVolume = 0.6;         // 0..1
    public double MasterRumble = 1.0;         // 0..1
    public bool FlashEnabled = true;
    public double MinFlashIntervalS = 0.5;    // clamped to >= MinFlashIntervalFloorS, <= 10
    public bool AssessedNeutral = true;
    public bool AssessedCoaching = false;
    public readonly Dictionary<string, CueSpec> Cues = new Dictionary<string, CueSpec>(StringComparer.Ordinal);
    public readonly Dictionary<string, string> EventCues = new Dictionary<string, string>(StringComparer.Ordinal);
    public readonly Dictionary<string, string> ContactCues = new Dictionary<string, string>(StringComparer.Ordinal);
    public static FeedbackConfig Defaults();   // same content as the shipped feedback.json, built in code
    // Never throws, never returns null. Starts from an EMPTY config (not Defaults) and fills what the JSON gives;
    // scalar settings missing from the JSON keep the field initialisers above. If the text is not a JSON object,
    // adds a problem and returns Defaults(). `problems` (may be null) gets one plain-English line per issue.
    public static FeedbackConfig Parse(string json, List<string> problems);
    public CueSpec CueForEvent(string eventKey);        // null if unmapped, cue missing or cue disabled
    public CueSpec CueForContact(string tissueOrNull);  // tissue's cue, else the "default" cue, else null (also null if disabled)
    public bool AllowsInMode(CueSpec cue, string mode); // mode "assessed" -> per class switches; anything else -> true
  }
}
```
Parse reports as problems (and then ignores or clamps): schema_version missing or not 1; unknown top-level key;
unknown key inside a cue/tone/rumble/flash/flash-settings/assessed object; unknown event key (not in EventKeys);
unknown tissue key (not in TissueKeys); a mapping that names a cue that does not exist; a number out of range
(clamped, reported); a wrong type; unknown wave / class / hand string (default kept); a cue with no tone, no
rumble and no flash; attack_s + release_s > duration_s (both scaled down to fit, reported); "color" not an array of 3 or 4 numbers.
The shipped feedback.json must parse with ZERO problems and equal Defaults() field by field (a test checks it).

### Core/TelemetryLine.cs
```csharp
namespace SurgSim.Feedback {
  public enum LineKind { Unknown, Header, Pose, Event }
  public struct TelemetryLine {
    public LineKind Kind;
    public double T;             // pose and event; 0 for header
    public string Tool;          // pose: tool id; event: tool id or null
    public string Contact;       // pose: structure id or null
    public string Event;         // event: full text, e.g. "critical_contact:cystic_duct"
    public string Mode;          // header
    public string TaskId;        // header
    public string SessionId;     // header
    // false for null, blank, invalid JSON, non-object, or an unrecognised shape. Never throws.
    // Header = has string "session_id" and string "mode" and no "t". Event = number "t" and string "event".
    // Pose = number "t", string "tool" and a "pos" key. Checked in that order.
    public static bool TryParse(string line, out TelemetryLine parsed);
    // "critical_contact:cystic_duct" -> key "critical_contact", arg "cystic_duct"; "drop" -> key "drop", arg null;
    // null or "" -> key null, arg null. Splits at the FIRST ':'.
    public static void SplitEvent(string evt, out string key, out string arg);
  }
}
```

### Core/CueEngine.cs
```csharp
namespace SurgSim.Feedback {
  public struct CueRequest {
    public CueSpec Cue;          // never null
    public string Trigger;       // "event:<key>" (e.g. "event:drop") or "contact"
    public string Tool;          // tool id or null
    public string StructureId;   // structure id or null
    public double T;             // telemetry time of the line
  }
  public sealed class CueEngine {
    public const double CriticalMaskS = 0.5;
    public CueEngine(FeedbackConfig config, Func<string, string> tissueOf);  // tissueOf(structureId) -> tissue or null; the delegate itself may be null
    public string Mode { get; }              // "practice" until a header says "assessed"
    public string SessionId { get; }         // from the last header, or null
    public int LinesSeen { get; }
    public int CuesIssued { get; }
    public int CuesSuppressed { get; }       // dropped by cooldown or by the assessed-mode gate
    public int CountOf(string cueName);      // issued count for a cue name in this session
    public string Summary();                 // e.g. "drop=1 step_done=2 task_end=1 task_start=1" (names sorted ordinal), "none" if nothing issued
    public void Reset();                     // forget session state and counters
    public void Feed(string line, List<CueRequest> output);   // appends 0..n requests. Never throws. output must not be null
  }
}
```
Rules of Feed, in order:
1. TelemetryLine.TryParse fails -> LinesSeen++ and return.
2. Header -> Reset(), then Mode = "assessed" only if header mode == "assessed", SessionId from the header.
3. Event -> SplitEvent. Key not in FeedbackConfig.EventKeys (overlay_answer, talk_start, talk_end, anything
   else) -> nothing. Else cue = config.CueForEvent(key). StructureId = arg for critical_contact, clip_placed and
   cut; null otherwise. For critical_contact remember (structure, T) for rule 4, but only when the cue is
   non-null and allowed in the current mode (an assessed session must not lose the touch sound on a critical
   structure when no warning plays: the missing sound would be a hint).
4. Pose -> per tool, compare Contact with that tool's previous Contact. Only a change TO a non-null id (from null
   or from a different id) is a contact start. The first pose line of a tool with a non-null contact counts as a
   start. Contact start on structure X: if a critical_contact:X event was seen with 0 <= T - Tcrit <= CriticalMaskS
   then no contact cue (the warning already covers it); else cue = config.CueForContact(tissueOf(X)).
5. Gates applied to every candidate cue, in this order: cue null -> nothing; !config.AllowsInMode(cue, Mode) ->
   CuesSuppressed++ ; cooldown: key = cue.Name + "|" + (tool ?? ""), if a previous issue exists with
   0 <= T - lastT < cue.CooldownS -> CuesSuppressed++ ; otherwise issue: append CueRequest, record T, count it.
   If T < lastT (clock went backwards without a header) the cue is issued and lastT replaced.

### Core/RumbleRouting.cs
```csharp
namespace SurgSim.Feedback {
  public static class RumbleRouting {
    // hand "both" -> both; "left"; "right"; "tool" (or null/unknown): tool id ending "_L" -> left only,
    // ending "_R" -> right only, any other tool or null -> both.
    public static void HandsFor(string hand, string toolId, out bool left, out bool right);
  }
}
```

### Core/ToneSynth.cs
```csharp
namespace SurgSim.Feedback {
  public static class ToneSynth {
    public const int MaxSamples = 288000;
    public static double TotalDurationS(ToneSpec spec);          // Repeats*DurationS + (Repeats-1)*GapS, 0 for null
    // Mono PCM, every value in [-Volume, +Volume]. Length = round(TotalDurationS * sampleRate), capped at MaxSamples.
    // Empty array for null spec, sampleRate < 8000 or > 192000, or zero length. Never throws.
    public static float[] Render(ToneSpec spec, int sampleRate);
  }
}
```
Each pulse: linear attack from exactly 0 and linear release to exactly 0 (first and last sample of every pulse
are 0, so no click); gaps are 0. Phase is accumulated sample by sample so a sweep has no jumps. Sine, triangle,
square (square scaled by 0.6 so it is not louder than sine), noise = deterministic LCG with a fixed seed (same
output every call). Defensive clamping of spec values (the spec may not have passed through Parse).

### Core/SessionTail.cs
```csharp
namespace SurgSim.Feedback {
  public sealed class SessionTail : IDisposable {
    public const int MaxLineBytes = 65536;
    // fromStart true: read from byte 0. fromStart false: output the first line (the header) on the first read,
    // then continue from the end of the file as it was at open time. Never throws; IsOpen false if the open failed.
    public SessionTail(string path, bool fromStart);
    public string Path { get; }
    public bool IsOpen { get; }
    // Appends complete lines (without the "\n") written since the last call; keeps an unfinished last line for
    // the next call. Returns the number appended (at most maxLines; the rest comes on the next call). Never throws.
    public int ReadNewLines(List<string> output, int maxLines = 2000);
    public void Dispose();
  }
}
```
Opens with FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete (the writer holds the file
with FileShare.Read). UTF-8 through a persistent Decoder so a multi-byte character split across two reads is
kept. A line longer than MaxLineBytes is dropped. If the file became shorter than the read position, start again
from 0. If the file vanished or a read fails, IsOpen becomes false. Empty lines are skipped. A trailing "\r" is trimmed.

### FeedbackRumble.cs (Unity)
```csharp
namespace SurgSim.Feedback {
  public interface IRumbleSink { bool Available { get; } void Pulse(bool left, bool right, float amplitude, float durationS); }
  public static class FeedbackRumble {
    public static IRumbleSink Sink;   // null = use the built-in XR sink. VR input code may assign its own.
    public static bool Available { get; }
    public static void Pulse(CueSpec cue, string toolId, float masterRumble);   // no-op if cue.Rumble null or nothing available. Never throws
  }
}
```
Built-in sink: XR controller haptics found BY REFLECTION (the project does not enable com.unity.modules.xr, so
there must be NO compile-time reference to UnityEngine.XR). Look up the types once, cache MethodInfos, and if
anything is missing set Available = false and log ONE Debug.Log line. Verify every type, method and enum value
name against the installed editor's assembly, do not trust memory:
/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/Resources/Scripting/Managed/UnityEngine/UnityEngine.XRModule.dll

### FeedbackAudio.cs (Unity)
```csharp
namespace SurgSim.Feedback {
  public sealed class FeedbackAudio {
    public FeedbackAudio(Transform parent);                     // builds a child GameObject with 4 AudioSources (2D, playOnAwake false)
    public void Play(CueSpec cue, float masterVolume);           // no-op if cue.Tone null. Clip cached per cue name. Never throws
    public void Dispose();                                       // destroys cached clips and the child object
  }
}
```
Clip = ToneSynth.Render(cue.Tone, rate) with rate = AudioSettings.outputSampleRate (44100 if <= 0), created
with AudioClip.Create(name, length, 1, rate, false) + SetData. PlayOneShot(clip, masterVolume) round-robin.

### FeedbackFlash.cs (Unity)
```csharp
namespace SurgSim.Feedback {
  public sealed class FeedbackFlash : MonoBehaviour {
    public void Show(FlashSpec spec, double minIntervalS);       // ignored if the last accepted flash started less than max(minIntervalS, FeedbackConfig.MinFlashIntervalFloorS) ago (unscaled time)
    public int FlashesShown { get; }
  }
}
```
OnGUI draws four edge bars only (thickness = 3% of the smaller screen side) with Texture2D.whiteTexture, colour
from the spec, alpha fading linearly to 0 over DurationS on unscaled time. It never covers the centre of the
view or the instrument tips (Contract 4 overlay rule), draws no controls and consumes no input. Nothing is drawn
when no flash is active (return at the top of OnGUI).

### FeedbackDriver.cs (Unity)
```csharp
namespace SurgSim.Feedback {
  [DefaultExecutionOrder(1000)]
  public sealed class FeedbackDriver : MonoBehaviour {
    public static FeedbackDriver Instance { get; private set; }
    public static bool Muted;                          // sound off; rumble and flash unaffected
    public FeedbackConfig Config { get; private set; }
    public CueEngine Engine { get; private set; }
    public string ConfigSource { get; private set; }   // "built-in", "resource" or the override file path
    public event Action<CueRequest> CuePlayed;
    public void FeedLine(string line);                 // public so session playback can push recorded lines later
  }
}
```
- Installs itself: `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] static void Install()`
  creates GameObject "Feedback" with the driver unless RepoPaths.HasFlag("-noBootstrap") or
  RepoPaths.HasFlag("-noFeedback") or an Instance already exists. `-feedbackMute` sets Muted = true.
- Config: file at RepoPaths.Arg("-feedbackConfig") if given and readable, else
  Resources.Load<TextAsset>("SurgSimFeedback/feedback"), else FeedbackConfig.Defaults(). Every problem from
  Parse is logged with Debug.LogError("[Feedback] config: " + problem). An unreadable override file is one
  LogError and falls through to the resource.
- LateUpdate: hub = TelemetryHub.Instance (null -> return). If hub.SessionPath differs from the path being
  tailed and is not the path already finished: dispose the old tail, open new SessionTail(path,
  fromStart: hub.TaskTime < 2.0). Read new lines into a reused List<string>, FeedLine each. When the hub is no
  longer running a task and the tail has been drained once more, log one line
  `[Feedback] session <id>: <CuesIssued> cues (<Engine.Summary()>), <CuesSuppressed> suppressed, config <ConfigSource>`
  with Debug.Log, dispose the tail and remember that path as finished.
- FeedLine: Engine.Feed(line, reusedList); for each request: audio (unless Muted) with Config.MasterVolume,
  FeedbackRumble.Pulse(cue, tool, MasterRumble), flash if cue.Flash != null and Config.FlashEnabled, then CuePlayed.
- tissueOf: Dictionary<string,string> built from FindObjectsByType<AnatomyStructure>(FindObjectsSortMode.None);
  rebuilt when an id is not found, at most once per second (unscaled time).
- Every Unity callback body is wrapped so an exception is caught and logged once per session with
  Debug.LogWarning (never LogError, never rethrown).
- OnDestroy: dispose tail and audio, clear Instance.

### Tests (unity/cs-tests/feedback/)
FeedbackTests.csproj: console app like ../Tests/SurgSim.Core.Tests.csproj, compiles
`..\..\Assets\Scripts\Runtime\Feedback\Core\**\*.cs` plus Program.cs, TreatWarningsAsErrors true,
LangVersion 9.0, Nullable disable, ImplicitUsings disable. run.sh: `dotnet run --project` it, pass through the
exit code, print the last line. Program.cs covers every pure file (see each API above), including: the shipped
feedback.json parses with zero problems and equals Defaults(); both real sample sessions replayed through
CueEngine with Defaults() give exactly task_start=1, drop=1, step_done=2, task_end=1 and no other cue; a
synthetic chole session (contact starts on soft, duct and bone structures, critical contact masking, cooldown,
assessed gating, reset on a second header); ToneSynth invariants for every default cue; SessionTail on a temp
file that grows between reads, with a half-written last line and a multi-byte character split across writes;
tests run under a comma-decimal culture (de-DE) like the existing runner. Paths to the repo files are found by
walking up from AppContext.BaseDirectory to the folder that holds AGENTS.md.
