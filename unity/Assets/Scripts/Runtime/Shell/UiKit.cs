using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SurgSim.Shell
{
    /// <summary>
    /// Dextra glass UI kit: uGUI built from code (spec sections 2 and 12). Every shell screen builds on this.
    ///
    /// COORDINATES. Canvases from NewCanvas use CanvasScaler ScaleWithScreenSize 1920x1080, match 0.5, so every
    /// number is in the spec's reference pixels. At(rt, x, y, w, h) takes the spec's top-left coordinates
    /// directly (x from the left, y from the top). Place(rt, anchorPivot, offset, size) is OverlayRenderer.Corner:
    /// anchor, pivot and position in Unity's convention (+y is up, so "bottom 24" is offset y = +24 with
    /// anchorPivot (x, 0)). Stretch(rt) fills the parent.
    ///
    /// RAYCASTS. Text never takes raycasts. Glass fills, buttons, toggles, segmented controls and Scrim do,
    /// so EventSystem.IsPointerOverGameObject() is true over them and DesktopInput.PointerOverUi() gates clicks.
    ///
    /// API (all static):
    ///   EnsureEventSystem()                          reuse the scene's EventSystem, else create one (StandaloneInputModule)
    ///   NewCanvas(name, sortingOrder) : Canvas       ScreenSpaceOverlay, scaler as above, GraphicRaycaster, UI layer 5
    ///   NewRect(parent, name) : RectTransform        empty UI-layer rect
    ///   Glass(parent, name, radius, alpha, shadow, tint) : RectTransform
    ///                                                root with children Shadow, Fill, Sheen, Rim, TopLine in that order.
    ///                                                Add content as children of the returned root; it draws on top.
    ///                                                Parts(glass) gives those Images (e.g. hide Rim for the top bar).
    ///   Scrim(parent, alpha) : Image                 full-screen BgDeep, takes raycasts (modals)
    ///   Label(parent, text, size, color, align, serif) : Text   wrapped, no rich text, no raycast
    ///   Keycap(parent, key, color) : RectTransform   14 px bold key in a 1 px radius-4 box; KeycapWidth(key)
    ///   Rule(parent, vertical) : RectTransform       1 px divider for layout groups
    ///   Button(parent, label, keycap, style, onClick) : Button
    ///       Style.Primary   solid Teal, BgDeep text (Start, Retry, Resume only)
    ///       Style.Secondary 2 px Teal outline, Teal text
    ///       Style.Ghost     white 0.06 fill, Ink text; hover 0.12 + Teal rim 0.6; pressed 0.20
    ///       Style.Text      no fill, Muted text, Teal on hover
    ///     Hover, pressed (scale 0.98 for 80 ms), selected (2 px Teal ring + white 0.16), disabled (alpha 0.35, no
    ///     hover, optional tooltip) and keyboard focus (2 px Teal ring offset 2) are drawn by the kit.
    ///     A button sized at least 64 high and under 150 wide stacks its keycap under the label (dock tools).
    ///     Default size 160x56 with a LayoutElement (min 44x44, preferred height 56). keycap may be null.
    ///   HoldButton(parent, label, keycap, onHold) : Button   onHold(true) on pointer down, onHold(false) on up,
    ///                                                exit, disable or disable-while-held. Secondary look.
    ///   SetSelected(b, on) / IsSelected(b)           selected/held-tool look
    ///   SetDisabled(b, off, tooltip)                 not interactable, alpha 0.35, tooltip on hover if given
    ///   SetPressedLook(b, down)                      pressed look driven by a key (e.g. T held for Hold to ask)
    ///   SetLabel(b, text) / LabelOf(b)               change the caption (e.g. "Loading…")
    ///   Segmented(parent, options, selected, onPick) : RectTransform   selected segment is Teal-filled
    ///     SetSegment(seg, index, notify) / GetSegment(seg)
    ///   Toggle(parent, label, on, onChange) : RectTransform   label left, switch right, whole row clickable
    ///     SetToggle(toggle, on, notify) / GetToggle(toggle)
    ///   InlineConfirm(b, question, yes, no, onYes)   call from b's onClick: b shows "question [yes] [no]" now, drawn
    ///                                                above neighbours and at least as wide as needed. Yes runs onYes,
    ///                                                No or 5 s closes it. While any is open ShellState.BlockWorldInput
    ///                                                reads true. Calling again while open does nothing.
    ///     IsConfirming(b), CancelConfirm(b)
    ///   Focus(b), EnableKeyboardNav(buttons)         buttons start with navigation None and drop selection after a
    ///                                                click, so Space and Enter keep reaching the scene. Modals call
    ///                                                EnableKeyboardNav + Focus to allow arrow/Enter navigation.
    ///   Place, At, Stretch, Prefer(rt, w, h), Stack(rt, vertical, spacing, padding)
    ///   Fade(group, to, dur) / Enter(rt, group) / Exit(rt, group) : IEnumerator   unscaled time, ease-out cubic,
    ///                                                respect ShellState.ReduceMotion. Run with StartCoroutine.
    /// </summary>
    public static class UiKit
    {
        public const int UiLayer = 5;
        public const float ConfirmTimeoutSeconds = 5f;

        public enum Style { Primary, Secondary, Ghost, Text }

        // ------------------------------------------------------------------ canvas and event system

        /// <summary>Reuses EventSystem.current (or any in the scene); creates one with StandaloneInputModule only if none exists.</summary>
        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() != null) return;
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
#if ENABLE_LEGACY_INPUT_MANAGER
            es.AddComponent<StandaloneInputModule>();
#else
            Debug.LogWarning("[Shell] Legacy Input Manager is disabled; shell buttons need Active Input Handling = Both or Old.");
#endif
        }

        /// <summary>Screen-space overlay canvas, 1920x1080 reference, match 0.5, with a GraphicRaycaster. Ensures an EventSystem.</summary>
        public static Canvas NewCanvas(string name, int sortingOrder)
        {
            EnsureEventSystem();
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = UiLayer;
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            canvas.pixelPerfect = false;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            scaler.referencePixelsPerUnit = 100f;
            go.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        public static RectTransform NewRect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = UiLayer;
            if (parent != null) go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        static Image NewImage(Transform parent, string name, Sprite sprite, Color color, bool raycast)
        {
            var rt = NewRect(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.type = sprite != null && sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        // ------------------------------------------------------------------ glass

        /// <summary>
        /// A glass panel: Shadow (black 0.35, 24 px larger, offset (0,-8)), Fill (tint or Bg at alpha, takes raycasts),
        /// Sheen (white 0.07 over the top 45%), Rim (1 px white 0.14) and TopLine (1 px white 0.24). Returns the root;
        /// size it with Place/At/Stretch and add content as its children.
        /// </summary>
        public static RectTransform Glass(Transform parent, string name, float radius, float alpha = DextraTheme.FillBar,
            bool shadow = true, Color? tint = null)
        {
            int r = Mathf.Clamp(Mathf.RoundToInt(radius), 0, UiSprites.MaxRadius);
            var root = NewRect(parent, name);
            var parts = root.gameObject.AddComponent<GlassParts>();
            parts.Radius = r;

            if (shadow)
            {
                parts.Shadow = NewImage(root, "Shadow", UiSprites.Shadow(), DextraTheme.A(Color.black, DextraTheme.ShadowAlpha), false);
                var srt = parts.Shadow.rectTransform;
                Stretch(srt);
                srt.offsetMin = new Vector2(-24f, -24f - 8f);
                srt.offsetMax = new Vector2(24f, 24f - 8f);
            }

            Color fill = tint.HasValue ? tint.Value : DextraTheme.Bg;
            fill.a = alpha;
            parts.Fill = NewImage(root, "Fill", UiSprites.Rounded(r), fill, true);
            Stretch(parts.Fill.rectTransform);

            parts.Sheen = NewImage(root, "Sheen", UiSprites.Sheen(r), DextraTheme.A(Color.white, DextraTheme.SheenAlpha), false);
            var sh = parts.Sheen.rectTransform;
            sh.anchorMin = new Vector2(0f, 0.55f);
            sh.anchorMax = Vector2.one;
            sh.offsetMin = sh.offsetMax = Vector2.zero;

            parts.Rim = NewImage(root, "Rim", UiSprites.Outline(r, 1), DextraTheme.A(Color.white, DextraTheme.RimAlpha), false);
            Stretch(parts.Rim.rectTransform);

            parts.TopLine = NewImage(root, "TopLine", UiSprites.White(), DextraTheme.A(Color.white, DextraTheme.TopLineAlpha), false);
            var tl = parts.TopLine.rectTransform;
            tl.anchorMin = new Vector2(0f, 1f);
            tl.anchorMax = new Vector2(1f, 1f);
            tl.pivot = new Vector2(0.5f, 1f);
            tl.offsetMin = new Vector2(r, -1f);
            tl.offsetMax = new Vector2(-r, 0f);

            // Layers are decoration: a layout group on the root must not arrange them.
            foreach (var img in new[] { parts.Shadow, parts.Fill, parts.Sheen, parts.Rim, parts.TopLine })
                if (img != null) img.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            return root;
        }

        /// <summary>The layer Images of a Glass root, or null if it is not one.</summary>
        public static GlassParts Parts(RectTransform glass) { return glass != null ? glass.GetComponent<GlassParts>() : null; }

        /// <summary>Full-screen BgDeep scrim that takes raycasts. Put it first under a modal canvas.</summary>
        public static Image Scrim(Transform parent, float alpha)
        {
            var img = NewImage(parent, "Scrim", UiSprites.White(), DextraTheme.A(DextraTheme.BgDeep, alpha), true);
            Stretch(img.rectTransform);
            return img;
        }

        // ------------------------------------------------------------------ text

        /// <summary>Wrapped, literal (no rich text), no raycast. serif = screen titles only.</summary>
        public static Text Label(Transform parent, string text, int size, Color color, TextAnchor align = TextAnchor.MiddleLeft,
            bool serif = false)
        {
            var rt = NewRect(parent, "Text");
            var t = rt.gameObject.AddComponent<Text>();
            t.font = serif ? DextraTheme.Serif : DextraTheme.Sans;
            t.text = text ?? "";
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.supportRichText = false;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        public static float KeycapWidth(string key)
        {
            if (string.IsNullOrEmpty(key)) return 0f;
            return Mathf.Max(24f, 12f + 9f * key.Length);
        }

        /// <summary>A keycap: 14 px bold key text in a 1 px outline box (radius 4), 24 high. Muted unless color is given.</summary>
        public static RectTransform Keycap(Transform parent, string key, Color? color = null)
        {
            Color c = color.HasValue ? color.Value : DextraTheme.Muted;
            var box = NewImage(parent, "Keycap", UiSprites.Outline(DextraTheme.RadiusKeycap, 1), c, false);
            var rt = box.rectTransform;
            rt.sizeDelta = new Vector2(KeycapWidth(key), 24f);
            var t = Label(rt, key, DextraTheme.SizeTag, c, TextAnchor.MiddleCenter);
            t.fontStyle = FontStyle.Bold;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            Stretch(t.rectTransform);
            return rt;
        }

        /// <summary>A 1 px divider (white 0.14) for a layout group: vertical = a vertical line in a row.</summary>
        public static RectTransform Rule(Transform parent, bool vertical)
        {
            var img = NewImage(parent, "Rule", UiSprites.White(), DextraTheme.A(Color.white, DextraTheme.RimAlpha), false);
            var le = img.gameObject.AddComponent<LayoutElement>();
            if (vertical) { le.preferredWidth = 1f; le.minWidth = 1f; le.flexibleHeight = 1f; img.rectTransform.sizeDelta = new Vector2(1f, 40f); }
            else { le.preferredHeight = 1f; le.minHeight = 1f; le.flexibleWidth = 1f; img.rectTransform.sizeDelta = new Vector2(40f, 1f); }
            return img.rectTransform;
        }

        // ------------------------------------------------------------------ buttons

        /// <summary>A button in one of the four styles. keycap may be null. onClick may be null.</summary>
        public static Button Button(Transform parent, string label, string keycap, Style style, Action onClick)
        {
            var b = BuildButton(parent, label, keycap, style, false);
            if (onClick != null) b.onClick.AddListener(() => onClick());
            return b;
        }

        /// <summary>Press-and-hold button (Hold to ask). onHold(true) on pointer down, onHold(false) on up, exit or disable.</summary>
        public static Button HoldButton(Transform parent, string label, string keycap, Action<bool> onHold)
        {
            var b = BuildButton(parent, label, keycap, Style.Secondary, false);
            b.GetComponent<ShellButtonFx>().onHold = onHold;
            return b;
        }

        public static void SetSelected(Button b, bool on)
        {
            var fx = Fx(b);
            if (fx != null) fx.SetSelected(on);
        }

        public static bool IsSelected(Button b)
        {
            var fx = Fx(b);
            return fx != null && fx.IsSelected;
        }

        /// <summary>off = true disables the button (alpha 0.35, no hover, not clickable); tooltip shows on hover while disabled.</summary>
        public static void SetDisabled(Button b, bool off, string tooltip = null)
        {
            if (b == null) return;
            var fx = Fx(b);
            if (fx != null) fx.SetDisabled(off, tooltip);
            else b.interactable = !off;
        }

        /// <summary>Show the pressed look while a key does the button's job (e.g. T held for Hold to ask). Sends nothing.</summary>
        public static void SetPressedLook(Button b, bool down)
        {
            var fx = Fx(b);
            if (fx != null) fx.SetPressedLook(down);
        }

        public static void SetLabel(Button b, string text)
        {
            var t = LabelOf(b);
            if (t != null) t.text = text ?? "";
        }

        public static Text LabelOf(Button b)
        {
            var fx = Fx(b);
            if (fx != null) return fx.label;
            return b != null ? b.GetComponentInChildren<Text>(true) : null;
        }

        /// <summary>Select b as keyboard focus; the focus ring shows.</summary>
        public static void Focus(Button b)
        {
            if (b == null || EventSystem.current == null) return;
            EventSystem.current.SetSelectedGameObject(null);
            EventSystem.current.SetSelectedGameObject(b.gameObject);
        }

        /// <summary>Turn on automatic arrow-key navigation for these buttons (modals only).</summary>
        public static void EnableKeyboardNav(params Button[] buttons)
        {
            if (buttons == null) return;
            foreach (var b in buttons)
            {
                if (b == null) continue;
                var nav = b.navigation;
                nav.mode = Navigation.Mode.Automatic;
                b.navigation = nav;
                var fx = Fx(b);
                if (fx != null) fx.keyboardNav = true;
            }
        }

        static ShellButtonFx Fx(Button b) { return b != null ? b.GetComponent<ShellButtonFx>() : null; }

        internal static Button BuildButton(Transform parent, string label, string keycap, Style style, bool segment)
        {
            var bg = NewImage(parent, "Button_" + (label ?? ""), UiSprites.Rounded(DextraTheme.RadiusButton), Color.clear, true);
            var go = bg.gameObject;
            var rt = bg.rectTransform;
            rt.sizeDelta = new Vector2(160f, 56f);

            var le = go.AddComponent<LayoutElement>();
            le.minWidth = 44f;
            le.minHeight = 44f;
            le.preferredHeight = 56f;

            var group = go.AddComponent<CanvasGroup>();
            var button = go.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.targetGraphic = bg;
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None;
            button.navigation = nav;

            var fx = go.AddComponent<ShellButtonFx>();
            fx.style = style;
            fx.segment = segment;
            fx.button = button;
            fx.fill = bg;
            fx.group = group;

            fx.ring = NewImage(rt, "Ring", UiSprites.Outline(DextraTheme.RadiusButton, 2), Color.clear, false);
            Stretch(fx.ring.rectTransform);

            fx.focus = NewImage(rt, "Focus", UiSprites.Outline(DextraTheme.RadiusButton + 4, 2), DextraTheme.Teal, false);
            Stretch(fx.focus.rectTransform);
            fx.focus.rectTransform.offsetMin = new Vector2(-4f, -4f); // 2 px ring, 2 px offset
            fx.focus.rectTransform.offsetMax = new Vector2(4f, 4f);
            fx.focus.enabled = false;

            int size = style == Style.Text ? DextraTheme.SizeSecondary : DextraTheme.SizeButton;
            fx.label = Label(rt, label, size, DextraTheme.Ink, TextAnchor.MiddleCenter);
            fx.label.resizeTextForBestFit = true;
            fx.label.resizeTextMinSize = DextraTheme.SizeTag;
            fx.label.resizeTextMaxSize = size;
            fx.label.verticalOverflow = VerticalWrapMode.Truncate;
            Stretch(fx.label.rectTransform);

            if (!string.IsNullOrEmpty(keycap))
            {
                fx.keycap = Keycap(rt, keycap);
                fx.keycapBox = fx.keycap.GetComponent<Image>();
                fx.keycapText = fx.keycap.GetComponentInChildren<Text>();
            }

            button.onClick.AddListener(fx.AfterClick);
            fx.Relayout();
            fx.Refresh();
            return button;
        }

        // ------------------------------------------------------------------ segmented and toggle

        /// <summary>Segmented control (e.g. "Practice | Assessed"). The selected segment is Teal-filled with BgDeep text.
        /// onPick runs on a click that changes the selection. Default size 320x52.</summary>
        public static RectTransform Segmented(Transform parent, string[] options, int selected, Action<int> onPick)
        {
            var bg = NewImage(parent, "Segmented", UiSprites.Rounded(DextraTheme.RadiusButton), DextraTheme.A(Color.white, 0.06f), true);
            var rt = bg.rectTransform;
            rt.sizeDelta = new Vector2(320f, 52f);
            var rim = NewImage(rt, "Rim", UiSprites.Outline(DextraTheme.RadiusButton, 1), DextraTheme.A(Color.white, DextraTheme.RimAlpha), false);
            Stretch(rim.rectTransform);
            rim.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

            var le = rt.gameObject.AddComponent<LayoutElement>();
            le.minHeight = 44f;
            le.preferredHeight = 52f;

            var row = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(4, 4, 4, 4);
            row.spacing = 4f;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = true;

            var seg = rt.gameObject.AddComponent<ShellSegmented>();
            int n = options != null ? options.Length : 0;
            seg.items = new Button[n];
            seg.onPick = onPick;
            for (int i = 0; i < n; i++)
            {
                var b = BuildButton(rt, options[i], null, Style.Ghost, true);
                var ble = b.GetComponent<LayoutElement>();
                ble.flexibleWidth = 1f;
                ble.minWidth = ble.preferredWidth = 0f; // equal halves, whatever the label lengths
                ble.minHeight = 36f;
                Text segLabel = LabelOf(b);
                if (segLabel != null) segLabel.horizontalOverflow = HorizontalWrapMode.Overflow; // "Right E" wrapped in the 160 px dock switch
                int index = i;
                b.onClick.AddListener(() => seg.Set(index, true));
                seg.items[i] = b;
            }
            seg.Set(Mathf.Clamp(selected, 0, Mathf.Max(0, n - 1)), false);
            return rt;
        }

        public static void SetSegment(RectTransform segmented, int index, bool notify = false)
        {
            var s = segmented != null ? segmented.GetComponent<ShellSegmented>() : null;
            if (s != null) s.Set(index, notify);
        }

        public static int GetSegment(RectTransform segmented)
        {
            var s = segmented != null ? segmented.GetComponent<ShellSegmented>() : null;
            return s != null ? s.Selected : -1;
        }

        /// <summary>A row with the label on the left and a switch on the right; clicking anywhere on the row flips it.
        /// onChange runs on a click. Default size 440x56.</summary>
        public static RectTransform Toggle(Transform parent, string label, bool on, Action<bool> onChange)
        {
            var bg = NewImage(parent, "Toggle_" + (label ?? ""), UiSprites.Rounded(DextraTheme.RadiusButton), Color.clear, true);
            var rt = bg.rectTransform;
            rt.sizeDelta = new Vector2(440f, 56f);
            var le = rt.gameObject.AddComponent<LayoutElement>();
            le.minHeight = 44f;
            le.preferredHeight = 56f;

            var button = rt.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.targetGraphic = bg;
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None;
            button.navigation = nav;

            var tg = rt.gameObject.AddComponent<ShellToggle>();
            tg.button = button;
            tg.onChange = onChange;

            tg.label = Label(rt, label, DextraTheme.SizeButton, DextraTheme.Ink, TextAnchor.MiddleLeft);
            var lrt = tg.label.rectTransform;
            Stretch(lrt);
            lrt.offsetMin = new Vector2(12f, 0f);
            lrt.offsetMax = new Vector2(-80f, 0f);

            tg.track = NewImage(rt, "Track", UiSprites.Rounded(15), Color.clear, false);
            Place(tg.track.rectTransform, new Vector2(1f, 0.5f), new Vector2(-12f, 0f), new Vector2(56f, 30f));
            tg.trackRim = NewImage(tg.track.rectTransform, "Rim", UiSprites.Outline(15, 1), Color.clear, false);
            Stretch(tg.trackRim.rectTransform);
            tg.knob = NewImage(tg.track.rectTransform, "Knob", UiSprites.Rounded(12), DextraTheme.Ink, false);
            tg.knob.rectTransform.sizeDelta = new Vector2(24f, 24f);

            button.onClick.AddListener(tg.Flip);
            tg.Set(on, false);
            return rt;
        }

        public static void SetToggle(RectTransform toggle, bool on, bool notify = false)
        {
            var t = toggle != null ? toggle.GetComponent<ShellToggle>() : null;
            if (t != null) t.Set(on, notify);
        }

        public static bool GetToggle(RectTransform toggle)
        {
            var t = toggle != null ? toggle.GetComponent<ShellToggle>() : null;
            return t != null && t.On;
        }

        // ------------------------------------------------------------------ inline confirm

        /// <summary>
        /// Call from b's onClick. b shows "question [yes] [no]" at once (drawn above its neighbours, at least b's width,
        /// wider if the words need it). yes runs onYes; no, or 5 s, closes it. Does nothing if b is already confirming.
        /// </summary>
        public static void InlineConfirm(Button b, string question, string yes, string no, Action onYes)
        {
            if (b == null) return;
            var c = b.GetComponent<ShellConfirm>();
            if (c == null) c = b.gameObject.AddComponent<ShellConfirm>();
            c.Show(question, yes, no, onYes);
        }

        public static bool IsConfirming(Button b)
        {
            var c = b != null ? b.GetComponent<ShellConfirm>() : null;
            return c != null && c.Showing;
        }

        public static void CancelConfirm(Button b)
        {
            var c = b != null ? b.GetComponent<ShellConfirm>() : null;
            if (c != null) c.Hide();
        }

        // ------------------------------------------------------------------ layout

        /// <summary>Like OverlayRenderer.Corner: anchors and pivot at anchorPivot, then offset and size (Unity +y up).</summary>
        public static void Place(RectTransform rt, Vector2 anchorPivot, Vector2 offset, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = anchorPivot;
            rt.anchoredPosition = offset;
            rt.sizeDelta = size;
        }

        /// <summary>Spec coordinates: top-left corner at x from the left, y from the top of the parent, size w x h.</summary>
        public static void At(RectTransform rt, float x, float y, float w, float h)
        {
            Place(rt, new Vector2(0f, 1f), new Vector2(x, -y), new Vector2(w, h));
        }

        public static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        /// <summary>Preferred size for a parent layout group (negative = leave unset). Also sets sizeDelta.</summary>
        public static LayoutElement Prefer(RectTransform rt, float w, float h)
        {
            var le = rt.GetComponent<LayoutElement>();
            if (le == null) le = rt.gameObject.AddComponent<LayoutElement>();
            if (w >= 0f) { le.preferredWidth = w; rt.sizeDelta = new Vector2(w, rt.sizeDelta.y); }
            if (h >= 0f) { le.preferredHeight = h; rt.sizeDelta = new Vector2(rt.sizeDelta.x, h); }
            return le;
        }

        /// <summary>Adds a vertical or horizontal layout group that controls child sizes without force-expanding.</summary>
        public static HorizontalOrVerticalLayoutGroup Stack(RectTransform rt, bool vertical, float spacing, int padding = 0)
        {
            HorizontalOrVerticalLayoutGroup g = vertical
                ? (HorizontalOrVerticalLayoutGroup)rt.gameObject.AddComponent<VerticalLayoutGroup>()
                : rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            g.spacing = spacing;
            g.padding = new RectOffset(padding, padding, padding, padding);
            g.childControlWidth = g.childControlHeight = true;
            g.childForceExpandWidth = g.childForceExpandHeight = false;
            g.childAlignment = vertical ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft;
            return g;
        }

        // ------------------------------------------------------------------ motion

        public static float EaseOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            float u = 1f - t;
            return 1f - u * u * u;
        }

        /// <summary>Fade a CanvasGroup's alpha to `to` over dur unscaled seconds (0.1 s cap under ReduceMotion).</summary>
        public static IEnumerator Fade(CanvasGroup g, float to, float dur)
        {
            if (g == null) yield break;
            if (ShellState.ReduceMotion) dur = Mathf.Min(dur, DextraTheme.ReducedFadeSeconds);
            float from = g.alpha;
            float t = 0f;
            while (t < dur)
            {
                if (g == null) yield break;
                t += Time.unscaledDeltaTime;
                g.alpha = Mathf.Lerp(from, to, EaseOutCubic(dur > 0f ? t / dur : 1f));
                yield return null;
            }
            if (g != null) g.alpha = to;
        }

        /// <summary>Enter: alpha 0→1 and scale 0.96→1 over 0.25 s, ease-out cubic (fade only, 0.1 s, under ReduceMotion).</summary>
        public static IEnumerator Enter(RectTransform rt, CanvasGroup g)
        {
            return Animate(rt, g, 0f, 1f, DextraTheme.EnterScaleFrom, 1f, DextraTheme.EnterSeconds);
        }

        /// <summary>Exit: alpha →0 and scale →0.96 over 0.15 s. Leaves the object active; deactivate it after if needed.</summary>
        public static IEnumerator Exit(RectTransform rt, CanvasGroup g)
        {
            return Animate(rt, g, g != null ? g.alpha : 1f, 0f, 1f, DextraTheme.EnterScaleFrom, DextraTheme.ExitSeconds);
        }

        static IEnumerator Animate(RectTransform rt, CanvasGroup g, float a0, float a1, float s0, float s1, float dur)
        {
            bool scale = !ShellState.ReduceMotion && rt != null;
            if (ShellState.ReduceMotion) dur = Mathf.Min(dur, DextraTheme.ReducedFadeSeconds);
            float t = 0f;
            while (true)
            {
                float k = EaseOutCubic(dur > 0f ? t / dur : 1f);
                if (g != null) g.alpha = Mathf.Lerp(a0, a1, k);
                if (rt != null) rt.localScale = Vector3.one * (scale ? Mathf.Lerp(s0, s1, k) : 1f);
                if (t >= dur) yield break;
                yield return null;
                if (rt == null && g == null) yield break;
                t += Time.unscaledDeltaTime;
            }
        }

        // ------------------------------------------------------------------ shared helpers for the components below

        internal static Canvas OverlayCanvas(GameObject go, int above, bool raycasts)
        {
            var c = go.AddComponent<Canvas>();
            c.overrideSorting = true;
            var parentCanvas = go.transform.parent != null ? go.transform.parent.GetComponentInParent<Canvas>() : null;
            int baseOrder = parentCanvas != null ? parentCanvas.rootCanvas.sortingOrder : 0;
            c.sortingOrder = baseOrder + above;
            if (raycasts) go.AddComponent<GraphicRaycaster>();
            return c;
        }
    }

    /// <summary>The layer Images of a UiKit.Glass root. Any may be null (Shadow when shadow was false).</summary>
    public sealed class GlassParts : MonoBehaviour
    {
        public int Radius;
        public Image Shadow, Fill, Sheen, Rim, TopLine;

        /// <summary>Change the fill colour, keeping alpha unless a is given.</summary>
        public void SetFill(Color c, float a = -1f)
        {
            if (Fill == null) return;
            c.a = a >= 0f ? a : Fill.color.a;
            Fill.color = c;
        }
    }

    /// <summary>Draws UiKit button states. Added by UiKit; use the UiKit.Set* methods instead of touching it.</summary>
    public sealed class ShellButtonFx : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler,
        IPointerUpHandler, ISelectHandler, IDeselectHandler
    {
        internal UiKit.Style style;
        internal bool segment;
        internal bool keyboardNav;
        internal Button button;
        internal Image fill, ring, focus, keycapBox;
        internal Text label, keycapText;
        internal RectTransform keycap;
        internal CanvasGroup group;
        internal Action<bool> onHold;

        bool hovered, pressed, pressedLook, holding, selected, disabled;
        float releaseAt = -1f;
        string tooltip;
        GameObject tip;
        bool layoutDirty;
        Vector2 laidOutFor = new Vector2(-1f, -1f);

        public bool IsSelected { get { return selected; } }
        public bool IsDisabled { get { return disabled; } }
        public bool IsHolding { get { return holding; } }

        internal void SetSelected(bool on) { selected = on; Refresh(); }

        internal void SetPressedLook(bool down) { pressedLook = down; Refresh(); }

        internal void SetDisabled(bool off, string tip)
        {
            disabled = off;
            tooltip = tip;
            if (button != null) button.interactable = !off;
            if (off)
            {
                pressed = false;
                ReleaseHold();
            }
            else HideTip();
            if (off && hovered) ShowTip();
            Refresh();
        }

        internal void AfterClick()
        {
            // Drop pointer-made selection so Space and Enter keep going to the scene, not back to this button.
            var es = EventSystem.current;
            if (es != null && es.currentSelectedGameObject == gameObject && !(keyboardNav && focus != null && focus.enabled))
                es.SetSelectedGameObject(null);
        }

        public void OnPointerEnter(PointerEventData e)
        {
            hovered = true;
            if (disabled) ShowTip();
            Refresh();
        }

        public void OnPointerExit(PointerEventData e)
        {
            hovered = false;
            if (pressed) { pressed = false; releaseAt = Time.unscaledTime + DextraTheme.PressSeconds; }
            HideTip();
            ReleaseHold();
            Refresh();
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || disabled) return;
            pressed = true;
            if (onHold != null && !holding)
            {
                holding = true;
                onHold(true);
            }
            Refresh();
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            if (pressed) releaseAt = Time.unscaledTime + DextraTheme.PressSeconds;
            pressed = false;
            ReleaseHold();
            Refresh();
        }

        public void OnSelect(BaseEventData e)
        {
            if (focus != null) focus.enabled = !(e is PointerEventData);
        }

        public void OnDeselect(BaseEventData e)
        {
            if (focus != null) focus.enabled = false;
        }

        void ReleaseHold()
        {
            if (!holding) return;
            holding = false;
            if (onHold != null) onHold(false);
        }

        void OnDisable()
        {
            ReleaseHold();
            hovered = pressed = false;
            releaseAt = -1f;
            HideTip();
            if (focus != null) focus.enabled = false;
            transform.localScale = Vector3.one;
        }

        void Update()
        {
            if (releaseAt >= 0f && Time.unscaledTime >= releaseAt)
            {
                releaseAt = -1f;
                Refresh();
            }
        }

        void LateUpdate()
        {
            if (layoutDirty) Relayout();
        }

        void OnRectTransformDimensionsChange()
        {
            if (CanvasUpdateRegistry.IsRebuildingLayout()) layoutDirty = true;
            else Relayout();
        }

        /// <summary>Places label and keycap for the current size: keycap right, or under the label on tall narrow buttons.</summary>
        internal void Relayout()
        {
            layoutDirty = false;
            if (label == null) return;
            var rt = (RectTransform)transform;
            Vector2 size = rt.rect.size;
            if (size.x <= 0f || size.y <= 0f) size = rt.sizeDelta;
            if (size == laidOutFor) return;
            laidOutFor = size;
            var lrt = label.rectTransform;
            if (keycap == null)
            {
                lrt.offsetMin = new Vector2(12f, 0f);
                lrt.offsetMax = new Vector2(-12f, 0f);
                label.alignment = TextAnchor.MiddleCenter;
                return;
            }
            float kw = keycap.sizeDelta.x;
            if (size.y >= 64f && size.x < 150f)
            {
                UiKit.Place(keycap, new Vector2(0.5f, 0f), new Vector2(0f, 8f), keycap.sizeDelta);
                lrt.offsetMin = new Vector2(6f, 34f);
                lrt.offsetMax = new Vector2(-6f, -4f);
                label.alignment = TextAnchor.MiddleCenter;
            }
            else
            {
                UiKit.Place(keycap, new Vector2(1f, 0.5f), new Vector2(-12f, 0f), keycap.sizeDelta);
                float side = kw + 20f;
                if (size.x >= 2f * side + 80f)
                {
                    lrt.offsetMin = new Vector2(side, 0f);
                    lrt.offsetMax = new Vector2(-side, 0f);
                    label.alignment = TextAnchor.MiddleCenter;
                }
                else
                {
                    lrt.offsetMin = new Vector2(12f, 0f);
                    lrt.offsetMax = new Vector2(-side, 0f);
                    label.alignment = TextAnchor.MiddleLeft;
                }
            }
        }

        internal void Refresh()
        {
            if (fill == null) return;
            bool hot = !disabled && hovered;
            bool down = !disabled && (pressed || pressedLook || holding || releaseAt >= 0f);
            Color white = Color.white;
            Color fillC, ringC = Color.clear, textC;
            int ringWidth = 2;

            if (segment)
            {
                fillC = selected ? DextraTheme.Teal : DextraTheme.A(white, down ? 0.20f : hot ? 0.10f : 0f);
                textC = selected ? DextraTheme.BgDeep : DextraTheme.Ink;
            }
            else
            {
                switch (style)
                {
                    case UiKit.Style.Primary:
                        fillC = DextraTheme.Teal;
                        if (hot) fillC = Color.Lerp(fillC, white, 0.15f);
                        if (down) fillC = Color.Lerp(DextraTheme.Teal, DextraTheme.BgDeep, 0.15f);
                        textC = DextraTheme.BgDeep;
                        if (selected) { ringC = DextraTheme.Ink; }
                        break;
                    case UiKit.Style.Secondary:
                        fillC = DextraTheme.A(white, down ? 0.20f : hot ? 0.12f : selected ? 0.16f : 0.06f);
                        ringC = DextraTheme.Teal;
                        textC = DextraTheme.Teal;
                        break;
                    case UiKit.Style.Text:
                        fillC = selected ? DextraTheme.A(white, 0.16f) : Color.clear;
                        if (selected) ringC = DextraTheme.Teal;
                        textC = hot || selected ? DextraTheme.Teal : DextraTheme.Muted;
                        break;
                    default: // Ghost
                        fillC = DextraTheme.A(white, down ? 0.20f : selected ? 0.16f : hot ? 0.12f : 0.06f);
                        if (selected) ringC = DextraTheme.Teal;
                        else if (hot) { ringC = DextraTheme.A(DextraTheme.Teal, 0.6f); ringWidth = 1; }
                        else { ringC = DextraTheme.A(white, DextraTheme.RimAlpha); ringWidth = 1; }
                        textC = DextraTheme.Ink;
                        break;
                }
            }

            fill.color = fillC;
            if (ring != null)
            {
                var want = UiSprites.Outline(DextraTheme.RadiusButton, ringWidth);
                if (ring.sprite != want) ring.sprite = want;
                ring.color = ringC;
            }
            if (label != null) label.color = textC;
            bool onTeal = (style == UiKit.Style.Primary && !segment) || (segment && selected);
            Color capC = onTeal ? DextraTheme.A(DextraTheme.BgDeep, 0.7f) : DextraTheme.Muted;
            if (keycapBox != null) keycapBox.color = capC;
            if (keycapText != null) keycapText.color = capC;
            if (group != null) group.alpha = disabled ? DextraTheme.DisabledAlpha : 1f;
            bool scale = down && !ShellState.ReduceMotion;
            transform.localScale = scale ? Vector3.one * DextraTheme.PressScale : Vector3.one;
        }

        void ShowTip()
        {
            if (string.IsNullOrEmpty(tooltip) || tip != null || !isActiveAndEnabled) return;
            var rt = UiKit.NewRect(transform, "Tooltip");
            tip = rt.gameObject;
            UiKit.OverlayCanvas(tip, 6, false);
            var cg = tip.AddComponent<CanvasGroup>();
            cg.ignoreParentGroups = true; // not dimmed with the disabled button
            cg.blocksRaycasts = false;
            cg.interactable = false;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 8f);
            var g = UiKit.Glass(rt, "Bg", DextraTheme.RadiusButton, 0.9f, false);
            UiKit.Stretch(g);
            g.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var t = UiKit.Label(rt, tooltip, DextraTheme.SizeSmall, DextraTheme.Ink, TextAnchor.MiddleCenter);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var row = UiKit.Stack(rt, false, 0f);
            row.padding = new RectOffset(12, 12, 8, 8);
            var fit = tip.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        void HideTip()
        {
            if (tip == null) return;
            Destroy(tip);
            tip = null;
        }
    }

    /// <summary>State of a UiKit.Segmented control.</summary>
    public sealed class ShellSegmented : MonoBehaviour
    {
        internal Button[] items;
        internal Action<int> onPick;
        int selected = -1;

        public int Selected { get { return selected; } }

        internal void Set(int index, bool notify)
        {
            if (items == null || items.Length == 0) return;
            index = Mathf.Clamp(index, 0, items.Length - 1);
            bool changed = index != selected;
            selected = index;
            for (int i = 0; i < items.Length; i++) UiKit.SetSelected(items[i], i == selected);
            if (notify && changed && onPick != null) onPick(selected);
        }
    }

    /// <summary>State and look of a UiKit.Toggle row.</summary>
    public sealed class ShellToggle : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        internal Button button;
        internal Action<bool> onChange;
        internal Text label;
        internal Image track, trackRim, knob;
        bool on, hovered;

        public bool On { get { return on; } }

        internal void Flip()
        {
            Set(!on, true);
            var es = EventSystem.current;
            if (es != null && es.currentSelectedGameObject == gameObject) es.SetSelectedGameObject(null);
        }

        internal void Set(bool value, bool notify)
        {
            bool changed = value != on;
            on = value;
            Refresh();
            if (notify && changed && onChange != null) onChange(on);
        }

        public void OnPointerEnter(PointerEventData e) { hovered = true; Refresh(); }
        public void OnPointerExit(PointerEventData e) { hovered = false; Refresh(); }

        void Refresh()
        {
            bool enabledNow = button == null || button.interactable;
            bool hot = hovered && enabledNow;
            if (track != null) track.color = on ? DextraTheme.Teal : DextraTheme.A(Color.white, hot ? 0.16f : 0.10f);
            if (trackRim != null)
                trackRim.color = hot ? DextraTheme.A(DextraTheme.Teal, 0.6f) : DextraTheme.A(Color.white, DextraTheme.RimAlpha);
            if (knob != null)
            {
                knob.color = on ? DextraTheme.BgDeep : DextraTheme.Ink;
                UiKit.Place(knob.rectTransform, new Vector2(on ? 1f : 0f, 0.5f), new Vector2(on ? -3f : 3f, 0f), new Vector2(24f, 24f));
            }
            if (label != null) label.color = DextraTheme.A(DextraTheme.Ink, enabledNow ? 1f : DextraTheme.DisabledAlpha);
        }
    }

    /// <summary>The "question [yes] [no]" row of UiKit.InlineConfirm. Added by UiKit.</summary>
    public sealed class ShellConfirm : MonoBehaviour
    {
        GameObject row;
        float closeAt;
        bool counted;

        public bool Showing { get { return row != null; } }

        internal void Show(string question, string yes, string no, Action onYes)
        {
            if (row != null) return;
            var rt = UiKit.NewRect(transform, "Confirm");
            row = rt.gameObject;
            UiKit.OverlayCanvas(row, 5, true);
            var cg = row.AddComponent<CanvasGroup>();
            cg.ignoreParentGroups = true;

            // Centred on the button, same height, at least as wide; grows to fit the words.
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(((RectTransform)transform).rect.width, 0f);

            var bg = row.AddComponent<Image>();
            bg.sprite = UiSprites.Rounded(DextraTheme.RadiusButton);
            bg.type = Image.Type.Sliced;
            bg.color = DextraTheme.A(DextraTheme.Bg, 0.96f);
            bg.raycastTarget = true;
            row.AddComponent<ClickSink>(); // a click on the row's background does not reach the button under it
            var rimImg = new GameObject("Rim", typeof(RectTransform)).AddComponent<Image>();
            rimImg.gameObject.layer = UiKit.UiLayer;
            rimImg.transform.SetParent(rt, false);
            rimImg.sprite = UiSprites.Outline(DextraTheme.RadiusButton, 1);
            rimImg.type = Image.Type.Sliced;
            rimImg.color = DextraTheme.A(DextraTheme.Teal, 0.6f);
            rimImg.raycastTarget = false;
            UiKit.Stretch(rimImg.rectTransform);
            rimImg.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

            var h = UiKit.Stack(rt, false, 8f);
            h.padding = new RectOffset(12, 6, 6, 6);
            h.childAlignment = TextAnchor.MiddleCenter;
            h.childForceExpandHeight = true;

            var q = UiKit.Label(rt, question, DextraTheme.SizeSecondary, DextraTheme.Ink, TextAnchor.MiddleLeft);
            q.horizontalOverflow = HorizontalWrapMode.Overflow;
            var qle = q.gameObject.AddComponent<LayoutElement>();
            qle.flexibleWidth = 1f;

            var yb = UiKit.Button(rt, yes, null, UiKit.Style.Secondary, () => { Hide(); if (onYes != null) onYes(); });
            UiKit.Prefer((RectTransform)yb.transform, Mathf.Max(64f, 24f + 10f * (yes ?? "").Length), -1f);
            yb.GetComponent<LayoutElement>().preferredHeight = -1f;
            var nb = UiKit.Button(rt, no, null, UiKit.Style.Ghost, Hide);
            UiKit.Prefer((RectTransform)nb.transform, Mathf.Max(64f, 24f + 10f * (no ?? "").Length), -1f);
            nb.GetComponent<LayoutElement>().preferredHeight = -1f;

            // Never narrower than the button: the fitter reads minWidth from the row's own LayoutElement.
            var le = row.AddComponent<LayoutElement>();
            le.minWidth = ((RectTransform)transform).rect.width;
            var fit = row.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fit.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

            closeAt = Time.unscaledTime + UiKit.ConfirmTimeoutSeconds;
            if (!counted) { counted = true; ShellState.OpenConfirms++; }
        }

        internal void Hide()
        {
            if (counted) { counted = false; ShellState.OpenConfirms = Mathf.Max(0, ShellState.OpenConfirms - 1); }
            if (row != null) Destroy(row);
            row = null;
        }

        void Update()
        {
            if (row != null && Time.unscaledTime >= closeAt) Hide();
        }

        void OnDisable() { Hide(); }
        void OnDestroy() { Hide(); }
    }

    /// <summary>Swallows clicks so they do not bubble to a parent Button.</summary>
    public sealed class ClickSink : MonoBehaviour, IPointerClickHandler
    {
        public void OnPointerClick(PointerEventData e) { }
    }
}
