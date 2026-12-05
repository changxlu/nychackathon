using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using SurgSim.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SurgSim.Shell
{
    /// <summary>
    /// In-task HUD on the Dextra.Hud canvas (sortingOrder 10), spec section 3.2:
    ///   top bar (y 0-64): step "Step 3 of 8" + one-liner (left), clock mm:ss from hub.TaskTime and a Peach REC dot
    ///     (centre), "Dex offline · still recording" when no socket client, mode chip + Keys (F10) + Menu (Esc) (right);
    ///   step rail at (24, 72): 10 px dots, 8 px gaps, Done Peach fill / Current Peach ring / To do Muted 0.3, pulse on
    ///     step_complete;
    ///   bottom dock (x 704-1520, y 976-1056): Grasper G / Hook H / Scissors X / Clip C, hand switch (Tab Q E),
    ///     Restart (R, inline confirm while running), End task (Enter);
    ///   toasts (Toasts, a child of the same canvas).
    /// While SessionPlayback replays, the dock is hidden and a Peach "Replay" chip shows in the top bar.
    ///
    /// The HUD reads keys for nothing: G H X C, Tab Q E, R and Enter stay with InstrumentRack, DesktopInput and the
    /// tasks; Esc and F10 belong to the shell (AppShell), which listens to MenuRequested and KeysRequested for the
    /// two buttons too. Nothing here writes telemetry or shows a score.
    /// </summary>
    public class TaskHud : MonoBehaviour
    {
        public const int SortingOrder = 10;
        public const float BarHeight = 64f;
        public const float DockX = 704f, DockWidth = 816f, DockHeight = 80f, DockBottom = 24f;
        const float ToolW = 88f, ButtonH = 72f, Gap = 8f, Pad = 16f, HandW = 160f, RestartW = 88f, EndW = 120f;
        const float DotSize = 10f, DotGap = 8f;

        public static TaskHud Instance { get; private set; }

        /// <summary>Raised by the Menu button (the shell also binds Esc).</summary>
        public event Action MenuRequested;
        /// <summary>Raised by the Keys button (the shell also binds F10).</summary>
        public event Action KeysRequested;
        /// <summary>Raised after the peg board was ended from the dock (peg.Restart() already ran): go to Home.</summary>
        public event Action HomeRequested;

        /// <summary>Optional world positions of the instrument tips for dimming the dock; null = the two hands' tools.</summary>
        public Func<IEnumerable<Vector3>> TipPositions;

        public Canvas Canvas { get; private set; }
        public Toasts Toasts { get; private set; }
        public bool Visible { get; private set; }

        RectTransform _root, _bar, _rail, _dock, _replayChip, _modeChip, _hand;
        CanvasGroup _rootGroup, _dockGroup;
        Text _stepLine, _stepText, _clock, _offline, _modeText;
        Image _rec;
        Button _keys, _menu, _restart, _end;
        readonly Button[] _tools = new Button[4];
        readonly Text[] _badges = new Text[4];
        static readonly string[] ToolIds = { null, Ids.Hook, Ids.Scissors, Ids.ClipApplier }; // null = the grasper itself
        readonly List<Image> _dots = new List<Image>();
        Coroutine _pulse;

        string[] _railSteps;
        int _lastDone = -1;
        object _lastContext;
        float _dockAlpha = 1f;
        float _nextFind;
        Sprite _dotFill, _dotRing;
        string _lastLabel;
        string _lastMenuLabel = "Menu";

        // ------------------------------------------------------------------ install

        /// <summary>Builds the HUD. hudCanvas null = a new "Dextra.Hud" canvas at sortingOrder 10. Starts hidden.</summary>
        public static TaskHud Install(Canvas hudCanvas = null)
        {
            Canvas c = hudCanvas != null ? hudCanvas : UiKit.NewCanvas("Dextra.Hud", SortingOrder);
            var hud = c.gameObject.AddComponent<TaskHud>();
            hud.Canvas = c;
            hud.Build();
            hud.Show(false);
            return hud;
        }

        void Awake() { Instance = this; }

        void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>Shows or hides the bar, rail and dock. Toasts keep recording facts while hidden but do not draw.</summary>
        public void Show(bool on)
        {
            Visible = on;
            if (_root != null) _root.gameObject.SetActive(on);
            if (Toasts != null)
            {
                Toasts.Suppressed = !on;
                if (!on) Toasts.Clear();
            }
            if (on)
            {
                _lastContext = null; // no pulse for what happened while hidden
                Refresh();
            }
        }

        /// <summary>
        /// The dock in canvas reference pixels, spec convention (x from the left, y from the top): (704, 976, 816, 80)
        /// at 16:9. For OverlayRenderer.ReservedRects.
        /// </summary>
        public Rect DockRect { get { return ReferenceRect(_dock); } }

        /// <summary>The dock in screen pixels, Unity convention (y from the bottom, like Input.mousePosition).</summary>
        public Rect DockScreenRect { get { return ScreenRect(_dock); } }

        /// <summary>True while the dock is drawn (HUD shown and not replaying).</summary>
        public bool DockShown { get { return _dock != null && _dock.gameObject.activeInHierarchy; } }

        /// <summary>The top bar in canvas reference pixels, y from the top.</summary>
        public Rect TopBarRect { get { return ReferenceRect(_bar); } }

        // ------------------------------------------------------------------ build

        void Build()
        {
            _dotFill = UiSprites.Rounded(5);
            _dotRing = UiSprites.Outline(5, 2);

            _root = UiKit.NewRect(Canvas.transform, "Hud");
            UiKit.Stretch(_root);
            _rootGroup = _root.gameObject.AddComponent<CanvasGroup>();

            BuildTopBar();
            BuildRail();
            BuildDock();

            Toasts = Toasts.Install(Canvas.transform);
        }

        void BuildTopBar()
        {
            _bar = UiKit.Glass(_root, "TopBar", 0f, 0.70f, false, DextraTheme.BgDeep);
            _bar.anchorMin = new Vector2(0f, 1f);
            _bar.anchorMax = new Vector2(1f, 1f);
            _bar.pivot = new Vector2(0.5f, 1f);
            _bar.anchoredPosition = Vector2.zero;
            _bar.sizeDelta = new Vector2(0f, BarHeight);
            var parts = UiKit.Parts(_bar);
            if (parts != null)
            {
                if (parts.Rim != null) parts.Rim.enabled = false;
                if (parts.TopLine != null) parts.TopLine.enabled = false;
            }
            var line = UiKit.NewRect(_bar, "BottomRim");
            var lineImg = line.gameObject.AddComponent<Image>();
            lineImg.sprite = UiSprites.White();
            lineImg.color = DextraTheme.A(Color.white, DextraTheme.RimAlpha);
            lineImg.raycastTarget = false;
            line.anchorMin = new Vector2(0f, 0f);
            line.anchorMax = new Vector2(1f, 0f);
            line.pivot = new Vector2(0.5f, 0f);
            line.anchoredPosition = Vector2.zero;
            line.sizeDelta = new Vector2(0f, 1f);

            // Left: step count and one-liner.
            _stepLine = UiKit.Label(_bar, "", DextraTheme.SizeTag, DextraTheme.Peach);
            UiKit.At(_stepLine.rectTransform, 24f, 8f, 760f, 18f);
            _stepText = UiKit.Label(_bar, "", DextraTheme.SizeBody, DextraTheme.Ink);
            _stepText.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.At(_stepText.rectTransform, 24f, 28f, 760f, 30f);

            // Centre: clock, REC dot and the offline line.
            _clock = UiKit.Label(_bar, "--:--", DextraTheme.SizeBody, DextraTheme.Ink, TextAnchor.MiddleCenter);
            UiKit.At(_clock.rectTransform, 880f, 0f, 160f, BarHeight);
            var rec = UiKit.NewRect(_bar, "Rec");
            _rec = rec.gameObject.AddComponent<Image>();
            _rec.sprite = _dotFill;
            _rec.type = Image.Type.Sliced;
            _rec.color = DextraTheme.Peach;
            _rec.raycastTarget = false;
            UiKit.At(rec, 912f, 27f, 10f, 10f);
            _offline = UiKit.Label(_bar, "Dex offline · still recording", DextraTheme.SizeTag, DextraTheme.Muted);
            _offline.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.At(_offline.rectTransform, 1048f, 0f, 220f, BarHeight);

            // Right, right-aligned at x 1896, gap 12: [Replay] [mode chip] [Keys] [Menu].
            var right = UiKit.NewRect(_bar, "Right");
            UiKit.Place(right, new Vector2(1f, 0.5f), new Vector2(-24f, 0f), new Vector2(620f, 44f));
            var row = UiKit.Stack(right, false, 12f);
            row.childAlignment = TextAnchor.MiddleRight;

            _replayChip = Chip(right, "Replay", out _);
            _modeChip = Chip(right, "Practice", out _modeText);

            _keys = UiKit.Button(right, "Keys", "F10", UiKit.Style.Ghost, () => Raise(KeysRequested));
            UiKit.Prefer((RectTransform)_keys.transform, 124f, 44f);
            _menu = UiKit.Button(right, "Menu", "Esc", UiKit.Style.Ghost, () => Raise(MenuRequested));
            UiKit.Prefer((RectTransform)_menu.transform, 124f, 44f);
        }

        /// <summary>A Peach-outline pill, not clickable.</summary>
        RectTransform Chip(Transform parent, string text, out Text label)
        {
            var rt = UiKit.NewRect(parent, "Chip_" + text);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = UiSprites.Outline(16, 1);
            img.type = Image.Type.Sliced;
            img.color = DextraTheme.Peach;
            img.raycastTarget = false;
            label = UiKit.Label(rt, text, DextraTheme.SizeSmall, DextraTheme.Peach, TextAnchor.MiddleCenter);
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Stretch(label.rectTransform);
            UiKit.Prefer(rt, 112f, 32f);
            return rt;
        }

        void BuildRail()
        {
            _rail = UiKit.NewRect(_root, "StepRail");
            UiKit.At(_rail, 24f, 72f, 8 * (DotSize + DotGap), DotSize);
        }

        void BuildDock()
        {
            _dock = UiKit.Glass(_root, "Dock", DextraTheme.RadiusCard);
            UiKit.Place(_dock, new Vector2(0f, 0f), new Vector2(DockX, DockBottom), new Vector2(DockWidth, DockHeight));
            _dockGroup = _dock.gameObject.AddComponent<CanvasGroup>();

            string[] labels = { "Grasper", "Hook", "Scissors", "Clip" };
            string[] keys = { "G", "H", "X", "C" };
            float x = Pad;
            for (int i = 0; i < 4; i++)
            {
                int index = i;
                var b = UiKit.Button(_dock, labels[i], keys[i], UiKit.Style.Ghost, () => EquipTool(index));
                DockPlace(b, x, ToolW);
                _tools[i] = b;
                Text toolLabel = UiKit.LabelOf(b);
                if (toolLabel != null) toolLabel.fontSize = (int)DextraTheme.SizeSecondary; // at 20 "Grasper" ran under the L badge
                var badge = UiKit.Label(b.transform, "", DextraTheme.SizeTag, DextraTheme.Peach, TextAnchor.UpperRight);
                badge.fontStyle = FontStyle.Bold;
                badge.horizontalOverflow = HorizontalWrapMode.Overflow;
                UiKit.Place(badge.rectTransform, new Vector2(1f, 1f), new Vector2(-4f, -2f), new Vector2(40f, 18f));
                badge.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                _badges[i] = badge;
                x += ToolW + (i < 3 ? Gap : 0f);
            }

            x += Pad / 2f;
            Divider(x);
            x += Pad / 2f;

            // Hand switch: segmented "Left Q | Right E" with the Tab keycap under it.
            _hand = UiKit.NewRect(_dock, "Hands");
            UiKit.Place(_hand, new Vector2(0f, 0.5f), new Vector2(x, 0f), new Vector2(HandW, ButtonH));
            var seg = UiKit.Segmented(_hand, new[] { "Left Q", "Right E" }, 0, PickHand);
            UiKit.Place(seg, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(HandW, 44f));
            var tab = UiKit.Keycap(_hand, "Tab");
            UiKit.Place(tab, new Vector2(0.5f, 0f), new Vector2(0f, 2f), new Vector2(UiKit.KeycapWidth("Tab"), 24f));
            _handSeg = seg;
            x += HandW + Pad / 2f;
            Divider(x);
            x += Pad / 2f;

            _restart = UiKit.Button(_dock, "Restart", "R", UiKit.Style.Ghost, OnRestart);
            DockPlace(_restart, x, RestartW);
            x += RestartW + Gap;
            _end = UiKit.Button(_dock, "End task", "Enter", UiKit.Style.Secondary, OnEnd);
            DockPlace(_end, x, EndW);
        }

        RectTransform _handSeg;

        void DockPlace(Button b, float x, float w)
        {
            UiKit.Place((RectTransform)b.transform, new Vector2(0f, 0.5f), new Vector2(x, 0f), new Vector2(w, ButtonH));
        }

        void Divider(float x)
        {
            var r = UiKit.Rule(_dock, true);
            UiKit.Place(r, new Vector2(0f, 0.5f), new Vector2(x, 0f), new Vector2(1f, 48f));
        }

        // ------------------------------------------------------------------ scene lookups

        TelemetryHub Hub { get { return TelemetryHub.Instance; } }
        CholeCvsTask Chole { get { return CholeCvsTask.Instance; } }
        DesktopInput _input;
        PegTransferTask _peg;
        SessionPlayback _playback;

        void FindRefs()
        {
            if ((_input != null && _peg != null && _playback != null) || Time.unscaledTime < _nextFind) return;
            _nextFind = Time.unscaledTime + 1f;
            if (_input == null) _input = DesktopInput.Instance != null ? DesktopInput.Instance : FindFirstObjectByType<DesktopInput>();
            if (_peg == null)
            {
                if (_input != null && _input.Task != null) _peg = _input.Task;
                else if (Chole != null && Chole.PegTask != null) _peg = Chole.PegTask;
                else _peg = FindFirstObjectByType<PegTransferTask>();
            }
            if (_playback == null) _playback = FindFirstObjectByType<SessionPlayback>();
        }

        bool CholeActive { get { return Chole != null && Chole.Active; } }

        // ------------------------------------------------------------------ actions

        void EquipTool(int index)
        {
            FindRefs();
            InstrumentRack rack = InstrumentRack.Instance;
            Grasper active = _input != null ? _input.Active : null;
            if (rack == null || active == null) return;
            string id = ToolIds[index];
            if (rack.Equip(active, id)) return;
            // Refused. The rack's reason is drawn by its IMGUI, which the shell hides, so answer here.
            Grasper other = active == _input.Left ? _input.Right : _input.Left;
            if (id != null && other != null && HeldId(rack, other) == id) { _input.Select(other); return; } // that hand has it: switch to it
            if (Toasts != null) Toasts.Show(active.Held != null || active.HeldStructure != null ? "Let go first, then change tool" : "Tool not available");
        }

        void PickHand(int i)
        {
            FindRefs();
            if (_input == null) return;
            _input.Select(i == 0 ? _input.Left : _input.Right);
        }

        void OnRestart()
        {
            TelemetryHub hub = Hub;
            if (hub != null && hub.TaskRunning) UiKit.InlineConfirm(_restart, "Restart?", "Yes", "No", DoRestart);
            else DoRestart();
        }

        void DoRestart()
        {
            FindRefs();
            if (CholeActive) Chole.Restart();
            else if (_peg != null) _peg.Restart();
        }

        void OnEnd()
        {
            FindRefs();
            if (CholeActive)
            {
                Chole.EndTask();
                return;
            }
            TelemetryHub hub = Hub;
            if (hub != null && hub.TaskRunning) UiKit.InlineConfirm(_end, "End now?", "Yes", "No", EndPeg);
            else EndPeg();
        }

        void EndPeg()
        {
            FindRefs();
            if (_peg != null) _peg.Restart();
            Raise(HomeRequested);
        }

        static void Raise(Action a)
        {
            if (a == null) return;
            try { a(); }
            catch (Exception e) { Debug.LogError("[TaskHud] handler threw: " + e); }
        }

        // ------------------------------------------------------------------ per frame

        void Update()
        {
            if (Visible) Refresh();
        }

        void Refresh()
        {
            FindRefs();
            TelemetryHub hub = Hub;
            bool chole = CholeActive;

            // Steps: from the task's own step_complete state (facts, not scores).
            string[] steps = chole ? Chole.Steps : (_peg != null ? _peg.Steps : null);
            if (steps == null || steps.Length == 0) steps = StepText.DefaultSteps(chole ? Ids.CholeCvs : Ids.FlsPegTransfer);
            int n = steps.Length;
            int done = 0, current = -1;
            bool started;
            if (chole)
            {
                started = Chole.State != CholeCvsTask.TaskState.Idle;
                for (int i = 0; i < n; i++)
                {
                    if (Chole.IsComplete(steps[i])) done++;
                    else if (current < 0) current = i;
                }
            }
            else
            {
                PegTransferTask.Phase phase = _peg != null ? _peg.Current : PegTransferTask.Phase.Idle;
                started = phase != PegTransferTask.Phase.Idle;
                done = phase == PegTransferTask.Phase.TransferBack ? 1 : phase == PegTransferTask.Phase.Done ? n : 0;
                done = Mathf.Min(done, n);
                current = done < n ? done : -1;
            }
            bool allDone = n > 0 && current < 0;

            int shown = allDone ? n : Mathf.Max(0, current) + 1;
            SetText(_stepLine, n > 0 ? "Step " + shown + " of " + n : "");
            string line = !started ? (chole ? StepText.BeginChole : StepText.BeginPeg)
                : allDone ? StepText.AllDone
                : StepText.For(steps[Mathf.Max(0, current)]);
            SetText(_stepText, line);

            UpdateRail(steps, chole, done, current);

            // Clock: hub.TaskTime only, no target, no colour change.
            bool running = hub != null && hub.TaskRunning;
            SetText(_clock, running ? Clock(hub.TaskTime) : "--:--");
            if (_rec.enabled != running) _rec.enabled = running;
            bool offline = hub == null || hub.ClientCount == 0;
            if (_offline.gameObject.activeSelf != offline) _offline.gameObject.SetActive(offline);

            string mode = chole ? Chole.Mode : (_peg != null ? _peg.Mode : null);
            SetText(_modeText, StepText.ModeName(mode));
            if (_modeChip.gameObject.activeSelf != !string.IsNullOrEmpty(mode)) _modeChip.gameObject.SetActive(!string.IsNullOrEmpty(mode));

            bool replay = _playback != null && _playback.IsReplaying;
            if (replay)
            {
                // The live step line would say "Grasp a peg to begin" over a replay; say what is on screen instead.
                SetText(_stepLine, "Replay");
                SetText(_stepText, _playback.SceneNote != null ? "Last run · instruments only" : "Last run");
            }
            string menuLabel = replay ? "Exit" : "Menu"; // Esc and this button leave the replay (AppShell.OpenMenu)
            if (_lastMenuLabel != menuLabel) { _lastMenuLabel = menuLabel; UiKit.SetLabel(_menu, menuLabel); }
            if (_replayChip.gameObject.activeSelf != replay) _replayChip.gameObject.SetActive(replay);
            if (_dock.gameObject.activeSelf == replay) _dock.gameObject.SetActive(!replay);

            if (!replay) UpdateDock(chole, running);
        }

        void UpdateDock(bool chole, bool running)
        {
            InstrumentRack rack = InstrumentRack.Instance;
            Grasper active = _input != null ? _input.Active : null;
            Grasper left = _input != null ? _input.Left : null;
            Grasper right = _input != null ? _input.Right : null;
            bool rackReady = rack != null && rack.Ready && active != null;
            string activeHeld = HeldId(rack, active);

            for (int i = 0; i < 4; i++)
            {
                string id = ToolIds[i];
                bool off; string tip = null;
                if (!rackReady) { off = true; tip = "Tools not ready"; }
                else if (id != null && !chole) { off = true; tip = "Chole only"; }
                else if (id != null && rack.Get(id) == null) { off = true; tip = "Not available"; }
                else off = false;
                SetDisabledCached(_tools[i], off, tip);
                bool sel = rackReady && activeHeld == id;
                if (UiKit.IsSelected(_tools[i]) != sel) UiKit.SetSelected(_tools[i], sel);

                string badge = "";
                if (rackReady)
                {
                    if (left != null && HeldId(rack, left) == id) badge += "L";
                    if (right != null && HeldId(rack, right) == id) badge += (badge.Length > 0 ? " " : "") + "R";
                }
                SetText(_badges[i], badge);
            }

            int handIndex = active != null && active == right ? 1 : 0;
            if (UiKit.GetSegment(_handSeg) != handIndex) UiKit.SetSegment(_handSeg, handIndex, false);

            if (chole)
                SetDisabledCached(_end, Chole.State != CholeCvsTask.TaskState.Running, "Not started");
            else
                SetDisabledCached(_end, false, null);

            // A tool tip over the dock: fade to 0.35, stay clickable.
            float want = TipOverDock() ? DextraTheme.DimmedAlpha : 1f;
            float speed = ShellState.ReduceMotion ? 20f : 8f;
            _dockAlpha = Mathf.MoveTowards(_dockAlpha, want, Time.unscaledDeltaTime * speed);
            _dockGroup.alpha = _dockAlpha;
        }

        /// <summary>The tool ID a hand holds: an instrument's ID, or null for the grasper itself.</summary>
        static string HeldId(InstrumentRack rack, Grasper hand)
        {
            if (rack == null || hand == null) return null;
            InstrumentBase held = rack.HeldBy(hand);
            return held != null ? held.ToolId : null;
        }

        readonly Dictionary<Button, string> _disabledState = new Dictionary<Button, string>();

        void SetDisabledCached(Button b, bool off, string tip)
        {
            string key = off ? "1" + (tip ?? "") : "0";
            string was;
            if (_disabledState.TryGetValue(b, out was) && was == key) return;
            _disabledState[b] = key;
            UiKit.SetDisabled(b, off, tip);
        }

        bool TipOverDock()
        {
            Camera cam = CholeActive && Chole.Cam != null ? Chole.Cam : Camera.main;
            if (cam == null || _dock == null) return false;
            Rect r = ScreenRect(_dock);
            foreach (Vector3 p in Tips())
            {
                Vector3 s = cam.WorldToScreenPoint(p);
                if (s.z > 0f && r.Contains(new Vector2(s.x, s.y))) return true;
            }
            return false;
        }

        readonly List<Vector3> _tipBuf = new List<Vector3>(2);

        IEnumerable<Vector3> Tips()
        {
            if (TipPositions != null)
            {
                IEnumerable<Vector3> custom = null;
                try { custom = TipPositions(); } catch (Exception e) { Debug.LogWarning("[TaskHud] TipPositions threw: " + e.Message); }
                if (custom != null) return custom;
            }
            _tipBuf.Clear();
            InstrumentRack rack = InstrumentRack.Instance;
            if (_input != null)
            {
                AddTip(rack, _input.Left);
                AddTip(rack, _input.Right);
            }
            return _tipBuf;
        }

        void AddTip(InstrumentRack rack, Grasper hand)
        {
            if (hand == null) return;
            InstrumentBase held = rack != null ? rack.HeldBy(hand) : null;
            if (held != null) _tipBuf.Add(held.TipPosition);
            else if (hand.gameObject.activeInHierarchy) _tipBuf.Add(hand.TipPosition);
        }

        // ------------------------------------------------------------------ rail

        void UpdateRail(string[] steps, bool chole, int done, int current)
        {
            if (_railSteps != steps)
            {
                _railSteps = steps;
                RebuildRail(steps.Length);
                _lastContext = null;
            }
            for (int i = 0; i < _dots.Count; i++)
            {
                bool isDone = chole ? Chole.IsComplete(steps[i]) : i < done;
                Image d = _dots[i];
                if (isDone) { d.sprite = _dotFill; d.color = DextraTheme.Peach; }
                else if (i == current) { d.sprite = _dotRing; d.color = DextraTheme.Peach; }
                else { d.sprite = _dotFill; d.color = DextraTheme.A(DextraTheme.Muted, 0.3f); }
            }

            // Pulse once on a new step_complete in the same task context (not on restart or a context switch).
            object context = chole ? (object)Chole : _peg;
            if (context == _lastContext && done > _lastDone && done > 0)
            {
                int idx = -1;
                if (chole)
                {
                    // The newest done dot: the last complete step before the current one.
                    for (int i = steps.Length - 1; i >= 0; i--)
                        if (Chole.IsComplete(steps[i]) && (current < 0 || i < current)) { idx = i; break; }
                }
                else idx = done - 1;
                if (idx >= 0 && idx < _dots.Count && !ShellState.ReduceMotion)
                {
                    if (_pulse != null) StopCoroutine(_pulse);
                    _pulse = StartCoroutine(Pulse(_dots[idx].rectTransform));
                }
            }
            _lastContext = context;
            _lastDone = done;
        }

        void RebuildRail(int n)
        {
            for (int i = 0; i < _dots.Count; i++) if (_dots[i] != null) Destroy(_dots[i].gameObject);
            _dots.Clear();
            _rail.sizeDelta = new Vector2(Mathf.Max(0, n * (DotSize + DotGap) - DotGap), DotSize);
            for (int i = 0; i < n; i++)
            {
                var rt = UiKit.NewRect(_rail, "Dot" + i);
                var img = rt.gameObject.AddComponent<Image>();
                img.sprite = _dotFill;
                img.type = Image.Type.Sliced;
                img.raycastTarget = false; // not clickable
                UiKit.At(rt, i * (DotSize + DotGap), 0f, DotSize, DotSize);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(i * (DotSize + DotGap) + DotSize / 2f, -DotSize / 2f);
                _dots.Add(img);
            }
        }

        IEnumerator Pulse(RectTransform dot)
        {
            const float dur = 0.25f;
            float t = 0f;
            while (t < dur && dot != null)
            {
                float k = t / dur;
                dot.localScale = Vector3.one * (1f + 0.6f * Mathf.Sin(k * Mathf.PI));
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            if (dot != null) dot.localScale = Vector3.one;
            _pulse = null;
        }

        // ------------------------------------------------------------------ helpers

        static void SetText(Text t, string s)
        {
            if (t != null && t.text != s) t.text = s ?? "";
        }

        /// <summary>mm:ss, display formatting only.</summary>
        public static string Clock(double seconds)
        {
            if (double.IsNaN(seconds) || seconds < 0) seconds = 0;
            long s = (long)Math.Floor(seconds);
            return (s / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (s % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        Rect ScreenRect(RectTransform rt)
        {
            if (rt == null) return new Rect();
            var c = new Vector3[4];
            rt.GetWorldCorners(c); // screen pixels on a ScreenSpaceOverlay canvas
            return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y);
        }

        Rect ReferenceRect(RectTransform rt)
        {
            if (rt == null || Canvas == null) return new Rect();
            Rect s = ScreenRect(rt);
            float k = Canvas.scaleFactor > 0f ? Canvas.scaleFactor : 1f;
            float h = ((RectTransform)Canvas.transform).rect.height;
            return new Rect(s.xMin / k, h - s.yMax / k, s.width / k, s.height / k);
        }
    }
}
