using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace SurgSim.Shell
{
    /// <summary>
    /// Esc menu (spec 3.3) on Dextra.Modal: scrim BgDeep 0.55, glass panel 520 wide, auto height, centred, padding 40.
    /// Rows full width, 56 high, gap 12. It does not pause physics or the clock ("Clock still running.").
    /// Keys while open (read by HandleKeys, called by the shell): Esc resume, R restart, Enter end task. F10 is the shell's.
    /// </summary>
    public sealed class EscMenu : MonoBehaviour
    {
        public bool IsOpen { get; private set; }

        AppShell _shell;
        RectTransform _root, _panel;
        CanvasGroup _group;
        Coroutine _anim;
        Button _resume, _restart, _end, _controls, _leave;
        RectTransform _reduceMotion, _tips;
        bool _endOff;

        public static EscMenu Build(Transform parent, AppShell shell)
        {
            RectTransform root = UiKit.NewRect(parent, "EscMenu");
            UiKit.Stretch(root);
            var menu = root.gameObject.AddComponent<EscMenu>();
            menu._shell = shell;
            menu._root = root;
            menu._group = root.gameObject.AddComponent<CanvasGroup>();
            menu.BuildContent();
            root.gameObject.SetActive(false);
            return menu;
        }

        void BuildContent()
        {
            UiKit.Scrim(_root, 0.55f);

            _panel = UiKit.Glass(_root, "Panel", DextraTheme.RadiusModal, DextraTheme.FillModal, true);
            UiKit.Place(_panel, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520f, 560f));
            var stack = UiKit.Stack(_panel, true, 12f, 40);
            stack.childForceExpandWidth = true;
            var fit = _panel.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Text title = UiKit.Label(_panel, "Menu", 32, DextraTheme.Ink, TextAnchor.MiddleLeft, true);
            UiKit.Prefer(title.rectTransform, -1f, 44f);
            Text note = UiKit.Label(_panel, "Clock still running.", DextraTheme.SizeSmall, DextraTheme.Muted);
            UiKit.Prefer(note.rectTransform, -1f, 24f);

            _resume = Row(UiKit.Button(_panel, "Resume", "Esc", UiKit.Style.Primary, () => _shell.CloseMenu()));
            _restart = Row(UiKit.Button(_panel, "Restart", "R", UiKit.Style.Ghost, OnRestart));
            _end = Row(UiKit.Button(_panel, "End task", "Enter", UiKit.Style.Ghost, OnEnd));
            _controls = Row(UiKit.Button(_panel, "Controls", "F10", UiKit.Style.Ghost, () => _shell.ToggleControls()));
            _reduceMotion = RowRect(UiKit.Toggle(_panel, "Reduce motion", ShellState.ReduceMotion, on => ShellState.ReduceMotion = on));
            _tips = RowRect(UiKit.Toggle(_panel, "Show tips again", !ShellState.SeenTip, on => ShellState.SeenTip = !on));
            _leave = Row(UiKit.Button(_panel, "Leave to Home", null, UiKit.Style.Text, OnLeave));
        }

        static Button Row(Button b)
        {
            RowRect((RectTransform)b.transform);
            return b;
        }

        static RectTransform RowRect(RectTransform rt)
        {
            LayoutElement le = UiKit.Prefer(rt, -1f, 56f);
            le.flexibleWidth = 1f;
            return rt;
        }

        // ------------------------------------------------------------------ actions

        void OnRestart()
        {
            if (_shell.TaskRunning) UiKit.InlineConfirm(_restart, "Restart?", "Yes", "No", RestartNow);
            else RestartNow();
        }

        void RestartNow()
        {
            _shell.RestartCurrent();
            _shell.CloseMenu();
        }

        void OnEnd()
        {
            if (!_shell.TaskRunning) return;
            if (_shell.IsChole)
            {
                _shell.CloseMenu();
                _shell.EndCholeTask(); // task_end; the shell opens the debrief on TaskEnded
            }
            else UiKit.InlineConfirm(_end, "End now?", "Yes", "No", () => _shell.EndPegToHome());
        }

        void OnLeave()
        {
            if (_shell.TaskRunning) UiKit.InlineConfirm(_leave, "Leave? Run saved as unfinished.", "Leave", "Stay", () => _shell.LeaveToHome());
            else _shell.LeaveToHome();
        }

        /// <summary>Menu keys. Called by the shell each frame while the menu is open and the Controls sheet is not.</summary>
        public void HandleKeys()
        {
            if (!IsOpen) return;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (UiKit.IsConfirming(_restart) || UiKit.IsConfirming(_end) || UiKit.IsConfirming(_leave))
                {
                    UiKit.CancelConfirm(_restart);
                    UiKit.CancelConfirm(_end);
                    UiKit.CancelConfirm(_leave);
                }
                else _shell.CloseMenu();
                return;
            }
            if (Input.GetKeyDown(KeyCode.R)) OnRestart();
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) OnEnd();
        }

        // ------------------------------------------------------------------ open / close

        public void Open()
        {
            if (IsOpen) return;
            IsOpen = true;
            Refresh();
            _root.gameObject.SetActive(true);
            _root.SetAsLastSibling();
            _group.blocksRaycasts = true;
            Run(UiKit.Enter(_panel, _group));
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            UiKit.CancelConfirm(_restart);
            UiKit.CancelConfirm(_end);
            UiKit.CancelConfirm(_leave);
            _group.blocksRaycasts = false;
            Run(ExitThenHide());
        }

        void Refresh()
        {
            UiKit.SetToggle(_reduceMotion, ShellState.ReduceMotion);
            UiKit.SetToggle(_tips, !ShellState.SeenTip);
            _endOff = !_shell.TaskRunning;
            UiKit.SetDisabled(_end, _endOff, "Not started");
        }

        void Update()
        {
            // The task can start or end under the open menu (clock still running).
            if (!IsOpen || _endOff == !_shell.TaskRunning) return;
            _endOff = !_shell.TaskRunning;
            UiKit.SetDisabled(_end, _endOff, "Not started");
        }

        IEnumerator ExitThenHide()
        {
            yield return UiKit.Exit(_panel, _group);
            if (!IsOpen) _root.gameObject.SetActive(false);
        }

        void Run(IEnumerator routine)
        {
            if (_anim != null) StopCoroutine(_anim);
            _anim = isActiveAndEnabled ? StartCoroutine(routine) : null;
        }
    }
}
