using System;
using System.Threading.Tasks;
using SurgSim.Core;
using SurgSim.Overlay;
using SurgSim.Room;
using UnityEngine;
using UnityEngine.UI;

namespace SurgSim.Shell
{
    /// <summary>
    /// The Dextra shell's state machine (spec section 6): Home -> Task -> Debrief -> (Retry -> Task | Home),
    /// plus the Menu and Controls overlays. Added by Bootstrap after the OverlayRenderer exists, unless "-legacyHud".
    ///
    /// Owns: the Esc and F10 keys, the Home keys (through HomeScreen), ShellState.Active (hides the legacy IMGUI text)
    /// and ShellState.BlockWorldInput (true while Home, Debrief, the Menu, the Controls sheet or a confirm is open).
    /// Builds the Dextra.Modal (30) and Dextra.Dex (25) canvases, the notice pill (Dextra.Notice, 40), installs Dex
    /// (DexMascot.Install), installs the task HUD (TaskHud.Install, Dextra.Hud, 10) and shows or hides it, and opens
    /// the debrief (DebriefScreen.Build/Open, on Dextra.Modal). Keeps its own entries in OverlayRenderer.ReservedRects (Dex, dock, pill).
    ///
    /// Boot goes to Home. A task that starts without Home's Start button (task_launch, "-task chole_cvs") moves the
    /// shell to Task: chole_cvs becoming active, a session opening, or an accepted task_launch reply.
    /// Nothing here writes telemetry: tasks are started, restarted, ended and left only through their own methods.
    /// The Menu does not pause physics or the clock.
    ///
    /// "-skipHome" (headless checks, playtest.sh): boot straight to Task with the HUD on and Home closed, so
    /// BlockWorldInput starts false and scripted tools, keys and overlay clicks reach the scene; Dex stays, but
    /// the overlay draws hint and caption cards itself again (ExternalSpeech and HideMicButton off).
    /// The Esc menu, Controls sheet, Debrief and Home (after a debrief) still block as usual.
    /// </summary>
    [DefaultExecutionOrder(-50)] // before the tasks and inputs read keys, so BlockWorldInput is current for the frame
    public sealed class AppShell : MonoBehaviour
    {
        public const string LegacySwitch = "-legacyHud";
        /// <summary>Boot to Task, not Home, and keep the overlay's own hint/caption cards (headless checks).</summary>
        public const string SkipHomeSwitch = "-skipHome";
        /// <summary>Room the Home toggle loads when no "-site" was given (the launcher passes -site charite_or).</summary>
        public const string DefaultSiteId = "charite_or";

        public enum ShellScreen { Home, Task, Debrief }

        public static AppShell Instance { get; private set; }

        // Wired by Bootstrap before Start.
        public TelemetryHub Hub;
        public OverlayRenderer Overlay;
        public PegTransferTask Peg;
        public CholeCvsTask Chole;
        public CaseView View;
        public DesktopInput Desktop;
        public TaskLaunch Launch;

        public ShellScreen Current { get; private set; } = ShellScreen.Home;
        public bool MenuOpen { get { return _menu != null && _menu.IsOpen; } }
        public bool ControlsOpen { get { return _controls != null && _controls.IsOpen; } }
        /// <summary>A session is open (task_start written, no task_end yet).</summary>
        public bool TaskRunning { get { return Hub != null && Hub.TaskRunning; } }
        /// <summary>The chole_cvs scene is loaded (else the peg board is the task).</summary>
        public bool IsChole { get { return Chole != null && Chole.Active; } }
        /// <summary>Practice or assessed for the task on screen.</summary>
        public string Mode { get { return IsChole ? Chole.Mode : Peg != null ? Peg.Mode : Ids.ModePractice; } }

        public Canvas ModalCanvas { get; private set; }
        public Canvas DexCanvas { get; private set; }
        public NoticePill Notice { get; private set; }
        public DexMascot Dex { get; private set; }
        public TaskHud Hud { get; private set; }
        public HomeScreen Home { get { return _home; } }
        public DebriefScreen Debrief { get { return _debrief; } }

        /// <summary>Raised after Current changes.</summary>
        public event Action<ShellScreen> ScreenChanged;

        HomeScreen _home;
        EscMenu _menu;
        ControlsSheet _controls;
        SessionPlayback _playback;
        float _nextPlaybackLookup;
        bool _started, _starting, _wasReplaying, _replayFromHome, _replayFromDebrief, _feedbackShown;
        DebriefScreen _debrief;
        string _debriefSession, _debriefHeader;
        bool _prevCholeActive, _prevRunning;
        string _lastReply;
        int _blockUntilFrame = -1;
        bool _tipShown;
        // Home "Browse anatomy": Home steps aside for CaseView's explore view; a top bar offers Next and Home.
        bool _browsing, _browseExiting;
        RectTransform _browseBar;
        Text _browseLabel;
        string _browseShown;
        readonly System.Collections.Generic.List<Rect> _reserved = new System.Collections.Generic.List<Rect>();
        int _reservedW, _reservedH;
        float _nextReserved;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
            ShellState.Active = true;
        }

        void Start()
        {
            try
            {
                Build();
                _started = true;
            }
            catch (Exception e)
            {
                Debug.LogError("[AppShell] could not build the shell; the legacy HUD is back: " + e);
                ShellState.Active = false;
                ShellState.BlockWorldInput = false;
                enabled = false;
            }
        }

        const int DexOrder = 25, DexOverModalOrder = 35; // 35: above Dextra.Modal (30), below Dextra.Notice (40)

        void Build()
        {
            UiKit.EnsureEventSystem();
            ModalCanvas = UiKit.NewCanvas("Dextra.Modal", 30);
            DexCanvas = UiKit.NewCanvas("Dextra.Dex", DexOrder);
            Notice = NoticePill.Create(View, Chole);

            // The shell's notice pill (Dextra.Notice) replaces the overlay's own bottom-left box, which sits under Dex.
            if (Overlay != null) Overlay.HideNotice = true;

            try { Dex = DexMascot.Install(Overlay, DexCanvas); }
            catch (Exception e) { Debug.LogError("[AppShell] Dex could not be installed, continuing without him: " + e); }

            try
            {
                Hud = TaskHud.Install();
                Hud.MenuRequested += OpenMenu;
                Hud.KeysRequested += ToggleControls;
                Hud.HomeRequested += GoHomeScreen; // peg ended from the dock; peg.Restart() already ran
            }
            catch (Exception e) { Debug.LogError("[AppShell] the task HUD could not be installed, continuing without it: " + e); }

            // Room row: shown when a room is loaded ("-site") or the default site's files exist (SiteRoomStage.Use).
            SiteRoomStage stage = SiteRoomStage.Instance;
            bool roomOnByFlag = stage != null && stage.Room != null;
            bool roomAvailable = roomOnByFlag || DefaultRoomExists();

            _home = HomeScreen.Build(ModalCanvas.transform, this, roomAvailable, roomOnByFlag, Mode);
            _home.UseOwnTip = Dex == null;
            _menu = EscMenu.Build(ModalCanvas.transform, this);
            _debrief = DebriefScreen.Build(ModalCanvas.transform);
            _debrief.FeedbackReady += OnFeedback;
            BuildBrowseBar();
            _controls = ControlsSheet.Build(ModalCanvas.transform, CloseControls); // last: draws above the others

            if (Hub != null) Hub.TaskEnded += OnTaskEnded;
            _lastReply = Launch != null ? Launch.LastReply : null;
            if (Dex != null) Dex.SetMode(_home.Mode);

            if (RepoPaths.HasFlag(SkipHomeSwitch))
            {
                // Dex subscribed above; with ExternalSpeech off the overlay raises no speech events and draws the cards.
                if (Overlay != null) { Overlay.ExternalSpeech = false; Overlay.HideMicButton = false; }
                _home.Close();
                ShowHud(true);
                Current = ShellScreen.Task;
                Debug.Log("[AppShell] Dextra shell on, " + SkipHomeSwitch + ": no Home at boot, overlay draws hint and caption cards.");
                return;
            }
            ShowHud(false);
            Current = ShellScreen.Home;
            OpenHome();
            Debug.Log("[AppShell] Dextra shell on (" + LegacySwitch + " for the old HUD).");
        }

        static bool DefaultRoomExists()
        {
            try
            {
                SiteRoom room;
                string reason;
                return RoomFiles.Load(DefaultSiteId, out room, out reason) == RoomFileStatus.Ok;
            }
            catch { return false; }
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
            ShellState.Active = false;
            ShellState.BlockWorldInput = false;
            if (Hub != null) Hub.TaskEnded -= OnTaskEnded;
            if (_debrief != null) _debrief.FeedbackReady -= OnFeedback;
            if (Overlay != null) foreach (Rect r in _reserved) Overlay.ReservedRects.Remove(r);
            if (Hud != null)
            {
                Hud.MenuRequested -= OpenMenu;
                Hud.KeysRequested -= ToggleControls;
                Hud.HomeRequested -= GoHomeScreen;
                Destroy(Hud.Canvas != null ? Hud.Canvas.gameObject : Hud.gameObject);
            }
            if (ModalCanvas != null) Destroy(ModalCanvas.gameObject);
            if (DexCanvas != null) Destroy(DexCanvas.gameObject);
            if (Notice != null) Destroy(Notice.gameObject);
        }

        // ------------------------------------------------------------------ per frame

        void Update()
        {
            if (!_started) return;
            WatchReplay();
            WatchBrowse();
            WatchExternalStart();
            ReadKeys();

            bool block = (Current == ShellScreen.Home && _home.IsOpen) || Current == ShellScreen.Debrief
                         || MenuOpen || ControlsOpen || Time.frameCount <= _blockUntilFrame;
            ShellState.BlockWorldInput = block;

            // Dex talks on Home (first-run tip) and on the Debrief (feedback), so he sits above their scrim there;
            // under the Esc menu and the Controls sheet he stays below it.
            if (DexCanvas != null)
            {
                bool dexOnTop = (Current == ShellScreen.Home || Current == ShellScreen.Debrief) && !MenuOpen && !ControlsOpen;
                int order = dexOnTop ? DexOverModalOrder : DexOrder;
                if (DexCanvas.sortingOrder != order) DexCanvas.sortingOrder = order;
            }

            _prevCholeActive = IsChole;
            _prevRunning = TaskRunning;
        }

        void LateUpdate()
        {
            if (_started) UpdateReservedRects();
        }

        // Spec 1: cards avoid Dex and his bubble, the bottom dock and the notice pill (OverlayRenderer.ReservedRects,
        // canvas reference units, origin bottom-left). Recomputed when the window size changes, at most once a second.
        void UpdateReservedRects()
        {
            if (Overlay == null) return;
            if (Screen.width == _reservedW && Screen.height == _reservedH && Time.unscaledTime < _nextReserved) return;
            _reservedW = Screen.width;
            _reservedH = Screen.height;
            _nextReserved = Time.unscaledTime + 1f;

            foreach (Rect r in _reserved) Overlay.ReservedRects.Remove(r);
            _reserved.Clear();
            _reserved.Add(DexMascot.Reserved);
            if (Hud != null)
            {
                float s = Hud.Canvas != null && Hud.Canvas.scaleFactor > 0.01f ? Hud.Canvas.scaleFactor : 1f;
                Rect d = Hud.DockScreenRect;
                if (d.width > 0f) _reserved.Add(new Rect(d.x / s, d.y / s, d.width / s, d.height / s));
            }
            if (Notice != null && Notice.Pill != null)
            {
                Rect n = OverlayRenderer.ReservedRectOf(Notice.Pill);
                if (n.width > 0f) _reserved.Add(n);
                else _nextReserved = 0f; // the pill is hidden: measure again next frame it may be shown
            }
            Overlay.ReservedRects.AddRange(_reserved);
        }

        void ReadKeys()
        {
            if (Input.GetKeyDown(KeyCode.F10)) { ToggleControls(); return; }
            if (ControlsOpen)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) CloseControls();
                return;
            }
            if (Replaying && Input.GetKeyDown(KeyCode.Escape)) { StopReplay(); return; } // the HUD's "Exit" button
            switch (Current)
            {
                case ShellScreen.Home:
                    if (_browsing) { if (Input.GetKeyDown(KeyCode.Escape)) ExitBrowse(); } // V is CaseView's own key
                    else if (Input.GetKeyDown(KeyCode.F8)) ToggleInstructorView();
                    else _home.HandleKeys();
                    break;
                case ShellScreen.Task:
                    if (MenuOpen) _menu.HandleKeys();
                    else if (Input.GetKeyDown(KeyCode.Escape)) OpenMenu();
                    break;
                case ShellScreen.Debrief:
                    _debrief.HandleKeys(); // Esc Home, R Retry; F9 stays with SessionPlayback
                    break;
            }
        }

        // Spec 6: a task started from outside Home (task_launch, command line) moves the shell to Task.
        void WatchExternalStart()
        {
            string reply = Launch != null ? Launch.LastReply : null;
            bool newAccepted = !ReferenceEquals(reply, _lastReply) && reply != null && reply.Contains("\"accepted\":true");
            _lastReply = reply;

            if (Current != ShellScreen.Home || _starting || _replayFromHome) return;
            bool choleOpened = IsChole && !_prevCholeActive;
            bool sessionOpened = TaskRunning && !_prevRunning;
            if (choleOpened || sessionOpened || newAccepted) EnterTask();
        }

        // Spec 6: Home steps aside while a replay plays and comes back after it.
        void WatchReplay()
        {
            if (_playback == null && Time.unscaledTime >= _nextPlaybackLookup)
            {
                _nextPlaybackLookup = Time.unscaledTime + 1f;
                _playback = FindAnyObjectByType<SessionPlayback>();
            }
            bool replaying = _playback != null && _playback.IsReplaying;
            if (replaying == _wasReplaying) return;
            _wasReplaying = replaying;

            if (replaying)
            {
                if (Current == ShellScreen.Home) { _replayFromHome = true; CloseHome(); }
                else if (Current == ShellScreen.Debrief) { _replayFromDebrief = true; HideFeedback(); _debrief.Close(); } // it closes itself too
                else return;
                CloseControls();
                ShowHud(true); // the HUD shows its Replay chip and hides the dock while SessionPlayback plays
            }
            else if (_replayFromHome || _replayFromDebrief)
            {
                bool home = _replayFromHome;
                _replayFromHome = _replayFromDebrief = false;
                ShowHud(false);
                if (home && Current == ShellScreen.Home) OpenHome();
                else if (!home && Current == ShellScreen.Debrief) OpenDebrief(); // back to the same run's debrief
            }
        }

        // ------------------------------------------------------------------ transitions

        /// <summary>Home's Start: room, mode, then chole.Enter(case) or the peg board, then the HUD.</summary>
        public void StartFromHome()
        {
            if (_starting || Current != ShellScreen.Home) return;
            var _ = StartAsync();
        }

        async Task StartAsync()
        {
            _starting = true;
            _home.SetLoading(true);
            try
            {
                string mode = _home.Mode;
                ApplyRoom();
                if (Dex != null) Dex.SetMode(mode);

                if (_home.Selected == HomeScreen.Procedure.Chole)
                {
                    string caseId = _home.CaseId;
                    if (Chole == null) { _home.SetError("Lap chole is not available."); return; }
                    if (Chole.Active && Chole.CaseId != caseId) Chole.Leave();
                    if (!Chole.Active)
                    {
                        Chole.SetMode(mode);
                        bool ok = await Chole.Enter(caseId);
                        if (this == null) return; // Play stopped while loading
                        if (!ok) { _home.SetError("Case did not load. See the console."); return; }
                    }
                    else if (Chole.State != CholeCvsTask.TaskState.Idle) Chole.Restart();
                    Chole.SetMode(mode);
                }
                else
                {
                    if (Peg == null) { _home.SetError("Peg transfer is not available."); return; }
                    if (Chole != null && Chole.Active) Chole.Leave();
                    if (View != null && View.Showing && !View.Busy)
                    {
                        await View.Show(null);
                        if (this == null) return;
                    }
                    Peg.Restart();      // back to Idle; the first grasp starts the task
                    Peg.SetMode(mode);  // SetMode only works while Idle
                }
                EnterTask();
            }
            catch (Exception e)
            {
                Debug.LogError("[AppShell] Start failed: " + e);
                if (this != null && _home != null) _home.SetError("Could not start. See the console.");
            }
            finally
            {
                _starting = false;
                if (this != null && _home != null && _home.Loading) _home.SetLoading(false);
            }
        }

        void ApplyRoom()
        {
            if (!_home.RoomRowVisible) return;
            SiteRoomStage stage = SiteRoomStage.Instance;
            try
            {
                if (_home.RoomOn)
                {
                    if (stage != null && stage.Room != null) stage.SetVisible(true);
                    else if (!SiteRoomStage.Use(DefaultSiteId)) Debug.LogWarning("[AppShell] the operating room did not load; continuing without it.");
                }
                else if (stage != null) stage.SetVisible(false);
            }
            catch (Exception e) { Debug.LogError("[AppShell] operating room toggle failed: " + e); }
        }

        void EnterTask()
        {
            CloseMenu();
            HideBrowseBar();
            CloseHome();
            if (Notice != null) { Notice.ForceVisible = false; Notice.ModalityOverride = null; }
            ShowHud(true);
            SetScreen(ShellScreen.Task);
        }

        void OnTaskEnded(string sessionId)
        {
            if (!_started) return;
            CloseMenu();
            CloseControls();
            CloseHome();
            ShowHud(false);
            if (Notice != null)
            {
                Notice.ForceVisible = true; // always on the debrief
                Notice.ModalityOverride = View != null && View.Current != null ? View.Current.Modality : null;
            }
            SetScreen(ShellScreen.Debrief);
            _debriefSession = sessionId;
            _debriefHeader = Hub != null ? Hub.HeaderLine : null;
            OpenDebrief();
        }

        // F8 on Home: educator/instructor view (the debrief offers C's rubric and liability estimate) or student view.
        void ToggleInstructorView()
        {
            bool on = !ShellState.InstructorView;
            ShellState.InstructorView = on;
            if (Dex != null) Dex.SayFixed("Dex", ShellState.InstructorView ? "Instructor view is on." : "Student view is on.", 4f);
        }

        void OpenDebrief()
        {
            try { _debrief.Open(_debriefSession, _debriefHeader, RetryFromDebrief, HomeFromDebrief); }
            catch (Exception e)
            {
                Debug.LogError("[AppShell] debrief could not open; back to Home. The run is saved: " + e);
                HomeFromDebrief();
            }
        }

        // Spec 3.5: feedback[0] from C's score JSON, verbatim, in Dex's bubble while the debrief is up.
        void OnFeedback(string text)
        {
            if (Dex == null || string.IsNullOrEmpty(text) || Current != ShellScreen.Debrief || !_debrief.IsOpen) return;
            Dex.SayFixed("Dex", text, 0f);
            _feedbackShown = true;
        }

        void HideFeedback()
        {
            if (_feedbackShown && Dex != null) Dex.HideBubble();
            _feedbackShown = false;
        }

        /// <summary>Debrief Retry: same task, case and mode.</summary>
        public void RetryFromDebrief()
        {
            if (_debrief.IsOpen) _debrief.Close();
            HideFeedback();
            RestartCurrent();
            EnterTask();
        }

        /// <summary>Debrief Home: leave the case (or reset the pegs) and show Home.</summary>
        public void HomeFromDebrief()
        {
            if (_debrief.IsOpen) _debrief.Close();
            HideFeedback();
            LeaveToHome();
        }

        /// <summary>Leave to Home from anywhere: chole.Leave() (an open run is closed without task_end) or peg.Restart().</summary>
        public void LeaveToHome()
        {
            if (IsChole) Chole.Leave();
            else if (Peg != null) Peg.Restart();
            GoHomeScreen();
        }

        void GoHomeScreen()
        {
            CloseMenu();
            CloseControls();
            ShowHud(false);
            if (Notice != null) { Notice.ForceVisible = false; Notice.ModalityOverride = null; }
            SetScreen(ShellScreen.Home);
            OpenHome();
        }

        // Home plus the first-run tip in Dex's bubble ("Got it" sets dextra.seenTip).
        void OpenHome()
        {
            _home.Open();
            if (Dex == null || ShellState.SeenTip) return;
            _tipShown = true;
            Dex.ShowTip(HomeScreen.TipText, "Got it", () => { ShellState.SeenTip = true; _tipShown = false; });
        }

        void CloseHome()
        {
            _home.Close();
            if (_tipShown && Dex != null) Dex.HideBubble();
            _tipShown = false;
        }

        void SetScreen(ShellScreen s)
        {
            if (Current == s) return;
            Current = s;
            _blockUntilFrame = Time.frameCount; // the key that changed screens must not also reach the scene
            var handler = ScreenChanged;
            if (handler != null)
            {
                try { handler(s); }
                catch (Exception e) { Debug.LogError("[AppShell] a ScreenChanged listener threw: " + e); }
            }
        }

        void ShowHud(bool on)
        {
            if (Hud == null) return;
            try { Hud.Show(on); }
            catch (Exception e) { Debug.LogError("[AppShell] TaskHud.Show(" + on + ") failed: " + e); }
        }

        // ------------------------------------------------------------------ actions for the HUD, Menu and Home

        /// <summary>Restart the task on screen: chole.Restart() or peg.Restart() (an open run is closed without task_end).</summary>
        public void RestartCurrent()
        {
            if (IsChole) Chole.Restart();
            else if (Peg != null) Peg.Restart();
        }

        /// <summary>chole_cvs End task (task_end). The debrief opens on TelemetryHub.TaskEnded.</summary>
        public void EndCholeTask()
        {
            if (IsChole) Chole.EndTask();
        }

        /// <summary>Peg "End now? Yes": reset the pegs (no task_end) and go Home. The peg task ends itself after transfer_back.</summary>
        public void EndPegToHome()
        {
            if (Peg != null) Peg.Restart();
            GoHomeScreen();
        }

        public void OpenMenu()
        {
            // During a replay the HUD's Menu button reads "Exit": it ends the replay, from any screen.
            if (Replaying) { StopReplay(); return; }
            if (Current != ShellScreen.Task || MenuOpen) return;
            CloseControls();
            _menu.Open();
        }

        public void CloseMenu()
        {
            if (!MenuOpen) return;
            _menu.Close();
            _blockUntilFrame = Time.frameCount;
        }

        public void ToggleControls()
        {
            if (ControlsOpen) CloseControls();
            else if (_controls != null) _controls.Open();
        }

        public void CloseControls()
        {
            if (!ControlsOpen) return;
            _controls.Close();
            _blockUntilFrame = Time.frameCount;
        }

        bool Replaying { get { return _playback != null && _playback.IsReplaying; } }

        /// <summary>Ends a replay; WatchReplay then puts back Home or the debrief it came from.</summary>
        public void StopReplay()
        {
            if (Replaying) _playback.Stop(null);
        }

        // ------------------------------------------------------------------ browse anatomy

        /// <summary>
        /// Home "Browse anatomy" (a secondary aid): Home steps aside and CaseView shows the next case (orbit with the
        /// mouse). A top bar shows the case with "Next" (V) and "Home" (Esc). Cycling past the last case, or Home,
        /// puts the peg board and Home back.
        /// </summary>
        public void BrowseAnatomy()
        {
            if (View == null || View.Busy || Current != ShellScreen.Home || _starting) return;
            _browsing = true;
            _browseShown = null;
            CloseHome();
            if (_browseBar != null) { _browseBar.gameObject.SetActive(true); _browseBar.SetAsLastSibling(); }
            if (_browseLabel != null) _browseLabel.text = "Loading…";
            if (!View.Showing) { var _ = View.Next(); }
        }

        void BrowseNext()
        {
            if (_browsing && View != null && !View.Busy) { var _ = View.Next(); }
        }

        void WatchBrowse()
        {
            if (!_browsing || _browseExiting || View == null || View.Busy) return;
            if (!View.Showing) { ExitBrowse(); return; } // V or Next went past the last case: the peg board is back
            string id = View.Current != null ? View.Current.CaseId : null;
            if (id == _browseShown || _browseLabel == null) return;
            _browseShown = id;
            string modality = View.Current != null ? View.Current.Modality : null;
            _browseLabel.text = "Anatomy · " + id + " · " + (NoticePill.IsLowConfidence(modality) ? "MR" : "CT");
        }

        async void ExitBrowse()
        {
            if (!_browsing || _browseExiting) return;
            _browseExiting = true;
            try
            {
                if (View != null && View.Showing)
                {
                    while (View.Busy) { await Task.Yield(); if (this == null) return; }
                    await View.Show(null);
                    if (this == null) return;
                }
            }
            catch (Exception e) { Debug.LogError("[AppShell] leaving the anatomy view failed: " + e); }
            finally { _browseExiting = false; }
            if (!_browsing) return; // a task started meanwhile
            HideBrowseBar();
            if (Current == ShellScreen.Home) OpenHome();
        }

        void HideBrowseBar()
        {
            _browsing = false;
            if (_browseBar != null) _browseBar.gameObject.SetActive(false);
        }

        void BuildBrowseBar()
        {
            _browseBar = UiKit.Glass(ModalCanvas.transform, "BrowseBar", DextraTheme.RadiusCard, DextraTheme.FillBar, true);
            UiKit.Place(_browseBar, new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(720f, 72f));
            _browseLabel = UiKit.Label(_browseBar, "", DextraTheme.SizeBody, DextraTheme.Ink);
            UiKit.At(_browseLabel.rectTransform, 24f, 0f, 380f, 72f);
            Button next = UiKit.Button(_browseBar, "Next", "V", UiKit.Style.Ghost, BrowseNext);
            UiKit.Place((RectTransform)next.transform, new Vector2(1f, 0.5f), new Vector2(-176f, 0f), new Vector2(136f, 48f));
            Button home = UiKit.Button(_browseBar, "Home", "Esc", UiKit.Style.Secondary, ExitBrowse);
            UiKit.Place((RectTransform)home.transform, new Vector2(1f, 0.5f), new Vector2(-16f, 0f), new Vector2(148f, 48f));
            _browseBar.gameObject.SetActive(false);
        }

        /// <summary>Replays the latest session. False when SessionPlayback refused (no runs yet, or none installed).</summary>
        public bool PlayLatestReplay()
        {
            if (_playback == null) _playback = FindAnyObjectByType<SessionPlayback>();
            if (_playback == null) return false;
            return _playback.PlayLatest();
        }
    }
}
