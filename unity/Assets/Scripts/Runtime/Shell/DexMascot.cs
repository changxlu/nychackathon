using System;
using System.Collections.Generic;
using SurgSim.Core;
using SurgSim.Overlay;
using UnityEngine;
using UnityEngine.UI;

namespace SurgSim.Shell
{
    /// <summary>
    /// Dex, the mascot (demo-shell-spec section 4), on the Dextra.Dex canvas (sortingOrder 25), bottom-left on every
    /// screen: sprite 160x172 at x 24-184, bottom 76; "Hold to ask" (keycap T) 160x44 under him at bottom 24; the
    /// speech bubble (DexBubble) to his right.
    ///
    /// Install(overlay, canvas) sets overlay.ExternalSpeech and overlay.HideMicButton, so hint and caption text come
    /// here through OverlayRenderer.SpeechShown / SpeechCleared and "Hold to ask" replaces the MIC box. Dex only
    /// subscribes to the overlay; the overlay never references Dex. Push-to-talk goes through overlay.SetTalk, the
    /// same path as the MIC box, so talk_start / talk_end telemetry is unchanged. T is read once, by the overlay.
    ///
    /// States: Idle (bob), Listening (Teal ring, "Listening… release to send"), Thinking (dots until the next speech;
    /// after 12 s "No answer yet. Keep going."), Talking (idle/talking sprite swap every 0.18 s for
    /// clamp(0.06 s x chars, 1.5, 6) s). Dimmed to 0.35 while a tool tip is over Dex or the bubble, back 0.5 s after.
    ///
    /// Fixed Unity strings only; every other word comes from C. Dex never shows a number, pass/fail or praise,
    /// except C's own summary line in the instructor view (InstructorPanel), which the student view never opens.
    /// Unity plays no audio (C speaks, AGENTS.md 4.16).
    /// </summary>
    public sealed class DexMascot : MonoBehaviour
    {
        public enum TalkState { Idle, Listening, Thinking, Talking }

        public const string ListeningLine = "Listening… release to send";
        public const string NoAnswerLine = "No answer yet. Keep going.";
        public const string QuizLine = "Quick question.";
        public const string AssessedLine = "Assessed: I can help with controls and safety only.";
        public const string HelpNote = "Counts as help";
        public const string TagDex = "Dex", TagHint = "Hint";

        const string FixedId = "\u0000dex.fixed"; // never a C overlay id
        const float ThinkingTimeout = 12f;
        const float SwapSeconds = 0.18f;
        const float DimDelay = 0.5f;
        const float BobPeriod = 3.6f;

        /// <summary>
        /// Everything Dex can cover, bubble at full height included: x 24-680, bottom 24-324. In
        /// OverlayRenderer.ReservedRects units (canvas reference units, origin bottom-left, +y up). Fixed, so it can be
        /// added to ReservedRects once.
        /// </summary>
        public static readonly Rect Reserved = new Rect(24f, 24f, DexBubble.Left + DexBubble.Width - 24f, DexBubble.MaxHeight);

        OverlayRenderer overlay;
        Canvas canvas;
        CanvasGroup dimGroup;
        RectTransform column, spriteRt;
        Image spriteImage, ringImage;
        Sprite idleSprite, talkingSprite;
        Button askButton;
        DexBubble bubble;

        TalkState state = TalkState.Idle;
        string mode = Ids.ModePractice;
        bool assessedNoted;
        string speechId;          // id whose text the bubble shows (C's overlay id, or FixedId)
        float fixedHideAt = -1f;  // FixedId lines with a duration
        float thinkingSince;
        float talkUntil = -1f;
        float lastTipInside = -10f;
        readonly List<Vector2> tipBuffer = new List<Vector2>(16);

        // ------------------------------------------------------------------ public API

        /// <summary>
        /// Builds Dex under `canvas` (null: a new "Dextra.Dex" canvas at sortingOrder 25) and attaches to the overlay
        /// (may be null: Dex then only shows SayFixed lines and the button does nothing).
        /// </summary>
        public static DexMascot Install(OverlayRenderer overlay, Canvas canvas)
        {
            UiKit.EnsureEventSystem();
            if (canvas == null) canvas = UiKit.NewCanvas("Dextra.Dex", 25);
            var rt = UiKit.NewRect(canvas.transform, "Dex");
            UiKit.Stretch(rt);
            var dex = rt.gameObject.AddComponent<DexMascot>();
            dex.canvas = canvas;
            dex.Build(rt);
            dex.Attach(overlay);
            return dex;
        }

        /// <summary>A fixed Unity line in the bubble (tag e.g. "Dex"), with the talking swap. seconds &lt;= 0: stays
        /// until replaced or closed.</summary>
        public void SayFixed(string tag, string text, float seconds)
        {
            speechId = FixedId;
            fixedHideAt = seconds > 0f ? Time.unscaledTime + seconds : -1f;
            bubble.Show(tag, text);
            StartTalking(text);
        }

        /// <summary>A fixed line with one action button (the Home first-run tip: "Got it"). The button hides the
        /// bubble, then runs onButton.</summary>
        public void ShowTip(string text, string buttonLabel, Action onButton)
        {
            speechId = FixedId;
            fixedHideAt = -1f;
            bubble.Show(TagDex, text, null, buttonLabel, onButton);
            StartTalking(text);
        }

        /// <summary>Hides the bubble now. Sends nothing.</summary>
        public void HideBubble()
        {
            speechId = null;
            fixedHideAt = -1f;
            bubble.Hide();
            if (state == TalkState.Thinking) state = TalkState.Idle;
        }

        /// <summary>"practice" or "assessed" (Ids.ModePractice / Ids.ModeAssessed). Practice adds "Counts as help"
        /// under hints; assessed shows the controls-and-safety line on the first hold.</summary>
        public void SetMode(string newMode)
        {
            string m = newMode == Ids.ModeAssessed ? Ids.ModeAssessed : Ids.ModePractice;
            if (m != mode) assessedNoted = false;
            mode = m;
        }

        /// <summary>Same as <see cref="Reserved"/>: Dex column plus the bubble at full height, ReservedRects units.</summary>
        public Rect ScreenRect { get { return Reserved; } }

        public TalkState State { get { return state; } }
        public DexBubble Bubble { get { return bubble; } }
        public Button AskButton { get { return askButton; } }
        public Canvas Canvas { get { return canvas; } }

        // ------------------------------------------------------------------ build and wiring

        void Build(RectTransform rootRt)
        {
            dimGroup = rootRt.gameObject.AddComponent<CanvasGroup>();

            column = UiKit.NewRect(rootRt, "DexColumn");
            UiKit.Place(column, Vector2.zero, new Vector2(24f, 24f), new Vector2(160f, 224f));

            idleSprite = LoadSprite("Ui/dex_idle");
            talkingSprite = LoadSprite("Ui/dex_talking");
            if (talkingSprite == null) talkingSprite = idleSprite;

            // Listening ring behind Dex: 3 px Teal circle.
            var ringRt = UiKit.NewRect(column, "ListenRing");
            UiKit.Place(ringRt, new Vector2(0.5f, 0f), new Vector2(0f, 46f), new Vector2(176f, 176f));
            ringImage = ringRt.gameObject.AddComponent<Image>();
            ringImage.sprite = UiSprites.Outline(88, 3);
            ringImage.type = Image.Type.Sliced;
            ringImage.color = DextraTheme.Teal;
            ringImage.raycastTarget = false;
            ringImage.enabled = false;

            spriteRt = UiKit.NewRect(column, "DexSprite");
            UiKit.Place(spriteRt, new Vector2(0.5f, 0f), new Vector2(0f, 52f), new Vector2(160f, 172f));
            spriteImage = spriteRt.gameObject.AddComponent<Image>();
            spriteImage.sprite = idleSprite;
            spriteImage.preserveAspect = true;
            spriteImage.raycastTarget = false;
            spriteImage.enabled = idleSprite != null;

            askButton = UiKit.HoldButton(column, "Hold to ask", "T", OnAskHeld);
            UiKit.Place((RectTransform)askButton.transform, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(160f, 44f));

            bubble = DexBubble.Create(rootRt);
            bubble.Closed += OnBubbleClosed;
        }

        void Attach(OverlayRenderer o)
        {
            overlay = o;
            if (overlay == null)
            {
                Debug.LogWarning("[Dex] No OverlayRenderer: speech and Hold to ask are inactive.");
                return;
            }
            overlay.ExternalSpeech = true;
            overlay.HideMicButton = true;
            overlay.SpeechShown += OnSpeechShown;
            overlay.SpeechCleared += OnSpeechCleared;
            overlay.TalkChanged += OnTalkChanged;
        }

        void OnDestroy()
        {
            if (bubble != null) bubble.Closed -= OnBubbleClosed;
            if (overlay == null) return;
            overlay.SpeechShown -= OnSpeechShown;
            overlay.SpeechCleared -= OnSpeechCleared;
            overlay.TalkChanged -= OnTalkChanged;
            overlay.ExternalSpeech = false;
            overlay.HideMicButton = false;
            overlay.SetTalk(false);
        }

        static Sprite LoadSprite(string path)
        {
            // The PNGs have no Sprite import settings, so fall back to the texture and make the sprite here.
            Sprite s = Resources.Load<Sprite>(path);
            if (s != null) return s;
            Texture2D tex = Resources.Load<Texture2D>(path);
            if (tex == null)
            {
                Debug.LogWarning("[Dex] Missing Resources/" + path + ".png; Dex is drawn without a sprite.");
                return null;
            }
            tex.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0f), 100f);
        }

        // ------------------------------------------------------------------ events

        void OnAskHeld(bool down)
        {
            if (overlay != null) overlay.SetTalk(down); // TalkChanged comes back through OnTalkChanged
        }

        void OnTalkChanged(bool talking)
        {
            UiKit.SetPressedLook(askButton, talking);
            if (talking)
            {
                state = TalkState.Listening;
                speechId = null;
                fixedHideAt = -1f;
                string note = null;
                if (mode == Ids.ModeAssessed && !assessedNoted)
                {
                    note = AssessedLine;
                    assessedNoted = true;
                }
                bubble.Show(TagDex, ListeningLine, note);
            }
            else if (state == TalkState.Listening)
            {
                state = TalkState.Thinking;
                thinkingSince = Time.unscaledTime;
                speechId = null;
                bubble.ShowDots(TagDex);
            }
        }

        void OnSpeechShown(string id, string kind, string text, float ttl)
        {
            string tag, body, note = null;
            switch (kind)
            {
                case "quiz": tag = TagDex; body = QuizLine; break; // the card itself is drawn by the overlay
                case "hint": tag = TagHint; body = text; if (mode == Ids.ModePractice) note = HelpNote; break;
                case "caption": tag = TagDex; body = text; break;
                default: return;
            }
            speechId = id;
            fixedHideAt = -1f; // C's ttl_s is tracked by the overlay, which raises SpeechCleared
            bubble.Show(tag, body, note);
            StartTalking(body);
        }

        void OnSpeechCleared(string id)
        {
            if (id == null || id != speechId) return;
            speechId = null;
            bubble.Hide();
            talkUntil = -1f;
        }

        void OnBubbleClosed()
        {
            speechId = null;
            fixedHideAt = -1f;
            talkUntil = -1f;
            if (state == TalkState.Thinking) state = TalkState.Idle;
        }

        void StartTalking(string text)
        {
            int chars = string.IsNullOrEmpty(text) ? 0 : text.Length;
            talkUntil = Time.unscaledTime + Mathf.Clamp(0.06f * chars, 1.5f, 6f);
            if (state != TalkState.Listening) state = TalkState.Talking;
        }

        // ------------------------------------------------------------------ per frame

        void Update()
        {
            float now = Time.unscaledTime;
            bool still = ShellState.ReduceMotion;

            if (fixedHideAt > 0f && now >= fixedHideAt)
            {
                fixedHideAt = -1f;
                if (speechId == FixedId) { speechId = null; bubble.Hide(); }
            }

            if (state == TalkState.Thinking && now - thinkingSince >= ThinkingTimeout)
            {
                state = TalkState.Idle;
                SayFixed(TagDex, NoAnswerLine, 6f);
            }

            // Sprite: swap while talking, else idle.
            bool swapping = talkUntil > now;
            if (!swapping && state == TalkState.Talking) state = TalkState.Idle;
            Sprite want = swapping && ((int)(now / SwapSeconds) & 1) == 1 ? talkingSprite : idleSprite;
            if (spriteImage != null && want != null && spriteImage.sprite != want) spriteImage.sprite = want;

            // Bob while idle or thinking; still under reduce motion.
            Vector3 scale = Vector3.one;
            if (!still && (state == TalkState.Idle || state == TalkState.Thinking))
            {
                float k = 0.5f - 0.5f * Mathf.Cos(now * (2f * Mathf.PI / BobPeriod)); // 0..1
                scale = new Vector3(1f + 0.02f * k, 1f - 0.025f * k, 1f);
            }
            if (spriteRt != null && spriteRt.localScale != scale) spriteRt.localScale = scale;

            // Listening ring: 1 Hz pulse, steady under reduce motion.
            bool listening = state == TalkState.Listening;
            if (ringImage != null)
            {
                if (ringImage.enabled != listening) ringImage.enabled = listening;
                if (listening)
                {
                    float a = still ? 0.9f : 0.55f + 0.45f * (0.5f + 0.5f * Mathf.Sin(now * 2f * Mathf.PI));
                    ringImage.color = DextraTheme.A(DextraTheme.Teal, a);
                }
            }

            UpdateDim(now);
        }

        void UpdateDim(float now)
        {
            if (dimGroup == null) return;
            if (overlay != null && overlay.ToolTipScreenPoints(tipBuffer) > 0)
            {
                for (int i = 0; i < tipBuffer.Count; i++)
                {
                    Vector2 p = tipBuffer[i];
                    if (RectTransformUtility.RectangleContainsScreenPoint(column, p, null) ||
                        (bubble.Visible && RectTransformUtility.RectangleContainsScreenPoint(bubble.Panel, p, null)))
                    {
                        lastTipInside = now;
                        break;
                    }
                }
            }
            float target = now - lastTipInside < DimDelay ? DextraTheme.DimmedAlpha : 1f;
            float step = Time.unscaledDeltaTime / DextraTheme.ExitSeconds;
            dimGroup.alpha = Mathf.MoveTowards(dimGroup.alpha, target, step); // stays clickable while dimmed
        }
    }
}
