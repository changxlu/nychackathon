using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Turns a recorded session into a numbered sequence of TGA frames, deterministically and with
    /// nobody at the keyboard (PLAN.md Phase 3: screen capture for the fallback demo). Created on
    /// demand with Begin; never installed by default.
    ///
    /// How: starts a replay through SessionPlayback's public API, keeps it paused, and for every
    /// frame time t = k / fps from 0 to the recording's Duration (plus one last frame at exactly
    /// Duration when Duration * fps is not a whole number, so the final pose is shown) seeks there, lets one frame of the
    /// scene update, renders the main camera into a RenderTexture, reads the pixels back, burns the
    /// notice into them and writes frame_NNNNNN.tga (FrameImage). One frame per coroutine step, so
    /// the editor stays responsive. frames_to_png.py (unity/cs-tests/playmode) makes PNGs and prints
    /// the ffmpeg command for an mp4.
    ///
    /// HONESTY (AGENTS.md 2.6): every frame carries, in its pixels, "REPLAY of &lt;session_id&gt;" and
    /// "Not for clinical use. Simulated training task.", so a capture is never mistaken for a live or
    /// scored attempt. The text is drawn into the read-back pixels (CaptureFont), because IMGUI and
    /// screen-space-overlay canvases are not part of a camera render; each frame is checked to carry
    /// it before it is written.
    ///
    /// SIDE EFFECTS: none on telemetry. This class never calls TelemetryHub, never opens a session
    /// file for writing, refuses to run while a live task or another replay is running (instead of
    /// aborting it), and ends with SessionPlayback.Stop, which gives the scene back. It writes only
    /// into the output folder: by default Application.temporaryCachePath/captures/&lt;session_id&gt;,
    /// never anywhere inside the repo (frames are large and no .gitignore rule covers them). Old
    /// frame_NNNNNN.tga files in the output folder are deleted first so a sequence never mixes runs;
    /// no other file there is touched except frames.txt (a short description of the run).
    /// </summary>
    public class ReplayFrameRecorder : MonoBehaviour
    {
        /// <summary>Default frames per second.</summary>
        public const int DefaultFps = 15;
        /// <summary>Default frame width in pixels.</summary>
        public const int DefaultWidth = 1280;
        /// <summary>Default frame height in pixels.</summary>
        public const int DefaultHeight = 720;
        /// <summary>Smallest accepted frame size; below it the notice would not fit legibly.</summary>
        public const int MinWidth = 320, MinHeight = 180;
        /// <summary>Second line burned into every frame.</summary>
        public const string NoticeLine = "Not for clinical use. Simulated training task.";
        /// <summary>Frame file names: FramePrefix + six digits + FrameExtension.</summary>
        public const string FramePrefix = "frame_", FrameExtension = ".tga";

        /// <summary>Session file path or id as passed to Begin.</summary>
        public string Source { get; private set; }
        /// <summary>session_id of the recording, once it is loaded.</summary>
        public string SessionId { get; private set; }
        /// <summary>Folder the frames are written to (absolute).</summary>
        public string OutputDir { get; private set; }
        public int Fps { get; private set; }
        public int Width { get; private set; }
        public int Height { get; private set; }
        /// <summary>Recording length in seconds (largest t).</summary>
        public double Duration { get; private set; }
        /// <summary>Number of frames this run will write: FrameCount(Duration, Fps).</summary>
        public int ExpectedFrames { get; private set; }
        /// <summary>0..1, frames written over ExpectedFrames.</summary>
        public float Progress { get; private set; }
        /// <summary>The run finished (successfully or not); the scene has been given back.</summary>
        public bool Done { get; private set; }
        /// <summary>The run stopped on an error; see Error.</summary>
        public bool Failed { get; private set; }
        /// <summary>Why the run failed, or null.</summary>
        public string Error { get; private set; }
        /// <summary>Absolute paths of the frames written, in order.</summary>
        public IList<string> Files { get { return _files; } }
        /// <summary>Frames whose pixels (notice excluded) were all one colour: nothing was rendered.</summary>
        public int FlatFrames { get; private set; }

        readonly List<string> _files = new List<string>();
        SessionPlayback _playback;
        bool _startedReplay;
        bool _savedLoop;
        Camera _camera;
        RenderTexture _savedTarget;
        bool _cameraTaken;
        RenderTexture _rt;
        Texture2D _readback;

        /// <summary>
        /// Creates a recorder on a new GameObject and starts it. Check Done / Failed / Error each
        /// frame; destroy the GameObject when finished with the results. Needs Play mode and a scene
        /// built by Bootstrap (SessionPlayback and a camera). outputDir null or empty means
        /// Application.temporaryCachePath/captures/&lt;session_id&gt;.
        /// </summary>
        public static ReplayFrameRecorder Begin(string sessionPathOrId, string outputDir = null,
                                                int fps = DefaultFps, int width = DefaultWidth, int height = DefaultHeight)
        {
            var go = new GameObject("ReplayFrameRecorder");
            var rec = go.AddComponent<ReplayFrameRecorder>();
            rec.Source = sessionPathOrId;
            rec.Fps = fps;
            rec.Width = width;
            rec.Height = height;
            rec.OutputDir = outputDir;
            rec.StartCoroutine(rec.Run());
            return rec;
        }

        /// <summary>
        /// Number of frames for a recording of this length: ceil(duration * fps) + 1. Frame k is at
        /// t = min(duration, k / fps), so the last frame is always at exactly duration (the final pose).
        /// </summary>
        public static int FrameCount(double duration, int fps)
        {
            if (fps < 1 || double.IsNaN(duration) || double.IsInfinity(duration) || duration < 0.0) return 0;
            return (int)Math.Ceiling(duration * fps - 1e-9) + 1;
        }

        /// <summary>Time in seconds of frame k: min(duration, k / fps).</summary>
        public static double FrameTime(int k, double duration, int fps)
        {
            return Math.Min(duration, k / (double)fps);
        }

        /// <summary>First text line burned into the frames of this session.</summary>
        public static string ReplayLine(string sessionId)
        {
            return "REPLAY of " + (string.IsNullOrEmpty(sessionId) ? "(unknown session)" : sessionId);
        }

        /// <summary>
        /// False (with the reason) when frames may not be written to this folder: anywhere inside the
        /// repo (RepoPaths.RepoRoot), inside Application.dataPath, or inside RepoPaths.SessionsDir.
        /// A relative path is resolved against the process working directory (usually &lt;repo&gt;/unity
        /// in the editor), so it is normally refused: pass an absolute folder outside the repo.
        /// </summary>
        public static bool OutputAllowed(string dir, out string why)
        {
            why = null;
            if (string.IsNullOrEmpty(dir)) { why = "no output folder"; return false; }
            string full;
            try { full = Path.GetFullPath(dir); }
            catch (Exception e) { why = "bad output folder '" + dir + "': " + e.Message; return false; }

            var forbidden = new List<string>();
            string root = RepoPaths.RepoRoot;
            if (root != null) forbidden.Add(root); // the whole working tree: hundreds of MB of .tga must never land where 'git add -A' sees them
            try { forbidden.Add(Application.dataPath); } catch (Exception) { }
            try { forbidden.Add(RepoPaths.SessionsDir); } catch (Exception) { }

            for (int i = 0; i < forbidden.Count; i++)
            {
                if (string.IsNullOrEmpty(forbidden[i])) continue;
                string f;
                try { f = Path.GetFullPath(forbidden[i]); } catch (Exception) { continue; }
                if (IsSameOrInside(full, f))
                {
                    why = "refusing to write frames into " + full + " (inside " + f + "): pass an absolute folder outside the repo";
                    return false;
                }
            }
            return true;
        }

        static bool IsSameOrInside(string path, string folder)
        {
            string p = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string f = folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            // Case-insensitive: macOS and Windows file systems usually are.
            if (string.Equals(p, f, StringComparison.OrdinalIgnoreCase)) return true;
            return p.StartsWith(f + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                || p.StartsWith(f + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        static string SafeName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "session";
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.' ? c : '_');
            }
            string r = sb.ToString().Trim('.');
            return r.Length == 0 ? "session" : r;
        }

        IEnumerator Run()
        {
            // ---- checks that need nothing changed --------------------------------------------------
            if (Fps < 1 || Fps > 120) { Fail("fps must be 1..120, got " + Fps.ToString(CultureInfo.InvariantCulture)); yield break; }
            if (Width < MinWidth || Height < MinHeight || Width > FrameImage.MaxSide || Height > FrameImage.MaxSide)
            {
                Fail("frame size must be at least " + MinWidth + "x" + MinHeight + " and at most " + FrameImage.MaxSide +
                     " per side, got " + Width + "x" + Height);
                yield break;
            }
            if (string.IsNullOrEmpty(Source)) { Fail("no session path or id"); yield break; }

            TelemetryHub hub = TelemetryHub.Instance;
            if (hub == null) { Fail("no TelemetryHub: the scene is not built (Play mode with Bootstrap needed)"); yield break; }
            if (hub.TaskRunning) { Fail("a live task is running: finish or restart it first (a capture never aborts a live attempt)"); yield break; }
            _playback = FindAnyObjectByType<SessionPlayback>();
            if (_playback == null) { Fail("no SessionPlayback in the scene (started with -noBootstrap?)"); yield break; }
            if (_playback.IsReplaying) { Fail("a replay is already running: close it (F9) first"); yield break; }
            _camera = Camera.main;
            if (_camera == null && Camera.allCamerasCount > 0) _camera = Camera.allCameras[0];
            if (_camera == null) { Fail("no camera to render"); yield break; }
            if (OutputDir != null && OutputDir.Length > 0)
            {
                string why;
                if (!OutputAllowed(OutputDir, out why)) { Fail(why); yield break; }
            }

            // ---- start the replay, paused at t = 0 -------------------------------------------------
            _savedLoop = _playback.Loop;
            _playback.Loop = false;
            if (!_playback.Play(Source))
            {
                _playback.Loop = _savedLoop;
                Fail("replay did not start: " + (_playback.LastError ?? "unknown reason"));
                yield break;
            }
            _startedReplay = true;
            _playback.SetPaused(true);
            SessionRecording recording = _playback.Recording;
            if (recording == null) { Fail("replay started without a recording"); yield break; }
            SessionId = recording.SessionId;
            Duration = recording.Duration;
            ExpectedFrames = FrameCount(Duration, Fps);
            if (ExpectedFrames < 1) { Fail("recording has no usable duration"); yield break; }

            if (string.IsNullOrEmpty(OutputDir))
                OutputDir = Path.Combine(Path.Combine(Application.temporaryCachePath, "captures"), SafeName(SessionId));
            try { OutputDir = Path.GetFullPath(OutputDir); }
            catch (Exception e) { Fail("bad output folder: " + e.Message); yield break; }
            {
                string why;
                if (!OutputAllowed(OutputDir, out why)) { Fail(why); yield break; }
            }
            try
            {
                Directory.CreateDirectory(OutputDir);
                foreach (string old in Directory.GetFiles(OutputDir, FramePrefix + "*" + FrameExtension + "*"))
                {
                    string name = Path.GetFileName(old);
                    if (IsFrameName(name)) File.Delete(old);
                }
            }
            catch (Exception e) { Fail("cannot prepare " + OutputDir + ": " + e.Message); yield break; }

            // ---- render targets ----------------------------------------------------------------
            var image = new FrameImage(Width, Height);
            try
            {
                _rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
                _rt.antiAliasing = 1;
                _rt.Create();
                _readback = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            }
            catch (Exception e) { Fail("cannot create render targets: " + e.Message); yield break; }

            string line1 = ReplayLine(SessionId);
            int scale = Math.Max(1, Height / 240);
            while (scale > 1 && 16 + Math.Max(CaptureFont.TextWidth(line1, scale), CaptureFont.TextWidth(NoticeLine, scale)) > Width) scale--;
            if (16 + Math.Max(CaptureFont.TextWidth(line1, scale), CaptureFont.TextWidth(NoticeLine, scale)) > Width)
            {
                Fail("frame width " + Width + " is too small for the notice '" + line1 + "'");
                yield break;
            }

            Debug.Log("[ReplayFrameRecorder] REPLAY of " + SessionId + ": " + ExpectedFrames.ToString(CultureInfo.InvariantCulture) +
                      " frames at " + Fps + " fps, " + Width + "x" + Height + " -> " + OutputDir + ". Display only: no telemetry is written.");

            // ---- one frame per step ------------------------------------------------------------
            for (int k = 0; k < ExpectedFrames; k++)
            {
                if (!StillOurs()) { Fail("the replay was closed or changed during the capture (frame " + k + ")"); yield break; }
                double t = FrameTime(k, Duration, Fps);
                _playback.Seek(t, true);
                _playback.SetPaused(true);
                yield return null; // let the scene run its Update for this pose
                if (!StillOurs()) { Fail("the replay was closed or changed during the capture (frame " + k + ")"); yield break; }
                _playback.Seek(t, true); // in case a key press moved the clock during that frame

                string path = Path.Combine(OutputDir, FramePrefix + k.ToString("D6", CultureInfo.InvariantCulture) + FrameExtension);
                try
                {
                    RenderInto(image);
                    int bandHeight = 8 + 2 * CaptureFont.LineHeight * scale;
                    if (image.IsFlat(0, bandHeight, Width, Height - bandHeight)) FlatFrames++;
                    BurnNotice(image, line1, t, scale);
                    image.WriteTga(path, true); // run-length encoded (TGA type 10): smaller where the background is flat
                }
                catch (Exception e) { Fail("frame " + k + ": " + e.Message); yield break; }
                _files.Add(path);
                Progress = (k + 1) / (float)ExpectedFrames;
            }

            try { WriteInfo(); } catch (Exception e) { Debug.LogWarning("[ReplayFrameRecorder] frames.txt not written: " + e.Message); }
            Finish();
            Debug.Log("[ReplayFrameRecorder] done: " + _files.Count.ToString(CultureInfo.InvariantCulture) + " frames in " + OutputDir +
                      (FlatFrames > 0 ? " (" + FlatFrames + " frame(s) all one colour)" : ""));
        }

        static bool IsFrameName(string name)
        {
            // frame_NNNNNN.tga or frame_NNNNNN.tga.part, nothing else.
            if (!name.StartsWith(FramePrefix, StringComparison.Ordinal)) return false;
            string rest = name.Substring(FramePrefix.Length);
            if (rest.Length < 6 + FrameExtension.Length) return false;
            for (int i = 0; i < 6; i++) if (rest[i] < '0' || rest[i] > '9') return false;
            string tail = rest.Substring(6);
            return tail == FrameExtension || tail == FrameExtension + ".part";
        }

        bool StillOurs()
        {
            return _playback != null && _playback.IsReplaying && _playback.Recording != null && _playback.Recording.SessionId == SessionId;
        }

        void RenderInto(FrameImage image)
        {
            RenderTexture savedActive = RenderTexture.active;
            if (!_cameraTaken)
            {
                _savedTarget = _camera.targetTexture;
                _cameraTaken = true;
            }
            try
            {
                _camera.targetTexture = _rt;
                _camera.Render();
                RenderTexture.active = _rt;
                _readback.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
                _readback.Apply(false);
            }
            finally
            {
                _camera.targetTexture = _savedTarget;
                RenderTexture.active = savedActive;
            }
            // RGBA32, bottom row first: the layout FrameImage expects.
            var raw = _readback.GetRawTextureData<byte>();
            if (raw.Length != image.Rgba.Length)
                throw new InvalidOperationException("read-back has " + raw.Length + " bytes, expected " + image.Rgba.Length);
            raw.CopyTo(image.Rgba);
        }

        void BurnNotice(FrameImage image, string line1, double t, int scale)
        {
            int pad = 4 * scale;
            int lineStep = CaptureFont.LineHeight * scale;
            int textWidth = Math.Max(CaptureFont.TextWidth(line1, scale), CaptureFont.TextWidth(NoticeLine, scale));
            image.FillRect(0, 0, textWidth + 2 * pad, 2 * lineStep + 2 * pad - 2 * scale, 0, 0, 0, 0.75f);
            image.DrawText(pad, pad, line1, scale, 255, 210, 60);
            image.DrawText(pad, pad + lineStep, NoticeLine, scale, 255, 255, 255);

            string clock = "t " + t.ToString("F2", CultureInfo.InvariantCulture) + " / " + Duration.ToString("F2", CultureInfo.InvariantCulture) + " s";
            int cw = CaptureFont.TextWidth(clock, scale);
            int y = Height - lineStep - pad;
            image.FillRect(0, y - pad, cw + 2 * pad, lineStep + pad, 0, 0, 0, 0.75f);
            image.DrawText(pad, y, clock, scale, 255, 255, 255);

            if (!image.TextIs(pad, pad, line1, scale, 255, 210, 60) || !image.TextIs(pad, pad + lineStep, NoticeLine, scale, 255, 255, 255))
                throw new InvalidOperationException("the REPLAY / Not for clinical use notice is not in the frame");
        }

        void WriteInfo()
        {
            var sb = new StringBuilder();
            sb.Append(ReplayLine(SessionId)).Append('\n');
            sb.Append(NoticeLine).Append('\n');
            sb.Append("source: ").Append(_playback != null && _playback.Recording != null ? _playback.Recording.SourcePath : Source).Append('\n');
            sb.Append("fps: ").Append(Fps.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("size: ").Append(Width.ToString(CultureInfo.InvariantCulture)).Append('x').Append(Height.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("frames: ").Append(_files.Count.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("duration_s: ").Append(Duration.ToString("F3", CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("pattern: ").Append(FramePrefix).Append("%06d").Append(FrameExtension).Append('\n');
            File.WriteAllText(Path.Combine(OutputDir, "frames.txt"), sb.ToString(), new UTF8Encoding(false));
        }

        void Fail(string why)
        {
            Error = why;
            Failed = true;
            Debug.LogError("[ReplayFrameRecorder] " + why);
            Finish();
        }

        // Gives everything back: the camera target, the replay (SessionPlayback.Stop restores the
        // live scene), Loop, and the GPU objects. Safe to call more than once.
        void Finish()
        {
            if (_cameraTaken && _camera != null) _camera.targetTexture = _savedTarget;
            _cameraTaken = false;
            if (_startedReplay && _playback != null)
            {
                _startedReplay = false;
                if (StillOurs()) _playback.Stop(null); // never close a replay someone else started
                _playback.Loop = _savedLoop;
            }
            if (_rt != null) { _rt.Release(); Destroy(_rt); _rt = null; }
            if (_readback != null) { Destroy(_readback); _readback = null; }
            Done = true;
        }

        void OnDestroy()
        {
            if (!Done) { Error = Error ?? "recorder destroyed before it finished"; Failed = true; Finish(); }
        }
    }
}
