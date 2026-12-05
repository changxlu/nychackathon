using System.Globalization;
using SurgSim.Shell;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SurgSim
{
    /// <summary>
    /// Mouse and keyboard fallback for both graspers (legacy UnityEngine.Input).
    /// Mouse moves the active tip left/right and up/down; W/S or scroll moves it away/toward
    /// the camera. Each grasper keeps its own jaw state, so a hand-off is: hold with one,
    /// Tab, bring the other tip to the object, close it. The first grasper then opens by itself.
    ///
    /// Workspace. The reach box (Min, Max), the three movement axes and the mouse scale are
    /// fields, not constants. Their defaults are the peg board's. A task scene with another camera
    /// (chole_cvs) sets them with SetWorkspace and puts the peg-board values back with
    /// ResetWorkspace when it is left. While ShowHud is false the scene draws its own text.
    ///
    /// The peg transfer task has no start key (owner B decision 4c): it starts at the first
    /// successful grasp. R and M act on the peg task only while that task component is enabled.
    ///
    /// Keys owned by the overlay and deliberately not used here: number keys (quiz answers)
    /// and T (push-to-talk). While the right mouse button is held the mouse and scroll belong to
    /// the camera (ScopeCamera.Panning) and the tip stays where it is.
    ///
    /// Shell gate (demo-shell-spec section 1): while ShellState.BlockWorldInput (Home, menu, debrief,
    /// controls sheet, an inline confirm) nothing here acts: no movement, jaw, hand switch, R or M. While
    /// the pointer is over UI the mouse does not move the tip or close the jaw; keys still work. M is
    /// ignored while a session is open. With the shell active (ShellState.Active) the IMGUI text is off.
    /// </summary>
    public class DesktopInput : MonoBehaviour
    {
        const string Help1 =
            "Tab: switch grasper (Q left, E right)   Mouse or arrows: left/right, up/down   W/S or scroll: away/toward";
        const string Help2 =
            "LMB or Space: close/open jaw (first grasp starts the task)   R: restart   M: practice/assessed (before start)   V: anatomy view   Hold T: talk   1-9: answer quiz";
        const string Help3 = "F2: chole_cvs task on case_001 (while no task is running)";

        /// <summary>Peg-board reach box, world meters. PegObject.ReachX/ReachZ follow these.</summary>
        public static readonly Vector3 DefaultMin = new Vector3(-0.09f, 0.001f, -0.06f);
        public static readonly Vector3 DefaultMax = new Vector3(0.09f, 0.10f, 0.06f);
        /// <summary>Peg-board mouse scale: tip travel for a mouse move of one screen height, meters.</summary>
        public const float DefaultMetersPerScreenHeight = 0.22f;

        public Grasper Left, Right;
        public PegTransferTask Task;

        /// <summary>Reachable volume for the tips, world meters, axis-aligned.</summary>
        public Vector3 Min = DefaultMin;
        public Vector3 Max = DefaultMax;
        /// <summary>World directions the tip moves in for: mouse or arrows right, mouse or arrows up, W or scroll up (away).</summary>
        public Vector3 AxisRight = Vector3.right;
        public Vector3 AxisUp = Vector3.up;
        public Vector3 AxisAway = Vector3.forward;
        /// <summary>Tip travel for a mouse move of one screen height, meters.</summary>
        public float MetersPerScreenHeight = DefaultMetersPerScreenHeight;
        /// <summary>Draw the peg-board status and help in the top-left corner. A task scene with its own HUD turns it off.</summary>
        public bool ShowHud = true;

        /// <summary>The grasper of the hand input is moving now (its hand may hold another instrument).</summary>
        public Grasper Active { get { return _active; } }

        /// <summary>The scene's DesktopInput, or null.</summary>
        public static DesktopInput Instance { get; private set; }

        public const string LegacyHudSwitch = "-legacyHud";
        static int _legacyHudFlag = -1; // -1 unread, 0 absent, 1 present

        /// <summary>
        /// True while the Dextra shell owns the screen: the older IMGUI text (DesktopInput, CaseView, CholeHud,
        /// InstrumentRack, PlaybackHud, SiteRoomStage) returns early from OnGUI. "-legacyHud" keeps it on.
        /// </summary>
        public static bool LegacyGuiHidden
        {
            get
            {
                if (!ShellState.Active) return false;
                if (_legacyHudFlag < 0) _legacyHudFlag = RepoPaths.HasFlag(LegacyHudSwitch) ? 1 : 0;
                return _legacyHudFlag == 0;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { _legacyHudFlag = -1; Instance = null; }

        Grasper _active;
        Vector3 _lastMouse;
        bool _hasLastMouse;
        GUIStyle _label;

        void Awake() { if (Instance == null) Instance = this; }

        void OnDestroy() { if (Instance == this) Instance = null; }

        void Start() { if (_active == null) Select(Left != null ? Left : Right); }

        void OnEnable() { _hasLastMouse = false; } // no jump from where the mouse went while this was off

        /// <summary>Makes g the hand input moves (Left or Right). Same as Q, E or Tab. Null is ignored.</summary>
        public void Select(Grasper g)
        {
            if (g == null) return;
            _active = g;
            if (Left != null) Left.IsActive = Left == g;
            if (Right != null) Right.IsActive = Right == g;
        }

        /// <summary>
        /// Moves the workspace: reach box in world meters, and the directions the tip moves in
        /// (normally the camera's right, up and forward). metersPerScreenHeight &lt;= 0 keeps the current scale.
        /// </summary>
        public void SetWorkspace(Vector3 min, Vector3 max, Vector3 axisRight, Vector3 axisUp, Vector3 axisAway, float metersPerScreenHeight)
        {
            Min = Vector3.Min(min, max);
            Max = Vector3.Max(min, max);
            if (axisRight.sqrMagnitude > 1e-8f) AxisRight = axisRight.normalized;
            if (axisUp.sqrMagnitude > 1e-8f) AxisUp = axisUp.normalized;
            if (axisAway.sqrMagnitude > 1e-8f) AxisAway = axisAway.normalized;
            if (metersPerScreenHeight > 0f) MetersPerScreenHeight = metersPerScreenHeight;
        }

        /// <summary>Back to the peg-board reach box, world axes and mouse scale.</summary>
        public void ResetWorkspace()
        {
            Min = DefaultMin;
            Max = DefaultMax;
            AxisRight = Vector3.right;
            AxisUp = Vector3.up;
            AxisAway = Vector3.forward;
            MetersPerScreenHeight = DefaultMetersPerScreenHeight;
        }

        /// <summary>True while the mouse is over a raycast-target UI element (shell glass, overlay card, button).</summary>
        public static bool PointerOverUi()
        {
            EventSystem es = EventSystem.current;
            return es != null && es.IsPointerOverGameObject();
        }

        void Update()
        {
            // Mouse delta from positions (no dependency on Input Manager axis names). Tracked every frame,
            // also while blocked, so the tip does not jump when the gate opens again.
            Vector3 mouse = Input.mousePosition;
            Vector3 delta = _hasLastMouse ? mouse - _lastMouse : Vector3.zero;
            _lastMouse = mouse;
            _hasLastMouse = true;

            // A shell screen has the keyboard and mouse: nothing reaches the scene.
            if (ShellState.BlockWorldInput) return;

            // Number keys answer quiz cards in the overlay, so they do not select a grasper here.
            if (Input.GetKeyDown(KeyCode.Tab)) Select(_active == Left ? Right : Left);
            if (Input.GetKeyDown(KeyCode.Q)) Select(Left);
            if (Input.GetKeyDown(KeyCode.E)) Select(Right);

            // While another task scene is shown the peg task component is disabled and these do nothing.
            if (Task != null && Task.isActiveAndEnabled)
            {
                // No start key (owner B decision 4c): the task starts at the first successful grasp.
                if (Input.GetKeyDown(KeyCode.R)) Task.Restart();
                // Mode only before the session opens (spec section 6).
                TelemetryHub hubNow = TelemetryHub.Instance;
                if (Input.GetKeyDown(KeyCode.M) && !(hubNow != null && hubNow.TaskRunning)) Task.ToggleMode();
            }

            if (!Application.isFocused || delta.magnitude > 300f) delta = Vector3.zero; // focus regain jump
            bool panning = ScopeCamera.Panning; // right-drag moves the camera, not the tip
            if (panning) delta = Vector3.zero;
            // The mouse over a panel, card or button belongs to the UI: it neither moves the tip nor scrolls depth.
            bool overUi = PointerOverUi();
            if (overUi) delta = Vector3.zero;

            if (_active == null) return;

            float metersPerPixel = MetersPerScreenHeight / Mathf.Max(1, Screen.height);
            float dt = Time.unscaledDeltaTime;
            const float keySpeed = 0.06f; // m/s

            float right = delta.x * metersPerPixel;
            float up = delta.y * metersPerPixel;
            float away = panning || overUi ? 0f : Input.mouseScrollDelta.y * 0.004f; // scroll belongs to the camera while panning
            if (Input.GetKey(KeyCode.LeftArrow)) right -= keySpeed * dt;
            if (Input.GetKey(KeyCode.RightArrow)) right += keySpeed * dt;
            if (Input.GetKey(KeyCode.UpArrow)) up += keySpeed * dt;
            if (Input.GetKey(KeyCode.DownArrow)) up -= keySpeed * dt;
            if (Input.GetKey(KeyCode.W)) away += keySpeed * dt;
            if (Input.GetKey(KeyCode.S)) away -= keySpeed * dt;

            // Only real input moves the tip. Without this guard the clamp below pulled the active tool back into
            // the reach box every frame with no input at all, fighting scripted poses (autopilot, scripted demo)
            // whenever no shell screen blocked this component, e.g. under -skipHome.
            if (right != 0f || up != 0f || away != 0f)
            {
                Vector3 p = _active.TargetPosition + AxisRight * right + AxisUp * up + AxisAway * away;
                p.x = Mathf.Clamp(p.x, Min.x, Max.x);
                p.y = Mathf.Clamp(p.y, Min.y, Max.y);
                p.z = Mathf.Clamp(p.z, Min.z, Max.z);
                _active.TargetPosition = p;
            }

            // A click on an overlay button (quiz option, mic) belongs to the overlay, not the jaw.
            // A hidden grasper is swapped out for an instrument (InstrumentRack): the action is the
            // instrument's, and the parked grasper must not bite at its park point.
            bool click = Input.GetMouseButtonDown(0) && !overUi;
            if ((click || Input.GetKeyDown(KeyCode.Space)) && _active.gameObject.activeSelf) _active.ToggleJaw();
        }

        void OnGUI()
        {
            if (!ShowHud || LegacyGuiHidden) return;
            if (_label == null)
            {
                _label = new GUIStyle(GUI.skin.label);
                _label.wordWrap = true;
            }

            // Top-left only. The overlay owns the other screen areas: mic and clinical notice along
            // the bottom, captions bottom-centre, listening pill top-centre, cards top-right.
            float w = Mathf.Max(380f, Screen.width * 0.5f - 230f);
            GUILayout.BeginArea(new Rect(10f, 8f, w, Mathf.Max(100f, Screen.height - 16f)));

            // Persistent training-only label (AGENTS.md: training only, never clinical).
            GUILayout.Label("Not for clinical use. Simulated training task.", _label);

            TelemetryHub hub = TelemetryHub.Instance;
            string status = "";
            if (Task != null)
            {
                status = "FLS peg transfer [" + Task.Mode + "]  " + PhaseText();
                if (hub != null && Task.Current != PegTransferTask.Phase.Idle)
                    status += "   t=" + hub.TaskTime.ToString("F1", CultureInfo.InvariantCulture) + " s   drops=" + Task.Drops;
            }
            if (_active != null) status += "   active: " + _active.ToolId;
            if (hub != null) status += "   ws clients: " + hub.ClientCount;
            GUILayout.Label(status, _label);
            GUILayout.Label(Help1, _label);
            GUILayout.Label(Help2, _label);
            GUILayout.Label(Help3, _label);
            GUILayout.Label(ScopeCamera.HelpText, _label);
            if (hub != null && Task != null && Task.Current == PegTransferTask.Phase.Done && hub.SessionPath != null)
                GUILayout.Label("Saved: " + hub.SessionPath, _label);

            GUILayout.EndArea();
        }

        string PhaseText()
        {
            int outCount = Task.Board != null ? Task.Board.CountOn(false) : 0;
            int backCount = Task.Board != null ? Task.Board.CountOn(true) : 0;
            switch (Task.Current)
            {
                case PegTransferTask.Phase.Idle: return "ready: grasp an object to start";
                case PegTransferTask.Phase.TransferOut: return "move all objects to the right pegs (" + outCount + "/6)";
                case PegTransferTask.Phase.TransferBack: return "move all objects back to the left pegs (" + backCount + "/6)";
                default: return "complete. Press R to go again";
            }
        }
    }
}
