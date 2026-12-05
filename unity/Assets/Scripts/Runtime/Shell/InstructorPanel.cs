using System;
using System.Collections;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace SurgSim.Shell
{
    using MiniJson = SurgSim.Feedback.MiniJson;

    /// <summary>C's instructor view of one attempt (GET /api/attempts/&lt;id&gt;/instructor): titled sections of text rows.
    /// Unity draws the rows as sent and never computes, parses or alters a number.</summary>
    public sealed class InstructorReport
    {
        public sealed class Row { public string Label, Value, Note, Flag; }
        public sealed class Section { public string Title, Note; public readonly List<Row> Rows = new List<Row>(); }

        public bool Ok;
        public bool ConnectionError;
        public string Notice, Dex;
        public readonly List<Section> Sections = new List<Section>();

        public static string Url(string sessionId)
        {
            return ScoreClient.BaseUrl + "/api/attempts/" + Uri.EscapeDataString(sessionId ?? "") + "/instructor";
        }

        public static bool Parse(string json, InstructorReport into)
        {
            object v; string error;
            if (!MiniJson.TryParse(json, out v, out error)) return false;
            Dictionary<string, object> o = MiniJson.AsObject(v);
            if (o == null) return false;
            into.Notice = MiniJson.GetString(o, "notice");
            into.Dex = MiniJson.GetString(o, "dex");
            into.Sections.Clear();
            object sv;
            List<object> sections = o.TryGetValue("sections", out sv) ? MiniJson.AsArray(sv) : null;
            if (sections == null) return false;
            for (int i = 0; i < sections.Count; i++)
            {
                Dictionary<string, object> s = MiniJson.AsObject(sections[i]);
                if (s == null) continue;
                var section = new Section { Title = MiniJson.GetString(s, "title"), Note = MiniJson.GetString(s, "note") };
                object rv;
                List<object> rows = s.TryGetValue("rows", out rv) ? MiniJson.AsArray(rv) : null;
                for (int j = 0; rows != null && j < rows.Count; j++)
                {
                    Dictionary<string, object> r = MiniJson.AsObject(rows[j]);
                    if (r == null) continue;
                    section.Rows.Add(new Row
                    {
                        Label = MiniJson.GetString(r, "label"), Value = MiniJson.GetString(r, "value"),
                        Note = MiniJson.GetString(r, "note"), Flag = MiniJson.GetString(r, "flag"),
                    });
                }
                into.Sections.Add(section);
            }
            return into.Sections.Count > 0;
        }

        static HttpClient _http;

        /// <summary>Retries until the view arrives or timeoutS passes, then calls done exactly once.</summary>
        public static IEnumerator Fetch(string sessionId, Action<InstructorReport> done, float timeoutS = 20f)
        {
            // The liability estimate takes the server a few seconds, so this client waits longer than ScoreClient's.
            if (_http == null) _http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var result = new InstructorReport();
            float deadline = Time.unscaledTime + timeoutS;
            while (!string.IsNullOrEmpty(sessionId))
            {
                Task<HttpResponseMessage> send = null;
                try { send = _http.GetAsync(Url(sessionId)); }
                catch (Exception) { result.ConnectionError = true; }
                while (send != null && !send.IsCompleted) yield return null;
                if (send != null)
                {
                    result.ConnectionError = send.IsFaulted || send.IsCanceled;
                    if (!result.ConnectionError)
                    {
                        HttpResponseMessage resp = send.Result;
                        if (resp.IsSuccessStatusCode)
                        {
                            Task<string> read = resp.Content.ReadAsStringAsync();
                            while (!read.IsCompleted) yield return null;
                            string body = read.IsFaulted || read.IsCanceled ? null : read.Result;
                            resp.Dispose();
                            if (body != null && Parse(body, result)) { result.Ok = true; break; }
                        }
                        else resp.Dispose();
                    }
                }
                if (Time.unscaledTime >= deadline) break;
                float resumeAt = Time.unscaledTime + ScoreClient.RetrySeconds;
                while (Time.unscaledTime < resumeAt) yield return null;
            }
            if (done != null) done(result);
        }
    }

    /// <summary>
    /// Instructor view of the run just ended, on Dextra.Modal above the debrief. Reached only from the debrief's
    /// "Instructor" button, which exists only while ShellState.InstructorView is on ("-instructor", or F8 on Home), so
    /// the student view never requests or shows the rubric or the liability estimate.
    /// One tab per section C sends; every word and number on it is C's. Dex says C's "dex" line. Esc or Back closes.
    /// </summary>
    public sealed class InstructorPanel : MonoBehaviour
    {
        const float W = 1280f, H = 820f, P = 48f;

        public static InstructorPanel Instance { get; private set; }
        public static bool Showing { get { return Instance != null && Instance.IsOpen; } }

        public bool IsOpen { get; private set; }

        RectTransform _root, _panel, _tabsHost, _tabs, _content;
        CanvasGroup _group;
        Text _notice, _status;
        ScrollRect _scroll;
        Button _back;
        Coroutine _fetch;
        int _generation;
        InstructorReport _report;
        bool _spoke;

        public static InstructorPanel EnsureInstance()
        {
            if (Instance != null) return Instance;
            Canvas canvas = AppShell.Instance != null ? AppShell.Instance.ModalCanvas : null;
            if (canvas == null) canvas = UiKit.NewCanvas("Dextra.Modal", DebriefScreen.ModalSortingOrder);
            RectTransform root = UiKit.NewRect(canvas.transform, "Instructor");
            UiKit.Stretch(root);
            var p = root.gameObject.AddComponent<InstructorPanel>();
            Instance = p;
            p._root = root;
            p._group = root.gameObject.AddComponent<CanvasGroup>();
            p.BuildContent();
            root.gameObject.SetActive(false);
            return p;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        void BuildContent()
        {
            UiKit.Scrim(_root, 0.60f);
            _panel = UiKit.Glass(_root, "Panel", DextraTheme.RadiusModal, DextraTheme.FillModal, true);
            UiKit.Place(_panel, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(W, H));

            Text title = UiKit.Label(_panel, "Instructor view", 36, DextraTheme.Ink, TextAnchor.MiddleLeft, true);
            UiKit.At(title.rectTransform, P, P, W - 2 * P, 48f);
            _notice = UiKit.Label(_panel, DebriefScreen.Footer, DextraTheme.SizeTag, DextraTheme.Muted);
            UiKit.At(_notice.rectTransform, P, P + 54f, W - 2 * P, 22f);

            _tabsHost = UiKit.NewRect(_panel, "Tabs");
            UiKit.At(_tabsHost, P, 140f, W - 2 * P, 52f);

            _status = UiKit.Label(_panel, "", DextraTheme.SizeSecondary, DextraTheme.Muted, TextAnchor.UpperLeft);
            UiKit.At(_status.rectTransform, P, 216f, W - 2 * P, 60f);

            RectTransform view = UiKit.NewRect(_panel, "Viewport");
            UiKit.At(view, P, 212f, W - 2 * P, H - 212f - P - 56f - 20f);
            var hit = view.gameObject.AddComponent<Image>(); // the wheel needs something to hit
            hit.color = new Color(0f, 0f, 0f, 0f);
            view.gameObject.AddComponent<RectMask2D>();
            _content = UiKit.NewRect(view, "Content");
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(1f, 1f);
            _content.pivot = new Vector2(0.5f, 1f);
            _content.sizeDelta = Vector2.zero;
            UiKit.Stack(_content, true, 10f);
            var fit = _content.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _scroll = view.gameObject.AddComponent<ScrollRect>();
            _scroll.viewport = view;
            _scroll.content = _content;
            _scroll.horizontal = false;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 40f;

            _back = UiKit.Button(_panel, "Back", "Esc", UiKit.Style.Primary, Close);
            UiKit.Place((RectTransform)_back.transform, new Vector2(1f, 0f), new Vector2(-P, P), new Vector2(150f, 56f));
        }

        public void Open(string sessionId)
        {
            IsOpen = true;
            _spoke = false;
            _root.gameObject.SetActive(true);
            _root.SetAsLastSibling();
            _group.alpha = 1f;
            _group.blocksRaycasts = true;
            UiKit.Focus(_back);
            Clear(_content);
            if (_tabs != null) { Destroy(_tabs.gameObject); _tabs = null; }
            _status.text = "Reading the run…";
            int gen = ++_generation;
            if (_fetch != null) StopCoroutine(_fetch);
            _fetch = StartCoroutine(InstructorReport.Fetch(sessionId, r =>
            {
                if (gen != _generation || !IsOpen) return;
                _fetch = null;
                if (r.Ok) Show(r);
                else _status.text = r.ConnectionError
                    ? "The web app is not answering. Start it with: python -m edu.app"
                    : "No instructor view for this run yet. The run is saved.";
            }));
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            _generation++;
            if (_fetch != null) StopCoroutine(_fetch);
            _fetch = null;
            _group.blocksRaycasts = false;
            _root.gameObject.SetActive(false);
            if (_spoke && AppShell.Instance != null && AppShell.Instance.Dex != null) AppShell.Instance.Dex.HideBubble();
            _spoke = false;
        }

        /// <summary>The debrief calls this first each frame; true = the key was this panel's.</summary>
        public bool HandleKeys()
        {
            if (!IsOpen) return false;
            if (Input.GetKeyDown(KeyCode.Escape)) Close();
            return true;
        }

        void Show(InstructorReport r)
        {
            _report = r;
            _status.text = "";
            if (!string.IsNullOrEmpty(r.Notice)) _notice.text = r.Notice;
            var titles = new string[r.Sections.Count];
            for (int i = 0; i < titles.Length; i++) titles[i] = r.Sections[i].Title ?? "";
            _tabs = UiKit.Segmented(_tabsHost, titles, 0, ShowSection);
            UiKit.Stretch(_tabs);
            ShowSection(0);

            DexMascot dex = AppShell.Instance != null ? AppShell.Instance.Dex : null;
            if (dex != null && !string.IsNullOrEmpty(r.Dex)) { dex.SayFixed("Dex", r.Dex, 0f); _spoke = true; }
        }

        void ShowSection(int index)
        {
            Clear(_content);
            if (_report == null || index < 0 || index >= _report.Sections.Count) return;
            InstructorReport.Section s = _report.Sections[index];
            if (!string.IsNullOrEmpty(s.Note))
                UiKit.Label(_content, s.Note, DextraTheme.SizeSmall, DextraTheme.Peach, TextAnchor.UpperLeft);
            for (int i = 0; i < s.Rows.Count; i++) AddRow(s.Rows[i]);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_content);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_content); // wrapped text needs its width before its height
            _scroll.verticalNormalizedPosition = 1f;
        }

        void AddRow(InstructorReport.Row r)
        {
            RectTransform line = UiKit.NewRect(_content, "Row");
            var group = UiKit.Stack(line, false, 24f);
            group.childAlignment = TextAnchor.UpperLeft;
            Text label = UiKit.Label(line, r.Label, DextraTheme.SizeSecondary, DextraTheme.Ink, TextAnchor.UpperLeft);
            var le = label.gameObject.AddComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.preferredWidth = 0f;
            Color c = r.Flag == "ok" ? DextraTheme.Teal : r.Flag == "bad" ? DextraTheme.Peach : DextraTheme.Ink;
            Text value = UiKit.Label(line, r.Value, DextraTheme.SizeSecondary, c, TextAnchor.UpperRight);
            var ve = value.gameObject.AddComponent<LayoutElement>();
            ve.preferredWidth = ve.minWidth = 380f;
            if (!string.IsNullOrEmpty(r.Note))
                UiKit.Label(_content, r.Note, DextraTheme.SizeTag, DextraTheme.Muted, TextAnchor.UpperLeft);
        }

        static void Clear(RectTransform rt)
        {
            for (int i = rt.childCount - 1; i >= 0; i--) Destroy(rt.GetChild(i).gameObject);
        }
    }
}
