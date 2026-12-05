using System.Globalization;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// On-screen state of a replay (IMGUI, like DesktopInput): the persistent "REPLAY of &lt;session_id&gt;"
    /// banner and a red screen frame so a replay cannot be mistaken for a live attempt, the time
    /// line with a scrub slider, the event ticker and the key help. Top-left only, the area
    /// DesktopInput uses when live (it is disabled during a replay); the overlay owns the rest.
    ///
    /// Shows recorded events as they are (AGENTS.md 2.6): no score, pass line or count is computed here.
    /// </summary>
    public class PlaybackHud : MonoBehaviour
    {
        const int TickerLines = 6;
        const int WarningLines = 3;
        static readonly Color ReplayColor = new Color(0.95f, 0.25f, 0.20f);

        /// <summary>The banner text the last repaint drew while a replay was on screen, else null.</summary>
        public string DrawnBanner { get; private set; }
        /// <summary>Time.frameCount of the last repaint that drew a replay banner, or -1 (OnGUI does not repaint without a Game view, for example in batch mode).</summary>
        public int DrawnFrame { get; private set; }

        SessionPlayback _playback;
        GUIStyle _label, _banner, _toolTag;

        void Awake()
        {
            DrawnFrame = -1;
            _playback = GetComponent<SessionPlayback>();
        }

        /// <summary>The banner line for a recording: "REPLAY of &lt;session_id&gt;". The one place this text is made.</summary>
        public static string BannerFor(SessionRecording rec)
        {
            return "REPLAY of " + Text(rec != null ? rec.SessionId : null, "unknown session");
        }

        /// <summary>The line under the banner: whose recorded attempt of which task in which mode, and that it is playback only.</summary>
        public static string DescriptionFor(SessionRecording rec)
        {
            if (rec == null) return "";
            return "Recorded " + Text(rec.Mode, "unknown-mode") + " attempt of " + Text(rec.TaskId, "unknown task") +
                   (string.IsNullOrEmpty(rec.CaseId) ? "" : " (" + rec.CaseId + ")") +
                   (string.IsNullOrEmpty(rec.UserId) ? "" : " by " + rec.UserId) +
                   ". Playback only: not a live attempt, nothing is recorded or scored from it.";
        }

        void OnGUI()
        {
            if (DesktopInput.LegacyGuiHidden) return; // the Dextra shell shows its Replay chip instead (spec section 6)
            if (_playback == null) _playback = GetComponent<SessionPlayback>();
            if (_playback == null) return;
            if (_label == null)
            {
                _label = new GUIStyle(GUI.skin.label);
                _label.wordWrap = true;
                _banner = new GUIStyle(GUI.skin.label);
                _banner.fontStyle = FontStyle.Bold;
                _banner.fontSize = 22;
                _banner.wordWrap = true;
                _banner.normal.textColor = Color.white;
                _toolTag = new GUIStyle(GUI.skin.label);
                _toolTag.fontSize = 11;
            }

            bool repaint = Event.current != null && Event.current.type == EventType.Repaint;
            float w = Mathf.Max(380f, Screen.width * 0.5f - 230f);
            Color old = GUI.color;

            SessionRecording rec = _playback.IsReplaying ? _playback.Recording : null;
            if (rec == null)
            {
                if (repaint) DrawnBanner = null;
                // Transient status only (file not found, replay refused, confirm abort, replay closed).
                // Left edge, under InstrumentRack's lines at mid height, above the overlay's bottom row.
                if (!string.IsNullOrEmpty(_playback.Message) && Time.unscaledTime < _playback.MessageUntil)
                {
                    if (_playback.MessageIsError) GUI.color = ReplayColor;
                    GUI.Label(new Rect(10f, Screen.height * 0.5f + 76f, w, 90f), _playback.Message, _label);
                    GUI.color = old;
                }
                return;
            }

            DrawFrame();
            DrawToolTags();

            var area = new Rect(10f, 8f, w, Mathf.Max(100f, Screen.height - 16f));
            GUILayout.BeginArea(area);

            string banner = BannerFor(rec);
            GUI.color = ReplayColor;
            GUILayout.Label(banner, _banner);
            GUI.color = old;
            if (repaint)
            {
                DrawnBanner = banner;
                DrawnFrame = Time.frameCount;
            }

            GUILayout.Label(DescriptionFor(rec), _label);
            GUILayout.Label("Not for clinical use. Simulated training task.", _label);

            string state = _playback.Ended ? "ENDED" : (_playback.Paused ? "PAUSED" : "PLAYING");
            GUILayout.Label("t = " + Seconds(_playback.Clock) + " / " + Seconds(rec.Duration) + " s   " +
                            _playback.Speed.ToString("0.#", CultureInfo.InvariantCulture) + "x   " + state +
                            (_playback.Loop ? "   loop" : ""), _label);

            float shown = (float)_playback.Clock;
            float picked = GUILayout.HorizontalSlider(shown, 0f, Mathf.Max(0.001f, (float)rec.Duration), GUILayout.Width(Mathf.Min(w - 20f, 420f)));
            if (Mathf.Abs(picked - shown) > 1e-4f) _playback.Seek(picked, true);
            GUILayout.Space(6f);

            // What is odd about this recording (aborted attempt, cut-off last line, ...), as read from the file.
            if (rec.WarningCount > 0)
            {
                GUI.color = Color.yellow;
                for (int i = 0; i < rec.Warnings.Count && i < WarningLines; i++) GUILayout.Label(rec.Warnings[i], _label);
                if (rec.WarningCount > WarningLines)
                    GUILayout.Label("(" + (rec.WarningCount - WarningLines).ToString(CultureInfo.InvariantCulture) + " more in the console)", _label);
                GUI.color = old;
            }
            if (_playback.SceneNote != null) GUILayout.Label(_playback.SceneNote, _label);
            if (_playback.ObjectsHidden && !_playback.BoardHidden)
                GUILayout.Label("Peg objects are hidden: the recording holds instrument poses and events, not object positions.", _label);

            GUILayout.Label("F9: exit replay   P: pause/resume   O: restart   [ ]: speed 0.5x/1x/2x   J/L: back/forward 2 s (Shift: 10 s)", _label);

            // Event ticker: the last few recorded events at or before the current time, newest last.
            // Derived from the clock, so it is right after a scrub in either direction.
            int upTo = rec.EventsUpTo(_playback.Clock);
            GUILayout.Label("Recorded events (" + upTo.ToString(CultureInfo.InvariantCulture) + " of " +
                            rec.Events.Count.ToString(CultureInfo.InvariantCulture) + " so far):", _label);
            for (int i = Mathf.Max(0, upTo - TickerLines); i < upTo; i++)
            {
                RecordedEvent e = rec.Events[i];
                bool fresh = _playback.Clock - e.T < 2.0;
                GUI.color = fresh ? Color.yellow : old;
                string line = "  " + Seconds(e.T) + " s   " + e.Name;
                if (!string.IsNullOrEmpty(e.Tool)) line += "   " + e.Tool;
                if (!string.IsNullOrEmpty(e.Id)) line += "   " + e.Id;
                if (e.Choice >= 0) line += "   choice " + e.Choice.ToString(CultureInfo.InvariantCulture);
                GUILayout.Label(line, _label);
            }
            GUI.color = old;

            if (rec.SourcePath != null) GUILayout.Label("File: " + rec.SourcePath, _label);
            if (!string.IsNullOrEmpty(_playback.Message) && Time.unscaledTime < _playback.MessageUntil)
                GUILayout.Label(_playback.Message, _label);

            GUILayout.EndArea();
        }

        // Thin red frame around the whole view, visible from across the room.
        static void DrawFrame()
        {
            Color old = GUI.color;
            GUI.color = ReplayColor;
            const float t = 4f;
            Texture2D tex = Texture2D.whiteTexture;
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, t), tex);
            GUI.DrawTexture(new Rect(0f, Screen.height - t, Screen.width, t), tex);
            GUI.DrawTexture(new Rect(0f, 0f, t, Screen.height), tex);
            GUI.DrawTexture(new Rect(Screen.width - t, 0f, t, Screen.height), tex);
            GUI.color = old;
        }

        // Tool ID next to each instrument tip, plus the recorded "contact" structure when there is one.
        void DrawToolTags()
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            for (int i = 0; i < _playback.Ghosts.Count; i++)
            {
                PlaybackGhost ghost = _playback.Ghosts[i];
                if (ghost == null || ghost.Root == null || !ghost.Present) continue;
                Vector3 s = cam.WorldToScreenPoint(ghost.Root.transform.position);
                if (s.z <= 0f) continue;
                string text = ghost.ToolId;
                if (!string.IsNullOrEmpty(ghost.Contact)) text += " (" + ghost.Contact + ")";
                GUI.Label(new Rect(s.x + 10f, Screen.height - s.y - 8f, 220f, 18f), text, _toolTag);
            }
        }

        static string Text(string value, string fallback) { return string.IsNullOrEmpty(value) ? fallback : value; }

        static string Seconds(double t) { return t.ToString("F2", CultureInfo.InvariantCulture); }
    }
}
