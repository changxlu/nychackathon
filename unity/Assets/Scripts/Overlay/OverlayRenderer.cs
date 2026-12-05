using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using SurgSim.Core;
using SurgSim.Shell;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SurgSim.Overlay
{
    /// <summary>
    /// Generic overlay renderer for Contract 4 (AGENTS.md section 3). Draws what C sends and reports
    /// answers and push-to-talk. Contains no quiz content, no grading and no LLM or speech code.
    ///
    /// Wiring: feed each raw JSON command line from the WebSocket to HandleCommand (any thread),
    /// set ResolveStructure to map a structure ID to its Transform, subscribe to Answered and
    /// TalkChanged and turn them into overlay_answer / talk_start / talk_end telemetry events.
    /// Optional: set ToolTipPositions; if it is left null the instrument tips are found through
    /// SurgSim.ITelemetryTool.Position (see autoFindToolTips).
    ///
    /// Assessed sessions: while a task is running whose session header says "mode":"assessed",
    /// quiz and hint cards are refused and removed here, whatever C sends (AGENTS.md Contract 4
    /// and 2.6). The whole rule is <see cref="RefusedInAssessedSession"/>.
    ///
    /// All UI is built from code under a child Canvas. Coordinates are canvas-local with the origin
    /// at the canvas centre, so the same layout code serves Screen Space Overlay and the
    /// camera-attached World Space mode; switch with <see cref="mode"/>.
    ///
    /// Mouse: quiz, hint and label cards, their buttons and the mic button are raycast targets, so
    /// EventSystem.current.IsPointerOverGameObject() is true over them. Captions, the notice, the
    /// listening pill, leader lines and markers are not, and nothing full-screen ever is.
    /// </summary>
    public class OverlayRenderer : MonoBehaviour
    {
        // ---- Public surface used by Runtime (found by reflection in Bootstrap; do not rename) ----

        /// <summary>One Contract 4 command as a JSON object. Any thread. Never throws (AGENTS.md 4.18).</summary>
        public void HandleCommand(string json)
        {
            try
            {
                if (json == null) { WarnOnce("null", "Ignored a null command."); return; }
                if (disabled) { WarnOnce("disabled", "Ignored a command while the overlay is disabled."); return; }
                if (inbox.Count >= MaxInbox)
                {
                    string dropped;
                    inbox.TryDequeue(out dropped); // a flooding sender loses its oldest commands
                }
                inbox.Enqueue(json); // drained on the main thread in Update
            }
            catch (Exception) { }
        }

        /// <summary>(overlay id, zero-based choice). Raised once per quiz card.</summary>
        public event Action<string, int> Answered;

        /// <summary>true when push-to-talk goes down (key or on-screen button), false when it is released.</summary>
        public event Action<bool> TalkChanged;

        /// <summary>Structure ID to Transform, or null if unknown.</summary>
        public Func<string, Transform> ResolveStructure;

        // ---- Additional public members ----

        /// <summary>World-space instrument tips that cards must not cover. Null: see autoFindToolTips.</summary>
        public Func<IEnumerable<Vector3>> ToolTipPositions;

        /// <summary>True while an unanswered quiz card is on screen. Number keys 1..9 are read only then.</summary>
        public bool QuizActive { get { return ActiveQuiz() != null; } }

        /// <summary>True while a card with "pause":true holds Time.timeScale at 0.</summary>
        public bool IsPausing { get { return pauseCount > 0; } }

        /// <summary>
        /// True while a task is running in an assessed session: overlay_show commands of kind quiz
        /// and hint are refused (AGENTS.md Contract 4, see RefusedInAssessedSession). Main thread.
        /// </summary>
        public bool RefusingQuizAndHints { get { return RefusedInAssessedSession("quiz"); } }

        /// <summary>True while a card with this id is on screen. Main thread.</summary>
        public bool IsShown(string id)
        {
            for (int i = 0; i < cards.Count; i++)
                if (cards[i].id == id) return true;
            return false;
        }

        /// <summary>Removes every card, restores highlights and releases any pause. Main thread.</summary>
        public void ClearAll()
        {
            for (int i = cards.Count - 1; i >= 0; i--) RemoveAt(i);
            DropExiting();
        }

        // ---- Dextra shell hooks (unity/docs/demo-shell-spec.md section 5). Main thread. ----

        /// <summary>
        /// (id, kind, text, ttl_s) raised once per shown card while <see cref="ExternalSpeech"/> is true, for
        /// kinds hint, caption and quiz. Hint and caption cards are then not drawn here: the host draws them
        /// (Dex's bubble). Quiz cards are still drawn here as usual; for them the event only says a quiz is up,
        /// and the host must not show its text (Dex shows the fixed "Quick question."). text is clipped and literal.
        /// A card that is refused in an assessed session is never shown, so it raises nothing.
        /// </summary>
        public event Action<string, string, string, float> SpeechShown;

        /// <summary>(id) raised when a card that raised SpeechShown goes: overlay_clear, ttl_s, a same-id
        /// replacement, the assessed-session rule, Skip or ClearAll.</summary>
        public event Action<string> SpeechCleared;

        /// <summary>
        /// Set by the host (DexMascot) that draws hint and caption text itself. While true, hint and caption cards
        /// are tracked (ttl, clear, highlight, pause) but not drawn, and SpeechShown / SpeechCleared are raised.
        /// Cards already shown when this changes keep the presentation they had.
        /// </summary>
        public bool ExternalSpeech;

        /// <summary>Hides the MIC box and the top-centre listening pill (Dex's "Hold to ask" replaces both).
        /// T still works through <see cref="talkKey"/>; the host calls <see cref="SetTalk"/> for its button.</summary>
        public bool HideMicButton
        {
            get { return hideMic; }
            set { hideMic = value; ApplyChromeVisibility(); }
        }

        /// <summary>
        /// Hides this overlay's own "Not for clinical use" notice. Only for a host that draws its own notice
        /// on every screen that shows scan-derived anatomy (the shell's Dextra.Notice pill). Default false.
        /// </summary>
        public bool HideNotice
        {
            get { return hideNotice; }
            set { hideNotice = value; ApplyChromeVisibility(); }
        }

        /// <summary>
        /// Push-to-talk from a host button: the same path as the MIC box (and, through UpdateTalk, the same as
        /// holding T). TalkChanged fires on each edge, so talk_start / talk_end telemetry is unchanged.
        /// </summary>
        public void SetTalk(bool down)
        {
            buttonHeld = down;
            if (!disabled) UpdateTalk();
        }

        /// <summary>True between TalkChanged(true) and TalkChanged(false).</summary>
        public bool Talking { get { return talking; } }

        /// <summary>
        /// Rects that cards must not cover, treated like the keep-out centre and the tips. Units: canvas reference
        /// units of the 1920x1080 ScaleWithScreenSize canvases (screen pixels / canvas.scaleFactor), origin at the
        /// bottom-left of the screen, +y up. Use <see cref="ReservedRectOf"/> to get one from a shell RectTransform.
        /// Screen space mode only.
        /// </summary>
        public readonly List<Rect> ReservedRects = new List<Rect>();

        /// <summary>The rect of a RectTransform on a ScreenSpaceOverlay canvas, in ReservedRects units.</summary>
        public static Rect ReservedRectOf(RectTransform rt)
        {
            if (rt == null) return new Rect();
            Canvas c = rt.GetComponentInParent<Canvas>();
            Canvas root = c != null ? c.rootCanvas : null;
            float s = root != null && root.scaleFactor > 0.01f ? root.scaleFactor : 1f;
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners); // screen pixels for a ScreenSpaceOverlay canvas
            return Rect.MinMaxRect(corners[0].x / s, corners[0].y / s, corners[2].x / s, corners[2].y / s);
        }

        /// <summary>
        /// Instrument tips in screen pixels (origin bottom-left), the same tips cards keep clear of
        /// (ToolTipPositions, else every ITelemetryTool). Fills `into` (cleared first) and returns the count.
        /// Tips behind the camera are left out. For dimming shell elements under a tip.
        /// </summary>
        public int ToolTipScreenPoints(List<Vector2> into)
        {
            if (into == null) return 0;
            into.Clear();
            var cam = Cam();
            if (cam == null) return 0;
            GatherTipWorlds(tipWorlds);
            for (int i = 0; i < tipWorlds.Count; i++)
            {
                Vector3 screen = cam.WorldToScreenPoint(tipWorlds[i]);
                if (screen.z > 0f) into.Add(new Vector2(screen.x, screen.y));
            }
            return into.Count;
        }

        // ---- Settings ----
        public enum CanvasMode { ScreenSpaceOverlay, CameraAttachedWorldSpace }

        [Tooltip("Desktop: ScreenSpaceOverlay. VR: CameraAttachedWorldSpace. Call ApplyCanvasMode() after changing at runtime.")]
        public CanvasMode mode = CanvasMode.ScreenSpaceOverlay;
        [Tooltip("Camera for anchoring and for VR mode. Null means Camera.main.")]
        public Camera targetCamera;
        [Tooltip("VR mode: distance of the panel in front of the camera, meters.")]
        public float worldDistance = 1.5f;
        [Tooltip("VR mode: width of the panel, meters.")]
        public float worldWidth = 1.6f;
        [Tooltip("Fraction of the view, centred, that cards must not cover (x = width, y = height).")]
        public Vector2 keepOutFraction = new Vector2(0.4f, 0.4f);
        [Tooltip("Half-size, in canvas units, of the square around each instrument tip that cards must not cover.")]
        public float tipClearance = 70f;
        [Tooltip("When ToolTipPositions is null, use the Position of every component that implements SurgSim.ITelemetryTool.")]
        public bool autoFindToolTips = true;
        [Tooltip("Canvas reference units (1920x1080 scaler space) at the bottom reserved for a host HUD bar. Screen space mode only.")]
        public float bottomInsetPixels = 0f;
        [Tooltip("Canvas reference units (1920x1080 scaler space) at the top reserved for a host HUD bar. Screen space mode only.")]
        public float topInsetPixels = 96f;
        [Tooltip("Seconds an answered quiz card stays, showing the chosen option, before it removes itself. 0: remove at once. Negative: stay until overlay_clear or ttl_s.")]
        public float answeredHoldSeconds = 1f;
        public KeyCode talkKey = KeyCode.T;
        [Tooltip("Hologram card motion (edu/hologram-card-spec.md): quiz, hint and label cards fade and scale in and out, and an anchored card docks top-right while its structure is off screen. Command line: -hologramCards. Off by default.")]
        public bool hologramCards;
        [Tooltip("Reduced motion: hologram cards keep scale 1 and fade in 0.1 s, highlights stop pulsing. Command line: -reducedMotion. Off by default.")]
        public bool reducedMotion;

        // ---- Look: Dextra glass (DextraTheme, demo-shell-spec section 2) for cards; captions keep their band ----
        static readonly Color PanelColor = new Color(0.07f, 0.09f, 0.12f, 0.72f);
        static readonly Color TextColor = new Color(0.95f, 0.96f, 0.97f, 1f);
        static readonly Color LeaderColor = DextraTheme.A(DextraTheme.Ink, 0.55f);
        static readonly Color OptionRest = new Color(1f, 1f, 1f, 0.06f);
        // Hologram cards only (-hologramCards).
        static readonly Color ButtonColor = new Color(1f, 1f, 1f, 0.12f);
        static readonly Color HoloLeaderColor = new Color(1f, 1f, 1f, 0.55f);
        static readonly Color QuizAccent = new Color(0.36f, 0.62f, 0.98f, 0.95f);
        static readonly Color HintAccent = new Color(0.98f, 0.74f, 0.25f, 0.95f);
        static readonly Color LabelAccent = new Color(0.45f, 0.85f, 0.65f, 0.95f);
        static readonly Color ListenColor = new Color(0.90f, 0.25f, 0.25f, 0.85f);

        const float RefW = 1920f, RefH = 1080f;
        const float Margin = 16f;
        const int UiLayer = 5;

        const float ChromeY = 12f;                  // notice and mic button sit this far above the bottom inset
        const float NoticeW = 236f, NoticeH = 34f;
        const float MicW = 170f, MicH = 52f;
        const float PillW = 420f, PillH = 48f;
        const float CaptionBase = 16f;              // lowest caption sits this far above the bottom inset
        const int CaptionFont = 36, CaptionMinFont = 22;
        const float AnchorGap = 60f;                // card edge to anchored structure
        const float LeaderStop = 26f;               // leader line ends this far short of the structure

        const int MaxInbox = 512;
        const int MaxTextChars = 1200;
        const int MaxOptionChars = 200;
        const int MaxTips = 16;
        const int MaxWarnKeys = 48;
        const string ToolInterfaceName = "SurgSim.ITelemetryTool";

        class Card
        {
            public string id, kind;
            public RectTransform rt;
            public float expiry; // unscaled time; <= 0 means no expiry
            public bool pause;   // this card currently holds a pause
            public string anchorId;
            public Transform anchor;
            public Renderer[] anchorRenderers;
            public float nextResolve;
            public RectTransform leader, dot;
            public int optionCount;
            public bool answered;
            public readonly List<Button> buttons = new List<Button>();
            public readonly List<Text> optionLabels = new List<Text>();
            public readonly List<RectTransform> optionKeycaps = new List<RectTransform>();
            public readonly List<CanvasGroup> optionGroups = new List<CanvasGroup>();
            public Button skip;
            public CanvasGroup group; // captions: faded while an instrument tip is under them; hologram cards: motion alpha
            public CanvasGroup fade;  // glass cards: enter animation
            public bool external;     // ExternalSpeech hint or caption: tracked here, drawn by the host
            public bool announced;    // SpeechShown was raised; SpeechCleared is owed
            public CardMotion motion; // hologram cards only (-hologramCards); null otherwise
            public bool docked, dockKnown; // hologram cards with an anchor: current dock state (CardDock)
            public float tipAlpha = 1f;    // captions: 0.3 while an instrument tip is under them
            public CanvasGroup leaderGroup, dotGroup; // hologram cards: leader and marker fade with the card
        }

        readonly ConcurrentQueue<string> inbox = new ConcurrentQueue<string>();
        readonly List<Card> cards = new List<Card>();
        // Hologram cards that were cleared, expired or answered and are fading out. Already out of
        // cards: not shown (IsShown false), not clickable, no highlight, no pause. Destroyed when Gone.
        readonly List<Card> exiting = new List<Card>();
        const float HologramKeepClearGrow = 12f; // the card glow reaches this far outside the panel
        readonly OverlayHighlighter highlighter = new OverlayHighlighter();

        // Rebuilt every LateUpdate, canvas units. The first hardBlockers entries are the keep-out
        // centre and the instrument tips; the rest are this overlay's own furniture and placed cards.
        readonly List<Rect> blockers = new List<Rect>(32);
        readonly List<Vector2> tips = new List<Vector2>(MaxTips);
        readonly List<Vector3> tipWorlds = new List<Vector3>(MaxTips);
        int hardBlockers;

        readonly HashSet<string> warned = new HashSet<string>();
        bool warnOverflow;
        volatile bool disabled;

        // Assessed-session rule (RefusedInAssessedSession): mode of the running task, read once per session.
        [Serializable]
        class SessionHeader // the two Contract 2 header fields the rule reads, for JsonUtility
        {
            public string session_id;
            public string mode;
        }
        const int MaxRefusedWarnings = 64;
        string modeHeader;     // the header line runningMode was read from
        string modeSessionId;  // the session that line belongs to
        string runningMode;    // Ids.ModePractice or Ids.ModeAssessed
        readonly HashSet<string> refusedIds = new HashSet<string>(); // card ids already warned about in this session
        bool refusedOverflow;

        // Fallback tip source: SurgSim.ITelemetryTool.Position, bound by name, not by a
        // compile-time reference.
        readonly List<Func<Vector3>> toolGetters = new List<Func<Vector3>>();
        readonly List<MonoBehaviour> toolOwners = new List<MonoBehaviour>();
        Type toolInterface;
        MethodInfo toolPositionGetter;
        bool toolTypeSearched;
        float nextToolScan;

        Canvas canvas;
        RectTransform canvasRt;
        CanvasScaler scaler;
        Font font;
        RectTransform noticeRt, micRt;
        Image micImage;
        GameObject listenPill;
        Image listenImage;
        float chromeInset = -1f;
        bool hideMic, hideNotice;

        int pauseCount;
        float savedTimeScale = 1f;
        bool keyHeld, buttonHeld, talking;

        // ------------------------------------------------------------------ lifecycle

        void Awake()
        {
            try
            {
#if UNITY_2022_2_OR_NEWER
                font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
#else
                font = Resources.GetBuiltinResource<Font>("Arial.ttf");
#endif
            }
            catch (Exception) { font = null; }
            if (font == null)
            {
                try { font = Font.CreateDynamicFontFromOSFont("Arial", 16); }
                catch (Exception) { font = null; }
            }
            if (RepoPaths.HasFlag("-hologramCards")) hologramCards = true;
            if (RepoPaths.HasFlag("-reducedMotion")) reducedMotion = true;
            BuildCanvas();
            BuildChrome();
            ApplyCanvasMode();
            ApplyChromeVisibility();
        }

        void Start()
        {
            // Checked in Start so an EventSystem already in the scene has had its OnEnable.
            if (EventSystem.current == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
#if ENABLE_LEGACY_INPUT_MANAGER
                es.AddComponent<StandaloneInputModule>();
#else
                Debug.LogWarning("[Overlay] Legacy Input Manager is disabled; overlay buttons and keys need Active Input Handling = Both or Old.");
#endif
            }
        }

        void OnEnable()
        {
            disabled = false;
            SyncTalkVisuals();
        }

        void Update()
        {
            RemoveRefusedCards(); // assessed-session rule: before commands are drawn and keys are read

            string json;
            int budget = 256;
            while (budget-- > 0 && inbox.TryDequeue(out json)) Process(json);

            float now = Time.unscaledTime;
            for (int i = cards.Count - 1; i >= 0; i--)
                if (cards[i].expiry > 0f && now >= cards[i].expiry) RetireAt(i);

            ReadKeys();

            highlighter.reducedMotion = reducedMotion;
            try { highlighter.Tick(); }
            catch (Exception e) { WarnOnce("tick", "Highlight update failed: " + e.Message); }

            if (listenPill != null && listenPill.activeSelf && listenImage != null)
            {
                var c = ListenColor;
                c.a = 0.55f + 0.35f * Mathf.PingPong(now * 2f, 1f);
                listenImage.color = c;
            }
        }

        void LateUpdate()
        {
            RemoveRefusedCards(); // an assessed task that started during this frame: gone before it is drawn
            try { LayoutCards(); }
            catch (Exception e) { WarnOnce("layout", "Card layout failed: " + e); }
            try { AnimateCards(Time.unscaledTime); }
            catch (Exception e) { WarnOnce("animate", "Card animation failed: " + e); }
        }

        void OnDisable()
        {
            // Nothing updates while disabled, so nothing may stay paused, highlighted or "talking".
            disabled = true;
            string dropped;
            while (inbox.TryDequeue(out dropped)) { }
            ClearAll();
            highlighter.Clear();
            if (pauseCount > 0)
            {
                pauseCount = 0;
                Time.timeScale = savedTimeScale;
            }
            keyHeld = false;
            buttonHeld = false;
            UpdateTalk();
        }

        void OnDestroy()
        {
            highlighter.Dispose();
        }

        void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) buttonHeld = false; // the pointer-up may never arrive
        }

        // ------------------------------------------------------------------ assessed sessions

        /// <summary>
        /// The assessed-session rule, in one place. AGENTS.md Contract 4:
        /// "In `assessed` mode the attending answers questions about controls and safety only,
        /// no hints, and no quiz cards appear."
        ///
        /// True when a card of this kind may not be on screen now: a task is running, its session
        /// is assessed, and the kind is quiz or hint. Captions and labels are never refused. While
        /// no task is running, and in a practice session, nothing is refused.
        ///
        /// Owner C decides what to send. This is B's own second check, because one quiz or hint
        /// card drawn during an assessed task would invalidate that session's score (AGENTS.md 2.6).
        /// It is asked before a card is drawn (Show), every frame for the cards already on screen
        /// (RemoveRefusedCards), before an answer is accepted (Choose) and before number keys are
        /// read (ActiveQuiz). A refused card sends nothing back: no overlay_answer and no other
        /// telemetry (AGENTS.md 4.18: "C must tolerate B not answering").
        /// </summary>
        bool RefusedInAssessedSession(string kind)
        {
            if (kind != "quiz" && kind != "hint") return false;
            return RunningSessionMode() == Ids.ModeAssessed;
        }

        /// <summary>
        /// Mode of the task that is running now, Ids.ModePractice or Ids.ModeAssessed, or null when
        /// no task is running. Read from the header line of the running session (Contract 2: the
        /// first line of every session carries "mode"), the line C scores from, once per session.
        ///
        /// Fails closed: while a task is running, anything but a header of that same session that
        /// says "practice" counts as assessed, with one warning.
        ///
        /// TelemetryHub is referenced directly, not by name, on purpose: if TaskRunning, HeaderLine
        /// or SessionId is renamed the build breaks, instead of this rule silently never applying.
        /// Main thread only.
        /// </summary>
        string RunningSessionMode()
        {
            TelemetryHub hub = TelemetryHub.Instance;
            if (hub == null || !hub.TaskRunning) return null;

            string header = hub.HeaderLine, sessionId = hub.SessionId;
            if (!ReferenceEquals(header, modeHeader) || sessionId != modeSessionId)
            {
                // A new session: read its mode once and start its list of refused card ids.
                modeHeader = header;
                modeSessionId = sessionId;
                runningMode = ReadMode(header, sessionId);
                refusedIds.Clear();
                refusedOverflow = false;
            }
            return runningMode;
        }

        static string ReadMode(string header, string sessionId)
        {
            try
            {
                SessionHeader h = string.IsNullOrEmpty(header) ? null : JsonUtility.FromJson<SessionHeader>(header);
                if (h != null && h.session_id == sessionId && (h.mode == Ids.ModePractice || h.mode == Ids.ModeAssessed))
                    return h.mode;
            }
            catch (Exception) { } // not JSON: same answer as a header without a usable mode
            Debug.LogWarning("[Overlay] Cannot read \"mode\" of the running session '" + sessionId + "' from its header line; " +
                             "treating it as assessed, so quiz and hint cards are refused. Header: " + Clip(header, 200));
            return Ids.ModeAssessed;
        }

        /// <summary>
        /// Removes the cards RefusedInAssessedSession refuses: the quiz and hint cards that were on
        /// screen when an assessed task started. Their highlights and pauses end with them and
        /// nothing is reported: Answered is not raised. Called at the start of Update, before
        /// commands are drawn and keys are read, and in LateUpdate, before the frame is drawn.
        /// </summary>
        void RemoveRefusedCards()
        {
            for (int i = cards.Count - 1; i >= 0; i--)
            {
                Card card = cards[i];
                if (!RefusedInAssessedSession(card.kind)) continue;
                WarnRefused(card.id, card.kind, "removed when the assessed task started");
                RemoveAt(i);
            }
        }

        /// <summary>One warning per refused card id per session, for a bounded number of ids. Never per frame.</summary>
        void WarnRefused(string id, string kind, string what)
        {
            if (refusedIds.Contains(id)) return;
            if (refusedIds.Count >= MaxRefusedWarnings)
            {
                if (refusedOverflow) return;
                refusedOverflow = true;
                Debug.LogWarning("[Overlay] Assessed session " + modeSessionId + ": too many distinct quiz or hint cards refused; " +
                                 "further ones are refused without a log line.");
                return;
            }
            refusedIds.Add(id);
            Debug.LogWarning("[Overlay] Assessed session " + modeSessionId + ": " + kind + " card '" + Clip(id, 40) + "' " + what +
                             ". Contract 4: no hints and no quiz cards in assessed mode.");
        }

        // ------------------------------------------------------------------ commands

        void Process(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                WarnOnce("empty", "Ignored an empty command.");
                return;
            }
            OverlayCommand c;
            try
            {
                c = JsonUtility.FromJson<OverlayCommand>(json);
            }
            catch (Exception e)
            {
                WarnOnce("json:" + Clip(json, 60), "Ignored malformed JSON (" + e.Message + "): " + Clip(json, 120));
                return;
            }
            if (c == null || string.IsNullOrEmpty(c.cmd))
            {
                WarnOnce("nocmd", "Ignored a message without cmd: " + Clip(json, 120));
                return;
            }
            try
            {
                switch (c.cmd)
                {
                    case "overlay_show": Show(c); break;
                    case "task_launch": break; // handled by WsServer (Contract 4); nothing to draw
                    case "overlay_clear":
                        // Extension beyond Contract 4: a clear without id clears every card.
                        if (string.IsNullOrEmpty(c.id)) RetireAll(); else Retire(c.id);
                        break;
                    default:
                        WarnOnce("cmd:" + Clip(c.cmd, 40), "Ignored unknown cmd '" + Clip(c.cmd, 40) + "'.");
                        break;
                }
            }
            catch (Exception e)
            {
                // Never let a bad command take down the task.
                WarnOnce("error:" + e.GetType().Name, "Ignored command after error: " + e);
            }
        }

        void Show(OverlayCommand c)
        {
            if (string.IsNullOrEmpty(c.id))
            {
                WarnOnce("noid", "Ignored overlay_show without id.");
                return;
            }
            if (c.kind != "quiz" && c.kind != "hint" && c.kind != "label" && c.kind != "caption")
            {
                string kind = string.IsNullOrEmpty(c.kind) ? "<none>" : Clip(c.kind, 40);
                WarnOnce("kind:" + kind, "Ignored overlay_show with unknown kind '" + kind + "'.");
                return;
            }
            if (RefusedInAssessedSession(c.kind))
            {
                // Assessed session: not drawn, not highlighted, no pause, nothing sent back. A live
                // card with the same id (it can only be a caption or a label) stays as it is.
                WarnRefused(c.id, c.kind, "not drawn");
                return;
            }

            bool replacing = IsShown(c.id);
            Remove(c.id); // same id replaces the card, at once (hologram: at full alpha, no fade)

            var card = new Card { id = c.id, kind = c.kind };
            card.expiry = c.ttl_s > 0f ? Time.unscaledTime + c.ttl_s : 0f;
            card.external = ExternalSpeech && (c.kind == "hint" || c.kind == "caption");
            if (!string.IsNullOrEmpty(c.anchor) && c.kind != "caption" && !card.external)
            {
                card.anchorId = c.anchor;
                ResolveAnchor(card);
            }

            if (!card.external)
            {
                try
                {
                    BuildCard(card, c);
                }
                catch (Exception)
                {
                    DestroyObjects(card); // no half-built card may stay on screen
                    throw;
                }
            }
            if (hologramCards && card.rt != null) StartMotion(card, replacing); // captions included: they gain the fades only
            cards.Add(card);

            if (c.highlight != null)
                for (int i = 0; i < c.highlight.Length; i++)
                    highlighter.Add(card.id, Resolve(c.highlight[i])); // unresolved IDs are skipped

            if (c.pause)
            {
                card.pause = true;
                if (pauseCount == 0)
                {
                    savedTimeScale = Time.timeScale;
                    Time.timeScale = 0f;
                }
                pauseCount++;
            }

            // Place it now, not a frame late, so it is never drawn over the centre or a tip.
            try { LayoutCards(); }
            catch (Exception e) { WarnOnce("layout", "Card layout failed: " + e); }

            if (ExternalSpeech && (card.external || c.kind == "quiz"))
            {
                card.announced = true;
                var handler = SpeechShown;
                if (handler != null)
                {
                    try { handler(card.id, card.kind, Clip(c.text, MaxTextChars), c.ttl_s); }
                    catch (Exception e) { Debug.LogException(e); }
                }
            }
        }

        Transform Resolve(string structureId)
        {
            if (string.IsNullOrEmpty(structureId) || ResolveStructure == null) return null;
            try
            {
                Transform t = ResolveStructure(structureId);
                return t != null ? t : null; // a destroyed object becomes a real null
            }
            catch (Exception e)
            {
                WarnOnce("resolve", "ResolveStructure threw: " + e.Message);
                return null;
            }
        }

        void ResolveAnchor(Card card)
        {
            card.nextResolve = Time.unscaledTime + 1f;
            card.anchor = Resolve(card.anchorId);
            card.anchorRenderers = card.anchor != null ? card.anchor.GetComponentsInChildren<Renderer>(false) : null;
        }

        void Remove(string id)
        {
            for (int i = cards.Count - 1; i >= 0; i--)
                if (cards[i].id == id) RemoveAt(i);
        }

        void RemoveAt(int index)
        {
            var card = cards[index];
            cards.RemoveAt(index);
            highlighter.Remove(card.id);
            ReleasePause(card);
            DestroyObjects(card);
            if (card.announced)
            {
                card.announced = false;
                var handler = SpeechCleared;
                if (handler != null)
                {
                    try { handler(card.id); }
                    catch (Exception e) { Debug.LogException(e); }
                }
            }
        }

        /// <summary>Skip on a quiz card: removes it here only. No overlay_answer and nothing else is sent.</summary>
        void Skip(Card card)
        {
            int index = cards.IndexOf(card);
            if (index >= 0) RemoveAt(index);
        }

        void ReleasePause(Card card)
        {
            if (!card.pause) return;
            card.pause = false;
            pauseCount--;
            if (pauseCount <= 0)
            {
                pauseCount = 0;
                Time.timeScale = savedTimeScale;
            }
        }

        void DestroyObjects(Card card)
        {
            // Destroy is deferred to the end of the frame: hide now so raycasts drop the card at once.
            // Not while this component is being disabled: Unity refuses SetActive during deactivation.
            bool hide = !disabled;
            if (card.rt != null) { if (hide) card.rt.gameObject.SetActive(false); Destroy(card.rt.gameObject); }
            if (card.leader != null) { if (hide) card.leader.gameObject.SetActive(false); Destroy(card.leader.gameObject); }
            if (card.dot != null) { if (hide) card.dot.gameObject.SetActive(false); Destroy(card.dot.gameObject); }
        }

        // ------------------------------------------------------------------ hologram motion
        // edu/hologram-card-spec.md, motion and dock only. Off unless hologramCards. The surface look
        // (rim, glow, corner radius, scanlines) is not drawn here yet.

        void StartMotion(Card card, bool replacing)
        {
            if (card.group == null) card.group = card.rt.gameObject.AddComponent<CanvasGroup>(); // stays clickable
            if (card.leader != null) card.leaderGroup = card.leader.gameObject.AddComponent<CanvasGroup>();
            if (card.dot != null) card.dotGroup = card.dot.gameObject.AddComponent<CanvasGroup>();
            card.motion = replacing ? CardMotion.StartShown() : CardMotion.StartEntering(Time.unscaledTime, reducedMotion);
            ApplyMotion(card, Time.unscaledTime); // the first drawn frame already has the start alpha
        }

        static void ApplyMotion(Card card, float now)
        {
            float alpha, scale;
            card.motion.Evaluate(now, out alpha, out scale);
            bool caption = card.kind == "caption";
            if (caption) scale = 1f; // captions gain the fades only (spec section 2)
            // Exact compares: the end values are exactly 1 and 0, and Vector3 != is approximate.
            float cardAlpha = alpha * card.tipAlpha;
            if (card.group != null && card.group.alpha != cardAlpha) card.group.alpha = cardAlpha;
            if (card.leaderGroup != null && card.leaderGroup.alpha != alpha) card.leaderGroup.alpha = alpha;
            if (card.dotGroup != null && card.dotGroup.alpha != alpha) card.dotGroup.alpha = alpha;
            if (card.rt != null)
            {
                Vector3 current = card.rt.localScale;
                if (current.x != scale || current.y != scale || current.z != 1f) card.rt.localScale = new Vector3(scale, scale, 1f);
            }
        }

        void AnimateCards(float now)
        {
            for (int i = 0; i < cards.Count; i++)
                if (cards[i].motion != null) ApplyMotion(cards[i], now);
            for (int i = exiting.Count - 1; i >= 0; i--)
            {
                Card card = exiting[i];
                ApplyMotion(card, now);
                if (card.motion.Phase != CardPhase.Gone) continue;
                exiting.RemoveAt(i);
                DestroyObjects(card);
            }
        }

        void DropExiting()
        {
            for (int i = 0; i < exiting.Count; i++) DestroyObjects(exiting[i]);
            exiting.Clear();
        }

        void Retire(string id)
        {
            for (int i = cards.Count - 1; i >= 0; i--)
                if (cards[i].id == id) RetireAt(i);
        }

        void RetireAll()
        {
            for (int i = cards.Count - 1; i >= 0; i--) RetireAt(i);
        }

        /// <summary>
        /// overlay_clear, ttl_s and the end of an answered card's hold. A hologram card leaves the
        /// card list now (highlight, pause and answers end at once, as with RemoveAt) and fades out;
        /// any other card, or any card while the overlay is being disabled, goes at once.
        /// </summary>
        void RetireAt(int index)
        {
            Card card = cards[index];
            if (card.motion == null || disabled || card.rt == null) { RemoveAt(index); return; }
            cards.RemoveAt(index);
            highlighter.Remove(card.id);
            ReleasePause(card);
            // Buttons stop answering (Choose also ignores a card that left the list), but the card keeps
            // blocking raycasts while it fades, so a click on it never reaches the grasper (spec section 3).
            // Leader and marker stay where they are and fade with it.
            card.group.interactable = false;
            card.motion.Exit(Time.unscaledTime, reducedMotion);
            exiting.Add(card);
        }

        // ------------------------------------------------------------------ hologram surface
        // edu/hologram-card-spec.md section 2, quiz, hint and label only: rounded fill (radius 8), a 2-wide
        // rim in the accent at 0.85, an outer glow from the edge to 12 outside with alpha
        // 0.35 * (1 - d / 12)^2 (zero inside the card), and static scanlines on the fill unless reduced
        // motion. All from small generated 9-sliced sprites: 1 sprite pixel = 1 canvas unit (100 PPU on
        // the canvas default reference of 100). Fill colour, text and buttons are unchanged.

        const float HoloRadius = 8f, HoloRim = 2f, HoloGlow = 12f, HoloGlowPeak = 0.35f;
        const float HoloRimAlpha = 0.85f, HoloScanAlpha = 0.06f; // scan: black lines, 6 percent darker at most
        const int HoloScanPitch = 3;
        static Sprite holoFillSprite, holoRimSprite, holoGlowSprite, holoScanSprite;

        void BuildSurface(RectTransform card, Color accent)
        {
            EnsureHoloSprites();
            var fill = card.GetComponent<Image>();
            fill.sprite = holoFillSprite;
            fill.type = Image.Type.Sliced;
            fill.pixelsPerUnitMultiplier = 1f;

            Color solid = accent; solid.a = 1f; // the glow texture carries the alpha profile
            var glow = HoloLayer("HoloGlow", card, holoGlowSprite, Image.Type.Sliced, solid);
            glow.offsetMin = new Vector2(-HoloGlow, -HoloGlow);
            glow.offsetMax = new Vector2(HoloGlow, HoloGlow);
            glow.SetSiblingIndex(0);

            if (!reducedMotion)
            {
                var scan = HoloLayer("HoloScan", card, holoScanSprite, Image.Type.Tiled, Color.white);
                scan.offsetMin = new Vector2(HoloRim, HoloRadius); // inside the rim and the corners
                scan.offsetMax = new Vector2(-HoloRim, -HoloRadius);
                scan.SetSiblingIndex(1); // under the stripe and the text
            }

            Color rimColor = accent; rimColor.a = HoloRimAlpha;
            HoloLayer("HoloRim", card, holoRimSprite, Image.Type.Sliced, rimColor).SetSiblingIndex(reducedMotion ? 1 : 2);
        }

        static RectTransform HoloLayer(string name, RectTransform parent, Sprite sprite, Image.Type type, Color color)
        {
            var rt = NewPanel(name, parent, color);
            rt.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var image = rt.GetComponent<Image>();
            image.sprite = sprite;
            image.type = type;
            image.pixelsPerUnitMultiplier = 1f;
            return rt;
        }

        static void EnsureHoloSprites()
        {
            if (holoFillSprite != null && holoRimSprite != null && holoGlowSprite != null && holoScanSprite != null) return;
            int r = (int)HoloRadius, g = (int)HoloGlow;
            // Fill and rim: 24 square, corners of radius 8, sliced at 8.
            holoFillSprite = RoundedSprite("HoloFill", 3 * r, 0, r, d => Mathf.Clamp01(0.5f - d));
            holoRimSprite = RoundedSprite("HoloRim", 3 * r, 0, r, d => Mathf.Clamp01(0.5f - d) * Mathf.Clamp01(HoloRim + 0.5f + d));
            // Glow: the card rect inset 12 in a 48 square, sliced at 20; alpha only outside the edge.
            holoGlowSprite = RoundedSprite("HoloGlow", 2 * (g + r) + r, g, g + r, d =>
            {
                if (d <= 0f) return 0f;
                float k = 1f - Mathf.Min(d, HoloGlow) / HoloGlow;
                return HoloGlowPeak * k * k;
            });
            var scan = new Texture2D(1, HoloScanPitch, TextureFormat.RGBA32, false);
            scan.name = "HoloScan";
            scan.hideFlags = HideFlags.DontSave;
            scan.wrapMode = TextureWrapMode.Repeat;
            scan.filterMode = FilterMode.Point;
            for (int y = 0; y < HoloScanPitch; y++) scan.SetPixel(0, y, y == 0 ? new Color(0f, 0f, 0f, HoloScanAlpha) : Color.clear);
            scan.Apply(false, false);
            holoScanSprite = Sprite.Create(scan, new Rect(0, 0, 1, HoloScanPitch), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            holoScanSprite.hideFlags = HideFlags.DontSave;
        }

        /// <summary>White square texture of side size whose alpha is f(signed distance to a rounded rect inset by margin, corner radius HoloRadius), 9-sliced at border.</summary>
        static Sprite RoundedSprite(string name, int size, int margin, int border, Func<float, float> alphaAt)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = name;
            tex.hideFlags = HideFlags.DontSave;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            float half = size * 0.5f - margin, rad = HoloRadius;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float qx = Mathf.Abs(x + 0.5f - size * 0.5f) - (half - rad);
                    float qy = Mathf.Abs(y + 0.5f - size * 0.5f) - (half - rad);
                    float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
                    float d = outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - rad; // < 0 inside
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alphaAt(d));
                }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(border, border, border, border));
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }

        void Choose(Card card, int choice)
        {
            if (card.answered) return; // one answer per quiz card
            int index = cards.IndexOf(card);
            if (index < 0) return; // already cleared or expired
            if (RefusedInAssessedSession(card.kind))
            {
                // An assessed task started after this card was drawn, and the click arrived before
                // the next RemoveRefusedCards (the EventSystem runs before Update). No answer leaves here.
                WarnRefused(card.id, card.kind, "removed when the assessed task started");
                RemoveAt(index);
                return;
            }
            if (choice < 0 || choice >= card.optionCount) return;
            card.answered = true;
            string id = card.id;

            ReleasePause(card); // answering ends this card's pause
            if (answeredHoldSeconds == 0f)
            {
                RetireAt(index);
            }
            else
            {
                // Show which option was taken, in a neutral colour: B never knows if it was right.
                MarkChosen(card, choice);
                if (answeredHoldSeconds > 0f)
                {
                    float until = Time.unscaledTime + answeredHoldSeconds;
                    if (card.expiry <= 0f || until < card.expiry) card.expiry = until;
                }
            }

            var handler = Answered;
            if (handler == null) return;
            try { handler(id, choice); }
            catch (Exception e) { Debug.LogException(e); }
        }

        static void MarkChosen(Card card, int choice)
        {
            // Chosen: Teal fill, BgDeep text. Others: alpha 0.35. Neutral either way: B never knows if it was right.
            for (int i = 0; i < card.buttons.Count; i++)
            {
                Button button = card.buttons[i];
                if (button == null) continue;
                bool chosen = i == choice;
                var colors = button.colors;
                colors.disabledColor = chosen ? DextraTheme.Teal : OptionRest;
                button.colors = colors;
                button.interactable = false;
                if (i < card.optionGroups.Count && card.optionGroups[i] != null)
                    card.optionGroups[i].alpha = chosen ? 1f : DextraTheme.DisabledAlpha;
                if (chosen && i < card.optionLabels.Count && card.optionLabels[i] != null)
                    card.optionLabels[i].color = DextraTheme.BgDeep;
                if (chosen && i < card.optionKeycaps.Count && card.optionKeycaps[i] != null)
                {
                    Color cap = DextraTheme.A(DextraTheme.BgDeep, 0.7f);
                    var box = card.optionKeycaps[i].GetComponent<Image>();
                    if (box != null) box.color = cap;
                    var t = card.optionKeycaps[i].GetComponentInChildren<Text>();
                    if (t != null) t.color = cap;
                }
            }
            if (card.skip != null) card.skip.gameObject.SetActive(false);
        }

        /// <summary>The most recently shown quiz card that can still be answered, or null.</summary>
        Card ActiveQuiz()
        {
            if (RefusedInAssessedSession("quiz")) return null; // assessed session: number keys answer nothing
            for (int i = cards.Count - 1; i >= 0; i--)
                if (cards[i].kind == "quiz" && !cards[i].answered && cards[i].optionCount > 0) return cards[i];
            return null;
        }

        // ------------------------------------------------------------------ input

        void ReadKeys()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            keyHeld = Input.GetKey(talkKey);

            // Number keys answer the most recently shown quiz card, and are not read at all
            // unless an unanswered quiz card is on screen.
            Card quiz = ActiveQuiz();
            if (quiz != null)
            {
                int n = Mathf.Min(quiz.optionCount, 9);
                for (int i = 0; i < n; i++)
                {
                    if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i))
                    {
                        Choose(quiz, i);
                        break;
                    }
                }
            }
#endif
            UpdateTalk();
        }

        void UpdateTalk()
        {
            bool want = keyHeld || buttonHeld;
            if (want == talking) return;
            talking = want;
            if (!disabled) SyncTalkVisuals();
            var handler = TalkChanged;
            if (handler == null) return;
            try { handler(talking); }
            catch (Exception e) { Debug.LogException(e); }
        }

        void SyncTalkVisuals()
        {
            bool pill = talking && !hideMic;
            if (listenPill != null && listenPill.activeSelf != pill) listenPill.SetActive(pill);
            if (micImage != null) micImage.color = talking ? ListenColor : PanelColor;
        }

        void ApplyChromeVisibility()
        {
            if (noticeRt != null && noticeRt.gameObject.activeSelf == hideNotice) noticeRt.gameObject.SetActive(!hideNotice);
            if (micRt != null && micRt.gameObject.activeSelf == hideMic) micRt.gameObject.SetActive(!hideMic);
            if (!disabled) SyncTalkVisuals();
        }

        // ------------------------------------------------------------------ canvas

        void BuildCanvas()
        {
            var go = new GameObject("OverlayCanvas", typeof(RectTransform));
            go.layer = UiLayer;
            go.transform.SetParent(transform, false);
            canvas = go.AddComponent<Canvas>();
            canvas.sortingOrder = 100;
            scaler = go.AddComponent<CanvasScaler>();
            go.AddComponent<GraphicRaycaster>();
            canvasRt = (RectTransform)go.transform;
        }

        /// <summary>The single switch between desktop and VR presentation.</summary>
        public void ApplyCanvasMode()
        {
            if (canvas == null) return;
            var cam = Cam();
            if (mode == CanvasMode.CameraAttachedWorldSpace && cam != null)
            {
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = cam;
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                scaler.dynamicPixelsPerUnit = 2f;
                canvasRt.SetParent(cam.transform, false);
                canvasRt.sizeDelta = new Vector2(RefW, RefH);
                canvasRt.localPosition = new Vector3(0f, 0f, worldDistance);
                canvasRt.localRotation = Quaternion.identity;
                canvasRt.localScale = Vector3.one * (worldWidth / RefW);
            }
            else
            {
                if (mode == CanvasMode.CameraAttachedWorldSpace)
                    Debug.LogWarning("[Overlay] No camera for world space mode; using screen space overlay.");
                canvasRt.SetParent(transform, false);
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(RefW, RefH);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0.5f;
            }
            chromeInset = -1f; // re-place the notice and mic button for the new mode
        }

        Camera Cam()
        {
            return targetCamera != null ? targetCamera : Camera.main;
        }

        void BuildChrome()
        {
            // "Not for clinical use", bottom-left, always visible.
            noticeRt = NewPanel("ClinicalNotice", canvasRt, new Color(0f, 0f, 0f, 0.45f));
            Corner(noticeRt, new Vector2(0f, 0f), new Vector2(Margin, ChromeY), new Vector2(NoticeW, NoticeH));
            Stretch(NewText(noticeRt, "Not for clinical use", 20, FontStyle.Bold, new Color(1f, 1f, 1f, 0.85f), TextAnchor.MiddleCenter).rectTransform);

            // Mic button, bottom-right. Hold to talk. B reports the button only; C owns the microphone.
            micRt = NewPanel("MicButton", canvasRt, PanelColor);
            Corner(micRt, new Vector2(1f, 0f), new Vector2(-Margin, ChromeY), new Vector2(MicW, MicH));
            micImage = micRt.GetComponent<Image>();
            micImage.raycastTarget = true;
            Stretch(NewText(micRt, "MIC  (hold " + talkKey + ")", 20, FontStyle.Bold, TextColor, TextAnchor.MiddleCenter).rectTransform);
            var trigger = micRt.gameObject.AddComponent<EventTrigger>();
            AddTrigger(trigger, EventTriggerType.PointerDown, true);
            AddTrigger(trigger, EventTriggerType.PointerUp, false);
            AddTrigger(trigger, EventTriggerType.PointerExit, false);

            // Listening indicator, top-centre, only while talking (key or button).
            var pillRt = NewPanel("Listening", canvasRt, ListenColor);
            Corner(pillRt, new Vector2(0.5f, 1f), new Vector2(0f, -Margin), new Vector2(PillW, PillH));
            listenImage = pillRt.GetComponent<Image>();
            Stretch(NewText(pillRt, "LISTENING  -  release to send", 22, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter).rectTransform);
            listenPill = pillRt.gameObject;
            listenPill.SetActive(false);
        }

        void AddTrigger(EventTrigger trigger, EventTriggerType type, bool held)
        {
            var entry = new EventTrigger.Entry();
            entry.eventID = type;
            entry.callback.AddListener(_ => SetTalk(held));
            trigger.triggers.Add(entry);
        }

        /// <summary>Canvas units reserved at the bottom for the host HUD (screen space mode only).</summary>
        float BottomInset()
        {
            if (canvas == null || canvas.renderMode != RenderMode.ScreenSpaceOverlay) return 0f;
            return Mathf.Max(0f, bottomInsetPixels);
        }

        /// <summary>Canvas units reserved at the top for the host HUD (screen space mode only).</summary>
        float TopInset()
        {
            if (canvas == null || canvas.renderMode != RenderMode.ScreenSpaceOverlay) return 0f;
            return Mathf.Max(0f, topInsetPixels);
        }

        void LayoutChrome(float inset)
        {
            if (Mathf.Abs(inset - chromeInset) < 0.5f) return;
            chromeInset = inset;
            if (noticeRt != null) noticeRt.anchoredPosition = new Vector2(Margin, inset + ChromeY);
            if (micRt != null) micRt.anchoredPosition = new Vector2(-Margin, inset + ChromeY);
        }

        // ------------------------------------------------------------------ card building

        void BuildCard(Card card, OverlayCommand c)
        {
            if (c.kind != "caption")
            {
                // -hologramCards keeps origin/main's hologram cards (edu/hologram-card-spec.md); default is Dextra glass.
                if (hologramCards) BuildHologramCard(card, c); else BuildGlassCard(card, c);
                return;
            }

            float canvasW = canvasRt.rect.width > 1f ? canvasRt.rect.width : RefW;
            float canvasH = canvasRt.rect.height > 1f ? canvasRt.rect.height : RefH;
            float width = Mathf.Clamp(canvasW - 520f, 480f, 1100f);
            int fontSize = CaptionFont;

            var rt = NewPanel("Card_" + c.kind + "_" + Clip(c.id, 40), canvasRt, PanelColor);
            card.rt = rt;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(width, 60f);
            // Captions never take the mouse; the group lets the layout fade them over a tip.
            card.group = rt.gameObject.AddComponent<CanvasGroup>();
            card.group.interactable = false;
            card.group.blocksRaycasts = false;

            var layout = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(24, 24, 12, 12);
            layout.spacing = 8f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var fitter = rt.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var body = NewText(rt, Clip(c.text, MaxTextChars), fontSize, FontStyle.Bold, TextColor, TextAnchor.MiddleCenter);
            var outline = body.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            outline.effectDistance = new Vector2(2f, -2f);

            LayoutRebuilder.ForceRebuildLayoutImmediate(rt);

            // A long reply steps the font down so the band stays below the keep-out centre.
            float room = canvasH * 0.5f * (1f - Mathf.Clamp01(keepOutFraction.y)) - BottomInset() - CaptionBase - 8f;
            float maxHeight = Mathf.Max(120f, room);
            int size = fontSize;
            while (rt.rect.height > maxHeight && size > CaptionMinFont)
            {
                size = Mathf.Max(CaptionMinFont, size - 4);
                body.fontSize = size;
                LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
            }
        }

        /// <summary>
        /// Quiz, hint and label cards in Dextra glass (demo-shell-spec sections 2 and 5): radius 16, Bg fill 0.72,
        /// a Peach kind tag, Ink body, Teal-outlined options with keycaps 1-9 on the left, and a Muted "Skip" on quiz.
        /// The glass Fill takes raycasts, so the card blocks clicks to the scene.
        /// </summary>
        void BuildGlassCard(Card card, OverlayCommand c)
        {
            float width;
            int fontSize;
            string tag;
            switch (c.kind)
            {
                case "quiz": width = 430f; fontSize = DextraTheme.SizeBody; tag = "Quick question"; break;
                case "hint": width = 380f; fontSize = DextraTheme.SizeBody; tag = "Hint"; break;
                default: width = 300f; fontSize = 20; tag = "Label"; break;
            }

            var rt = UiKit.Glass(canvasRt, "Card_" + c.kind + "_" + Clip(c.id, 40), DextraTheme.RadiusCard, DextraTheme.FillBar, true);
            card.rt = rt;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(width, 60f);
            card.fade = rt.gameObject.AddComponent<CanvasGroup>();

            var layout = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(22, 22, 16, 18);
            layout.spacing = 8f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var fitter = rt.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Text tagText = UiKit.Label(rt, tag, DextraTheme.SizeTag, DextraTheme.Peach, TextAnchor.UpperLeft);
            tagText.fontStyle = FontStyle.Bold;
            UiKit.Label(rt, Clip(c.text, MaxTextChars), fontSize, DextraTheme.Ink, TextAnchor.UpperLeft);

            if (c.kind == "quiz")
            {
                if (c.options != null)
                {
                    card.optionCount = c.options.Length;
                    for (int i = 0; i < c.options.Length; i++) BuildOption(card, rt, i, c.options[i]);
                }
                card.skip = UiKit.Button(rt, "Skip", null, UiKit.Style.Text, () => Skip(card));
                var le = card.skip.GetComponent<LayoutElement>();
                if (le != null) { le.minHeight = 44f; le.preferredHeight = 44f; }
            }

            if (card.anchorId != null)
            {
                // Hidden until the layout has an on-screen point for the structure.
                card.leader = NewPanel("Leader_" + Clip(c.id, 40), canvasRt, LeaderColor);
                card.leader.anchorMin = card.leader.anchorMax = card.leader.pivot = new Vector2(0.5f, 0.5f);
                card.leader.SetAsFirstSibling();
                card.leader.gameObject.SetActive(false);
                card.dot = NewPanel("Marker_" + Clip(c.id, 40), canvasRt, DextraTheme.Peach);
                card.dot.anchorMin = card.dot.anchorMax = card.dot.pivot = new Vector2(0.5f, 0.5f);
                card.dot.sizeDelta = new Vector2(12f, 12f);
                card.dot.localRotation = Quaternion.Euler(0f, 0f, 45f);
                card.dot.SetAsFirstSibling();
                card.dot.gameObject.SetActive(false);
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
            StartCoroutine(UiKit.Enter(rt, card.fade)); // unscaled time, so it also runs under pause:true
        }

        void BuildOption(Card card, RectTransform parent, int index, string label)
        {
            var go = new GameObject("Option" + (index + 1), typeof(RectTransform));
            go.layer = UiLayer;
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            var image = go.AddComponent<Image>();
            image.sprite = UiSprites.Rounded(DextraTheme.RadiusButton);
            image.type = Image.Type.Sliced;
            image.color = Color.white; // the tint multiplies this, so the button states carry the colour
            image.raycastTarget = true;
            var element = go.AddComponent<LayoutElement>();
            element.minHeight = 48f;
            element.preferredHeight = 48f;
            card.optionGroups.Add(go.AddComponent<CanvasGroup>());

            var button = go.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.normalColor = OptionRest;
            colors.highlightedColor = new Color(1f, 1f, 1f, 0.12f);
            colors.pressedColor = new Color(1f, 1f, 1f, 0.20f);
            colors.selectedColor = OptionRest;
            colors.disabledColor = OptionRest;
            colors.colorMultiplier = 1f;
            colors.fadeDuration = DextraTheme.PressSeconds;
            button.colors = colors;
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None; // keep keyboard focus off the cards
            button.navigation = nav;
            button.onClick.AddListener(() =>
            {
                // Drop the click's selection so Space (Submit) keeps going to the scene.
                var es = EventSystem.current;
                if (es != null && es.currentSelectedGameObject == go) es.SetSelectedGameObject(null);
                Choose(card, index);
            });
            card.buttons.Add(button);

            var ring = new GameObject("Ring", typeof(RectTransform));
            ring.layer = UiLayer;
            ring.transform.SetParent(rt, false);
            var ringImage = ring.AddComponent<Image>();
            ringImage.sprite = UiSprites.Outline(DextraTheme.RadiusButton, 2);
            ringImage.type = Image.Type.Sliced;
            ringImage.color = DextraTheme.Teal;
            ringImage.raycastTarget = false;
            Stretch((RectTransform)ring.transform);

            float left = 14f;
            if (index < 9)
            {
                RectTransform cap = UiKit.Keycap(rt, (index + 1).ToString(), DextraTheme.Teal);
                UiKit.Place(cap, new Vector2(0f, 0.5f), new Vector2(12f, 0f), cap.sizeDelta);
                card.optionKeycaps.Add(cap);
                left = 12f + cap.sizeDelta.x + 12f;
            }
            else card.optionKeycaps.Add(null);

            Text text = UiKit.Label(rt, Clip(label, MaxOptionChars), 20, DextraTheme.Ink, TextAnchor.MiddleLeft);
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = DextraTheme.SizeTag;
            text.resizeTextMaxSize = 20;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            var trt = text.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(left, 2f);
            trt.offsetMax = new Vector2(-12f, -2f);
            card.optionLabels.Add(text);
        }

        /// <summary>
        /// Quiz, hint and label cards with -hologramCards: origin/main's flat card (accent stripe, numbered options)
        /// with the hologram surface (BuildSurface). Motion and dock are added by StartMotion. Not the default.
        /// </summary>
        void BuildHologramCard(Card card, OverlayCommand c)
        {
            float width;
            int fontSize;
            Color accent;
            switch (c.kind)
            {
                case "quiz": width = 430f; fontSize = 24; accent = QuizAccent; break;
                case "hint": width = 380f; fontSize = 22; accent = HintAccent; break;
                default: width = 280f; fontSize = 20; accent = LabelAccent; break;
            }

            var rt = NewPanel("Card_" + c.kind + "_" + Clip(c.id, 40), canvasRt, PanelColor);
            card.rt = rt;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(width, 60f);
            // Cards block clicks to the scene: the host checks EventSystem.IsPointerOverGameObject().
            rt.GetComponent<Image>().raycastTarget = true;

            var layout = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(22, 16, 14, 14);
            layout.spacing = 8f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var fitter = rt.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var stripe = NewPanel("Accent", rt, accent);
            stripe.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            stripe.anchorMin = new Vector2(0f, 0f);
            stripe.anchorMax = new Vector2(0f, 1f);
            stripe.pivot = new Vector2(0f, 0.5f);
            stripe.sizeDelta = new Vector2(6f, -2f * HoloRadius); // inset 8 top and bottom, inside the corners
            stripe.anchoredPosition = Vector2.zero;
            BuildSurface(rt, accent);

            NewText(rt, Clip(c.text, MaxTextChars), fontSize, FontStyle.Normal, TextColor, TextAnchor.UpperLeft);

            if (c.kind == "quiz" && c.options != null)
            {
                card.optionCount = c.options.Length;
                for (int i = 0; i < c.options.Length; i++) BuildHologramOption(card, rt, i, c.options[i]);
            }

            if (card.anchorId != null)
            {
                // Hidden until the layout has an on-screen point for the structure.
                card.leader = NewPanel("Leader_" + Clip(c.id, 40), canvasRt, HoloLeaderColor);
                card.leader.anchorMin = card.leader.anchorMax = card.leader.pivot = new Vector2(0.5f, 0.5f);
                card.leader.SetAsFirstSibling();
                card.leader.gameObject.SetActive(false);
                card.dot = NewPanel("Marker_" + Clip(c.id, 40), canvasRt, accent);
                card.dot.anchorMin = card.dot.anchorMax = card.dot.pivot = new Vector2(0.5f, 0.5f);
                card.dot.sizeDelta = new Vector2(12f, 12f);
                card.dot.localRotation = Quaternion.Euler(0f, 0f, 45f);
                card.dot.SetAsFirstSibling();
                card.dot.gameObject.SetActive(false);
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
        }

        void BuildHologramOption(Card card, RectTransform parent, int index, string label)
        {
            var rt = NewPanel("Option" + (index + 1), parent, ButtonColor);
            var image = rt.GetComponent<Image>();
            image.raycastTarget = true;
            var element = rt.gameObject.AddComponent<LayoutElement>();
            element.minHeight = 46f;
            element.preferredHeight = 46f;

            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            // The tint multiplies the image colour, so the image is white and the states carry the alpha.
            image.color = Color.white;
            colors.normalColor = ButtonColor;
            colors.highlightedColor = new Color(1f, 1f, 1f, 0.28f);
            colors.pressedColor = new Color(1f, 1f, 1f, 0.42f);
            colors.selectedColor = ButtonColor;
            colors.disabledColor = new Color(1f, 1f, 1f, 0.05f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.05f;
            button.colors = colors;
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None; // keep keyboard focus off the cards
            button.navigation = nav;
            button.onClick.AddListener(() => Choose(card, index));
            card.buttons.Add(button);

            string prefix = index < 9 ? (index + 1) + "   " : "";
            var text = NewText(rt, prefix + Clip(label, MaxOptionChars), 22, FontStyle.Normal, TextColor, TextAnchor.MiddleLeft);
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 16; // hologram spec: option best-fit floor 16
            text.resizeTextMaxSize = 22;
            var trt = text.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(12f, 2f);
            trt.offsetMax = new Vector2(-8f, -2f);
            // Answered state (Choose) indexes these lists; hologram options have no keycap or group.
            card.optionLabels.Add(text);
            card.optionKeycaps.Add(null);
            card.optionGroups.Add(null);
        }

        // ------------------------------------------------------------------ layout
        // Recomputed from scratch every frame, without smoothing, so the keep-clear rules hold on
        // every frame; a card slides continuously as an instrument tip pushes it.

        void LayoutCards()
        {
            if (canvasRt == null) return;
            Rect area = canvasRt.rect;
            if (area.width < 2f || area.height < 2f) return;
            float halfW = area.width * 0.5f, halfH = area.height * 0.5f;
            float inset = BottomInset();
            LayoutChrome(inset);
            if (cards.Count == 0) return;

            var cam = Cam();

            // Hard blockers: the centre of the operative field, then a square round each instrument tip.
            blockers.Clear();
            tips.Clear();
            float kx = Mathf.Clamp01(keepOutFraction.x), ky = Mathf.Clamp01(keepOutFraction.y);
            blockers.Add(new Rect(-halfW * kx, -halfH * ky, area.width * kx, area.height * ky));
            CollectTips(cam);
            // The host's reserved rects (Dex, bubble, dock, notice): origin bottom-left, so shift to the centre.
            for (int i = 0; i < ReservedRects.Count; i++)
            {
                Rect r = ReservedRects[i];
                if (r.width <= 0f || r.height <= 0f) continue;
                blockers.Add(new Rect(r.x - halfW, r.y - halfH, r.width, r.height));
            }
            hardBlockers = blockers.Count;
            if (hologramCards)
                for (int i = 0; i < hardBlockers; i++)
                {
                    Rect r = blockers[i];
                    blockers[i] = new Rect(r.x - HologramKeepClearGrow, r.y - HologramKeepClearGrow,
                        r.width + 2f * HologramKeepClearGrow, r.height + 2f * HologramKeepClearGrow);
                }

            // Soft blockers: this overlay's own furniture, then captions and cards as they are placed.
            float chromeY = -halfH + inset + ChromeY;
            if (!hideNotice) blockers.Add(new Rect(-halfW + Margin, chromeY, NoticeW, NoticeH));
            if (!hideMic) blockers.Add(new Rect(halfW - Margin - MicW, chromeY, MicW, MicH));
            if (talking && !hideMic) blockers.Add(new Rect(-PillW * 0.5f, halfH - Margin - PillH, PillW, PillH));

            // Captions stack upwards from the bottom, newest lowest. They are exempt from the
            // centre rule (their height is limited when built) and fade while a tip is under them.
            float captionY = -halfH + inset + CaptionBase;
            for (int i = cards.Count - 1; i >= 0; i--)
            {
                var card = cards[i];
                if (card.kind != "caption" || card.rt == null) continue;
                Vector2 size = card.rt.rect.size;
                var rect = new Rect(-size.x * 0.5f, captionY, size.x, size.y);
                SetPosition(card.rt, rect.center);
                if (card.group != null)
                {
                    card.tipAlpha = TipNear(rect, 20f) ? 0.3f : 1f;
                    if (card.motion == null && Mathf.Abs(card.group.alpha - card.tipAlpha) > 0.001f) card.group.alpha = card.tipAlpha;
                }
                blockers.Add(rect);
                captionY += size.y + 8f;
            }

            float top = Mathf.Max(Margin, TopInset());
            Rect bounds = Rect.MinMaxRect(-halfW + Margin, -halfH + inset + Margin, halfW - Margin, halfH - top);
            float dockTop = bounds.yMax; // unanchored cards stack down the top-right corner

            for (int i = 0; i < cards.Count; i++)
            {
                var card = cards[i];
                if (card.kind == "caption" || card.rt == null) continue;
                Vector2 size = card.rt.rect.size;

                Rect rect;
                Vector2 a;
                bool anchored = TryAnchorPoint(card, cam, out a);
                if (card.motion != null && card.anchorId != null)
                {
                    // Hologram dock rule: top-right once the structure is more than 40 outside the
                    // canvas, beside it again once more than 40 inside. A change is a fresh entrance
                    // at the new place, never a slide.
                    bool docked;
                    if (!card.dockKnown) { docked = !anchored || !area.Contains(a); card.dockKnown = true; }
                    else
                    {
                        docked = CardDock.Docked(card.docked, anchored, a, area);
                        if (docked != card.docked) card.motion.Enter(Time.unscaledTime, reducedMotion);
                    }
                    card.docked = docked;
                    anchored = !docked;
                }
                if (anchored)
                {
                    // Beside the structure, on the side away from the middle of the view.
                    float x = a.x >= 0f ? a.x + AnchorGap : a.x - AnchorGap - size.x;
                    if (x + size.x > bounds.xMax) x = a.x - AnchorGap - size.x;
                    else if (x < bounds.xMin) x = a.x + AnchorGap;
                    rect = new Rect(x, a.y + 40f - size.y * 0.5f, size.x, size.y);
                }
                else
                {
                    rect = new Rect(bounds.xMax - size.x, dockTop - size.y, size.x, size.y);
                    dockTop -= size.y + 10f;
                }

                rect = ClampInto(rect, bounds);
                rect = PushClear(rect, bounds);
                SetPosition(card.rt, rect.center);
                blockers.Add(rect);
                UpdateLeader(card, anchored, a, rect, halfW, halfH);
            }
        }

        /// <summary>
        /// Moves rect out of every blocker it overlaps. For each overlap it tries the four straight
        /// moves that clear that blocker (left, right, down, up) and takes the shortest one that
        /// stays on screen and lands clear of the other blockers. Hard blockers (centre, tips)
        /// outweigh soft ones (other cards, own furniture). A card too large to fit anywhere clear
        /// stays where it overlaps least.
        /// </summary>
        Rect PushClear(Rect rect, Rect bounds)
        {
            for (int pass = 0; pass < 6; pass++)
            {
                int hit = -1;
                for (int i = 0; i < blockers.Count; i++)
                    if (blockers[i].Overlaps(rect)) { hit = i; break; }
                if (hit < 0) break;

                Rect blocker = blockers[hit];
                Rect best = rect;
                float bestCost = OverlapCost(rect); // staying put is the baseline
                for (int k = 0; k < 4; k++)
                {
                    Rect candidate = rect;
                    if (k == 0) candidate.x = blocker.xMin - rect.width - 0.5f;
                    else if (k == 1) candidate.x = blocker.xMax + 0.5f;
                    else if (k == 2) candidate.y = blocker.yMin - rect.height - 0.5f;
                    else candidate.y = blocker.yMax + 0.5f;

                    float cost = Mathf.Abs(candidate.x - rect.x) + Mathf.Abs(candidate.y - rect.y);
                    Rect clamped = ClampInto(candidate, bounds);
                    cost += OverlapCost(clamped);
                    if (cost < bestCost)
                    {
                        bestCost = cost;
                        best = clamped;
                    }
                }
                if (best.x == rect.x && best.y == rect.y) break; // nowhere better
                rect = best;
            }
            return rect;
        }

        float OverlapCost(Rect rect)
        {
            float cost = 0f;
            for (int i = 0; i < blockers.Count; i++)
                if (blockers[i].Overlaps(rect)) cost += i < hardBlockers ? 100000f : 3000f;
            return cost;
        }

        static Rect ClampInto(Rect rect, Rect bounds)
        {
            if (rect.width >= bounds.width) rect.x = bounds.xMin;
            else rect.x = Mathf.Clamp(rect.x, bounds.xMin, bounds.xMax - rect.width);
            if (rect.height >= bounds.height) rect.y = bounds.yMax - rect.height;
            else rect.y = Mathf.Clamp(rect.y, bounds.yMin, bounds.yMax - rect.height);
            return rect;
        }

        static void SetPosition(RectTransform rt, Vector2 position)
        {
            Vector2 current = rt.anchoredPosition;
            if (Mathf.Abs(current.x - position.x) > 0.05f || Mathf.Abs(current.y - position.y) > 0.05f)
                rt.anchoredPosition = position;
        }

        /// <summary>Canvas point of the anchored structure, or false if the card belongs in the corner.</summary>
        bool TryAnchorPoint(Card card, Camera cam, out Vector2 point)
        {
            point = Vector2.zero;
            if (card.anchorId == null || cam == null) return false;
            if (card.anchor == null)
            {
                // Not loaded yet, or destroyed since: ask again at most once a second.
                if (Time.unscaledTime < card.nextResolve) return false;
                ResolveAnchor(card);
                if (card.anchor == null) return false;
            }
            return WorldToCanvas(cam, AnchorWorldPosition(card), out point);
        }

        /// <summary>
        /// Centre of the structure's renderer bounds. Not transform.position: every mesh of a case
        /// shares one origin (AGENTS.md 2.1), so that would be the same point for all structures.
        /// </summary>
        static Vector3 AnchorWorldPosition(Card card)
        {
            Renderer[] renderers = card.anchorRenderers;
            bool any = false;
            var bounds = new Bounds();
            if (renderers != null)
            {
                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer r = renderers[i];
                    if (r == null || !r.enabled) continue;
                    if (!any) { bounds = r.bounds; any = true; }
                    else bounds.Encapsulate(r.bounds);
                }
            }
            return any ? bounds.center : card.anchor.position;
        }

        /// <summary>World point to canvas-local units (origin at the canvas centre), in either canvas mode.</summary>
        bool WorldToCanvas(Camera cam, Vector3 world, out Vector2 point)
        {
            point = Vector2.zero;
            Vector3 screen = cam.WorldToScreenPoint(world);
            if (!(screen.z > 0f)) return false; // behind the camera, or NaN
            Camera uiCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : cam;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, new Vector2(screen.x, screen.y), uiCamera, out point);
        }

        void UpdateLeader(Card card, bool anchored, Vector2 a, Rect rect, float halfW, float halfH)
        {
            if (card.leader == null && card.dot == null) return;
            if (!anchored)
            {
                SetActive(card.leader, false);
                SetActive(card.dot, false);
                return;
            }

            a.x = Mathf.Clamp(a.x, -halfW, halfW);
            a.y = Mathf.Clamp(a.y, -halfH, halfH);
            var edge = new Vector2(Mathf.Clamp(a.x, rect.xMin, rect.xMax), Mathf.Clamp(a.y, rect.yMin, rect.yMax));
            Vector2 d = edge - a;
            float length = d.magnitude;

            // The line stops short of the structure and the marker hides while an instrument tip
            // is on it, so neither is drawn over a tip.
            bool showLine = length > LeaderStop + 24f;
            SetActive(card.leader, showLine);
            if (showLine && card.leader != null)
            {
                Vector2 start = a + d / length * LeaderStop;
                card.leader.anchoredPosition = (start + edge) * 0.5f;
                card.leader.sizeDelta = new Vector2(length - LeaderStop, 2f);
                card.leader.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            }

            bool showDot = !TipNear(new Rect(a.x, a.y, 0f, 0f), tipClearance);
            SetActive(card.dot, showDot);
            if (showDot && card.dot != null) card.dot.anchoredPosition = a;
        }

        static void SetActive(RectTransform rt, bool active)
        {
            if (rt != null && rt.gameObject.activeSelf != active) rt.gameObject.SetActive(active);
        }

        // ------------------------------------------------------------------ instrument tips

        void CollectTips(Camera cam)
        {
            if (cam == null) return;
            GatherTipWorlds(tipWorlds);
            for (int i = 0; i < tipWorlds.Count; i++) AddTip(cam, tipWorlds[i]);
        }

        /// <summary>World tips from ToolTipPositions, else (autoFindToolTips) every ITelemetryTool. At most MaxTips.</summary>
        void GatherTipWorlds(List<Vector3> into)
        {
            into.Clear();
            try
            {
                Func<IEnumerable<Vector3>> source = ToolTipPositions;
                if (source != null)
                {
                    IEnumerable<Vector3> positions = source();
                    if (positions == null) return;
                    var indexed = positions as IList<Vector3>; // arrays and List<T>: no enumerator allocation
                    if (indexed != null)
                    {
                        for (int i = 0; i < indexed.Count && into.Count < MaxTips; i++) into.Add(indexed[i]);
                    }
                    else
                    {
                        foreach (Vector3 p in positions)
                        {
                            if (into.Count >= MaxTips) break;
                            into.Add(p);
                        }
                    }
                    return;
                }

                if (!autoFindToolTips) return;
                float now = Time.unscaledTime;
                if (now >= nextToolScan)
                {
                    nextToolScan = now + 2f;
                    ScanTools();
                }
                for (int i = 0; i < toolGetters.Count && into.Count < MaxTips; i++)
                {
                    MonoBehaviour owner = toolOwners[i];
                    if (owner == null || !owner.isActiveAndEnabled) continue;
                    into.Add(toolGetters[i]());
                }
            }
            catch (Exception e)
            {
                WarnOnce("tips", "Instrument tip lookup failed: " + e.Message);
            }
        }

        void AddTip(Camera cam, Vector3 world)
        {
            if (tips.Count >= MaxTips) return;
            Vector2 p;
            if (!WorldToCanvas(cam, world, out p)) return;
            tips.Add(p);
            blockers.Add(new Rect(p.x - tipClearance, p.y - tipClearance, tipClearance * 2f, tipClearance * 2f));
        }

        /// <summary>True if any instrument tip is inside rect grown by margin.</summary>
        bool TipNear(Rect rect, float margin)
        {
            for (int i = 0; i < tips.Count; i++)
            {
                Vector2 t = tips[i];
                if (t.x > rect.xMin - margin && t.x < rect.xMax + margin &&
                    t.y > rect.yMin - margin && t.y < rect.yMax + margin) return true;
            }
            return false;
        }

        /// <summary>
        /// Every two seconds while cards are shown: finds the components that implement
        /// SurgSim.ITelemetryTool and binds their Position getter (the jaw tip) to a delegate, so
        /// reading the tips each frame allocates nothing.
        /// </summary>
        void ScanTools()
        {
            toolGetters.Clear();
            toolOwners.Clear();
            if (!toolTypeSearched)
            {
                toolTypeSearched = true;
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type found = null;
                    try { found = asm.GetType(ToolInterfaceName, false); }
                    catch (Exception) { found = null; }
                    if (found != null && found.IsInterface) { toolInterface = found; break; }
                }
                if (toolInterface != null)
                {
                    PropertyInfo position = toolInterface.GetProperty("Position");
                    if (position != null && position.PropertyType == typeof(Vector3)) toolPositionGetter = position.GetGetMethod();
                }
            }
            if (toolInterface == null || toolPositionGetter == null) return;

            MonoBehaviour[] all = FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                MonoBehaviour b = all[i];
                if (b == null || !toolInterface.IsInstanceOfType(b)) continue;
                try
                {
                    toolGetters.Add((Func<Vector3>)Delegate.CreateDelegate(typeof(Func<Vector3>), b, toolPositionGetter));
                    toolOwners.Add(b);
                }
                catch (Exception) { }
            }
        }

        // ------------------------------------------------------------------ UI helpers

        static RectTransform NewPanel(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = UiLayer;
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false; // opt in per element: cards, buttons and the mic button only
            return (RectTransform)go.transform;
        }

        Text NewText(Transform parent, string content, int size, FontStyle style, Color color, TextAnchor align)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.layer = UiLayer;
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.font = font;
            text.text = content;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = align;
            text.supportRichText = false; // text comes from outside; show it literally
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        static void Corner(RectTransform rt, Vector2 corner, Vector2 offset, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = corner;
            rt.anchoredPosition = offset;
            rt.sizeDelta = size;
        }

        static string Clip(string value, int max)
        {
            if (value == null) return "";
            return value.Length <= max ? value : value.Substring(0, max) + "...";
        }

        /// <summary>
        /// One warning per distinct key and a bounded number of keys, so a bad sender cannot flood
        /// the log. Safe from any thread.
        /// </summary>
        void WarnOnce(string key, string message)
        {
            bool overflow = false;
            lock (warned)
            {
                if (warned.Contains(key)) return;
                if (warned.Count >= MaxWarnKeys)
                {
                    if (warnOverflow) return;
                    warnOverflow = true;
                    overflow = true;
                }
                else
                {
                    warned.Add(key);
                }
            }
            if (overflow) Debug.LogWarning("[Overlay] Too many distinct warnings; further ones are suppressed.");
            else Debug.LogWarning("[Overlay] " + message);
        }
    }
}
