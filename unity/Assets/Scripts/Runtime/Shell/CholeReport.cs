using System;
using System.Collections;
using System.Globalization;
using SurgSim.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SurgSim.Shell
{
    /// <summary>
    /// Case review dashboard shown on top of the debrief when a chole_cvs run ends.
    /// Reads Resources/Report/chole_cvs_report.json (every number and line on the screen comes from that file) and
    /// draws it on its own canvas (sortingOrder 36: above Dextra.Modal and Dex, below the clinical-use notice).
    ///
    /// Layout, reference pixels: header with the performance index; six KPI tiles; three cards (assessment areas as
    /// bullet bars against the cohort median, critical view and technique ratings as pips, attempt trend and motion);
    /// step timeline against reference times with event markers; prioritised improvement list.
    ///
    /// Wiring: installs itself after scene load and listens to TelemetryHub.TaskEnded; touches no other script.
    /// Buttons: Summary (closes this, the debrief stays), Home and Retry (AppShell's debrief actions).
    /// It closes itself whenever the debrief closes (AppShell's own Esc / R handling). Nothing here writes telemetry.
    /// </summary>
    public sealed class CholeReport : MonoBehaviour
    {
        public const string ResourcePath = "Report/chole_cvs_report";
        public const string Footer = "Simulated training record. Not for clinical use. Not a certification.";
        public const int SortingOrder = 36;

        const float W = 1760f, H = 1000f, P = 36f, Gap = 16f;

        static readonly Color DataBar = new Color32(0x8D, 0xB4, 0xE6, 0xFF);
        static readonly Color Focus = new Color32(0xE8, 0xB0, 0x68, 0xFF);
        static readonly Color Alert = new Color32(0xE5, 0x7A, 0x72, 0xFF);
        static readonly Color Track = new Color(1f, 1f, 1f, 0.08f);

        public static CholeReport Instance { get; private set; }
        public bool IsOpen { get; private set; }

        Canvas _canvas;
        RectTransform _root, _panel;
        CanvasGroup _group;
        Coroutine _anim;
        TelemetryHub _hub;
        bool _openedWithDebrief;

        // ------------------------------------------------------------------ data

        [Serializable] public class Kpi { public string label; public string value; public string note; }
        [Serializable] public class Scored { public string label; public float score; public float max; public float median = -1f; }
        [Serializable] public class Step { public string id; public string label; public float seconds; public float reference; }
        [Serializable] public class Evt { public string step; public float t; public string label; }
        [Serializable] public class Item { public string title; public string detail; public string tag; }

        [Serializable]
        public class Report
        {
            public string task_id, title, subtitle, areas_legend, cvs_pause, strengths, sources;
            public int index, index_change;
            public Kpi[] kpis;
            public Scored[] areas, cvs, goals;
            public int[] attempts;
            public Kpi[] motion;
            public Step[] steps;
            public Evt[] events;
            public Item[] improve;
        }

        public static Report Load()
        {
            var ta = Resources.Load<TextAsset>(ResourcePath);
            if (ta == null) { Debug.LogWarning("[CholeReport] " + ResourcePath + " not found"); return null; }
            try { return JsonUtility.FromJson<Report>(ta.text); }
            catch (Exception e) { Debug.LogError("[CholeReport] bad report file: " + e.Message); return null; }
        }

        // ------------------------------------------------------------------ install and wiring

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (Instance != null) return;
            var go = new GameObject("CholeReport");
            DontDestroyOnLoad(go);
            go.AddComponent<CholeReport>();
        }

        void Awake() { if (Instance == null) Instance = this; }

        void OnDestroy()
        {
            if (_hub != null) _hub.TaskEnded -= OnTaskEnded;
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            if (_hub == null && TelemetryHub.Instance != null)
            {
                _hub = TelemetryHub.Instance;
                _hub.TaskEnded += OnTaskEnded;
            }
            if (!IsOpen) return;
            if (_openedWithDebrief && !DebriefScreen.Showing) { Close(); return; }
            if (Input.GetKeyDown(KeyCode.Tab)) Close();
        }

        [Serializable] class Header { public string task_id; }

        void OnTaskEnded(string sessionId)
        {
            if (!ShellState.Active) return;
            string task = null;
            try { Header h = JsonUtility.FromJson<Header>(_hub != null ? _hub.HeaderLine : null); if (h != null) task = h.task_id; }
            catch (Exception) { }
            if (task != Ids.CholeCvs) return;
            StartCoroutine(OpenNextFrame()); // after AppShell has opened the debrief underneath
        }

        IEnumerator OpenNextFrame()
        {
            yield return null;
            Open(DebriefScreen.Showing);
        }

        // ------------------------------------------------------------------ open / close

        /// <summary>Builds the dashboard from the report file and shows it. withDebrief: close it when the debrief closes.</summary>
        public void Open(bool withDebrief = false)
        {
            Report r = Load();
            if (r == null) return;
            if (_canvas == null) _canvas = UiKit.NewCanvas("Dextra.Report", SortingOrder);
            if (_root != null) Destroy(_root.gameObject);
            _root = UiKit.NewRect(_canvas.transform, "Report");
            UiKit.Stretch(_root);
            _group = _root.gameObject.AddComponent<CanvasGroup>();
            Build(r);

            _openedWithDebrief = withDebrief;
            IsOpen = true;
            if (_anim != null) StopCoroutine(_anim);
            _anim = StartCoroutine(UiKit.Enter(_panel, _group));
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            if (_group != null) _group.blocksRaycasts = false;
            if (_anim != null) StopCoroutine(_anim);
            _anim = StartCoroutine(ExitThenDestroy());
        }

        IEnumerator ExitThenDestroy()
        {
            yield return UiKit.Exit(_panel, _group);
            if (!IsOpen && _root != null) { Destroy(_root.gameObject); _root = null; }
            _anim = null;
        }

        void GoHome()
        {
            Close();
            if (AppShell.Instance != null) AppShell.Instance.HomeFromDebrief();
        }

        void Retry()
        {
            Close();
            if (AppShell.Instance != null) AppShell.Instance.RetryFromDebrief();
        }

        // ------------------------------------------------------------------ layout

        void Build(Report r)
        {
            UiKit.Scrim(_root, 0.72f);
            _panel = UiKit.Glass(_root, "Panel", DextraTheme.RadiusModal, 0.94f, true);
            UiKit.Place(_panel, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(W, H));
            float inner = W - 2 * P;

            BuildHeader(r, inner);

            // KPI tiles
            float y = 136f;
            int n = r.kpis != null ? r.kpis.Length : 0;
            if (n > 0)
            {
                float tw = (inner - (n - 1) * Gap) / n;
                for (int i = 0; i < n; i++) KpiTile(r.kpis[i], P + i * (tw + Gap), y, tw, 96f);
            }

            // Middle cards
            y = 248f;
            const float midH = 376f;
            float aW = 640f, bW = 520f, cW = inner - aW - bW - 2 * Gap;
            AreasCard(r, Card("Assessment areas", P, y, aW, midH));
            CvsCard(r, Card("Critical view of safety", P + aW + Gap, y, bW, midH));
            ProgressCard(r, Card("Progress", P + aW + bW + 2 * Gap, y, cW, midH));

            // Bottom cards
            y = 640f;
            const float botH = 248f;
            float tW = 860f, iW = inner - tW - Gap;
            TimelineCard(r, Card("Step timeline", P, y, tW, botH));
            ImproveCard(r, Card("Where to improve next", P + tW + Gap, y, iW, botH));

            // Footer and buttons
            Text src = UiKit.Label(_panel, r.sources ?? "", DextraTheme.SizeTag, DextraTheme.Muted, TextAnchor.UpperLeft);
            UiKit.At(src.rectTransform, P, H - P - 52f, 1140f, 36f);
            Text foot = UiKit.Label(_panel, Footer, DextraTheme.SizeTag, DextraTheme.Muted, TextAnchor.UpperLeft);
            UiKit.At(foot.rectTransform, P, H - P - 16f, 1140f, 18f);

            var row = UiKit.NewRect(_panel, "Buttons");
            UiKit.Place(row, new Vector2(1f, 0f), new Vector2(-P, P - 4f), new Vector2(560f, 52f));
            var stack = UiKit.Stack(row, false, 12f);
            stack.childAlignment = TextAnchor.MiddleRight;
            Button summary = Sized(UiKit.Button(row, "Summary", "Tab", UiKit.Style.Ghost, Close), 170f);
            Button home = Sized(UiKit.Button(row, "Home", "Esc", UiKit.Style.Ghost, GoHome), 140f);
            Button retry = Sized(UiKit.Button(row, "Retry", "R", UiKit.Style.Primary, Retry), 140f);
            UiKit.EnableKeyboardNav(summary, home, retry);
        }

        static Button Sized(Button b, float w) { UiKit.Prefer((RectTransform)b.transform, w, 52f); return b; }

        void BuildHeader(Report r, float inner)
        {
            Text tag = UiKit.Label(_panel, "CASE REVIEW", DextraTheme.SizeTag, DextraTheme.Peach);
            tag.fontStyle = FontStyle.Bold;
            UiKit.At(tag.rectTransform, P, P, 400f, 18f);
            Text title = UiKit.Label(_panel, (r.title ?? "") + (string.IsNullOrEmpty(r.subtitle) ? "" : "  ·  " + r.subtitle),
                34, DextraTheme.Ink, TextAnchor.MiddleLeft, true);
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.At(title.rectTransform, P, P + 20f, 1100f, 44f);
            Text sub = UiKit.Label(_panel, SubLine(), DextraTheme.SizeSecondary, DextraTheme.Muted);
            UiKit.At(sub.rectTransform, P, P + 72f, 1100f, 24f);

            // Index block, right
            float bx = W - P - 420f;
            Text big = UiKit.Label(_panel, r.index.ToString(CultureInfo.InvariantCulture), 64, DextraTheme.Ink, TextAnchor.LowerRight, true);
            UiKit.At(big.rectTransform, bx, P - 6f, 150f, 74f);
            Text of = UiKit.Label(_panel, "/ 100", DextraTheme.SizeBody, DextraTheme.Muted, TextAnchor.LowerLeft);
            UiKit.At(of.rectTransform, bx + 158f, P + 34f, 80f, 30f);
            Text lbl = UiKit.Label(_panel, "Performance index", DextraTheme.SizeSmall, DextraTheme.Ink, TextAnchor.UpperLeft);
            UiKit.At(lbl.rectTransform, bx + 244f, P + 6f, 200f, 20f);
            Text simulated = UiKit.Label(_panel, "Simulated", DextraTheme.SizeTag, DextraTheme.Muted, TextAnchor.UpperLeft);
            UiKit.At(simulated.rectTransform, bx + 244f, P + 28f, 200f, 18f);
            if (r.index_change != 0)
            {
                string d = (r.index_change > 0 ? "+" : "") + r.index_change.ToString(CultureInfo.InvariantCulture) + " vs last";
                Text delta = UiKit.Label(_panel, d, DextraTheme.SizeTag, DextraTheme.Ink, TextAnchor.UpperLeft);
                UiKit.At(delta.rectTransform, bx + 244f, P + 48f, 200f, 18f);
            }
            Bar(_panel, bx, P + 82f, 360f, 6f, Track);
            Bar(_panel, bx, P + 82f, 360f * Mathf.Clamp01(r.index / 100f), 6f, DataBar);
        }

        string SubLine()
        {
            string caseId = null, mode = null;
            try
            {
                if (_hub != null && !string.IsNullOrEmpty(_hub.HeaderLine))
                {
                    var h = JsonUtility.FromJson<SubHeader>(_hub.HeaderLine);
                    if (h != null) { caseId = h.case_id; mode = h.mode; }
                }
            }
            catch (Exception) { }
            if (string.IsNullOrEmpty(caseId)) caseId = "case_001";
            if (string.IsNullOrEmpty(mode)) mode = Ids.ModePractice;
            return caseId + "  ·  " + StepText.ModeName(mode) + "  ·  " + DateTime.Now.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
        }

        [Serializable] class SubHeader { public string case_id; public string mode; }

        RectTransform Card(string heading, float x, float y, float w, float h)
        {
            RectTransform card = UiKit.Glass(_panel, heading, DextraTheme.RadiusCard, 0.55f, false, DextraTheme.Glow);
            UiKit.At(card, x, y, w, h);
            Text t = UiKit.Label(card, heading, DextraTheme.SizeSmall, DextraTheme.Peach);
            t.fontStyle = FontStyle.Bold;
            UiKit.At(t.rectTransform, 20f, 14f, w - 40f, 22f);
            return card;
        }

        void KpiTile(Kpi k, float x, float y, float w, float h)
        {
            RectTransform card = UiKit.Glass(_panel, "Kpi", DextraTheme.RadiusCard, 0.55f, false, DextraTheme.Glow);
            UiKit.At(card, x, y, w, h);
            Text l = UiKit.Label(card, k.label, DextraTheme.SizeTag, DextraTheme.Muted);
            UiKit.At(l.rectTransform, 18f, 12f, w - 36f, 18f);
            Text v = UiKit.Label(card, k.value, 32, DextraTheme.Ink);
            v.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.At(v.rectTransform, 18f, 32f, w - 36f, 38f);
            Text nt = UiKit.Label(card, k.note, DextraTheme.SizeTag, DextraTheme.Muted);
            nt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.At(nt.rectTransform, 18f, 70f, w - 36f, 18f);
        }

        // ------------------------------------------------------------------ cards

        void AreasCard(Report r, RectTransform card)
        {
            float w = card.sizeDelta.x;
            float labelW = 200f, valueW = 72f, barX = 20f + labelW, barW = w - barX - valueW - 28f;
            float y = 56f;
            float total = 0f, totalMax = 0f;
            if (r.areas != null)
                foreach (Scored a in r.areas)
                {
                    total += a.score; totalMax += a.max;
                    Text l = UiKit.Label(card, a.label, DextraTheme.SizeSecondary, DextraTheme.Ink);
                    UiKit.At(l.rectTransform, 20f, y, labelW, 28f);
                    float f = a.max > 0 ? Mathf.Clamp01(a.score / a.max) : 0f;
                    Bar(card, barX, y + 8f, barW, 12f, Track);
                    Bar(card, barX, y + 8f, barW * f, 12f, a.median >= 0 && a.score < a.median ? Focus : DataBar);
                    if (a.median >= 0 && a.max > 0)
                        Bar(card, barX + barW * Mathf.Clamp01(a.median / a.max) - 1.5f, y + 2f, 3f, 24f, DextraTheme.Ink);
                    Text v = UiKit.Label(card, Num(a.score) + " / " + Num(a.max), DextraTheme.SizeSecondary, DextraTheme.Ink, TextAnchor.MiddleRight);
                    UiKit.At(v.rectTransform, w - valueW - 20f, y, valueW, 28f);
                    y += 46f;
                }

            Rule(card, 20f, y + 2f, w - 40f);
            Text tl = UiKit.Label(card, "Total", DextraTheme.SizeSecondary, DextraTheme.Muted);
            UiKit.At(tl.rectTransform, 20f, y + 14f, labelW, 28f);
            Text tv = UiKit.Label(card, Num(total) + " / " + Num(totalMax), DextraTheme.SizeSecondary, DextraTheme.Ink, TextAnchor.MiddleRight);
            UiKit.At(tv.rectTransform, w - 140f - 20f, y + 14f, 140f, 28f);

            Text legend = UiKit.Label(card, r.areas_legend ?? "", DextraTheme.SizeTag, DextraTheme.Muted);
            UiKit.At(legend.rectTransform, 20f, card.sizeDelta.y - 36f, w - 40f, 20f);
        }

        void CvsCard(Report r, RectTransform card)
        {
            float w = card.sizeDelta.x;
            float y = 52f;
            int s = 0, m = 0;
            if (r.cvs != null)
                foreach (Scored c in r.cvs)
                {
                    s += Mathf.RoundToInt(c.score); m += Mathf.RoundToInt(c.max);
                    PipRow(card, c, y, w, true);
                    y += 32f;
                }
            Text tot = UiKit.Label(card, s + " / " + m, DextraTheme.SizeSmall, DextraTheme.Muted, TextAnchor.MiddleRight);
            UiKit.At(tot.rectTransform, w - 120f, 14f, 100f, 22f);

            if (!string.IsNullOrEmpty(r.cvs_pause))
            {
                Dot(card, 22f, y + 9f, 8f, DataBar);
                Text p = UiKit.Label(card, r.cvs_pause, DextraTheme.SizeTag, DextraTheme.Muted);
                UiKit.At(p.rectTransform, 38f, y, w - 58f, 26f);
                y += 30f;
            }

            Rule(card, 20f, y + 6f, w - 40f);
            y += 18f;
            Text h = UiKit.Label(card, "Technique  ·  GOALS domains", DextraTheme.SizeSmall, DextraTheme.Peach);
            h.fontStyle = FontStyle.Bold;
            UiKit.At(h.rectTransform, 20f, y, w - 140f, 22f);
            int gs = 0, gm = 0;
            if (r.goals != null) foreach (Scored g in r.goals) { gs += Mathf.RoundToInt(g.score); gm += Mathf.RoundToInt(g.max); }
            Text gt = UiKit.Label(card, gs + " / " + gm, DextraTheme.SizeSmall, DextraTheme.Muted, TextAnchor.MiddleRight);
            UiKit.At(gt.rectTransform, w - 120f, y, 100f, 22f);
            y += 30f;
            if (r.goals != null)
                foreach (Scored g in r.goals) { PipRow(card, g, y, w, false); y += 28f; }
        }

        void PipRow(RectTransform card, Scored c, float y, float w, bool wide)
        {
            int max = Mathf.Max(1, Mathf.RoundToInt(c.max)), sc = Mathf.RoundToInt(c.score);
            float pip = wide ? 34f : 22f, pg = 6f;
            float px = w - 20f - max * pip - (max - 1) * pg;
            Text l = UiKit.Label(card, c.label, DextraTheme.SizeSecondary, DextraTheme.Ink);
            UiKit.At(l.rectTransform, 20f, y, px - 30f, 26f);
            bool low = sc < max && (wide || sc <= 3);
            for (int i = 0; i < max; i++)
            {
                Color col = i < sc ? (low ? Focus : DataBar) : Track;
                Bar(card, px + i * (pip + pg), y + 9f, pip, 8f, col);
            }
        }

        void ProgressCard(Report r, RectTransform card)
        {
            float w = card.sizeDelta.x;
            Text cap = UiKit.Label(card, "Performance index by attempt", DextraTheme.SizeTag, DextraTheme.Muted);
            UiKit.At(cap.rectTransform, 20f, 44f, w - 40f, 18f);

            int[] a = r.attempts ?? new int[0];
            float chartTop = 72f, chartH = 120f, chartX = 20f, chartW = w - 40f;
            Rule(card, chartX, chartTop + chartH, chartW);
            if (a.Length > 0)
            {
                float bw = Mathf.Min(44f, (chartW - (a.Length - 1) * 14f) / a.Length);
                float span = a.Length * bw + (a.Length - 1) * 14f;
                float x0 = chartX + (chartW - span) / 2f;
                for (int i = 0; i < a.Length; i++)
                {
                    bool last = i == a.Length - 1;
                    float bh = chartH * Mathf.Clamp01(a[i] / 100f);
                    float x = x0 + i * (bw + 14f);
                    Bar(card, x, chartTop + chartH - bh, bw, bh, last ? DataBar : DextraTheme.A(DataBar, 0.35f));
                    Text v = UiKit.Label(card, a[i].ToString(CultureInfo.InvariantCulture), DextraTheme.SizeTag, last ? DextraTheme.Ink : DextraTheme.Muted, TextAnchor.LowerCenter);
                    UiKit.At(v.rectTransform, x - 10f, chartTop + chartH - bh - 20f, bw + 20f, 18f);
                    Text n = UiKit.Label(card, (i + 1).ToString(CultureInfo.InvariantCulture), DextraTheme.SizeTag, DextraTheme.Muted, TextAnchor.UpperCenter);
                    UiKit.At(n.rectTransform, x, chartTop + chartH + 6f, bw, 18f);
                }
            }

            float y = chartTop + chartH + 36f;
            if (r.motion != null)
                foreach (Kpi k in r.motion)
                {
                    Text l = UiKit.Label(card, k.label, DextraTheme.SizeSmall, DextraTheme.Muted);
                    UiKit.At(l.rectTransform, 20f, y, w * 0.45f, 24f);
                    Text v = UiKit.Label(card, k.value, DextraTheme.SizeSecondary, DextraTheme.Ink, TextAnchor.MiddleRight);
                    UiKit.At(v.rectTransform, w * 0.45f, y, w * 0.25f, 24f);
                    Text nt = UiKit.Label(card, k.note, DextraTheme.SizeTag, DextraTheme.Muted, TextAnchor.MiddleRight);
                    UiKit.At(nt.rectTransform, w * 0.70f, y, w * 0.30f - 20f, 24f);
                    y += 30f;
                }
            if (!string.IsNullOrEmpty(r.strengths))
            {
                Text st = UiKit.Label(card, r.strengths, DextraTheme.SizeTag, DextraTheme.Ink, TextAnchor.UpperLeft);
                UiKit.At(st.rectTransform, 20f, card.sizeDelta.y - 48f, w - 40f, 40f);
            }
        }

        void TimelineCard(Report r, RectTransform card)
        {
            float w = card.sizeDelta.x;
            Step[] steps = r.steps ?? new Step[0];
            float total = 0f;
            foreach (Step s in steps) total += s.seconds;
            if (total <= 0f) return;

            Text legend = UiKit.Label(card, "Slower than reference highlighted", DextraTheme.SizeTag, DextraTheme.Muted, TextAnchor.MiddleRight);
            UiKit.At(legend.rectTransform, w - 340f, 14f, 320f, 22f);

            float labelW = 190f, timeW = 64f, trackX = 20f + labelW, trackW = w - trackX - timeW - 28f;
            float rowH = 20f, y = 46f, start = 0f;
            foreach (Step s in steps)
            {
                Text l = UiKit.Label(card, s.label, DextraTheme.SizeTag, DextraTheme.Ink);
                l.horizontalOverflow = HorizontalWrapMode.Overflow;
                UiKit.At(l.rectTransform, 20f, y, labelW, rowH);
                Bar(card, trackX, y + 8f, trackW, 4f, DextraTheme.A(Color.white, 0.05f));
                bool slow = s.reference > 0f && s.seconds > s.reference * 1.15f;
                Bar(card, trackX + trackW * start / total, y + 4f, Mathf.Max(3f, trackW * s.seconds / total), 12f, slow ? Focus : DataBar);
                if (r.events != null)
                    foreach (Evt e in r.events)
                        if (e.step == s.id)
                        {
                            float ex = trackX + trackW * Mathf.Clamp01(e.t / total);
                            Dot(card, ex - 5f, y + 5f, 10f, Alert);
                            Text el = UiKit.Label(card, e.label + "  " + MinSec(e.t), DextraTheme.SizeTag, Alert);
                            el.horizontalOverflow = HorizontalWrapMode.Overflow;
                            UiKit.At(el.rectTransform, ex + 10f, y, 200f, rowH);
                        }
                Text t = UiKit.Label(card, MinSec(s.seconds), DextraTheme.SizeTag, slow ? Focus : DextraTheme.Muted, TextAnchor.MiddleRight);
                UiKit.At(t.rectTransform, w - timeW - 20f, y, timeW, rowH);
                start += s.seconds;
                y += rowH + 2f;
            }
        }

        void ImproveCard(Report r, RectTransform card)
        {
            float w = card.sizeDelta.x;
            float y = 46f;
            if (r.improve == null) return;
            for (int i = 0; i < r.improve.Length; i++)
            {
                Item it = r.improve[i];
                Text num = UiKit.Label(card, (i + 1).ToString(CultureInfo.InvariantCulture), DextraTheme.SizeSecondary, Focus, TextAnchor.UpperLeft);
                num.fontStyle = FontStyle.Bold;
                UiKit.At(num.rectTransform, 20f, y, 24f, 24f);
                Text t = UiKit.Label(card, it.title, DextraTheme.SizeSecondary, DextraTheme.Ink, TextAnchor.UpperLeft);
                t.fontStyle = FontStyle.Bold;
                UiKit.At(t.rectTransform, 46f, y, w - 220f, 24f);
                if (!string.IsNullOrEmpty(it.tag)) Chip(card, it.tag, w - 20f, y);
                Text d = UiKit.Label(card, it.detail, DextraTheme.SizeTag, DextraTheme.Muted, TextAnchor.UpperLeft);
                UiKit.At(d.rectTransform, 46f, y + 26f, w - 66f, 36f);
                y += 66f;
            }
        }

        // ------------------------------------------------------------------ primitives

        static Image Bar(RectTransform parent, float x, float y, float w, float h, Color c)
        {
            var rt = UiKit.NewRect(parent, "Bar");
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = UiSprites.Rounded(Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(w, h) / 2f), 0, 6));
            img.type = Image.Type.Sliced;
            img.color = c;
            img.raycastTarget = false;
            UiKit.At(rt, x, y, w, h);
            return img;
        }

        static void Dot(RectTransform parent, float x, float y, float d, Color c) { Bar(parent, x, y, d, d, c); }

        static void Rule(RectTransform parent, float x, float y, float w) { Bar(parent, x, y, w, 1f, DextraTheme.A(Color.white, DextraTheme.RimAlpha)); }

        /// <summary>A small outlined tag, right edge at rightX.</summary>
        static void Chip(RectTransform parent, string text, float rightX, float y)
        {
            float w = 16f + 8.2f * text.Length;
            var rt = UiKit.NewRect(parent, "Chip");
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = UiSprites.Outline(10, 1);
            img.type = Image.Type.Sliced;
            img.color = DextraTheme.A(Focus, 0.8f);
            img.raycastTarget = false;
            UiKit.At(rt, rightX - w, y, w, 24f);
            Text t = UiKit.Label(rt, text, DextraTheme.SizeTag, Focus, TextAnchor.MiddleCenter);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Stretch(t.rectTransform);
        }

        static string Num(float v) { return Mathf.Approximately(v, Mathf.Round(v)) ? Mathf.RoundToInt(v).ToString(CultureInfo.InvariantCulture) : v.ToString("0.0", CultureInfo.InvariantCulture); }

        static string MinSec(float s) { return DebriefScreen.MinSec(s); }
    }
}
