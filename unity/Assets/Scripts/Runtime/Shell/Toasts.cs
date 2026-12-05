using System.Collections;
using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SurgSim.Shell
{
    /// <summary>
    /// Fact toasts under the top bar (spec section 3.2): top-centre, y 84, at most 520 wide, glass with a Peach rim,
    /// 2.5 s, one at a time (a new one replaces the old). Driven by TelemetryHub.EventLogged:
    ///   critical_contact:&lt;id&gt; "Critical structure: &lt;id with spaces&gt;"
    ///   clip_placed:&lt;id&gt;      "Clip placed: &lt;id&gt;"
    ///   cut:&lt;id&gt;              "Divided: &lt;id&gt;"
    ///   drop                    "Peg dropped"
    ///   step_complete:&lt;s&gt;     no toast (TaskHud's rail pulses)
    /// Facts only, no numbers.
    ///
    /// The same listener records, per session id, the steps reached (step_complete) and the critical structures
    /// touched (critical_contact, deduplicated, in first-touch order). DebriefScreen reads them with
    /// StepsReached(sessionId) and Touched(sessionId). Nothing here writes telemetry.
    /// </summary>
    public class Toasts : MonoBehaviour
    {
        public const float ShowSeconds = 2.5f;
        public const float MaxWidth = 520f;
        public const float Height = 48f;
        public const float TopY = 84f;

        public static Toasts Instance { get; private set; }

        class SessionFacts
        {
            public readonly List<string> Steps = new List<string>();
            public readonly List<string> Touched = new List<string>();
        }

        readonly Dictionary<string, SessionFacts> _facts = new Dictionary<string, SessionFacts>();
        TelemetryHub _hub;
        RectTransform _root;
        CanvasGroup _group;
        Text _text;
        Coroutine _run;

        /// <summary>Hide toasts without unsubscribing (facts are still recorded). For replay or modals.</summary>
        public bool Suppressed;

        /// <summary>Builds the toast under parent (normally the Dextra.Hud canvas) and starts listening.</summary>
        public static Toasts Install(Transform parent)
        {
            var go = new GameObject("Dextra.Toasts", typeof(RectTransform));
            go.layer = UiKit.UiLayer;
            go.transform.SetParent(parent, false);
            UiKit.Stretch((RectTransform)go.transform);
            return go.AddComponent<Toasts>();
        }

        void Awake()
        {
            Instance = this;
            _root = UiKit.Glass(transform, "Toast", DextraTheme.RadiusCard);
            UiKit.Place(_root, new Vector2(0.5f, 1f), new Vector2(0f, -TopY), new Vector2(MaxWidth, Height));
            var parts = UiKit.Parts(_root);
            if (parts != null && parts.Rim != null)
            {
                parts.Rim.sprite = UiSprites.Outline(DextraTheme.RadiusCard, 1);
                parts.Rim.color = DextraTheme.A(DextraTheme.Peach, 0.8f);
            }
            _group = _root.gameObject.AddComponent<CanvasGroup>();
            _group.alpha = 0f;
            _group.blocksRaycasts = false; // a toast never steals a click
            _group.interactable = false;
            _text = UiKit.Label(_root, "", DextraTheme.SizeSecondary, DextraTheme.Ink, TextAnchor.MiddleCenter);
            _text.horizontalOverflow = HorizontalWrapMode.Wrap;
            var trt = _text.rectTransform;
            UiKit.Stretch(trt);
            trt.offsetMin = new Vector2(24f, 0f);
            trt.offsetMax = new Vector2(-24f, 0f);
            _root.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            Unsubscribe();
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            // The hub may be created after the shell, or replaced; keep exactly one subscription.
            TelemetryHub hub = TelemetryHub.Instance;
            if (hub != _hub)
            {
                Unsubscribe();
                _hub = hub;
                if (_hub != null) _hub.EventLogged += OnEvent;
            }
        }

        void Unsubscribe()
        {
            if (_hub != null) _hub.EventLogged -= OnEvent;
            _hub = null;
        }

        // ------------------------------------------------------------------ facts for the debrief

        /// <summary>Steps with a step_complete line in that session, in the order they were written.</summary>
        public IList<string> StepsReached(string sessionId)
        {
            SessionFacts f;
            return sessionId != null && _facts.TryGetValue(sessionId, out f) ? (IList<string>)f.Steps.AsReadOnly() : new string[0];
        }

        /// <summary>Critical structure ids touched in that session, deduplicated, first touch first.</summary>
        public IList<string> Touched(string sessionId)
        {
            SessionFacts f;
            return sessionId != null && _facts.TryGetValue(sessionId, out f) ? (IList<string>)f.Touched.AsReadOnly() : new string[0];
        }

        // ------------------------------------------------------------------ events

        void OnEvent(string line)
        {
            string evt = EventName(line);
            if (string.IsNullOrEmpty(evt)) return;

            string session = _hub != null ? _hub.SessionId : null;
            SessionFacts facts = null;
            if (session != null && !_facts.TryGetValue(session, out facts))
            {
                facts = new SessionFacts();
                _facts[session] = facts;
            }

            string id;
            if (Strip(evt, Ids.StepCompletePrefix, out id))
            {
                if (facts != null && !facts.Steps.Contains(id)) facts.Steps.Add(id);
                return; // the rail pulses instead
            }
            if (Strip(evt, Ids.CriticalContactPrefix, out id))
            {
                if (facts != null && !facts.Touched.Contains(id)) facts.Touched.Add(id);
                Show("Critical structure: " + StepText.Humanize(id));
                return;
            }
            if (Strip(evt, Ids.ClipPlacedPrefix, out id)) { Show("Clip placed: " + StepText.Humanize(id)); return; }
            if (Strip(evt, Ids.CutPrefix, out id)) { Show("Divided: " + StepText.Humanize(id)); return; }
            if (evt == Ids.Drop) Show("Peg dropped");
        }

        static bool Strip(string evt, string prefix, out string rest)
        {
            rest = null;
            if (!evt.StartsWith(prefix, System.StringComparison.Ordinal) || evt.Length <= prefix.Length) return false;
            rest = evt.Substring(prefix.Length);
            return true;
        }

        /// <summary>EventLogged carries the event name; a whole JSON line is also accepted (its "event" field).</summary>
        static string EventName(string line)
        {
            if (string.IsNullOrEmpty(line)) return null;
            string s = line.Trim();
            if (!s.StartsWith("{", System.StringComparison.Ordinal)) return s;
            object v;
            string err;
            if (!SurgSim.Feedback.MiniJson.TryParse(s, out v, out err)) return null;
            return SurgSim.Feedback.MiniJson.GetString(SurgSim.Feedback.MiniJson.AsObject(v), "event");
        }

        // ------------------------------------------------------------------ display

        /// <summary>Shows one toast now, replacing any toast on screen. Fixed fact text only.</summary>
        public void Show(string text)
        {
            if (Suppressed || string.IsNullOrEmpty(text) || _root == null) return;
            _text.text = text;
            float w = Mathf.Min(MaxWidth, _text.preferredWidth + 48f + 2f);
            _root.sizeDelta = new Vector2(Mathf.Max(160f, w), Height);
            if (_run != null) StopCoroutine(_run);
            _root.gameObject.SetActive(true);
            _run = StartCoroutine(Run());
        }

        /// <summary>Hides the current toast at once.</summary>
        public void Clear()
        {
            if (_run != null) StopCoroutine(_run);
            _run = null;
            if (_group != null) _group.alpha = 0f;
            if (_root != null) _root.gameObject.SetActive(false);
        }

        IEnumerator Run()
        {
            _group.alpha = 0f;
            yield return UiKit.Enter(_root, _group);
            float until = Time.unscaledTime + ShowSeconds - DextraTheme.EnterSeconds;
            while (Time.unscaledTime < until)
            {
                if (Suppressed) break;
                yield return null;
            }
            yield return UiKit.Exit(_root, _group);
            _root.gameObject.SetActive(false);
            _run = null;
        }
    }
}
