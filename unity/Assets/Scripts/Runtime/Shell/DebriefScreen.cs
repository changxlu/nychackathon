using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SurgSim.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SurgSim.Shell
{
    using MiniJson = SurgSim.Feedback.MiniJson; // inside the namespace: SurgSim has an internal MiniJson too

    /// <summary>
    /// Debrief (spec section 3.5) on Dextra.Modal: scrim BgDeep 0.60, glass panel 1120x720 centred, padding 48.
    ///   Header: "Rehearsal complete" (every step reached) or "Ended early"; subline "Lap chole · case_001 · Practice ·
    ///     Simulated" from the session header line.
    ///   Left "Your run": the step one-liners with a Teal tick (reached) or a Muted circle, facts from step_complete
    ///     (Toasts' record of the session plus the task's own state), then "Touched: ..." (critical_contact ids).
    ///   Right "Score · Simulated": only C's numbers from GET /api/attempts/&lt;id&gt;/score (ScoreClient), formatted,
    ///     never computed. Skeleton "Scoring…" while loading; "Score not ready. Your run is saved." + "Try again" after
    ///     15 s.
    ///   Footer and buttons: Watch replay (F9), Full report, Home (Esc), Retry (R, primary).
    /// The shell builds it (Build, or EnsureInstance), opens it on hub.TaskEnded, keeps ShellState.BlockWorldInput true
    /// while it shows and calls HandleKeys each frame (Esc = Home, R = Retry). F9 stays with SessionPlayback, which this
    /// screen watches: when a replay starts the screen closes and raises ReplayStarted.
    /// </summary>
    public sealed class DebriefScreen : MonoBehaviour
    {
        public const string Footer = "Simulated training record. Not for clinical use. Not a certification.";
        const float W = 1120f, H = 720f, P = 48f, ColW = 480f, RowH = 36f;

        public const int ModalSortingOrder = 30;

        /// <summary>The screen built by Build (or EnsureInstance), or null.</summary>
        public static DebriefScreen Instance { get; private set; }

        public bool IsOpen { get; private set; }
        public string SessionId { get; private set; }

        /// <summary>feedback[0] from the score JSON, verbatim, for Dex's bubble.</summary>
        public event Action<string> FeedbackReady;
        /// <summary>A replay started from this screen (button or F9); the screen has closed.</summary>
        public event Action ReplayStarted;

        RectTransform _root, _panel, _steps, _score;
        CanvasGroup _group;
        Text _title, _sub, _touched;
        Button _watch, _report, _home, _retry, _instructor;
        Coroutine _anim, _fetch;
        int _generation;
        Action _retryAction, _homeAction;
        string _taskId, _caseId, _mode;
        SessionPlayback _playback;

        // ------------------------------------------------------------------ build

        /// <summary>The screen, built on first use under AppShell's ModalCanvas, else an existing "Dextra.Modal" canvas,
        /// else a new one at sortingOrder 30.</summary>
        public static DebriefScreen EnsureInstance()
        {
            if (Instance != null) return Instance;
            Canvas canvas = AppShell.Instance != null ? AppShell.Instance.ModalCanvas : null;
            if (canvas == null)
            {
                GameObject go = GameObject.Find("Dextra.Modal");
                canvas = go != null ? go.GetComponent<Canvas>() : null;
            }
            if (canvas == null) canvas = UiKit.NewCanvas("Dextra.Modal", ModalSortingOrder);
            return Build(canvas.transform);
        }

        /// <summary>True while the debrief is showing.</summary>
        public static bool Showing { get { return Instance != null && Instance.IsOpen; } }

        void Awake() { if (Instance == null) Instance = this; }

        void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>Builds the screen under parent (the Dextra.Modal canvas). Starts closed.</summary>
        public static DebriefScreen Build(Transform parent)
        {
            RectTransform root = UiKit.NewRect(parent, "Debrief");
            UiKit.Stretch(root);
            var d = root.gameObject.AddComponent<DebriefScreen>();
            Instance = d;
            d._root = root;
            d._group = root.gameObject.AddComponent<CanvasGroup>();
            d.BuildContent();
            root.gameObject.SetActive(false);
            return d;
        }

        void BuildContent()
        {
            UiKit.Scrim(_root, 0.60f);
            _panel = UiKit.Glass(_root, "Panel", DextraTheme.RadiusModal, DextraTheme.FillModal, true);
            UiKit.Place(_panel, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(W, H));

            _title = UiKit.Label(_panel, "", 36, DextraTheme.Ink, TextAnchor.MiddleLeft, true);
            UiKit.At(_title.rectTransform, P, P, W - 2 * P, 48f);
            _sub = UiKit.Label(_panel, "", DextraTheme.SizeSecondary, DextraTheme.Muted);
            UiKit.At(_sub.rectTransform, P, P + 54f, W - 2 * P, 26f);

            float colY = 150f;
            Text left = UiKit.Label(_panel, "Your run", DextraTheme.SizeTag, DextraTheme.Peach);
            UiKit.At(left.rectTransform, P, colY, ColW, 20f);
            _steps = UiKit.NewRect(_panel, "Steps");
            UiKit.At(_steps, P, colY + 30f, ColW, 360f);

            Text right = UiKit.Label(_panel, "Score · Simulated", DextraTheme.SizeTag, DextraTheme.Peach);
            UiKit.At(right.rectTransform, W - P - ColW, colY, ColW, 20f);
            _score = UiKit.NewRect(_panel, "Score");
            UiKit.At(_score, W - P - ColW, colY + 30f, ColW, 380f);

            Text footer = UiKit.Label(_panel, Footer, DextraTheme.SizeTag, DextraTheme.Muted);
            UiKit.At(footer.rectTransform, P, H - P - 56f - 16f - 20f, W - 2 * P, 20f);

            var row = UiKit.NewRect(_panel, "Buttons");
            UiKit.Place(row, new Vector2(1f, 0f), new Vector2(-P, P), new Vector2(W - 2 * P, 56f));
            var stack = UiKit.Stack(row, false, 16f);
            stack.childAlignment = TextAnchor.MiddleRight;
            // Instructor view only (ShellState.InstructorView); hidden in the student view.
            _instructor = Sized(UiKit.Button(row, "Instructor", "I", UiKit.Style.Ghost, OpenInstructor), 190f);
            _watch = Sized(UiKit.Button(row, "Watch replay", "F9", UiKit.Style.Ghost, WatchReplay), 230f);
            _report = Sized(UiKit.Button(row, "Full report", null, UiKit.Style.Ghost, () => Application.OpenURL(ScoreClient.ReportUrl)), 160f);
            _home = Sized(UiKit.Button(row, "Home", "Esc", UiKit.Style.Ghost, GoHome), 150f);
            _retry = Sized(UiKit.Button(row, "Retry", "R", UiKit.Style.Primary, Retry), 140f);
        }

        static Button Sized(Button b, float w)
        {
            UiKit.Prefer((RectTransform)b.transform, w, 56f);
            return b;
        }

        // ------------------------------------------------------------------ open / close

        /// <summary>
        /// Shows the debrief for a session that just ended (hub.TaskEnded). headerLine is hub.HeaderLine (the session's
        /// first line). retry / home run after the screen closes; null = the defaults (Retry: chole.Restart() or
        /// peg.Restart(); Home: chole.Leave() or peg.Restart()).
        /// </summary>
        public void Open(string sessionId, string headerLine, Action retry, Action home)
        {
            SessionId = sessionId;
            _retryAction = retry;
            _homeAction = home;
            ReadHeader(headerLine);

            BuildSteps();
            _instructor.gameObject.SetActive(InstructorAvailable);
            UiKit.SetDisabled(_report, false);
            // SessionPlayback replays on the peg board only: with the chole scene loaded it always refuses.
            CholeCvsTask choleNow = CholeCvsTask.Instance;
            bool choleScene = choleNow != null && choleNow.Active;
            UiKit.SetDisabled(_watch, choleScene, choleScene ? "Peg runs only" : null);

            if (_anim != null) StopCoroutine(_anim);
            IsOpen = true;
            _root.gameObject.SetActive(true); // before StartFetch: a coroutine cannot start on an inactive object
            _root.SetAsLastSibling();
            _group.blocksRaycasts = true;
            StartFetch();
            _anim = StartCoroutine(UiKit.Enter(_panel, _group));
            UiKit.EnableKeyboardNav(_watch, _report, _home, _retry);
            UiKit.Focus(_retry);
        }

        public void Close()
        {
            if (!IsOpen) return;
            if (InstructorPanel.Showing) InstructorPanel.Instance.Close();
            IsOpen = false;
            _generation++; // drop a fetch still in flight
            if (_fetch != null) StopCoroutine(_fetch);
            _fetch = null;
            _group.blocksRaycasts = false;
            if (_anim != null) StopCoroutine(_anim);
            _anim = isActiveAndEnabled ? StartCoroutine(ExitThenHide()) : null;
        }

        IEnumerator ExitThenHide()
        {
            yield return UiKit.Exit(_panel, _group);
            if (!IsOpen) _root.gameObject.SetActive(false);
            _anim = null;
        }

        /// <summary>Keys while open; the shell calls it each frame. Esc = Home, R = Retry. A second call in the same frame
        /// does nothing more (the first key closes the screen). F9 is SessionPlayback's own key.</summary>
        public void HandleKeys()
        {
            if (!IsOpen) return;
            if (InstructorPanel.Showing) { InstructorPanel.Instance.HandleKeys(); return; }
            if (InstructorAvailable && Input.GetKeyDown(KeyCode.I)) { OpenInstructor(); return; }
            if (Input.GetKeyDown(KeyCode.Escape)) GoHome();
            else if (Input.GetKeyDown(KeyCode.R)) Retry();
        }

        void Update()
        {
            if (!IsOpen) return;
            if (_playback == null) _playback = FindFirstObjectByType<SessionPlayback>();
            if (_playback != null && _playback.IsReplaying)
            {
                Close();
                var h = ReplayStarted;
                if (h != null) h();
            }
        }

        // ------------------------------------------------------------------ buttons

        // C's five-area assessment exists for chole_cvs only; peg transfer has no benchmark file.
        bool InstructorAvailable { get { return ShellState.InstructorView && _taskId == Ids.CholeCvs; } }

        void OpenInstructor()
        {
            if (!InstructorAvailable || string.IsNullOrEmpty(SessionId)) return;
            InstructorPanel.EnsureInstance().Open(SessionId);
        }

        void WatchReplay()
        {
            if (_playback == null) _playback = FindFirstObjectByType<SessionPlayback>();
            if (_playback == null || !_playback.PlayLatest()) UiKit.SetDisabled(_watch, true, "Replay unavailable");
            // Update closes the screen and raises ReplayStarted once the replay is running.
        }

        void Retry()
        {
            Action a = _retryAction;
            Close();
            if (a != null) Safe(a);
            else
            {
                CholeCvsTask chole = CholeCvsTask.Instance;
                if (_taskId == Ids.CholeCvs && chole != null && chole.Active) chole.Restart();
                else { PegTransferTask peg = FindPeg(); if (peg != null) peg.Restart(); }
            }
        }

        void GoHome()
        {
            Action a = _homeAction;
            Close();
            if (a != null) Safe(a);
            else
            {
                CholeCvsTask chole = CholeCvsTask.Instance;
                if (_taskId == Ids.CholeCvs && chole != null && chole.Active) chole.Leave();
                else { PegTransferTask peg = FindPeg(); if (peg != null) peg.Restart(); }
            }
        }

        static void Safe(Action a)
        {
            try { a(); }
            catch (Exception e) { Debug.LogError("[DebriefScreen] handler threw: " + e); }
        }

        static PegTransferTask FindPeg()
        {
            DesktopInput input = DesktopInput.Instance;
            if (input != null && input.Task != null) return input.Task;
            CholeCvsTask chole = CholeCvsTask.Instance;
            if (chole != null && chole.PegTask != null) return chole.PegTask;
            return FindFirstObjectByType<PegTransferTask>();
        }

        // ------------------------------------------------------------------ header and steps

        [Serializable]
        class Header { public string session_id; public string task_id; public string case_id; public string mode; }

        void ReadHeader(string headerLine)
        {
            _taskId = _caseId = _mode = null;
            if (!string.IsNullOrEmpty(headerLine))
            {
                try
                {
                    Header h = JsonUtility.FromJson<Header>(headerLine);
                    if (h != null)
                    {
                        _taskId = h.task_id;
                        _caseId = h.case_id;
                        _mode = h.mode;
                        if (string.IsNullOrEmpty(SessionId)) SessionId = h.session_id;
                    }
                }
                catch (Exception e) { Debug.LogWarning("[DebriefScreen] bad header line: " + e.Message); }
            }

            var parts = new List<string>();
            if (!string.IsNullOrEmpty(_taskId)) parts.Add(StepText.TaskName(_taskId));
            if (!string.IsNullOrEmpty(_caseId) && _caseId != PegTransferTask.CaseId) parts.Add(_caseId); // case_000 = peg board, no scan
            if (!string.IsNullOrEmpty(_mode)) parts.Add(StepText.ModeName(_mode));
            parts.Add("Simulated");
            _sub.text = string.Join(" · ", parts.ToArray());
        }

        void BuildSteps()
        {
            Clear(_steps);

            string[] steps = null;
            CholeCvsTask chole = CholeCvsTask.Instance;
            PegTransferTask peg = FindPeg();
            if (_taskId == Ids.CholeCvs && chole != null && chole.Steps != null && chole.Steps.Length > 0) steps = chole.Steps;
            else if (_taskId == Ids.FlsPegTransfer && peg != null && peg.Steps != null && peg.Steps.Length > 0) steps = peg.Steps;
            if (steps == null) steps = StepText.DefaultSteps(_taskId);

            // Reached = a step_complete line was written in this session (Toasts' record), or the task says so.
            var reached = new HashSet<string>();
            Toasts toasts = Toasts.Instance;
            if (toasts != null) foreach (string s in toasts.StepsReached(SessionId)) reached.Add(s);
            if (_taskId == Ids.CholeCvs && chole != null && chole.Active)
            {
                foreach (string s in steps) if (chole.IsComplete(s)) reached.Add(s);
            }
            else if (_taskId == Ids.FlsPegTransfer && peg != null && steps.Length >= 2)
            {
                if (peg.Current == PegTransferTask.Phase.TransferBack || peg.Current == PegTransferTask.Phase.Done) reached.Add(steps[0]);
                if (peg.Current == PegTransferTask.Phase.Done) reached.Add(steps[1]);
            }

            int all = 0;
            for (int i = 0; i < steps.Length; i++)
            {
                bool ok = reached.Contains(steps[i]);
                if (ok) all++;
                StepRow(i, StepText.For(steps[i]), ok);
            }
            _title.text = steps.Length > 0 && all == steps.Length ? "Rehearsal complete" : "Ended early";

            IList<string> touched = toasts != null ? toasts.Touched(SessionId) : null;
            if (touched != null && touched.Count > 0)
            {
                var names = new List<string>();
                foreach (string id in touched) names.Add(StepText.Humanize(id));
                _touched = UiKit.Label(_steps, "Touched: " + string.Join(", ", names.ToArray()), DextraTheme.SizeSmall, DextraTheme.Muted, TextAnchor.UpperLeft);
                UiKit.At(_touched.rectTransform, 0f, steps.Length * RowH + 12f, ColW, 60f);
            }
            else _touched = null;
        }

        void StepRow(int i, string text, bool reached)
        {
            float y = i * RowH;
            var icon = UiKit.NewRect(_steps, "Icon" + i);
            UiKit.At(icon, 0f, y + 8f, 20f, 20f);
            if (reached) Tick(icon);
            else
            {
                var ring = icon.gameObject.AddComponent<Image>();
                ring.sprite = UiSprites.Outline(10, 2);
                ring.type = Image.Type.Sliced;
                ring.color = DextraTheme.Muted;
                ring.raycastTarget = false;
            }
            Text t = UiKit.Label(_steps, text, DextraTheme.SizeSecondary, reached ? DextraTheme.Ink : DextraTheme.Muted);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.At(t.rectTransform, 32f, y, ColW - 32f, RowH);
        }

        /// <summary>A Teal tick from two rotated bars (no glyph needed from the font).</summary>
        static void Tick(RectTransform box)
        {
            Bar(box, new Vector2(7f, 8f), new Vector2(9f, 3f), -45f);   // short stroke, down-right
            Bar(box, new Vector2(13f, 10f), new Vector2(15f, 3f), 50f); // long stroke, up-right
        }

        static void Bar(RectTransform box, Vector2 centreFromBottomLeft, Vector2 size, float angle)
        {
            var rt = UiKit.NewRect(box, "Stroke");
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = UiSprites.Rounded(1);
            img.type = Image.Type.Sliced;
            img.color = DextraTheme.Teal;
            img.raycastTarget = false;
            UiKit.Place(rt, Vector2.zero, Vector2.zero, size);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = centreFromBottomLeft;
            rt.localRotation = Quaternion.Euler(0f, 0f, angle);
        }

        // ------------------------------------------------------------------ score

        void StartFetch()
        {
            _generation++;
            int gen = _generation;
            if (_fetch != null) StopCoroutine(_fetch);
            ShowLoading();
            if (string.IsNullOrEmpty(SessionId))
            {
                ShowError(false);
                return;
            }
            _fetch = StartCoroutine(ScoreClient.Fetch(SessionId, r =>
            {
                if (gen != _generation || !IsOpen) return;
                _fetch = null;
                if (r.Ok) ShowScore(r);
                else ShowError(r.ConnectionError);
            }));
        }

        void ShowLoading()
        {
            Clear(_score);
            float[] widths = { 420f, 360f, 400f, 300f };
            for (int i = 0; i < widths.Length; i++)
            {
                var rt = UiKit.NewRect(_score, "Skeleton" + i);
                var img = rt.gameObject.AddComponent<Image>();
                img.sprite = UiSprites.Rounded(8);
                img.type = Image.Type.Sliced;
                img.color = DextraTheme.A(Color.white, 0.06f);
                img.raycastTarget = false;
                UiKit.At(rt, 0f, i * (RowH + 4f) + 8f, widths[i], 20f);
            }
            Text t = UiKit.Label(_score, "Scoring…", DextraTheme.SizeSmall, DextraTheme.Muted);
            UiKit.At(t.rectTransform, 0f, widths.Length * (RowH + 4f) + 8f, ColW, 24f);
        }

        void ShowError(bool connectionError)
        {
            Clear(_score);
            Text t = UiKit.Label(_score, "Score not ready. Your run is saved.", DextraTheme.SizeSecondary, DextraTheme.Ink);
            UiKit.At(t.rectTransform, 0f, 0f, ColW, RowH);
            Button again = UiKit.Button(_score, "Try again", null, UiKit.Style.Text, StartFetch);
            UiKit.At((RectTransform)again.transform, 0f, RowH + 8f, 140f, 44f);
            Text label = UiKit.LabelOf(again);
            if (label != null) label.color = DextraTheme.Teal;
            if (connectionError) UiKit.SetDisabled(_report, true, "Web app not running");
        }

        void ShowScore(ScoreResult r)
        {
            Clear(_score);
            UiKit.SetDisabled(_report, false);
            int row = 0;
            double v;

            // Only keys present in metrics, formatted only (rule 2.6).
            if (r.TryMetric("time_s", out v)) Row(row++, "Time", MinSec(v));
            if (r.TryMetric("critical_contacts", out v)) Row(row++, "Critical contacts", Int(v));
            if (r.TryMetric("path_m", out v)) Row(row++, "Instrument path", v.ToString("0.00", CultureInfo.InvariantCulture) + " m");
            if (r.TryMetric("drops", out v)) Row(row++, "Drops", Int(v));

            string mode = !string.IsNullOrEmpty(r.Mode) ? r.Mode : _mode;
            bool assessed = mode == Ids.ModeAssessed;
            Row(row++, "Help used", r.Assists.HasValue ? r.Assists.Value.ToString(CultureInfo.InvariantCulture) : "not reported");
            if (!assessed)
                Row(row++, "Quiz", r.QuizAsked.HasValue && r.QuizCorrect.HasValue
                    ? r.QuizCorrect.Value.ToString(CultureInfo.InvariantCulture) + "/" + r.QuizAsked.Value.ToString(CultureInfo.InvariantCulture)
                    : "not reported");
            else Row(row++, "Assessed · no help", "");

            string taskId = !string.IsNullOrEmpty(r.TaskId) ? r.TaskId : _taskId;
            bool? sourced = HasSourcedTarget(taskId);
            string pass;
            if (!r.Pass.HasValue || sourced == false) pass = "No published target";
            else pass = r.Pass.Value ? "Target met (simulated)" : "Target not met (simulated)";
            row++; // a gap before the pass row
            Text pt = UiKit.Label(_score, pass, DextraTheme.SizeSecondary, DextraTheme.Ink);
            UiKit.At(pt.rectTransform, 0f, row * RowH - RowH / 2f, ColW, RowH);

            if (r.Feedback.Count > 0) SayFeedback(r.Feedback[0]);
        }

        // feedback[0], verbatim, in Dex's bubble: to FeedbackReady's listeners, else straight to AppShell's Dex.
        void SayFeedback(string text)
        {
            try
            {
                var h = FeedbackReady;
                if (h != null) { h(text); return; }
                DexMascot dex = AppShell.Instance != null ? AppShell.Instance.Dex : null;
                if (dex != null) dex.SayFixed(DexMascot.TagDex, text, Mathf.Clamp(0.06f * text.Length, 4f, 15f));
            }
            catch (Exception e) { Debug.LogError("[DebriefScreen] feedback could not be shown: " + e); }
        }

        void Row(int i, string label, string value)
        {
            float y = i * RowH;
            Text l = UiKit.Label(_score, label, DextraTheme.SizeSecondary, DextraTheme.Muted);
            l.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.At(l.rectTransform, 0f, y, ColW * 0.6f, RowH);
            if (string.IsNullOrEmpty(value)) return;
            Text t = UiKit.Label(_score, value, DextraTheme.SizeSecondary, DextraTheme.Ink, TextAnchor.MiddleRight);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.At(t.rectTransform, ColW * 0.6f, y, ColW * 0.4f - 8f, RowH); // 8 px inset: the last glyph drew cut at the column edge
        }

        /// <summary>m:ss, display formatting of C's time_s.</summary>
        public static string MinSec(double seconds)
        {
            if (double.IsNaN(seconds) || seconds < 0) seconds = 0;
            long s = (long)Math.Floor(seconds);
            return (s / 60).ToString(CultureInfo.InvariantCulture) + ":" + (s % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        static string Int(double v)
        {
            return Math.Round(v).ToString("0", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// True when contracts/tasks/&lt;task_id&gt;.json gives at least one metric a target or max with a published
        /// source; false when it gives none (chole_cvs today); null when the file cannot be read.
        /// </summary>
        public static bool? HasSourcedTarget(string taskId)
        {
            if (string.IsNullOrEmpty(taskId)) return null;
            try
            {
                string root = RepoPaths.RepoRoot;
                if (root == null) return null;
                string path = Path.Combine(Path.Combine(Path.Combine(root, "contracts"), "tasks"), taskId + ".json");
                if (!File.Exists(path)) return null;
                object v;
                string err;
                if (!MiniJson.TryParse(File.ReadAllText(path), out v, out err)) return null;
                Dictionary<string, object> file = MiniJson.AsObject(v);
                object mv = null;
                if (file != null) file.TryGetValue("metrics", out mv);
                Dictionary<string, object> metrics = MiniJson.AsObject(mv);
                if (metrics == null) return false;
                foreach (KeyValuePair<string, object> kv in metrics)
                {
                    Dictionary<string, object> m = MiniJson.AsObject(kv.Value);
                    if (m == null || string.IsNullOrEmpty(MiniJson.GetString(m, "source"))) continue;
                    double n;
                    if (MiniJson.TryGetNumber(m, "target", out n) || MiniJson.TryGetNumber(m, "max", out n)) return true;
                }
                return false;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DebriefScreen] could not read task file for " + taskId + ": " + e.Message);
                return null;
            }
        }

        static void Clear(RectTransform rt)
        {
            for (int i = rt.childCount - 1; i >= 0; i--) Destroy(rt.GetChild(i).gameObject);
        }
    }
}
