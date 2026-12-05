using UnityEngine;
using UnityEngine.UI;

namespace SurgSim.Shell
{
    /// <summary>
    /// "Not for clinical use" pill (spec 3.0), on its own canvas Dextra.Notice (sortingOrder 40) so nothing covers it.
    /// Bottom-right (right 24, bottom 24), glass, Peach text. For a non-CT case it reads
    /// "Not for clinical use · MRI, low confidence" and grows to fit.
    /// Visible while a case is on screen (CaseView.Showing, or chole_cvs active) or while ForceVisible is set
    /// (the debrief). Modality comes from the shown case's manifest, else from ModalityOverride.
    /// </summary>
    public sealed class NoticePill : MonoBehaviour
    {
        public const string Words = "Not for clinical use";
        public const string WordsMr = "Not for clinical use · MRI, low confidence";
        const float Height = 40f, Width = 260f, WidthMr = 420f, Margin = 24f;

        public CaseView View;
        public CholeCvsTask Chole;

        /// <summary>Show even without a case on screen (debrief, Home preview).</summary>
        public bool ForceVisible;
        /// <summary>Modality to use when no case is loaded in the view (e.g. "MR" on a debrief); null = CT wording.</summary>
        public string ModalityOverride;

        /// <summary>The pill's RectTransform (for OverlayRenderer.ReservedRects).</summary>
        public RectTransform Pill { get { return _pill; } }

        /// <summary>True while the pill is drawn.</summary>
        public bool Visible { get; private set; }

        Canvas _canvas;
        RectTransform _pill;
        Text _label;
        bool _mr;

        public static NoticePill Create(CaseView view, CholeCvsTask chole)
        {
            Canvas canvas = UiKit.NewCanvas("Dextra.Notice", 40);
            var pill = canvas.gameObject.AddComponent<NoticePill>();
            pill._canvas = canvas;
            pill.View = view;
            pill.Chole = chole;
            pill.Build();
            return pill;
        }

        void Build()
        {
            _pill = UiKit.Glass(_canvas.transform, "NoticePill", Height / 2f, DextraTheme.FillBar, true);
            UiKit.Place(_pill, new Vector2(1f, 0f), new Vector2(-24f, 24f), new Vector2(Width, Height));
            _label = UiKit.Label(_pill, Words, DextraTheme.SizeSmall, DextraTheme.Peach, TextAnchor.MiddleCenter);
            _label.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Stretch(_label.rectTransform);
            _pill.gameObject.SetActive(false);
        }

        /// <summary>True for any modality other than CT (spec 4.6: MR cases show a low-confidence notice).</summary>
        public static bool IsLowConfidence(string modality)
        {
            return !string.IsNullOrEmpty(modality) && modality.Trim().ToUpperInvariant() != "CT";
        }

        void LateUpdate()
        {
            bool caseShown = View != null && View.Showing;
            bool show = ForceVisible || caseShown || (Chole != null && Chole.Active);
            if (show != Visible)
            {
                Visible = show;
                if (_pill != null) _pill.gameObject.SetActive(show);
            }
            if (!show || _pill == null) return;
            KeepClearOfDock();

            string modality = caseShown && View.Current != null ? View.Current.Modality : ModalityOverride;
            bool mr = IsLowConfidence(modality);
            if (mr == _mr) return;
            _mr = mr;
            _label.text = mr ? WordsMr : Words;
            _pill.sizeDelta = new Vector2(mr ? WidthMr : Width, Height);
        }

        // On a window narrower than 16:9 the dock (x 704-1520) reaches under the pill and hid "End task":
        // then the pill sits just above the dock instead (it is never covered, and covers nothing).
        void KeepClearOfDock()
        {
            float bottom = Margin;
            TaskHud hud = TaskHud.Instance;
            if (hud != null && hud.Visible && hud.DockShown && _canvas != null)
            {
                Rect dock = hud.DockScreenRect; // screen pixels
                float k = _canvas.scaleFactor > 0.01f ? _canvas.scaleFactor : 1f;
                float pillLeft = Screen.width - (Margin + _pill.sizeDelta.x) * k;
                if (dock.width > 0f && dock.xMax > pillLeft - 8f * k)
                    bottom = TaskHud.DockBottom + TaskHud.DockHeight + 12f;
            }
            if (!Mathf.Approximately(_pill.anchoredPosition.y, bottom)) _pill.anchoredPosition = new Vector2(-Margin, bottom);
        }

        void OnDestroy()
        {
            if (_canvas != null && _canvas.gameObject != gameObject) Destroy(_canvas.gameObject);
        }
    }
}
