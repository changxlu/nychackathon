using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SurgSim.Hud
{
    /// <summary>
    /// Centred modal that shows one score JSON file: a plain table, minimal styling.
    ///
    /// Rules that bind this file (AGENTS.md 2.6): every number is shown exactly as the scorer wrote it (this
    /// class never computes a score, pass or fail, or an entrustment level); a missing field reads
    /// "not available", never 0; assists sit in the same block as the score; the wording says "simulated" and
    /// never implies certification; "Not for clinical use" is in the footer; sample data carries a banner.
    ///
    /// Keys: Esc closes, F10 toggles the last loaded report (F9 belongs to SessionPlayback). Mouse: the Close button. It never touches
    /// Time.timeScale, so the sim keeps running while it is open. A parse or read failure is shown on the
    /// panel as text; nothing here throws out of a public method or out of Update.
    ///
    /// It never opens, and closes at once, while a task is running (TelemetryHub.TaskRunning): the report stays
    /// loaded and F10 brings it back after the task ends. A report read from a file names the file and says it is
    /// not an attempt from this run; a file whose name contains "synthetic" also gets the SAMPLE banner.
    /// Desktop only: a screen-space canvas, not drawn in a headset.
    ///
    /// All ScoreOutput access is in ScoreView.From at the bottom of this file; if the model's field names
    /// change, that one method is the only thing to edit.
    /// </summary>
    public sealed class ScorePanel : MonoBehaviour
    {
        // ------------------------------------------------------------------ public API

        /// <summary>True while the panel is on screen.</summary>
        public bool Visible { get { return canvasGo != null && canvasGo.activeSelf; } }

        /// <summary>Line shown under the title for every report read from a file.</summary>
        public const string FromFileNote = "Loaded from a file, not an attempt from this run.";

        /// <summary>
        /// Shows a parsed score. Null shows an error text instead. sourceNote, when given, is printed under the
        /// title (where the report came from).
        /// </summary>
        public void Show(ScoreOutput score, bool isSample, string sourceNote = null)
        {
            try
            {
                if (score == null) { ShowError("No score data was given.", sourceNote); return; }
                ScoreView view = ScoreView.From(score, isSample, sourceNote);
                Render(view);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ScorePanel] could not show score: " + e);
                ShowError("Could not show the score: " + e.Message, sourceNote);
            }
        }

        /// <summary>Parses the score JSON and shows it; a parse failure is shown as text on the panel.</summary>
        public void ShowFromJson(string json, bool isSample, string sourceNote = null)
        {
            try
            {
                if (string.IsNullOrEmpty(json)) { ShowError("The score JSON is empty.", sourceNote); return; }
                ScoreOutput score;
                string error;
                if (!ScoreOutput.TryParse(json, out score, out error) || score == null)
                {
                    ShowError("Could not read the score JSON: " + (string.IsNullOrEmpty(error) ? "unknown parse error" : error), sourceNote);
                    return;
                }
                Show(score, isSample, sourceNote);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ScorePanel] could not parse score JSON: " + e);
                ShowError("Could not read the score JSON: " + e.Message, sourceNote);
            }
        }

        /// <summary>
        /// Reads a score JSON file and shows it; a missing or unreadable file is shown as text. Always prints the
        /// file path and FromFileNote. A file name containing "synthetic" (any case) is shown as sample data.
        /// </summary>
        public void ShowFromFile(string path)
        {
            string note = null;
            try
            {
                if (string.IsNullOrEmpty(path)) { ShowError("No score file path was given."); return; }
                note = "File: " + FullPath(path) + "\n" + FromFileNote;
                if (!File.Exists(path)) { ShowError("Score file not found.", note); return; }
                bool isSample = IsSyntheticName(path);
                ShowFromJson(File.ReadAllText(path), isSample, note);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ScorePanel] could not read score file: " + e);
                ShowError("Could not read the score file: " + e.Message, note);
            }
        }

        /// <summary>True when the file name (not the folder) contains "synthetic", ignoring case.</summary>
        public static bool IsSyntheticName(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string name;
            try { name = Path.GetFileName(path); }
            catch (Exception) { name = path; }
            return name != null && name.IndexOf("synthetic", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static string FullPath(string path)
        {
            try { return Path.GetFullPath(path); }
            catch (Exception) { return path; }
        }

        static bool TaskRunning()
        {
            TelemetryHub hub = TelemetryHub.Instance;
            return hub != null && hub.TaskRunning;
        }

        /// <summary>Hides the panel. The last report stays loaded so F10 can bring it back.</summary>
        public void Hide()
        {
            if (canvasGo != null && canvasGo.activeSelf) canvasGo.SetActive(false);
        }

        // ------------------------------------------------------------------ constants

        /// <summary>Toggle key. F9 is taken by SessionPlayback (replay), so this is F10.</summary>
        public const KeyCode ToggleKey = KeyCode.F10;

        const float RefW = 1920f, RefH = 1080f;
        const int UiLayer = 5;
        const int SortingOrder = 200; // above the overlay canvas (100)
        const float PanelW = 940f, PanelH = 880f;
        const float Pad = 26f;

        static readonly Color Backdrop = new Color(0f, 0f, 0f, 0.6f);
        static readonly Color PanelBg = new Color(0.07f, 0.08f, 0.11f, 0.97f);
        static readonly Color TextCol = new Color(0.93f, 0.94f, 0.96f, 1f);
        static readonly Color DimText = new Color(0.68f, 0.71f, 0.76f, 1f);
        static readonly Color RowA = new Color(1f, 1f, 1f, 0.05f);
        static readonly Color RowB = new Color(1f, 1f, 1f, 0.0f);
        static readonly Color SectionBg = new Color(0.16f, 0.2f, 0.28f, 1f);
        static readonly Color BannerBg = new Color(0.85f, 0.55f, 0.05f, 1f);
        static readonly Color ErrorText = new Color(1f, 0.55f, 0.5f, 1f);
        static readonly Color ButtonBg = new Color(0.22f, 0.32f, 0.5f, 1f);

        // ------------------------------------------------------------------ state

        GameObject canvasGo;
        RectTransform panelRt;
        RectTransform contentRt;
        ScrollRect scroll;
        GameObject bannerGo;
        Text titleText, metaText, sourceText, footerText;
        Font font;
        ScoreView lastView;     // what F10 brings back
        string lastError;       // set when the last load failed (and lastView is then null)
        string lastErrorSource; // source note that goes with lastError
        bool hasContent;
        readonly HashSet<string> warned = new HashSet<string>();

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
            try
            {
                BuildSkeleton();
                canvasGo.SetActive(false);
            }
            catch (Exception e)
            {
                WarnOnce("build", "could not build the panel, it will stay hidden: " + e);
            }
        }

        void Start()
        {
            EnsureEventSystem();
        }

        void OnDestroy()
        {
            if (canvasGo != null) Destroy(canvasGo);
        }

        void Update()
        {
            try
            {
#if ENABLE_LEGACY_INPUT_MANAGER
                if (canvasGo == null) return;
                if (Input.GetKeyDown(ToggleKey))
                {
                    if (Visible) Hide();
                    else if (hasContent && !TaskRunning()) Reshow();
                }
                else if (Visible && Input.GetKeyDown(KeyCode.Escape))
                {
                    Hide();
                }
#endif
                // Never stays open over a running task, whatever opened it.
                if (Visible && TaskRunning()) Hide();
            }
            catch (Exception e)
            {
                WarnOnce("update", "update failed: " + e.Message);
            }
        }

        void Reshow()
        {
            if (lastView != null) Render(lastView);
            else ShowError(lastError ?? "No score is loaded.", lastErrorSource);
        }

        // ------------------------------------------------------------------ rendering

        void ShowError(string message, string sourceNote = null)
        {
            try
            {
                lastView = null;
                lastError = message;
                lastErrorSource = sourceNote;
                hasContent = true;
                if (canvasGo == null) { Debug.LogWarning("[ScorePanel] " + message); return; }
                EnsureEventSystem();
                SetBanner(false);
                titleText.text = "Simulated attempt report";
                metaText.text = "Report not available";
                SetSource(sourceNote);
                ClearContent();
                AddText(contentRt, message, 26, FontStyle.Bold, ErrorText, TextAnchor.UpperLeft);
                footerText.text = ScoreView.FooterText;
                Present();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ScorePanel] could not show the error text: " + e.Message);
            }
        }

        void Render(ScoreView v)
        {
            if (canvasGo == null)
            {
                Debug.LogWarning("[ScorePanel] panel was not built; nothing to show.");
                return;
            }
            lastView = v;
            lastError = null;
            hasContent = true;
            EnsureEventSystem();

            SetBanner(v.IsSample);
            titleText.text = "Simulated attempt report";
            metaText.text = "Task: " + v.TaskId + "      Session: " + v.SessionId + "      Mode: " + v.Mode;
            SetSource(v.SourceNote);
            footerText.text = ScoreView.FooterText;

            ClearContent();

            // Score block: pass, entrustment and assists together, so assists are never read apart from the score.
            AddSection("Score (simulated)");
            AddRow("Result", v.Result, 0);
            AddRow("Entrustment", v.Entrustment, 1);
            AddRow("Assists used", v.Assists, 2);
            AddRow("Quiz questions asked", v.QuizAsked, 3);
            AddRow("Quiz answers correct", v.QuizCorrect, 4);

            AddSection("Metrics");
            if (v.Metrics.Count == 0) AddText(contentRt, v.MetricsNote, 24, FontStyle.Normal, DimText, TextAnchor.UpperLeft);
            for (int i = 0; i < v.Metrics.Count; i++) AddRow(v.Metrics[i].Name, v.Metrics[i].Value, i);

            AddSection("Flags");
            if (v.Flags.Count == 0) AddText(contentRt, v.FlagsNote, 24, FontStyle.Normal, DimText, TextAnchor.UpperLeft);
            for (int i = 0; i < v.Flags.Count; i++) AddText(contentRt, "- " + v.Flags[i], 24, FontStyle.Normal, TextCol, TextAnchor.UpperLeft);

            AddSection("Feedback (from the scorer)");
            if (v.Feedback.Count == 0) AddText(contentRt, v.FeedbackNote, 24, FontStyle.Normal, DimText, TextAnchor.UpperLeft);
            for (int i = 0; i < v.Feedback.Count; i++) AddText(contentRt, v.Feedback[i], 24, FontStyle.Normal, TextCol, TextAnchor.UpperLeft);

            Present();
        }

        void Present()
        {
            // Loaded but not opened over a running task; F10 shows it once the task has ended.
            if (TaskRunning())
            {
                canvasGo.SetActive(false);
                return;
            }
            canvasGo.SetActive(true);
            // Twice: wrapped text only reports its final height once its width is known.
            LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
            LayoutRebuilder.ForceRebuildLayoutImmediate(contentRt);
            LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
            if (scroll != null) scroll.verticalNormalizedPosition = 1f;
        }

        void SetBanner(bool on)
        {
            if (bannerGo != null) bannerGo.SetActive(on);
        }

        void SetSource(string note)
        {
            if (sourceText == null) return;
            bool on = !string.IsNullOrEmpty(note);
            sourceText.text = on ? note : "";
            sourceText.gameObject.SetActive(on);
        }

        void ClearContent()
        {
            if (contentRt == null) return;
            for (int i = contentRt.childCount - 1; i >= 0; i--)
            {
                Transform c = contentRt.GetChild(i);
                c.SetParent(null, false);
                Destroy(c.gameObject);
            }
        }

        // ------------------------------------------------------------------ building blocks

        void BuildSkeleton()
        {
            canvasGo = new GameObject("ScorePanelCanvas", typeof(RectTransform));
            canvasGo.layer = UiLayer;
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(RefW, RefH);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            // Backdrop: dims the scene and swallows clicks so they never reach the instruments.
            RectTransform back = NewPanel("Backdrop", (RectTransform)canvasGo.transform, Backdrop, true);
            Stretch(back);

            panelRt = NewPanel("Panel", back, PanelBg, true);
            panelRt.anchorMin = panelRt.anchorMax = panelRt.pivot = new Vector2(0.5f, 0.5f);
            panelRt.anchoredPosition = Vector2.zero;
            panelRt.sizeDelta = new Vector2(PanelW, PanelH);
            var vlg = panelRt.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset((int)Pad, (int)Pad, (int)Pad, (int)Pad);
            vlg.spacing = 10f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Sample banner (shown only for sample data).
            RectTransform banner = NewPanel("SampleBanner", panelRt, BannerBg, false);
            bannerGo = banner.gameObject;
            var bannerText = NewText(banner, "SAMPLE DATA, not a real attempt", 30, FontStyle.Bold, Color.black, TextAnchor.MiddleCenter);
            Stretch(bannerText.rectTransform);
            var bannerLe = banner.gameObject.AddComponent<LayoutElement>();
            bannerLe.preferredHeight = 52f;
            bannerLe.minHeight = 52f;
            bannerGo.SetActive(false);

            titleText = NewText(panelRt, "Simulated attempt report", 36, FontStyle.Bold, TextCol, TextAnchor.MiddleLeft);
            metaText = NewText(panelRt, "", 22, FontStyle.Normal, DimText, TextAnchor.MiddleLeft);
            sourceText = NewText(panelRt, "", 22, FontStyle.Bold, TextCol, TextAnchor.MiddleLeft);
            sourceText.gameObject.SetActive(false);

            BuildScroll();

            footerText = NewText(panelRt, ScoreView.FooterText, 20, FontStyle.Bold, DimText, TextAnchor.MiddleLeft);

            // Close button.
            RectTransform btn = NewPanel("CloseButton", panelRt, ButtonBg, true);
            var btnLe = btn.gameObject.AddComponent<LayoutElement>();
            btnLe.preferredHeight = 54f;
            btnLe.minHeight = 54f;
            var button = btn.gameObject.AddComponent<Button>();
            button.targetGraphic = btn.GetComponent<Image>();
            button.onClick.AddListener(Hide);
            var btnText = NewText(btn, "Close  (Esc)", 26, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            Stretch(btnText.rectTransform);
        }

        void BuildScroll()
        {
            RectTransform scrollRt = NewPanel("Scroll", panelRt, new Color(0f, 0f, 0f, 0.25f), true);
            var le = scrollRt.gameObject.AddComponent<LayoutElement>();
            le.flexibleHeight = 1f;
            le.minHeight = 240f;

            RectTransform viewport = NewPanel("Viewport", scrollRt, new Color(0f, 0f, 0f, 0.001f), true);
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(10f, 6f);
            viewport.offsetMax = new Vector2(-26f, -6f);
            viewport.gameObject.AddComponent<RectMask2D>();

            var content = new GameObject("Content", typeof(RectTransform));
            content.layer = UiLayer;
            content.transform.SetParent(viewport, false);
            contentRt = (RectTransform)content.transform;
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = Vector2.zero;
            var vlg = content.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 6f;
            vlg.padding = new RectOffset(0, 0, 4, 8);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            var fitter = content.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

            // Vertical scrollbar on the right edge.
            RectTransform barRt = NewPanel("Scrollbar", scrollRt, new Color(1f, 1f, 1f, 0.08f), true);
            barRt.anchorMin = new Vector2(1f, 0f);
            barRt.anchorMax = new Vector2(1f, 1f);
            barRt.pivot = new Vector2(1f, 0.5f);
            barRt.sizeDelta = new Vector2(14f, -12f);
            barRt.anchoredPosition = new Vector2(-6f, 0f);
            RectTransform slide = new GameObject("SlidingArea", typeof(RectTransform)).GetComponent<RectTransform>();
            slide.gameObject.layer = UiLayer;
            slide.SetParent(barRt, false);
            Stretch(slide);
            RectTransform handle = NewPanel("Handle", slide, new Color(1f, 1f, 1f, 0.45f), true);
            handle.offsetMin = Vector2.zero;
            handle.offsetMax = Vector2.zero;
            var bar = barRt.gameObject.AddComponent<Scrollbar>();
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.handleRect = handle;
            bar.targetGraphic = handle.GetComponent<Image>();

            scroll = scrollRt.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = contentRt;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
        }

        void AddSection(string title)
        {
            RectTransform bar = NewPanel("Section", contentRt, SectionBg, false);
            var le = bar.gameObject.AddComponent<LayoutElement>();
            le.minHeight = 36f;
            var t = NewText(bar, title, 24, FontStyle.Bold, TextCol, TextAnchor.MiddleLeft);
            Stretch(t.rectTransform);
            t.rectTransform.offsetMin = new Vector2(10f, 0f);
        }

        void AddRow(string name, string value, int index)
        {
            RectTransform row = NewPanel("Row", contentRt, (index & 1) == 0 ? RowA : RowB, false);
            var hlg = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(10, 10, 4, 4);
            hlg.spacing = 12f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            Text n = NewText(row, name ?? "", 24, FontStyle.Normal, TextCol, TextAnchor.UpperLeft);
            var nle = n.gameObject.AddComponent<LayoutElement>();
            nle.flexibleWidth = 1f;
            nle.minWidth = 200f;

            Text v = NewText(row, value ?? "", 24, FontStyle.Bold, TextCol, TextAnchor.UpperRight);
            var vle = v.gameObject.AddComponent<LayoutElement>();
            vle.preferredWidth = 380f;
            vle.minWidth = 160f;
        }

        void AddText(Transform parent, string content, int size, FontStyle style, Color color, TextAnchor align)
        {
            NewText(parent, content, size, style, color, align);
        }

        static RectTransform NewPanel(string name, Transform parent, Color color, bool raycast)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = UiLayer;
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = raycast;
            return (RectTransform)go.transform;
        }

        Text NewText(Transform parent, string content, int size, FontStyle style, Color color, TextAnchor align)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.layer = UiLayer;
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.font = font;
            text.text = content ?? "";
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = align;
            text.supportRichText = false; // file text (feedback, flags, path) is shown literally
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

        // Same rule as OverlayRenderer: reuse the scene's single EventSystem, create one only if none exists.
        void EnsureEventSystem()
        {
            try
            {
                if (EventSystem.current != null) return;
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
#if ENABLE_LEGACY_INPUT_MANAGER
                es.AddComponent<StandaloneInputModule>();
#else
                WarnOnce("input", "Legacy Input Manager is disabled; the Close button needs Active Input Handling = Both or Old.");
#endif
            }
            catch (Exception e)
            {
                WarnOnce("eventsystem", "could not create an EventSystem: " + e.Message);
            }
        }

        void WarnOnce(string key, string message)
        {
            if (warned.Count >= 8 || !warned.Add(key)) return;
            Debug.LogWarning("[ScorePanel] " + message);
        }

        // ------------------------------------------------------------------ view model

        /// <summary>One metric row, already formatted for display.</summary>
        struct MetricRow
        {
            public string Name;
            public string Value;
        }

        /// <summary>
        /// Everything the panel prints, as strings. The only place that reads ScoreOutput, so a change to the
        /// score model touches this method and nothing else in the UI.
        /// </summary>
        sealed class ScoreView
        {
            public const string FooterText = "Simulated training only. Not for clinical use. Not an official certification or assessment.";
            public const string NotAvailable = "not available";

            public bool IsSample;
            public string SourceNote;
            public string TaskId, SessionId, Mode;
            public string Result, Entrustment, Assists, QuizAsked, QuizCorrect;
            public string MetricsNote, FlagsNote, FeedbackNote;
            public readonly List<MetricRow> Metrics = new List<MetricRow>();
            public readonly List<string> Flags = new List<string>();
            public readonly List<string> Feedback = new List<string>();

            public static ScoreView From(ScoreOutput s, bool isSample, string sourceNote)
            {
                var v = new ScoreView();
                v.IsSample = isSample;
                v.SourceNote = sourceNote;
                v.TaskId = OrNa(s.TaskId);
                v.SessionId = OrNa(s.SessionId);
                v.Mode = OrNa(s.Mode);

                // Pass is shown as the scorer gave it, with "simulated" beside it.
                v.Result = s.HasPass ? (s.Pass ? "Pass (simulated)" : "Not passed (simulated)") : NotAvailable;
                v.Entrustment = s.HasEntrustment
                    ? "Simulated entrustment level: " + s.EntrustmentLevel.ToString(CultureInfo.InvariantCulture)
                    : NotAvailable;
                v.Assists = s.HasAssists
                    ? "Assists used: " + s.Assists.ToString(CultureInfo.InvariantCulture)
                    : NotAvailable;
                // Asked and correct each on their own row, each "not available" on its own when missing.
                v.QuizAsked = s.HasQuizAsked ? s.QuizAsked.ToString(CultureInfo.InvariantCulture) : NotAvailable;
                v.QuizCorrect = s.HasQuizCorrect ? s.QuizCorrect.ToString(CultureInfo.InvariantCulture) : NotAvailable;

                if (!s.HasMetrics) v.MetricsNote = "Metrics: " + NotAvailable;
                else if (s.Metrics == null || s.Metrics.Count == 0) v.MetricsNote = "No metrics were reported.";
                if (s.Metrics != null)
                {
                    for (int i = 0; i < s.Metrics.Count; i++)
                    {
                        double? value = s.Metrics[i].Value;
                        v.Metrics.Add(new MetricRow
                        {
                            Name = s.Metrics[i].Key,
                            Value = value.HasValue ? FormatNumber(value.Value) : NotAvailable
                        });
                    }
                }

                v.FlagsNote = s.HasFlags ? "None reported" : NotAvailable;
                v.FeedbackNote = s.HasFeedback ? "No feedback was provided" : NotAvailable;
                if (s.Flags != null) for (int i = 0; i < s.Flags.Count; i++) if (s.Flags[i] != null) v.Flags.Add(s.Flags[i]);
                if (s.Feedback != null) for (int i = 0; i < s.Feedback.Count; i++) if (s.Feedback[i] != null) v.Feedback.Add(s.Feedback[i]);
                return v;
            }

            static string OrNa(string value)
            {
                return string.IsNullOrEmpty(value) ? NotAvailable : value;
            }

            // Shortest string that round-trips the parsed double, invariant culture: no rounding, so the panel
            // matches the score file (AGENTS.md 2.6).
            static string FormatNumber(double d)
            {
                if (double.IsNaN(d) || double.IsInfinity(d)) return NotAvailable;
                string s = d.ToString("R", CultureInfo.InvariantCulture);
                return s;
            }
        }
    }
}
