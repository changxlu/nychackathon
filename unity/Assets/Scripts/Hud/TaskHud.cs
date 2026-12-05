using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace SurgSim.Hud
{
    /// <summary>
    /// In-task HUD: a semi-transparent card in the right margin band (about 55 to 90 percent of the view height,
    /// below the overlay's card stack) with the task name, practice or assessed mode, a timer, drops, assists
    /// (only when the source reports them), a progress bar and a step checklist. The current step is highlighted
    /// and finished steps are ticked, with a short fade between states. It reads an ITaskHudSource and shows what
    /// the source says: it computes no score, pass or fail, or entrustment level.
    ///
    /// Takes no mouse input: no GraphicRaycaster, every graphic has raycastTarget false and the group blocks
    /// nothing. Fades to a low alpha while an instrument tip is under the card (tips found through
    /// SurgSim.ITelemetryTool, rescanned every 2 s). F6 toggles Visible. With Source null it shows nothing.
    /// A source that implements ITaskHudGate is shown only while its Showable is true (the peg source: peg task
    /// active, board visible, DesktopInput.ShowHud on). Desktop only: a screen-space canvas, not drawn in a headset.
    /// More steps than fit in the band: the list scrolls to keep the current step in view.
    /// Uses unscaled time throughout, so it keeps working while the overlay holds Time.timeScale at 0.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TaskHud : MonoBehaviour
    {
        /// <summary>What to show. Assign at any time; null hides the card.</summary>
        public ITaskHudSource Source;

        /// <summary>Master switch. F6 flips it.</summary>
        public bool Visible = true;

        [Tooltip("While Source is null, look for a PegTransferTask once a second and bind a PegTransferHudSource to it.")]
        public bool AutoBindPegTask;

        public KeyCode toggleKey = KeyCode.F6;

        [Tooltip("Card top, as a fraction of the view height measured from the top.")]
        public float bandTop = 0.55f;
        [Tooltip("Card bottom limit, as a fraction of the view height measured from the top.")]
        public float bandBottom = 0.90f;
        [Tooltip("Instrument tip clearance around the card, in canvas units, before it fades.")]
        public float tipClearance = 60f;
        [Range(0.05f, 1f)] public float fadedAlpha = 0.22f;

        // ------------------------------------------------------------------ look (own palette)

        const float RefW = 1920f, RefH = 1080f;
        const int UiLayer = 5;
        const float PanelW = 360f, Pad = 14f, RightMargin = 16f;
        const float MaxRowH = 27f, MinRowH = 20f;
        const float TitleY = 14f, TitleH = 28f;
        const float TimerY = 46f, TimerH = 46f;
        const float BarY = 100f, BarH = 14f;
        const float RowsY = 124f;
        const float FooterGap = 8f, FooterH = 18f, BottomPad = 12f;
        const float FixedH = RowsY + FooterGap + FooterH + BottomPad;

        static readonly Color CardColor = new Color(0.04f, 0.07f, 0.10f, 0.66f);
        static readonly Color Accent = new Color(0.38f, 0.80f, 0.92f, 1f);
        static readonly Color DoneColor = new Color(0.42f, 0.84f, 0.58f, 1f);
        static readonly Color TextBright = new Color(0.96f, 0.97f, 0.98f, 1f);
        static readonly Color TextDim = new Color(0.62f, 0.68f, 0.74f, 0.95f);
        static readonly Color PendingText = new Color(0.74f, 0.79f, 0.84f, 0.85f);
        static readonly Color DoneText = new Color(0.66f, 0.78f, 0.72f, 0.80f);
        static readonly Color PendingBorder = new Color(0.55f, 0.61f, 0.68f, 0.75f);
        static readonly Color PendingFill = new Color(0.04f, 0.06f, 0.08f, 0.85f);
        static readonly Color TickColor = new Color(0.03f, 0.10f, 0.06f, 1f);
        static readonly Color PracticeChip = new Color(0.20f, 0.42f, 0.58f, 0.95f);
        static readonly Color AssessedChip = new Color(0.72f, 0.46f, 0.10f, 0.95f);
        static readonly Color NeutralChip = new Color(0.30f, 0.34f, 0.40f, 0.95f);

        // ------------------------------------------------------------------ ui

        sealed class Row
        {
            public RectTransform rt;
            public Image highlight, stripe, boxOuter, boxInner, dot, tickA, tickB;
            public Text label, detail;
            public int step = -1;
            public string labelText, detailText;
            public bool bold;
            public int fontSize;
        }

        Font font;
        Canvas canvas;
        CanvasScaler scaler;
        RectTransform canvasRt;
        CanvasGroup group;
        RectTransform panelRt;
        GameObject panelGo;
        Image cardImage, topStrip, chipImage, barFill;
        RectTransform barFillRt, barTrackRt, footerRt, titleRt, timerRt, statsRt, barCountRt, chipRt;
        Text titleText, chipText, timerText, statsText, barCountText, statusText, simText;
        readonly List<Row> rows = new List<Row>();

        // ------------------------------------------------------------------ state

        ITaskHudSource boundSource;
        IReadOnlyList<string> boundSteps;
        int boundCount = -1;
        string[] stepLabels = new string[0];
        float[] hi = new float[0], dn = new float[0];
        string[] details = new string[0];
        bool snap;

        float fade = 1f;
        float barShown;
        float nextDetail, nextScan, nextBind;
        long lastTenths = -1;
        readonly StringBuilder sb = new StringBuilder(16);
        string lastTitle, lastChip, lastTaskId, lastMode, lastStatus;
        Color chipColor;
        int lastFinished = -1, lastTotal = -1;
        int lastDrops = int.MinValue, lastAssists = int.MinValue;
        Color lastTimerColor;

        Vector2 lastCanvasSize;
        int laidOutVisible = -1;
        float laidOutRowH;
        float panelHeight;
        int firstRow;

        Camera cam;
        readonly List<MonoBehaviour> toolOwners = new List<MonoBehaviour>();
        readonly List<ITelemetryTool> tools = new List<ITelemetryTool>();
        readonly Vector3[] corners = new Vector3[4];

        readonly HashSet<string> warned = new HashSet<string>();
        bool built;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            // No statics are kept; present so every file in this lane follows the same domain-reload-off rule.
        }

        // ------------------------------------------------------------------ lifecycle

        void Awake()
        {
            try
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
                BuildCanvas();
                BuildPanel();
                built = true;
            }
            catch (Exception e)
            {
                WarnOnce("build", "could not build the HUD: " + e.Message);
            }
        }

        void OnDisable()
        {
            if (panelGo != null) panelGo.SetActive(false);
        }

        void Update()
        {
            try
            {
                Tick();
            }
            catch (Exception e)
            {
                WarnOnce("update", "update failed: " + e.Message);
            }
        }

        void Tick()
        {
            if (!built) return;

#if ENABLE_LEGACY_INPUT_MANAGER
            if (toggleKey != KeyCode.None && Input.GetKeyDown(toggleKey)) Visible = !Visible;
#endif

            if (Source == null && AutoBindPegTask) TryAutoBind();

            ITaskHudSource src = Source;
            var gate = src as ITaskHudGate;
            bool show = Visible && src != null && (gate == null || gate.Showable);
            if (panelGo.activeSelf != show) panelGo.SetActive(show);
            if (!show) return;

            float dt = Time.unscaledDeltaTime;

            SyncSteps(src);
            bool running = src.Running, done = src.Done;
            int current = src.CurrentStep;

            // Smooth per-step highlight and tick fade.
            float k = snap ? 1f : 1f - Mathf.Exp(-10f * dt);
            int n = stepLabels.Length;
            var states = src as ITaskHudStepStates;
            int finishedCount = 0;
            for (int i = 0; i < n; i++)
            {
                bool isDone = states != null ? states.IsStepDone(i) : (done || (current >= 0 && i < current));
                if (isDone) finishedCount++;
                float th = (!done && running && i == current) ? 1f : 0f;
                float td = isDone ? 1f : 0f;
                hi[i] += (th - hi[i]) * k;
                dn[i] += (td - dn[i]) * k;
            }

            PollDetails(src, n);
            UpdateHeader(src, running, done);
            UpdateBar(finishedCount, n, done, dt);
            UpdateStatus(running, done);
            Layout(src, n, current);
            BindRows(n);
            UpdateFade(dt);
            snap = false;
        }

        // ------------------------------------------------------------------ source sync

        void TryAutoBind()
        {
            float now = Time.unscaledTime;
            if (now < nextBind) return;
            nextBind = now + 1f;
            PegTransferTask task = FindAnyObjectByType<PegTransferTask>();
            if (task != null) Source = new PegTransferHudSource(task);
        }

        void SyncSteps(ITaskHudSource src)
        {
            IReadOnlyList<string> list = src.Steps;
            int count = list != null ? list.Count : 0;
            if (ReferenceEquals(src, boundSource) && ReferenceEquals(list, boundSteps) && count == boundCount) return;

            boundSource = src;
            boundSteps = list;
            boundCount = count;
            stepLabels = new string[count];
            for (int i = 0; i < count; i++) stepLabels[i] = Humanize(list[i], 44);
            hi = new float[count];
            dn = new float[count];
            details = new string[count];
            snap = true;
            laidOutVisible = -1; // force a relayout
            lastTitle = null; // the task may have changed too
            lastFinished = -1;
        }

        void PollDetails(ITaskHudSource src, int n)
        {
            float now = Time.unscaledTime;
            if (now < nextDetail && !snap) return;
            nextDetail = now + 0.1f;
            var provider = src as ITaskHudStepDetail;
            for (int i = 0; i < n; i++)
            {
                string d = null;
                if (provider != null)
                {
                    try { d = provider.GetStepDetail(i); }
                    catch (Exception e) { WarnOnce("detail", "step detail failed: " + e.Message); }
                }
                details[i] = d;
            }
        }

        // ------------------------------------------------------------------ header, bar, footer

        void UpdateHeader(ITaskHudSource src, bool running, bool done)
        {
            string taskId = src.TaskId;
            if (!string.Equals(taskId, lastTaskId, StringComparison.Ordinal) || lastTitle == null)
            {
                lastTaskId = taskId;
                string title = Humanize(taskId, 30);
                lastTitle = title.Length == 0 ? "Task" : title;
                titleText.text = lastTitle;
            }

            string mode = src.Mode;
            if (!string.Equals(mode, lastMode, StringComparison.Ordinal) || lastChip == null)
            {
                lastMode = mode;
                if (mode == "practice") { lastChip = "PRACTICE"; chipColor = PracticeChip; }
                else if (mode == "assessed") { lastChip = "ASSESSED"; chipColor = AssessedChip; }
                else if (string.IsNullOrEmpty(mode)) { lastChip = "MODE N/A"; chipColor = NeutralChip; }
                else { lastChip = Clip(mode.ToUpperInvariant(), 12); chipColor = NeutralChip; }
                chipText.text = lastChip;
                chipImage.color = chipColor;
                topStrip.color = new Color(chipColor.r, chipColor.g, chipColor.b, 0.9f);
            }

            // Timer m:ss.s, rebuilt only when the tenth changes. Rounded to the nearest tenth (not truncated), the
            // same as the desktop status line's TaskTime.ToString("F1"), so both read the same number.
            double seconds = src.ElapsedSeconds;
            if (double.IsNaN(seconds) || seconds < 0.0) seconds = 0.0;
            if (seconds > 35999.0) seconds = 35999.0;
            long tenths = (long)Math.Round(seconds * 10.0, MidpointRounding.AwayFromZero);
            if (tenths != lastTenths)
            {
                lastTenths = tenths;
                long totalSeconds = tenths / 10;
                sb.Length = 0;
                sb.Append(totalSeconds / 60).Append(':');
                long s = totalSeconds % 60;
                if (s < 10) sb.Append('0');
                sb.Append(s).Append('.').Append(tenths % 10);
                timerText.text = sb.ToString();
            }
            Color timerColor = done ? DoneColor : (running ? TextBright : TextDim);
            if (timerColor != lastTimerColor)
            {
                lastTimerColor = timerColor;
                timerText.color = timerColor;
            }

            int drops = src.Drops;
            int assists = src.Assists;
            if (drops != lastDrops || assists != lastAssists)
            {
                lastDrops = drops;
                lastAssists = assists;
                statsText.text = assists >= 0 ? "Drops  " + drops + "\nAssists  " + assists : "Drops  " + drops;
            }
        }

        void UpdateBar(int finished, int total, bool done, float dt)
        {
            float target = total > 0 ? Mathf.Clamp01((float)finished / total) : 0f;
            barShown = snap ? target : Mathf.MoveTowards(barShown, target, dt * 1.5f);
            barFillRt.anchorMax = new Vector2(barShown, 1f);
            barFill.color = done ? DoneColor : Accent;
            if (finished != lastFinished || total != lastTotal)
            {
                lastFinished = finished;
                lastTotal = total;
                barCountText.text = total > 0 ? finished + "/" + total : "";
            }
        }

        void UpdateStatus(bool running, bool done)
        {
            string status = done ? "Finished" : (running ? "In progress" : "Waiting to start");
            if (status != lastStatus)
            {
                lastStatus = status;
                statusText.text = status;
            }
        }

        // ------------------------------------------------------------------ layout

        void Layout(ITaskHudSource src, int n, int current)
        {
            Vector2 size = canvasRt.rect.size;
            if (size.x < 1f || size.y < 1f) size = new Vector2(RefW, RefH);

            float bandH = Mathf.Max(FixedH + MinRowH, size.y * (bandBottom - bandTop));
            float avail = bandH - FixedH;
            int maxRows = Mathf.Max(1, (int)(avail / MinRowH));
            int visible = Mathf.Min(n, maxRows);
            float rowH = visible > 0 ? Mathf.Min(MaxRowH, avail / visible) : MaxRowH;

            // Window: keep the current step in view when the list is longer than the band allows.
            int first = 0;
            if (n > visible)
            {
                int anchorStep = current >= 0 ? current : (src.Done ? n - 1 : 0);
                first = Mathf.Clamp(anchorStep - 2, 0, n - visible);
            }
            firstRow = first;

            bool geometryChanged = visible != laidOutVisible || !Mathf.Approximately(rowH, laidOutRowH)
                                   || (size - lastCanvasSize).sqrMagnitude > 0.25f;
            if (!geometryChanged) return;

            laidOutVisible = visible;
            laidOutRowH = rowH;
            lastCanvasSize = size;

            while (rows.Count < visible) rows.Add(BuildRow(rows.Count));
            int fontSize = rowH >= 26f ? 19 : (rowH >= 22f ? 17 : 15);
            for (int r = 0; r < rows.Count; r++)
            {
                Row row = rows[r];
                bool use = r < visible;
                if (row.rt.gameObject.activeSelf != use) row.rt.gameObject.SetActive(use);
                if (!use) { row.step = -1; continue; }
                Place(row.rt, 0f, RowsY + r * rowH, PanelW, rowH);
                row.fontSize = fontSize;
                row.label.fontSize = fontSize;
                row.step = -1; // rebind
                LayoutRow(row, rowH);
            }

            float rowsH = visible * rowH;
            Place(footerRt, Pad, RowsY + rowsH + FooterGap, PanelW - 2f * Pad, FooterH);
            panelHeight = RowsY + rowsH + FooterGap + FooterH + BottomPad;

            panelRt.anchorMin = panelRt.anchorMax = panelRt.pivot = new Vector2(1f, 1f);
            panelRt.anchoredPosition = new Vector2(-RightMargin, -size.y * bandTop);
            panelRt.sizeDelta = new Vector2(PanelW, panelHeight);
        }

        void LayoutRow(Row row, float rowH)
        {
            const float boxSize = 18f;
            float boxY = (rowH - boxSize) * 0.5f;
            Stretch(row.highlight.rectTransform, 6f, 1f, 6f, 1f);
            Place(row.stripe.rectTransform, 6f, 3f, 3f, rowH - 6f);
            Place(row.boxOuter.rectTransform, Pad + 4f, boxY, boxSize, boxSize);
            Stretch(row.boxInner.rectTransform, 2f, 2f, 2f, 2f);
            Center(row.dot.rectTransform, 6f, 6f);
            float labelX = Pad + 4f + boxSize + 10f;
            Place(row.label.rectTransform, labelX, 0f, PanelW - labelX - Pad - 56f, rowH);
            Place(row.detail.rectTransform, PanelW - Pad - 56f, 0f, 56f, rowH);
        }

        void BindRows(int n)
        {
            float pulse = 0.7f + 0.3f * Mathf.Sin(Time.unscaledTime * 4f);
            for (int r = 0; r < rows.Count; r++)
            {
                Row row = rows[r];
                if (!row.rt.gameObject.activeSelf) continue;
                int step = firstRow + r;
                if (step >= n) { row.step = -1; continue; }
                if (row.step != step)
                {
                    row.step = step;
                    row.labelText = null;
                    row.detailText = null;
                }

                float h = hi[step], d = dn[step];
                if (row.labelText != stepLabels[step])
                {
                    row.labelText = stepLabels[step];
                    row.label.text = row.labelText;
                }
                string detail = details[step] ?? "";
                if (row.detailText != detail)
                {
                    row.detailText = detail;
                    row.detail.text = detail;
                }
                bool bold = h > 0.5f;
                if (bold != row.bold)
                {
                    row.bold = bold;
                    row.label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
                }

                row.highlight.color = new Color(Accent.r, Accent.g, Accent.b, 0.20f * h);
                row.stripe.color = new Color(Accent.r, Accent.g, Accent.b, h);
                row.label.color = Color.Lerp(Color.Lerp(PendingText, TextBright, h), DoneText, d);
                row.detail.color = Color.Lerp(TextDim, DoneText, d);
                row.boxOuter.color = Color.Lerp(Color.Lerp(PendingBorder, Accent, h), DoneColor, d);
                row.boxInner.color = Color.Lerp(PendingFill, DoneColor, d);
                row.dot.color = new Color(Accent.r, Accent.g, Accent.b, h * (1f - d) * pulse);
                Color tick = new Color(TickColor.r, TickColor.g, TickColor.b, d);
                row.tickA.color = tick;
                row.tickB.color = tick;
            }
        }

        // ------------------------------------------------------------------ tip fade

        void UpdateFade(float dt)
        {
            float now = Time.unscaledTime;
            if (now >= nextScan)
            {
                nextScan = now + 2f;
                ScanTools();
            }
            if (cam == null || !cam.isActiveAndEnabled) cam = Camera.main;

            bool near = false;
            if (cam != null && tools.Count > 0)
            {
                panelRt.GetWorldCorners(corners); // screen pixels in an overlay canvas
                float clear = tipClearance * canvas.scaleFactor;
                float x0 = corners[0].x - clear, y0 = corners[0].y - clear;
                float x1 = corners[2].x + clear, y1 = corners[2].y + clear;
                for (int i = 0; i < tools.Count && !near; i++)
                {
                    MonoBehaviour owner = toolOwners[i];
                    if (owner == null || !owner.isActiveAndEnabled) continue;
                    Vector3 s = cam.WorldToScreenPoint(tools[i].Position);
                    if (s.z > 0f && s.x >= x0 && s.x <= x1 && s.y >= y0 && s.y <= y1) near = true;
                }
            }
            float target = near ? fadedAlpha : 1f;
            fade = Mathf.MoveTowards(fade, target, dt * 4f);
            group.alpha = fade;
        }

        void ScanTools()
        {
            tools.Clear();
            toolOwners.Clear();
            MonoBehaviour[] all = FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                MonoBehaviour b = all[i];
                if (b == null) continue;
                var tool = b as ITelemetryTool;
                if (tool == null) continue;
                tools.Add(tool);
                toolOwners.Add(b);
            }
        }

        // ------------------------------------------------------------------ build

        void BuildCanvas()
        {
            var go = new GameObject("TaskHudCanvas", typeof(RectTransform));
            go.layer = UiLayer;
            go.transform.SetParent(transform, false);
            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 90; // under the overlay (100): its cards win any overlap
            scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(RefW, RefH);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            // No GraphicRaycaster on purpose: this canvas takes no mouse input.
            canvasRt = (RectTransform)go.transform;
        }

        void BuildPanel()
        {
            panelRt = NewImage("TaskHudPanel", canvasRt, CardColor, out cardImage);
            panelGo = panelRt.gameObject;
            group = panelGo.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            panelRt.anchorMin = panelRt.anchorMax = panelRt.pivot = new Vector2(1f, 1f);
            panelRt.sizeDelta = new Vector2(PanelW, 300f);

            RectTransform strip = NewImage("ModeStrip", panelRt, NeutralChip, out topStrip);
            strip.anchorMin = new Vector2(0f, 1f);
            strip.anchorMax = new Vector2(1f, 1f);
            strip.pivot = new Vector2(0.5f, 1f);
            strip.offsetMin = new Vector2(0f, -3f);
            strip.offsetMax = Vector2.zero;

            titleText = NewText(panelRt, "", 22, FontStyle.Bold, TextBright, TextAnchor.MiddleLeft);
            titleText.verticalOverflow = VerticalWrapMode.Truncate;
            titleRt = titleText.rectTransform;
            Place(titleRt, Pad, TitleY, PanelW - 2f * Pad - 104f, TitleH);

            chipRt = NewImage("ModeChip", panelRt, NeutralChip, out chipImage);
            Place(chipRt, PanelW - Pad - 100f, TitleY + 2f, 100f, 24f);
            chipText = NewText(chipRt, "", 15, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            chipText.verticalOverflow = VerticalWrapMode.Truncate;
            Stretch(chipText.rectTransform, 0f, 0f, 0f, 0f);

            timerText = NewText(panelRt, "0:00.0", 38, FontStyle.Bold, TextDim, TextAnchor.MiddleLeft);
            timerText.horizontalOverflow = HorizontalWrapMode.Overflow;
            timerRt = timerText.rectTransform;
            Place(timerRt, Pad, TimerY, 190f, TimerH);

            statsText = NewText(panelRt, "", 19, FontStyle.Normal, TextBright, TextAnchor.MiddleRight);
            statsText.verticalOverflow = VerticalWrapMode.Truncate;
            statsRt = statsText.rectTransform;
            Place(statsRt, PanelW - Pad - 130f, TimerY, 130f, TimerH);

            barTrackRt = NewImage("BarTrack", panelRt, new Color(1f, 1f, 1f, 0.14f), out Image track);
            Place(barTrackRt, Pad, BarY + 4f, PanelW - 2f * Pad - 56f, 6f);
            barFillRt = NewImage("BarFill", barTrackRt, Accent, out barFill);
            barFillRt.anchorMin = Vector2.zero;
            barFillRt.anchorMax = new Vector2(0f, 1f);
            barFillRt.offsetMin = Vector2.zero;
            barFillRt.offsetMax = Vector2.zero;

            barCountText = NewText(panelRt, "", 16, FontStyle.Normal, TextDim, TextAnchor.MiddleRight);
            barCountText.verticalOverflow = VerticalWrapMode.Truncate;
            barCountRt = barCountText.rectTransform;
            Place(barCountRt, PanelW - Pad - 50f, BarY, 50f, BarH);

            footerRt = NewRect("Footer", panelRt);
            statusText = NewText(footerRt, "", 15, FontStyle.Normal, TextDim, TextAnchor.MiddleLeft);
            statusText.verticalOverflow = VerticalWrapMode.Truncate;
            Stretch(statusText.rectTransform, 0f, 0f, 0f, 0f);
            simText = NewText(footerRt, "Simulated training", 15, FontStyle.Normal, TextDim, TextAnchor.MiddleRight);
            simText.verticalOverflow = VerticalWrapMode.Truncate;
            Stretch(simText.rectTransform, 0f, 0f, 0f, 0f);

            panelGo.SetActive(false);
        }

        Row BuildRow(int index)
        {
            var row = new Row();
            row.rt = NewRect("Step" + index, panelRt);
            NewImage("Highlight", row.rt, Color.clear, out row.highlight);
            NewImage("Stripe", row.rt, Color.clear, out row.stripe);
            RectTransform box = NewImage("Box", row.rt, PendingBorder, out row.boxOuter);
            NewImage("Fill", box, PendingFill, out row.boxInner);
            NewImage("Dot", box, Color.clear, out row.dot);
            // Tick: two strokes, drawn in the box's centre-origin coordinates (box is 18 x 18).
            Segment(box, new Vector2(-4.5f, -0.5f), new Vector2(-1.5f, -3.5f), 2.4f, out row.tickA);
            Segment(box, new Vector2(-1.5f, -3.5f), new Vector2(4.5f, 3.5f), 2.4f, out row.tickB);
            row.label = NewText(row.rt, "", 19, FontStyle.Normal, PendingText, TextAnchor.MiddleLeft);
            row.label.verticalOverflow = VerticalWrapMode.Truncate;
            row.detail = NewText(row.rt, "", 16, FontStyle.Normal, TextDim, TextAnchor.MiddleRight);
            row.detail.verticalOverflow = VerticalWrapMode.Truncate;
            row.fontSize = 19;
            return row;
        }

        // ------------------------------------------------------------------ helpers

        RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = UiLayer;
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        RectTransform NewImage(string name, Transform parent, Color color, out Image image)
        {
            RectTransform rt = NewRect(name, parent);
            image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return rt;
        }

        Text NewText(Transform parent, string content, int size, FontStyle style, Color color, TextAnchor align)
        {
            RectTransform rt = NewRect("Text", parent);
            var text = rt.gameObject.AddComponent<Text>();
            text.font = font;
            text.text = content;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = align;
            text.supportRichText = false; // names come from files; show them literally
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        /// <summary>Top-left anchored placement: x from the left edge, y down from the top edge.</summary>
        static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        static void Stretch(RectTransform rt, float left, float bottom, float right, float top)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        static void Center(RectTransform rt, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(w, h);
        }

        /// <summary>A thin rectangle from a to b in the parent's centre-origin coordinates.</summary>
        RectTransform Segment(Transform parent, Vector2 a, Vector2 b, float thickness, out Image image)
        {
            RectTransform rt = NewImage("Seg", parent, Color.clear, out image);
            Vector2 d = b - a;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = (a + b) * 0.5f;
            rt.sizeDelta = new Vector2(thickness, d.magnitude + thickness * 0.5f);
            rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f);
            return rt;
        }

        /// <summary>"transfer_out" becomes "Transfer out"; "fls" and "cvs" are upper-cased. Null gives "".</summary>
        static string Humanize(string id, int max)
        {
            if (string.IsNullOrEmpty(id)) return "";
            string[] parts = id.Split('_');
            var sbh = new StringBuilder(id.Length);
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i];
                if (p.Length == 0) continue;
                if (sbh.Length > 0) sbh.Append(' ');
                if (p == "fls" || p == "cvs") sbh.Append(p.ToUpperInvariant());
                else if (sbh.Length == 0) sbh.Append(char.ToUpperInvariant(p[0])).Append(p, 1, p.Length - 1);
                else sbh.Append(p);
            }
            return Clip(sbh.ToString(), max);
        }

        static string Clip(string value, int max)
        {
            if (value == null) return "";
            return value.Length <= max ? value : value.Substring(0, max - 1) + "...";
        }

        void WarnOnce(string key, string message)
        {
            if (warned.Count < 16 && warned.Add(key)) Debug.LogWarning("[TaskHud] " + message);
        }
    }
}
