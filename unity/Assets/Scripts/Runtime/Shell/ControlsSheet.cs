using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace SurgSim.Shell
{
    /// <summary>
    /// Controls sheet (spec 3.4): one glass card, 560x440, docked bottom-centre above the dock (x 680-1240,
    /// y 520-960), the same card from Home, the HUD and the Menu. Two columns, one row per action. No scrim.
    /// Closed with "Close" or F10 (the shell reads F10). While it is open the shell keeps BlockWorldInput true.
    /// </summary>
    public sealed class ControlsSheet : MonoBehaviour
    {
        static readonly string[,] Rows =
        {
            { "Move tool", "mouse / arrows, W S depth" },
            { "Open/close jaws", "click / Space" },
            { "Pan camera", "right-drag" },
            { "Zoom", "right + scroll" },
            { "Tools", "G H X C" },
            { "Hands", "Tab Q E" },
            { "Ask Dex", "hold T" },
            { "Answer quiz", "1-9" },
            { "Restart", "R" },
            { "End task", "Enter" },
            { "Menu", "Esc" },
            { "Replay", "F9" },
        };

        public bool IsOpen { get; private set; }

        Action _onClose;
        RectTransform _card;
        CanvasGroup _group;
        Coroutine _anim;

        /// <summary>Builds the (hidden) card under parent. onClose runs when "Close" is clicked.</summary>
        public static ControlsSheet Build(Transform parent, Action onClose)
        {
            RectTransform card = UiKit.Glass(parent, "ControlsSheet", DextraTheme.RadiusCard, 0.92f, true); // no scrim: denser than 0.82 so Home or the Menu under it does not read through
            UiKit.At(card, 680f, 520f, 560f, 440f);
            var sheet = card.gameObject.AddComponent<ControlsSheet>();
            sheet._card = card;
            sheet._onClose = onClose;
            sheet._group = card.gameObject.AddComponent<CanvasGroup>();
            sheet.BuildContent();
            card.gameObject.SetActive(false);
            return sheet;
        }

        void BuildContent()
        {
            Text tag = UiKit.Label(_card, "Controls", DextraTheme.SizeTag, DextraTheme.Peach);
            UiKit.At(tag.rectTransform, 24f, 24f, 300f, 24f);

            Button close = UiKit.Button(_card, "Close", "F10", UiKit.Style.Ghost, () => { if (_onClose != null) _onClose(); });
            UiKit.Place((RectTransform)close.transform, new Vector2(1f, 1f), new Vector2(-16f, -12f), new Vector2(140f, 44f));

            const float top = 72f, rowH = 28f;
            int n = Rows.GetLength(0);
            for (int i = 0; i < n; i++)
            {
                float y = top + i * rowH;
                Text action = UiKit.Label(_card, Rows[i, 0], DextraTheme.SizeSecondary, DextraTheme.Muted);
                UiKit.At(action.rectTransform, 24f, y, 200f, rowH);
                Text keys = UiKit.Label(_card, Rows[i, 1], DextraTheme.SizeSecondary, DextraTheme.Ink);
                UiKit.At(keys.rectTransform, 232f, y, 304f, rowH);
            }
        }

        public void Toggle() { if (IsOpen) Close(); else Open(); }

        public void Open()
        {
            if (IsOpen) return;
            IsOpen = true;
            _card.gameObject.SetActive(true);
            _card.SetAsLastSibling(); // above Home or the Menu on the same canvas
            _group.blocksRaycasts = true;
            Run(UiKit.Enter(_card, _group));
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            _group.blocksRaycasts = false;
            Run(ExitThenHide());
        }

        IEnumerator ExitThenHide()
        {
            yield return UiKit.Exit(_card, _group);
            if (!IsOpen) _card.gameObject.SetActive(false);
        }

        void Run(IEnumerator routine)
        {
            if (_anim != null) StopCoroutine(_anim);
            _anim = isActiveAndEnabled ? StartCoroutine(routine) : null;
        }
    }
}
