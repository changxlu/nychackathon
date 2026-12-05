using System.Globalization;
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
    /// Keys owned by the overlay and deliberately not used here: number keys (quiz answers)
    /// and T (push-to-talk). While the right mouse button is held the mouse and scroll belong to
    /// the camera (ScopeCamera.Panning) and the tip stays where it is.
    /// </summary>
    public class DesktopInput : MonoBehaviour
    {
        const string Help1 =
            "Tab: switch grasper (Q left, E right)   Mouse or arrows: left/right, up/down   W/S or scroll: away/toward";
        const string Help2 =
            "LMB or Space: close/open jaw (first grasp starts the task)   R: restart   M: practice/assessed (before start)   V: anatomy view   Hold T: talk   1-9: answer quiz";

        public Grasper Left, Right;
        public PegTransferTask Task;

        // Reachable volume for the tips, world meters. PegObject.ReachX/ReachZ follow these.
        static readonly Vector3 Min = new Vector3(-0.09f, -0.004f, -0.06f);
        static readonly Vector3 Max = new Vector3(0.09f, 0.10f, 0.06f);

        Grasper _active;
        Vector3 _lastMouse;
        bool _hasLastMouse;
        GUIStyle _label;

        void Start() { Select(Left != null ? Left : Right); }

        void Select(Grasper g)
        {
            if (g == null) return;
            _active = g;
            if (Left != null) Left.IsActive = Left == g;
            if (Right != null) Right.IsActive = Right == g;
        }

        /// <summary>True while the mouse is over an overlay button (quiz option, mic).</summary>
        static bool PointerOverUi()
        {
            EventSystem es = EventSystem.current;
            return es != null && es.IsPointerOverGameObject();
        }

        void Update()
        {
            // Number keys answer quiz cards in the overlay, so they do not select a grasper here.
            if (Input.GetKeyDown(KeyCode.Tab)) Select(_active == Left ? Right : Left);
            if (Input.GetKeyDown(KeyCode.Q)) Select(Left);
            if (Input.GetKeyDown(KeyCode.E)) Select(Right);

            if (Task != null)
            {
                // No start key (owner B decision 4c): the task starts at the first successful grasp.
                if (Input.GetKeyDown(KeyCode.R)) Task.Restart();
                if (Input.GetKeyDown(KeyCode.M)) Task.ToggleMode();
            }

            // Mouse delta from positions (no dependency on Input Manager axis names).
            Vector3 mouse = Input.mousePosition;
            Vector3 delta = _hasLastMouse ? mouse - _lastMouse : Vector3.zero;
            _lastMouse = mouse;
            _hasLastMouse = true;
            if (!Application.isFocused || delta.magnitude > 300f) delta = Vector3.zero; // focus regain jump
            bool panning = ScopeCamera.Panning; // right-drag moves the camera, not the tip
            if (panning) delta = Vector3.zero;

            if (_active == null) return;

            float metersPerPixel = 0.22f / Mathf.Max(1, Screen.height);
            float dt = Time.unscaledDeltaTime;
            const float keySpeed = 0.06f; // m/s

            Vector3 p = _active.TargetPosition;
            p.x += delta.x * metersPerPixel;
            p.y += delta.y * metersPerPixel;
            if (Input.GetKey(KeyCode.LeftArrow)) p.x -= keySpeed * dt;
            if (Input.GetKey(KeyCode.RightArrow)) p.x += keySpeed * dt;
            if (Input.GetKey(KeyCode.UpArrow)) p.y += keySpeed * dt;
            if (Input.GetKey(KeyCode.DownArrow)) p.y -= keySpeed * dt;
            if (Input.GetKey(KeyCode.W)) p.z += keySpeed * dt;
            if (Input.GetKey(KeyCode.S)) p.z -= keySpeed * dt;
            if (!panning) p.z += Input.mouseScrollDelta.y * 0.004f;

            p.x = Mathf.Clamp(p.x, Min.x, Max.x);
            p.y = Mathf.Clamp(p.y, Min.y, Max.y);
            p.z = Mathf.Clamp(p.z, Min.z, Max.z);
            _active.TargetPosition = p;

            // A click on an overlay button (quiz option, mic) belongs to the overlay, not the jaw.
            bool click = Input.GetMouseButtonDown(0) && !PointerOverUi();
            if (click || Input.GetKeyDown(KeyCode.Space)) _active.ToggleJaw();
        }

        void OnGUI()
        {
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
