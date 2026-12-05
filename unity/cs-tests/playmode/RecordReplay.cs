using System.IO;
using System.Linq;
using System.Text;
using SurgSim;

// Play mode script, run like Autopilot.cs through `unity command script eval --file` while the editor
// is in Play mode with the Bootstrap scene. Records unity/tools/samples/s_20261205_040314.jsonl to TGA
// frames at 5 fps with ReplayFrameRecorder and checks them.
// Output folder: the environment variable REPLAY_FRAMES_DIR if set (an absolute folder outside the
// repo; the recorder refuses anything inside it), else Application.temporaryCachePath/captures/<session_id>.
// FAIL if the recorder fails, the frame count is not ceil(duration * 5) + 1, the last frame is not at the
// recording's end, a frame is missing or of the wrong size, or the picture between the burned-in notice
// (top) and clock (bottom) is all one colour (nothing rendered). The last line is "PASS ..." or "FAIL ...".

static async Task Hold(float secs)
{
    float t0 = Time.unscaledTime;
    while (Time.unscaledTime - t0 < secs) await Task.Yield();
}

var log = new StringBuilder();
int Fps = 5;
string root = RepoPaths.RepoRoot;
string sample = root != null ? Path.Combine(root, "unity", "tools", "samples", "s_20261205_040314.jsonl") : null;
if (sample == null || !File.Exists(sample))
{
    log.AppendLine("FAIL sample not found: " + (sample ?? "(repo root not found)"));
    return log.ToString();
}
string outDir = System.Environment.GetEnvironmentVariable("REPLAY_FRAMES_DIR");

SessionRecording expected = SessionRecording.Load(sample);
int expectedCount = ReplayFrameRecorder.FrameCount(expected.Duration, Fps);
int sessionFilesBefore = Directory.Exists(RepoPaths.SessionsDir) ? Directory.GetFiles(RepoPaths.SessionsDir).Length : -1;

ReplayFrameRecorder rec = ReplayFrameRecorder.Begin(sample, string.IsNullOrEmpty(outDir) ? null : outDir, Fps, 1280, 720);
float t0 = Time.unscaledTime;
while (!rec.Done && Time.unscaledTime - t0 < 170f) await Task.Yield();
await Hold(0.2f);

var problems = new StringBuilder();
if (!rec.Done) problems.Append(" not done after 170 s (progress " + rec.Progress.ToString("F2") + ");");
if (rec.Failed) problems.Append(" recorder failed: " + rec.Error + ";");
if (rec.Files.Count != expectedCount) problems.Append(" frames " + rec.Files.Count + " != expected " + expectedCount + ";");

int flat = 0, missing = 0, wrongSize = 0;
FrameImage img = null;
foreach (string f in rec.Files)
{
    if (!File.Exists(f)) { missing++; continue; }
    int w, h;
    FrameImage.ReadTgaSize(f, out w, out h);
    if (w != 1280 || h != 720) { wrongSize++; continue; }
    if (img == null) img = new FrameImage(w, h);
    img.LoadTga(f);
    // Skip the notice band at the top and the clock band at the bottom: both are always drawn,
    // so a whole-image check could never see a blank render. Band height as in the recorder.
    int band = 8 + 2 * CaptureFont.LineHeight * System.Math.Max(1, h / 240);
    if (img.IsFlat(0, band, w, h - 2 * band)) flat++;
}
if (missing > 0) problems.Append(" " + missing + " frame file(s) missing;");
if (wrongSize > 0) problems.Append(" " + wrongSize + " frame(s) not 1280x720;");
if (flat > 0) problems.Append(" " + flat + " frame(s) all one colour between the notice and the clock;");
double lastT = expectedCount > 0 ? ReplayFrameRecorder.FrameTime(expectedCount - 1, expected.Duration, Fps) : -1.0;
if (System.Math.Abs(lastT - expected.Duration) > 1e-9) problems.Append(" last frame at t=" + lastT.ToString("F3") + " is not the recording end " + expected.Duration.ToString("F3") + ";");
if (rec.FlatFrames > 0) problems.Append(" " + rec.FlatFrames + " frame(s) had a blank render under the notice;");

var playback = Object.FindAnyObjectByType<SessionPlayback>();
if (playback != null && playback.IsReplaying) problems.Append(" replay still running after the capture;");
if (TelemetryHub.Instance != null && TelemetryHub.Instance.TaskRunning) problems.Append(" a live task is running after the capture;");
int sessionFilesAfter = Directory.Exists(RepoPaths.SessionsDir) ? Directory.GetFiles(RepoPaths.SessionsDir).Length : -1;
if (sessionFilesAfter != sessionFilesBefore) problems.Append(" sessions folder changed: " + sessionFilesBefore + " -> " + sessionFilesAfter + " files;");

log.AppendLine("folder=" + rec.OutputDir);
log.AppendLine("session=" + rec.SessionId + " duration=" + rec.Duration.ToString("F3") + " fps=" + Fps + " frames=" + rec.Files.Count + " expected=" + expectedCount
    + " seconds=" + (Time.unscaledTime - t0).ToString("F1"));
string folder = rec.OutputDir;
Object.Destroy(rec.gameObject);
log.AppendLine(problems.Length == 0 ? "PASS " + folder : "FAIL" + problems.ToString());
return log.ToString();
