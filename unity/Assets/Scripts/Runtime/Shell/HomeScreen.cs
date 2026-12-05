using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using SurgSim.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SurgSim.Shell
{
    /// <summary>
    /// Home (spec 3.1), the boot screen, on Dextra.Modal. The live scene shows under a BgDeep 0.80 scrim.
    /// Holds only the choices (procedure, case, room, mode); AppShell.StartFromHome does the loading.
    /// Keys (HandleKeys, called by the shell while Home is open): F1/F2 pick a tile, V cycles the case,
    /// M toggles the mode, Enter starts. F9 is SessionPlayback's own key; F10 is the shell's.
    /// </summary>
    public sealed class HomeScreen : MonoBehaviour
    {
        public enum Procedure { Chole, Peg }

        /// <summary>Cases offered for chole (spec 3.1). Only those with a manifest are shown.</summary>
        public static readonly string[] CholeCases = { "case_001", "case_004" };

        public const string TipText = "Warm up on pegs, or go straight to the gallbladder.";
        const string PracticeHelp = "Dex gives hints and quizzes. Help is counted.";
        const string AssessedHelp = "No hints. Dex answers controls and safety only.";

        public bool IsOpen { get; private set; }
        public Procedure Selected { get; private set; } = Procedure.Chole;
        public string CaseId { get { return _cases.Count > 0 ? _cases[Mathf.Clamp(_caseIndex, 0, _cases.Count - 1)] : null; } }
        public string Mode { get; private set; } = Ids.ModePractice;
        /// <summary>True when the Operating room row is shown (a SiteRoomStage exists and a room can be loaded).</summary>
        public bool RoomRowVisible { get; private set; }
        public bool RoomOn { get; private set; }
        public bool Loading { get; private set; }
        /// <summary>Draw the first-run tip on Home itself (only when there is no Dex to show it in his bubble).</summary>
        public bool UseOwnTip;

        AppShell _shell;
        RectTransform _root, _column, _panel, _tip;
        CanvasGroup _group;
        Coroutine _anim;
        Button _tileChole, _tilePeg, _start, _replay;
        Text _tagChole, _tagPeg, _mrLine, _modeHelp, _error;
        RectTransform _caseRow, _roomRow, _caseSeg, _roomSeg, _modeSeg;
        readonly List<string> _cases = new List<string>();
        readonly List<string> _modalities = new List<string>();
        int _caseIndex;

        public static HomeScreen Build(Transform parent, AppShell shell, bool roomAvailable, bool roomDefaultOn, string startMode)
        {
            RectTransform root = UiKit.NewRect(parent, "Home");
            UiKit.Stretch(root);
            var home = root.gameObject.AddComponent<HomeScreen>();
            home._shell = shell;
            home._root = root;
            home._group = root.gameObject.AddComponent<CanvasGroup>();
            home.RoomRowVisible = roomAvailable;
            home.RoomOn = roomAvailable && roomDefaultOn;
            if (startMode == Ids.ModeAssessed) home.Mode = Ids.ModeAssessed;
            home.FindCases();
            home.BuildContent();
            home.Refresh();
            root.gameObject.SetActive(false);
            return home;
        }

        // ------------------------------------------------------------------ build

        void FindCases()
        {
            _cases.Clear();
            _modalities.Clear();
            foreach (string id in CholeCases)
            {
                string modality;
                if (!ReadModality(id, out modality)) continue;
                _cases.Add(id);
                _modalities.Add(modality);
            }
            if (_cases.Count == 0) // no manifests found: offer the task's default case anyway, so Start still says why it fails
            {
                _cases.Add(new CholeConfig().CaseId);
                _modalities.Add("CT");
            }
        }

        [Serializable] class ManifestModality { public string modality; }

        /// <summary>Reads modality from assets/&lt;caseId&gt;/manifest.json. False when there is no manifest.</summary>
        public static bool ReadModality(string caseId, out string modality)
        {
            modality = null;
            try
            {
                string root = CaseLoader.AssetsRoot;
                if (string.IsNullOrEmpty(root)) return false;
                string path = Path.Combine(Path.Combine(root, caseId), "manifest.json");
                if (!File.Exists(path)) return false;
                ManifestModality m = JsonUtility.FromJson<ManifestModality>(File.ReadAllText(path));
                modality = m != null && !string.IsNullOrEmpty(m.modality) ? m.modality : "CT";
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[HomeScreen] could not read the manifest of " + caseId + ": " + e.Message);
                return false;
            }
        }

        void BuildContent()
        {
            UiKit.Scrim(_root, 0.80f);

            Text brand = UiKit.Label(_root, "Dextra", 32, DextraTheme.Ink, TextAnchor.MiddleLeft, true);
            UiKit.At(brand.rectTransform, 48f, 40f, 300f, 44f);

            // Column: the panel, then the text buttons under it, centred on screen.
            _column = UiKit.NewRect(_root, "Column");
            UiKit.Place(_column, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(880f, 700f));
            var col = UiKit.Stack(_column, true, 20f);
            col.childAlignment = TextAnchor.UpperCenter;
            var colFit = _column.gameObject.AddComponent<ContentSizeFitter>();
            colFit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _panel = UiKit.Glass(_column, "Panel", DextraTheme.RadiusModal, DextraTheme.FillModal, true);
            UiKit.Prefer(_panel, 880f, -1f);
            var stack = UiKit.Stack(_panel, true, 20f, 48);
            stack.childForceExpandWidth = true;

            Text title = UiKit.Label(_panel, "Rehearse the operation", 44, DextraTheme.Ink, TextAnchor.MiddleLeft, true);
            UiKit.Prefer(title.rectTransform, -1f, 56f);

            // Procedure tiles.
            RectTransform tiles = UiKit.NewRect(_panel, "Tiles");
            UiKit.Prefer(tiles, -1f, 150f);
            UiKit.Stack(tiles, false, 24f);
            _tileChole = Tile(tiles, "Lap chole", "Critical view of safety · 8 steps", "F2", out _tagChole, () => Select(Procedure.Chole));
            _tilePeg = Tile(tiles, "Peg transfer", "Warm-up · 2 steps", "F1", out _tagPeg, () => Select(Procedure.Peg));

            // Case row (chole only).
            var chips = new string[_cases.Count];
            for (int i = 0; i < _cases.Count; i++) chips[i] = _cases[i] + " · " + (NoticePill.IsLowConfidence(_modalities[i]) ? "MR" : "CT");
            _caseRow = OptionRow(_panel, "Case", chips, 0, 440f, "V", i => { _caseIndex = i; Refresh(); }, out _caseSeg);
            _mrLine = UiKit.Label(_panel, "MRI case: lower confidence anatomy", DextraTheme.SizeSmall, DextraTheme.Peach);
            UiKit.Prefer(_mrLine.rectTransform, -1f, 22f);

            // Operating room row (hidden without a room).
            _roomRow = OptionRow(_panel, "Operating room", new[] { "On", "Off" }, RoomOn ? 0 : 1, 200f, null,
                i => { RoomOn = i == 0; }, out _roomSeg);

            // Mode row and its helper line.
            RectTransform modeGroup = UiKit.NewRect(_panel, "ModeGroup");
            var mg = UiKit.Stack(modeGroup, true, 6f);
            mg.childForceExpandWidth = true;
            OptionRow(modeGroup, "Mode", new[] { "Practice", "Assessed" }, Mode == Ids.ModeAssessed ? 1 : 0, 360f, "M",
                i => { Mode = i == 1 ? Ids.ModeAssessed : Ids.ModePractice; Refresh(); }, out _modeSeg);
            _modeHelp = UiKit.Label(modeGroup, PracticeHelp, DextraTheme.SizeSmall, DextraTheme.Muted);
            UiKit.Prefer(_modeHelp.rectTransform, -1f, 22f);

            _start = UiKit.Button(_panel, "Start", "Enter", UiKit.Style.Primary, StartClicked);
            UiKit.Prefer((RectTransform)_start.transform, 784f, 64f).minHeight = 64f;

            _error = UiKit.Label(_panel, "", DextraTheme.SizeSmall, DextraTheme.Muted);
            UiKit.Prefer(_error.rectTransform, -1f, 22f);
            _error.gameObject.SetActive(false);

            // Text buttons under the panel.
            RectTransform links = UiKit.NewRect(_column, "Links");
            UiKit.Prefer(links, 920f, 44f);
            var lg = UiKit.Stack(links, false, 16f);
            lg.childAlignment = TextAnchor.MiddleCenter;
            _replay = Link(links, "Watch last run", "F9", ReplayClicked);
            Link(links, "Controls", "F10", () => _shell.ToggleControls());
            Link(links, "Browse anatomy", "V", () => _shell.BrowseAnatomy());
            Button quit = null;
            quit = Link(links, "Quit", null, () => UiKit.InlineConfirm(quit, "Quit Dextra?", "Quit", "Cancel", Application.Quit));

            BuildTip();
        }

        Button Tile(Transform parent, string title, string subline, string key, out Text selectedTag, Action onClick)
        {
            Button b = UiKit.Button(parent, "", null, UiKit.Style.Ghost, onClick);
            var rt = (RectTransform)b.transform;
            LayoutElement le = UiKit.Prefer(rt, 380f, 150f);
            le.minHeight = 150f;

            Text t = UiKit.Label(rt, title, DextraTheme.SizeBody + 4, DextraTheme.Ink);
            UiKit.At(t.rectTransform, 24f, 28f, 260f, 34f);
            Text s = UiKit.Label(rt, subline, DextraTheme.SizeSecondary, DextraTheme.Muted);
            UiKit.At(s.rectTransform, 24f, 68f, 332f, 48f);
            s.alignment = TextAnchor.UpperLeft;
            RectTransform cap = UiKit.Keycap(rt, key);
            UiKit.Place(cap, new Vector2(1f, 0f), new Vector2(-20f, 20f), cap.sizeDelta);
            selectedTag = UiKit.Label(rt, "Selected", DextraTheme.SizeTag, DextraTheme.Peach, TextAnchor.MiddleRight);
            UiKit.Place(selectedTag.rectTransform, new Vector2(1f, 1f), new Vector2(-20f, -20f), new Vector2(120f, 24f));
            return b;
        }

        static RectTransform OptionRow(Transform parent, string label, string[] options, int selected, float width, string key,
            Action<int> onPick, out RectTransform segmented)
        {
            RectTransform row = UiKit.NewRect(parent, "Row_" + label);
            UiKit.Prefer(row, -1f, 52f);
            UiKit.Stack(row, false, 16f);

            Text l = UiKit.Label(row, label, DextraTheme.SizeTag, DextraTheme.Peach);
            UiKit.Prefer(l.rectTransform, 160f, 52f);
            segmented = UiKit.Segmented(row, options, selected, onPick);
            UiKit.Prefer(segmented, width, 52f);
            if (!string.IsNullOrEmpty(key))
            {
                RectTransform cap = UiKit.Keycap(row, key);
                UiKit.Prefer(cap, cap.sizeDelta.x, 24f);
            }
            return row;
        }

        static Button Link(Transform parent, string label, string key, Action onClick)
        {
            Button b = UiKit.Button(parent, label, key, UiKit.Style.Text, onClick);
            UiKit.Prefer((RectTransform)b.transform, key != null ? 240f : 120f, 44f); // 200 wrapped "Watch last run"
            return b;
        }

        // First-run tip, drawn where Dex's bubble sits (left 200, bottom 24, 480 wide).
        void BuildTip()
        {
            _tip = UiKit.Glass(_root, "Tip", DextraTheme.RadiusCard, DextraTheme.FillBar, true);
            UiKit.Place(_tip, new Vector2(0f, 0f), new Vector2(200f, 24f), new Vector2(480f, 156f));
            Text tag = UiKit.Label(_tip, "Dex", DextraTheme.SizeTag, DextraTheme.Peach);
            UiKit.At(tag.rectTransform, 24f, 20f, 200f, 20f);
            Text body = UiKit.Label(_tip, TipText, DextraTheme.SizeBody - 2, DextraTheme.Ink);
            body.alignment = TextAnchor.UpperLeft;
            UiKit.At(body.rectTransform, 24f, 46f, 432f, 52f);
            Button gotIt = UiKit.Button(_tip, "Got it", null, UiKit.Style.Secondary, () =>
            {
                ShellState.SeenTip = true;
                _tip.gameObject.SetActive(false);
            });
            UiKit.Place((RectTransform)gotIt.transform, new Vector2(1f, 0f), new Vector2(-16f, 14f), new Vector2(120f, 44f));
        }

        // ------------------------------------------------------------------ state

        public void Select(Procedure p)
        {
            Selected = p;
            Refresh();
        }

        public void CycleCase()
        {
            if (Selected != Procedure.Chole || _cases.Count < 2) return;
            _caseIndex = (_caseIndex + 1) % _cases.Count;
            UiKit.SetSegment(_caseSeg, _caseIndex);
            Refresh();
        }

        public void ToggleMode()
        {
            Mode = Mode == Ids.ModePractice ? Ids.ModeAssessed : Ids.ModePractice;
            UiKit.SetSegment(_modeSeg, Mode == Ids.ModeAssessed ? 1 : 0);
            Refresh();
        }

        /// <summary>Mode chosen outside Home (task_launch, -mode): shown the next time Home opens.</summary>
        public void SetMode(string mode)
        {
            if (mode != Ids.ModePractice && mode != Ids.ModeAssessed) return;
            Mode = mode;
            UiKit.SetSegment(_modeSeg, Mode == Ids.ModeAssessed ? 1 : 0);
            Refresh();
        }

        void Refresh()
        {
            bool chole = Selected == Procedure.Chole;
            UiKit.SetSelected(_tileChole, chole);
            UiKit.SetSelected(_tilePeg, !chole);
            _tagChole.gameObject.SetActive(chole);
            _tagPeg.gameObject.SetActive(!chole);

            _caseRow.gameObject.SetActive(chole);
            int i = Mathf.Clamp(_caseIndex, 0, _modalities.Count - 1);
            _mrLine.gameObject.SetActive(chole && _modalities.Count > 0 && NoticePill.IsLowConfidence(_modalities[i]));
            _roomRow.gameObject.SetActive(RoomRowVisible);
            _modeHelp.text = Mode == Ids.ModeAssessed ? AssessedHelp : PracticeHelp;
        }

        /// <summary>While a case loads the Start button reads "Loading…" and is disabled.</summary>
        public void SetLoading(bool loading)
        {
            Loading = loading;
            UiKit.SetLabel(_start, loading ? "Loading…" : "Start");
            UiKit.SetDisabled(_start, loading);
            if (loading) SetError(null);
        }

        /// <summary>One Muted line under Start (null hides it).</summary>
        public void SetError(string text)
        {
            _error.text = text ?? "";
            _error.gameObject.SetActive(!string.IsNullOrEmpty(text));
        }

        void StartClicked()
        {
            if (Loading) return;
            _shell.StartFromHome();
        }

        void ReplayClicked()
        {
            if (!_shell.PlayLatestReplay()) UiKit.SetDisabled(_replay, true, "No runs yet");
        }

        /// <summary>Home keys. Called by the shell each frame while Home is open and the Controls sheet is not.</summary>
        public void HandleKeys()
        {
            if (!IsOpen || Loading) return;
            if (Input.GetKeyDown(KeyCode.F1)) Select(Procedure.Peg);
            else if (Input.GetKeyDown(KeyCode.F2)) Select(Procedure.Chole);
            else if (Input.GetKeyDown(KeyCode.V)) CycleCase();
            else if (Input.GetKeyDown(KeyCode.M)) ToggleMode();
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) StartClicked();
        }

        // ------------------------------------------------------------------ open / close

        public void Open()
        {
            if (IsOpen) return;
            IsOpen = true;
            SetLoading(false);
            Refresh();
            UiKit.SetDisabled(_replay, false);
            _tip.gameObject.SetActive(UseOwnTip && !ShellState.SeenTip);
            _root.gameObject.SetActive(true);
            _root.SetAsFirstSibling(); // the Controls sheet and confirms draw above it
            _group.blocksRaycasts = true;
            Run(UiKit.Enter(_column, _group));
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
            yield return UiKit.Exit(_column, _group);
            if (!IsOpen) _root.gameObject.SetActive(false);
        }

        void Run(IEnumerator routine)
        {
            if (_anim != null) StopCoroutine(_anim);
            _anim = isActiveAndEnabled ? StartCoroutine(routine) : null;
        }
    }
}
