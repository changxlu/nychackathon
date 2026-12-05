// Plays sound, controller rumble and an edge flash for what the telemetry record says happened
// (unity/docs/feedback.md, "FeedbackDriver.cs"). Reads the session file only; writes nothing to it or the socket.
// Training only, not for clinical use.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SurgSim.Feedback
{
    /// <summary>
    /// Tails TelemetryHub's current session .jsonl and feeds every line to a CueEngine; each cue it issues is played
    /// as a generated tone (FeedbackAudio), a rumble pulse (FeedbackRumble) and, for cues with a flash, an edge flash
    /// (FeedbackFlash). A cue plays if and only if its line is in the record. Installs itself after the scene loads
    /// unless the command line has -noBootstrap or -noFeedback. -feedbackMute turns sound off, -feedbackConfig
    /// &lt;path&gt; loads another config file. Never throws into the frame loop.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public sealed class FeedbackDriver : MonoBehaviour
    {
        const string ResourcePath = "SurgSimFeedback/feedback";
        const double FromStartIfTaskTimeBelowS = 2.0;
        const double TissueRescanIntervalS = 1.0;
        const int MaxLinesPerRead = 2000;
        const int MaxFinalReads = 64;

        public static FeedbackDriver Instance { get; private set; }

        /// <summary>Sound off; rumble and flash unaffected.</summary>
        public static bool Muted;

        public FeedbackConfig Config { get; private set; }
        public CueEngine Engine { get; private set; }

        /// <summary>"built-in", "resource" or the override file path.</summary>
        public string ConfigSource { get; private set; }

        public event Action<CueRequest> CuePlayed;

        readonly List<string> _lines = new List<string>(64);
        readonly List<CueRequest> _requests = new List<CueRequest>(8);
        readonly Dictionary<string, string> _tissues = new Dictionary<string, string>(StringComparer.Ordinal);

        FeedbackAudio _audio;
        FeedbackFlash _flash;
        SessionTail _tail;
        string _tailPath;      // session file being tailed, or null
        string _finishedPath;  // last session file already summarised; not reopened while the hub still reports it
        double _lastTissueScan = double.NegativeInfinity;
        bool _feeding;
        bool _faultLogged;     // one warning per session

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            try
            {
                if (RepoPaths.HasFlag("-feedbackMute")) Muted = true;
                if (RepoPaths.HasFlag("-noBootstrap") || RepoPaths.HasFlag("-noFeedback")) return;
                if (Instance != null) return;
                var go = new GameObject("Feedback");
                go.AddComponent<FeedbackDriver>();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Feedback] install failed, no feedback this run: " + e.Message);
            }
        }

        // With "Enter Play Mode" domain reload switched off, statics keep their values between runs.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
            Muted = false;
        }

        /// <summary>
        /// Feeds one telemetry line to the engine and plays the cues it issues. Public so session playback can push
        /// recorded lines. Call from the main thread. Never throws.
        /// </summary>
        public void FeedLine(string line)
        {
            if (line == null || Engine == null) return;
            // A CuePlayed handler that feeds a line itself gets its own list instead of clearing the one being played.
            List<CueRequest> requests = _feeding ? new List<CueRequest>(4) : _requests;
            bool outer = !_feeding;
            _feeding = true;
            try
            {
                requests.Clear();
                Engine.Feed(line, requests);
                for (int i = 0; i < requests.Count; i++) Play(requests[i]);
            }
            catch (Exception e)
            {
                Fault("FeedLine", e);
            }
            finally
            {
                requests.Clear();
                if (outer) _feeding = false;
            }
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            try
            {
                LoadConfig();
                Engine = new CueEngine(Config, TissueOf);
                _audio = new FeedbackAudio(transform);
                _flash = gameObject.AddComponent<FeedbackFlash>();
                FeedbackRumble.Prepare();
            }
            catch (Exception e)
            {
                Fault("Awake", e);
                try
                {
                    if (Config == null) { Config = FeedbackConfig.Defaults(); ConfigSource = "built-in"; }
                    if (Engine == null) Engine = new CueEngine(Config, TissueOf);
                }
                catch (Exception)
                {
                }
            }
        }

        void LateUpdate()
        {
            try
            {
                Tick();
            }
            catch (Exception e)
            {
                Fault("LateUpdate", e);
            }
        }

        void OnDestroy()
        {
            try
            {
                if (_tail != null) _tail.Dispose();
            }
            catch (Exception)
            {
            }
            _tail = null;
            _tailPath = null;
            try
            {
                if (_audio != null) _audio.Dispose();
            }
            catch (Exception)
            {
            }
            _audio = null;
            if (Instance == this) Instance = null;
        }

        void Tick()
        {
            TelemetryHub hub = TelemetryHub.Instance;
            if (hub == null)
            {
                if (_tail != null) FinishTail();
                return;
            }

            string path = hub.SessionPath;
            // A different session (or none): finish the old one first so its last lines and summary are not lost.
            if (_tail != null && !string.Equals(path, _tailPath, StringComparison.Ordinal)) FinishTail();

            if (_tail == null && !string.IsNullOrEmpty(path) && !string.Equals(path, _finishedPath, StringComparison.Ordinal))
                OpenTail(path, hub.TaskTime < FromStartIfTaskTimeBelowS);

            if (_tail == null) return;
            ReadOnce();
            if (!hub.TaskRunning) FinishTail(); // drains once more, then summarises
        }

        void OpenTail(string path, bool fromStart)
        {
            _tail = new SessionTail(path, fromStart);
            _tailPath = path;
            _faultLogged = false;
            if (Engine != null) Engine.Reset();
            if (!_tail.IsOpen)
                Debug.LogWarning("[Feedback] cannot read session file " + path + "; no feedback for this session.");
        }

        int ReadOnce()
        {
            if (_tail == null) return 0;
            _lines.Clear();
            int n = _tail.ReadNewLines(_lines, MaxLinesPerRead);
            for (int i = 0; i < _lines.Count; i++) FeedLine(_lines[i]);
            _lines.Clear();
            return n;
        }

        void FinishTail()
        {
            for (int i = 0; i < MaxFinalReads; i++)
                if (ReadOnce() < MaxLinesPerRead) break;
            try
            {
                if (_tail != null) _tail.Dispose();
            }
            catch (Exception)
            {
            }
            _tail = null;
            _finishedPath = _tailPath;
            _tailPath = null;

            if (Engine == null) return;
            string id = Engine.SessionId;
            if (string.IsNullOrEmpty(id))
            {
                try { id = Path.GetFileNameWithoutExtension(_finishedPath ?? ""); }
                catch (Exception) { id = null; }
                if (string.IsNullOrEmpty(id)) id = "?";
            }
            Debug.Log("[Feedback] session " + id + ": " + Engine.CuesIssued + " cues (" + Engine.Summary() + "), " +
                      Engine.CuesSuppressed + " suppressed, config " + ConfigSource);
        }

        void Play(CueRequest request)
        {
            CueSpec cue = request.Cue;
            if (cue == null || Config == null) return;

            if (!Muted && _audio != null) _audio.Play(cue, (float)Config.MasterVolume);
            FeedbackRumble.Pulse(cue, request.Tool, (float)Config.MasterRumble);
            if (cue.Flash != null && Config.FlashEnabled && _flash != null) _flash.Show(cue.Flash, Config.MinFlashIntervalS);

            Action<CueRequest> handler = CuePlayed;
            if (handler == null) return;
            try
            {
                handler(request);
            }
            catch (Exception e)
            {
                Fault("CuePlayed handler", e);
            }
        }

        // Override file (-feedbackConfig), else the shipped resource, else the defaults built in code.
        // Only a broken custom config logs errors (Debug.LogError); a normal run logs none.
        void LoadConfig()
        {
            string text = null;
            string source = null;

            string overridePath = RepoPaths.Arg("-feedbackConfig");
            if (!string.IsNullOrEmpty(overridePath))
            {
                try
                {
                    text = File.ReadAllText(overridePath);
                    source = overridePath;
                }
                catch (Exception e)
                {
                    text = null;
                    Debug.LogError("[Feedback] config: cannot read " + overridePath + " (" + e.Message + "); using the shipped config.");
                }
            }

            if (text == null)
            {
                TextAsset asset = null;
                try { asset = Resources.Load<TextAsset>(ResourcePath); }
                catch (Exception) { asset = null; }
                if (asset != null)
                {
                    text = asset.text;
                    source = "resource";
                }
            }

            if (text == null)
            {
                Config = FeedbackConfig.Defaults();
                ConfigSource = "built-in";
                return;
            }

            var problems = new List<string>();
            Config = FeedbackConfig.Parse(text, problems);
            ConfigSource = source;
            for (int i = 0; i < problems.Count; i++) Debug.LogError("[Feedback] config: " + problems[i]);
        }

        // Structure ID -> tissue from the AnatomyStructure components in the scene. An unknown ID triggers a rescan,
        // at most once per TissueRescanIntervalS (unscaled), so cases loaded later are picked up.
        string TissueOf(string structureId)
        {
            if (string.IsNullOrEmpty(structureId)) return null;
            string tissue;
            if (_tissues.TryGetValue(structureId, out tissue)) return tissue;

            double now = Time.unscaledTimeAsDouble;
            if (now - _lastTissueScan < TissueRescanIntervalS) return null;
            _lastTissueScan = now;
            RebuildTissues();
            return _tissues.TryGetValue(structureId, out tissue) ? tissue : null;
        }

        void RebuildTissues()
        {
            _tissues.Clear();
            AnatomyStructure[] all = FindObjectsByType<AnatomyStructure>(FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                AnatomyStructure s = all[i];
                if (s == null) continue;
                string id = string.IsNullOrEmpty(s.Id) ? s.gameObject.name : s.Id;
                if (string.IsNullOrEmpty(id)) continue;
                _tissues[id] = string.IsNullOrEmpty(s.Tissue) ? null : s.Tissue;
            }
        }

        void Fault(string where, Exception e)
        {
            if (_faultLogged) return;
            _faultLogged = true;
            Debug.LogWarning("[Feedback] " + where + " failed (further faults this session are not logged): " + e);
        }
    }
}
