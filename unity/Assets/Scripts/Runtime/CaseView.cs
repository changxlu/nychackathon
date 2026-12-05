using System;
using System.Threading.Tasks;
using SurgSim.Overlay;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Anatomy view: shows one of A's cases instead of the peg board, so a case can be inspected and
    /// the overlay can anchor to its structures. V cycles peg board -> each case -> peg board while
    /// no task is running. "-case &lt;case_id&gt;" on the command line opens a case at start.
    ///
    /// Default camera is anterior: it looks from the patient's front, superior up, so the patient's
    /// right is on the viewer's left (the liver sits on the left of the screen). Drag with the left
    /// mouse button to orbit, drag with the right button to pan, scroll to zoom, Backspace or Home
    /// to recentre. View only: no task, no telemetry, no scoring here.
    ///
    /// A task that plays on a case (chole_cvs) loads it through ShowForTask instead. Then TaskMode
    /// is true: the peg board is hidden but the tools stay visible and desktop input stays on, and
    /// this view does not orbit, does not answer V and draws no text. The task owns the camera.
    /// </summary>
    public class CaseView : MonoBehaviour
    {
        public PegTransferSceneBuilder Board;
        public PegTransferTask Task;
        public DesktopInput DesktopInput;
        public Grasper[] Tools;
        public Camera Cam;

        public CaseLoader Current { get; private set; }
        public bool Busy { get; private set; }
        public bool Showing { get { return Current != null; } }
        /// <summary>True while the shown case is the scene of a task (ShowForTask), not the explore view.</summary>
        public bool TaskMode { get; private set; }
        /// <summary>Why the last Show or ShowForTask failed, or null.</summary>
        public string LastError { get; private set; }

        /// <summary>Frame in which this view last placed the camera. ScopeCamera stands aside while it is recent.</summary>
        public static int LastCameraFrame = -10;

        string[] _cases = new string[0];
        int _index = -1; // -1 = peg board
        Vector3 _pegCamPos;
        Quaternion _pegCamRot;
        bool _pegCamSaved;
        Vector3 _focus;
        Vector3 _homeFocus;
        float _distance = 0.5f, _yaw, _pitch;
        Vector3 _lastMouse;
        bool _hasLastMouse;
        GUIStyle _label;

        void Start()
        {
            _cases = CaseLoader.ListCases();
            // With "-task chole_cvs" the task opens the case itself (and reads "-case" as its case).
            string arg = RepoPaths.Arg("-case");
            if (!string.IsNullOrEmpty(arg) && !CholeCvsTask.RequestedOnCommandLine) { var _ = Show(arg); }
        }

        /// <summary>For the overlay: structure ID to Transform, or null.</summary>
        public Transform Resolve(string structureId)
        {
            if (Current == null) return null;
            AnatomyStructure s = Current.Find(structureId);
            return s != null ? s.transform : null;
        }

        void Update()
        {
            TelemetryHub hub = TelemetryHub.Instance;
            bool taskIdle = (Task == null || Task.Current == PegTransferTask.Phase.Idle || Task.Current == PegTransferTask.Phase.Done)
                         && (hub == null || !hub.TaskRunning);
            // In TaskMode the task decides what V does (it has to take its own scene down first).
            // Under a shell screen (Home, menu, debrief) V and the mouse belong to that screen, not the view.
            bool blocked = SurgSim.Shell.ShellState.BlockWorldInput;
            if (!TaskMode && !blocked && Input.GetKeyDown(KeyCode.V) && !Busy && taskIdle) { var _ = Next(); }
            if (!Showing || Cam == null || TaskMode) return; // no orbit in a task: the left button is the tool action
            if (blocked) { _hasLastMouse = false; return; }

            Vector3 mouse = Input.mousePosition;
            Vector3 delta = _hasLastMouse ? mouse - _lastMouse : Vector3.zero;
            _lastMouse = mouse;
            _hasLastMouse = true;
            if (Input.GetMouseButton(0) && delta.magnitude < 300f)
            {
                _yaw += delta.x * 0.3f;
                _pitch = Mathf.Clamp(_pitch - delta.y * 0.3f, -85f, 85f);
            }
            else if (Input.GetMouseButton(ScopeCamera.PanButton) && delta.magnitude < 300f)
            {
                // Pan: the point under the cursor at the focus depth stays under the cursor.
                float metersPerPixel = 2f * _distance * Mathf.Tan(0.5f * Cam.fieldOfView * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
                _focus -= (Cam.transform.right * delta.x + Cam.transform.up * delta.y) * metersPerPixel;
            }
            if (Input.GetKeyDown(ScopeCamera.ResetKey) || Input.GetKeyDown(ScopeCamera.ResetKeyAlt)) _focus = _homeFocus;
            _distance = Mathf.Clamp(_distance * (1f - Input.mouseScrollDelta.y * 0.08f), 0.08f, 3f);
            PlaceCamera();
        }

        /// <summary>Peg board -> first case -> ... -> last case -> peg board.</summary>
        public Task<bool> Next()
        {
            _cases = CaseLoader.ListCases();
            int next = _index + 1;
            return Show(next < _cases.Length ? _cases[next] : null);
        }

        /// <summary>Shows the case, or the peg board when caseId is null. False if the case failed to load.</summary>
        public Task<bool> Show(string caseId) { return ShowInternal(caseId, false); }

        /// <summary>
        /// Loads the case as the scene of a task: same loader, no flip and no scale, peg board hidden,
        /// tools visible, desktop input on, camera left to the caller. A failed load puts the peg
        /// board back and is NOT logged here: the reason is in LastError, for the task to report once.
        /// </summary>
        public Task<bool> ShowForTask(string caseId) { return ShowInternal(caseId, true); }

        async Task<bool> ShowInternal(string caseId, bool forTask)
        {
            if (Busy) { LastError = "a case is still loading"; return false; }
            Busy = true;
            LastError = null;
            try
            {
                if (Current != null) { Destroy(Current.gameObject); Current = null; }
                TaskMode = false;

                if (string.IsNullOrEmpty(caseId))
                {
                    _index = -1;
                    SetPegBoardVisible(true);
                    if (forTask) LastError = "no case ID given";
                    return !forTask;
                }

                var go = new GameObject("Case_" + caseId);
                var loader = go.AddComponent<CaseLoader>();
                loader.LogErrors = !forTask;
                bool ok = await loader.LoadAsync(caseId);
                if (this == null) return false; // Play stopped while loading
                if (!ok)
                {
                    LastError = loader.Error;
                    Destroy(go);
                    _index = -1;
                    SetPegBoardVisible(true);
                    return false;
                }

                Current = loader;
                _index = Array.IndexOf(_cases, caseId);
                if (forTask)
                {
                    TaskMode = true;
                    ApplyView(false, true);
                    return true;
                }
                SetPegBoardVisible(false);

                Bounds b = loader.WorldBounds();
                _focus = b.center;
                _homeFocus = _focus;
                float fov = Cam != null ? Cam.fieldOfView : 40f;
                _distance = Mathf.Max(0.15f, b.extents.magnitude / Mathf.Sin(fov * 0.5f * Mathf.Deg2Rad) * 0.85f);
                _yaw = 0f;
                _pitch = 0f;
                PlaceCamera();
                return true;
            }
            finally
            {
                Busy = false;
            }
        }

        // Yaw 0, pitch 0 = anterior view: camera on the patient's front (-Z in Unity), looking +Z, +Y up.
        void PlaceCamera()
        {
            if (Cam == null) return;
            Quaternion rot = Quaternion.Euler(_pitch, _yaw, 0f);
            Cam.transform.position = _focus + rot * new Vector3(0f, 0f, -_distance);
            Cam.transform.rotation = rot;
            LastCameraFrame = Time.frameCount;
        }

        // Peg board shown: tools live. Explore view of a case: tools hidden, input off.
        void SetPegBoardVisible(bool visible) { ApplyView(visible, visible); }

        // boardVisible: the peg board and its objects. toolsLive: tools shown and desktop input on
        // (true on the peg board and in a task scene, false in the explore view).
        void ApplyView(bool boardVisible, bool toolsLive)
        {
            if (Cam != null)
            {
                if (!boardVisible && !_pegCamSaved)
                {
                    _pegCamPos = Cam.transform.position;
                    _pegCamRot = Cam.transform.rotation;
                    _pegCamSaved = true;
                }
                else if (boardVisible && _pegCamSaved)
                {
                    Cam.transform.SetPositionAndRotation(_pegCamPos, _pegCamRot);
                    _pegCamSaved = false;
                }
            }
            if (Board != null)
            {
                Board.gameObject.SetActive(boardVisible);
                foreach (PegObject obj in Board.Objects) if (obj != null) obj.gameObject.SetActive(boardVisible); // seated objects are scene roots
            }
            if (Tools != null)
            {
                foreach (Grasper g in Tools)
                {
                    if (g == null) continue;
                    g.ShadowOnBoard = boardVisible; // the depth-cue disc lies on the board; there is none in a case
                    g.SetVisible(toolsLive);
                }
            }
            if (DesktopInput != null) DesktopInput.enabled = toolsLive; // no tools in the explore view
            _hasLastMouse = false;
        }

        void OnGUI()
        {
            if (!Showing || TaskMode) return; // a task scene draws its own text, including the notice below
            if (DesktopInput.LegacyGuiHidden) return; // the Dextra shell draws the notice and case line
            if (_label == null) { _label = new GUIStyle(GUI.skin.label); _label.wordWrap = true; }
            float w = Mathf.Max(380f, Screen.width * 0.5f - 230f);
            GUILayout.BeginArea(new Rect(10f, 8f, w, Mathf.Max(100f, Screen.height - 16f)));
            // Every screen that shows scan-derived anatomy carries this (AGENTS.md).
            GUILayout.Label("Not for clinical use. Training only. De-identified public scan.", _label);
            GUILayout.Label("Anatomy view: " + Current.CaseId + " (" + Current.Modality + ")   " + Current.Structures.Count + " structures, " + Current.Triangles + " triangles", _label);
            GUILayout.Label("Source: " + Current.Source, _label);
            // AGENTS.md 4.6: every view of a case that is not CT shows a low-confidence notice.
            if (!string.Equals(Current.Modality, "CT", StringComparison.OrdinalIgnoreCase))
                GUILayout.Label("Low confidence: this case comes from " + Current.Modality + ", where automatic segmentation is less reliable than on CT.", _label);
            GUILayout.Label("Anterior view: the patient's right is on your left.   Drag: orbit   Right-drag: pan   Scroll: zoom   Backspace: recentre   V: next case / peg board   F1: peg board   F2: chole task", _label);
            GUILayout.EndArea();
        }
    }
}
