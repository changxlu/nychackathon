using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace SurgSim.Shell
{
    /// <summary>
    /// Dex's speech bubble (demo-shell-spec section 4). Glass radius 16, left x 200, bottom 24, width 480, height
    /// grows upward to at most 300. A 16 px rotated-square tail on the left edge points at Dex. Inside: padding 24,
    /// a Peach 14 kind tag, Ink 22 body (clipped with "…" past the height cap), an optional Muted 16 note, an
    /// optional action button ("Got it"), and a 44x44 close "×" top-right that hides it locally and sends nothing.
    ///
    /// Built by DexMascot; position is in canvas reference units from the bottom-left of a 1920x1080 scaler canvas.
    /// Hidden means alpha 0 and no raycasts; the object stays active.
    /// </summary>
    public sealed class DexBubble : MonoBehaviour
    {
        public const float Left = 200f, Bottom = 24f, Width = 480f, MaxHeight = 300f, MinHeight = 88f, Pad = 24f;
        const float TagH = 18f, CloseSize = 44f, NoteH = 22f, ActionW = 140f, ActionH = 44f;
        const float MouthY = 129f; // Dex's mouth, bubble-local units from the bubble's bottom (sprite bottom 76, height 172)
        const string Ellipsis = "…";

        RectTransform root, panel, tail;
        CanvasGroup group;
        Text tagText, bodyText, noteText;
        Button closeButton, actionButton;
        Action onAction;
        Coroutine anim;
        bool shown, dots;
        float dotsStart;
        int dotsShown = -1;

        /// <summary>True while the bubble is showing (or entering).</summary>
        public bool Visible { get { return shown; } }

        /// <summary>The glass panel (for hit tests such as "is a tool tip over the bubble").</summary>
        public RectTransform Panel { get { return panel; } }

        /// <summary>Raised when the learner presses "×". Nothing is sent anywhere.</summary>
        public event Action Closed;

        public static DexBubble Create(Transform parent)
        {
            var rt = UiKit.NewRect(parent, "DexBubble");
            var b = rt.gameObject.AddComponent<DexBubble>();
            b.Build(rt);
            return b;
        }

        void Build(RectTransform rt)
        {
            root = rt;
            UiKit.Place(root, Vector2.zero, new Vector2(Left, Bottom), new Vector2(Width, MinHeight));
            group = root.gameObject.AddComponent<CanvasGroup>();

            // Tail first so the panel draws over its inner half.
            tail = UiKit.Glass(root, "Tail", 2, DextraTheme.FillBar, false);
            tail.anchorMin = tail.anchorMax = Vector2.zero;
            tail.pivot = new Vector2(0.5f, 0.5f);
            tail.sizeDelta = new Vector2(16f, 16f);
            tail.localRotation = Quaternion.Euler(0f, 0f, 45f);
            var tp = UiKit.Parts(tail);
            if (tp != null)
            {
                if (tp.Sheen != null) tp.Sheen.enabled = false;
                if (tp.TopLine != null) tp.TopLine.enabled = false;
            }

            panel = UiKit.Glass(root, "Panel", DextraTheme.RadiusCard, DextraTheme.FillBar, true);
            UiKit.Stretch(panel);

            tagText = UiKit.Label(panel, "", DextraTheme.SizeTag, DextraTheme.Peach, TextAnchor.MiddleLeft);
            tagText.fontStyle = FontStyle.Bold;
            tagText.horizontalOverflow = HorizontalWrapMode.Overflow;

            bodyText = UiKit.Label(panel, "", DextraTheme.SizeBody, DextraTheme.Ink, TextAnchor.UpperLeft);
            bodyText.verticalOverflow = VerticalWrapMode.Truncate;

            noteText = UiKit.Label(panel, "", DextraTheme.SizeSmall, DextraTheme.Muted, TextAnchor.MiddleLeft);

            closeButton = UiKit.Button(panel, "×", null, UiKit.Style.Text, OnClose);
            var cl = UiKit.LabelOf(closeButton);
            if (cl != null) { cl.resizeTextMaxSize = 28; cl.fontSize = 28; }
            UiKit.Place((RectTransform)closeButton.transform, new Vector2(1f, 1f), new Vector2(-4f, -4f), new Vector2(CloseSize, CloseSize));

            actionButton = UiKit.Button(panel, "OK", null, UiKit.Style.Secondary, OnAction);
            actionButton.gameObject.SetActive(false);

            SetShownState(false);
            group.alpha = 0f;
        }

        // ------------------------------------------------------------------ public

        /// <summary>
        /// Shows text now, replacing whatever is showing (no transition when already visible). tag is the Peach kind
        /// tag ("Hint", "Dex", ...). note is an optional Muted line under the body. actionLabel/action add a button
        /// that hides the bubble and then runs action.
        /// </summary>
        public void Show(string tag, string body, string note = null, string actionLabel = null, Action action = null)
        {
            dots = false;
            dotsShown = -1;
            tagText.text = tag ?? "";
            noteText.text = note ?? "";
            onAction = action;
            bool hasAction = !string.IsNullOrEmpty(actionLabel);
            actionButton.gameObject.SetActive(hasAction);
            if (hasAction) UiKit.SetLabel(actionButton, actionLabel);
            Layout(body ?? "");
            Appear();
        }

        /// <summary>The thinking state: three animated dots (static under reduce motion).</summary>
        public void ShowDots(string tag)
        {
            Show(tag, "· · ·");
            dots = true;
            dotsStart = Time.unscaledTime;
        }

        /// <summary>Hides with the exit fade. Sends nothing.</summary>
        public void Hide()
        {
            dots = false;
            onAction = null;
            if (!shown) return;
            SetShownState(false);
            Run(Disappear());
        }

        // ------------------------------------------------------------------ internals

        void Update()
        {
            if (!dots || !shown) return;
            int n = ShellState.ReduceMotion ? 3 : 1 + (int)((Time.unscaledTime - dotsStart) / 0.4f) % 3;
            if (n == dotsShown) return;
            dotsShown = n;
            bodyText.text = n == 1 ? "·" : n == 2 ? "· ·" : "· · ·";
        }

        void Appear()
        {
            bool wasShown = shown;
            SetShownState(true);
            if (wasShown && anim == null) { group.alpha = 1f; return; } // replace instantly
            Run(UiKit.Enter(root, group));
        }

        IEnumerator Disappear()
        {
            yield return UiKit.Exit(root, group);
            root.localScale = Vector3.one;
            anim = null;
        }

        void Run(IEnumerator routine)
        {
            if (anim != null) StopCoroutine(anim);
            anim = null;
            if (!isActiveAndEnabled)
            {
                group.alpha = shown ? 1f : 0f;
                root.localScale = Vector3.one;
                return;
            }
            anim = StartCoroutine(Wrap(routine));
        }

        IEnumerator Wrap(IEnumerator routine)
        {
            yield return routine;
            anim = null;
        }

        void SetShownState(bool on)
        {
            shown = on;
            group.blocksRaycasts = on;
            group.interactable = on;
        }

        void OnClose()
        {
            Hide();
            var h = Closed;
            if (h != null) h();
        }

        void OnAction()
        {
            Action a = onAction;
            Hide();
            if (a != null) a();
        }

        /// <summary>Places tag, body, note and action top-down and sizes the bubble; clips the body to MaxHeight.</summary>
        void Layout(string body)
        {
            float inner = Width - 2f * Pad;
            float y = Pad;
            TopLeft(tagText.rectTransform, Pad, y, inner - CloseSize, TagH);
            y += TagH + 8f;

            bool hasNote = !string.IsNullOrEmpty(noteText.text);
            bool hasAction = actionButton.gameObject.activeSelf;
            float extras = (hasNote ? 8f + NoteH : 0f) + (hasAction ? 12f + ActionH : 0f) + Pad;
            float maxBody = Mathf.Max(TextLine(), MaxHeight - y - extras);

            string shownBody = body;
            float bodyH = PreferredHeight(bodyText, shownBody, inner);
            if (bodyH > maxBody)
            {
                shownBody = Clip(body, inner, maxBody);
                bodyH = maxBody;
            }
            bodyText.text = shownBody;
            bodyH = Mathf.Max(bodyH, TextLine());
            TopLeft(bodyText.rectTransform, Pad, y, inner, bodyH);
            y += bodyH;

            noteText.gameObject.SetActive(hasNote);
            if (hasNote)
            {
                y += 8f;
                TopLeft(noteText.rectTransform, Pad, y, inner, NoteH);
                y += NoteH;
            }
            if (hasAction)
            {
                y += 12f;
                TopLeft((RectTransform)actionButton.transform, Pad, y, ActionW, ActionH);
                y += ActionH;
            }
            y += Pad;

            float height = Mathf.Clamp(y, MinHeight, MaxHeight);
            root.sizeDelta = new Vector2(Width, height);
            tail.anchoredPosition = new Vector2(0f, Mathf.Clamp(MouthY, 20f, height - 20f));
        }

        float TextLine() { return bodyText.fontSize * 1.3f; }

        string Clip(string body, float width, float maxH)
        {
            int lo = 0, hi = body.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (PreferredHeight(bodyText, body.Substring(0, mid).TrimEnd() + Ellipsis, width) <= maxH) lo = mid;
                else hi = mid - 1;
            }
            return body.Substring(0, lo).TrimEnd() + Ellipsis;
        }

        static float PreferredHeight(Text t, string s, float width)
        {
            if (t == null || t.font == null || string.IsNullOrEmpty(s)) return 0f;
            var settings = t.GetGenerationSettings(new Vector2(width, 0f));
            float ppu = t.pixelsPerUnit > 0.01f ? t.pixelsPerUnit : 1f;
            return t.cachedTextGeneratorForLayout.GetPreferredHeight(s, settings) / ppu;
        }

        static void TopLeft(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }
    }
}
