using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using SurgSim.Core;
using SurgSim.Room;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Home screen with a Simulate button, then a scripted demonstration of laparoscopic
    /// cholecystectomy (gallbladder removal) on one case inside the operating room. Each press of
    /// Space plays the next of five parts at a human pace, from A's step_targets.json.
    ///
    /// It is a demonstration, not a task attempt: the chole parts are paused, no tool action is
    /// raised, so no session is opened, no event is written and nothing reaches the scorer
    /// (AGENTS.md 2.6). Esc returns to the home screen. "-noHome" (or batch mode, "-task",
    /// "-case", "-replay", "-taskLaunch", "-overlayDebug") starts on the peg board as before.
    /// </summary>
    public class DemoFlow : MonoBehaviour
    {
        public CholeCvsTask Chole;
        public DesktopInput DesktopInput;
        public Grasper Left, Right;
        public Camera Cam;

        public string CaseId = "case_001";
        public string SiteId = "charite_or";
        public KeyCode NextKey = KeyCode.Space;
        public KeyCode HomeKey = KeyCode.Escape;

        public static readonly string[] Titles =
        {
            "Retract the gallbladder",
            "Clear the triangle and expose the cystic plate",
            "Confirm the critical view of safety",
            "Clip the cystic duct and the cystic artery",
            "Divide the duct and the artery, remove the gallbladder",
        };

        const string Notice = "Not for clinical use. Training only. De-identified public scan.";

        enum Phase { Off, Home, Loading, Intro, Waiting, Playing, Finished }

        /// <summary>How many of the five parts have finished playing.</summary>
        public int PartsDone { get; private set; }
        public bool HomeShown { get { return _phase == Phase.Home; } }
        public bool InDemo { get { return _phase >= Phase.Loading; } }

        Phase _phase = Phase.Off;
        string _error;
        Targets _targets;
        Transform _caseRoot;
        Transform _body;
        Vector3 _bodyRestPos;
        Quaternion _bodyRestRot;
        Vector3 _pivot;
        Vector3 _taskCamPos;
        Quaternion _taskCamRot;
        float _taskFar;
        Vector3 _leftHome;
        readonly List<GameObject> _made = new List<GameObject>();
        readonly List<KeyValuePair<MeshFilter, Mesh>> _swapped = new List<KeyValuePair<MeshFilter, Mesh>>();
        readonly List<Behaviour> _disabled = new List<Behaviour>();
        readonly List<Behaviour> _homeLocked = new List<Behaviour>();
        GUIStyle _title, _text, _small, _button;
        Coroutine _routine;
        bool _tipBlock, _tipBlockSaved;

        /// <summary>False when a switch asks for something else; Bootstrap then installs the Dextra shell as on main.</summary>
        public static bool Wanted()
        {
            if (Application.isBatchMode) return false;
            foreach (string f in new[] { "-shell", "-legacyHud", "-noHome", "-task", "-case", "-replay", "-taskLaunch", "-overlayDebug", "-executeMethod" })
                if (RepoPaths.HasFlag(f)) return false;
            return true;
        }

        void Start()
        {
            bool skip = !Wanted();
            _phase = skip ? Phase.Off : Phase.Home;
            LockHome(!skip);
        }

        // Behind the home screen no task or case key may act (F2, V, Space on the peg board).
        void LockHome(bool locked)
        {
            if (!locked)
            {
                foreach (Behaviour b in _homeLocked) if (b != null) b.enabled = true;
                _homeLocked.Clear();
                return;
            }
            var all = new Behaviour[] { Chole, Chole != null ? Chole.View : null, DesktopInput, InstrumentRack.Instance,
                                        Chole != null ? Chole.PegTask : null,
                                        FindAnyObjectByType<SessionPlayback>() }; // F9 would capture the locked states
            foreach (Behaviour b in all)
                if (b != null && b.enabled && !_homeLocked.Contains(b)) { b.enabled = false; _homeLocked.Add(b); }
        }

        void Update()
        {
            if (_phase == Phase.Off || _phase == Phase.Home || _phase == Phase.Loading) return;

            // The task scene was left some other way (F1, V): tidy up and show the home screen.
            if (Chole == null || !Chole.Active) { Stop(false); return; }
            if (Input.GetKeyDown(HomeKey)) { Stop(true); return; }

            if (Input.GetKeyDown(NextKey))
            {
                if (_phase == Phase.Waiting && PartsDone < Titles.Length) Run(Play(PartsDone));
                else if (_phase == Phase.Finished) Stop(true);
            }
        }

        void Run(IEnumerator routine)
        {
            if (_routine != null) StopCoroutine(_routine);
            _routine = StartCoroutine(Guard(routine));
        }

        // A part that throws must not leave the demo stuck in Playing.
        IEnumerator Guard(IEnumerator routine)
        {
            while (true)
            {
                bool more;
                try { more = routine.MoveNext(); }
                catch (Exception e)
                {
                    Debug.LogError("[DemoFlow] part threw and was skipped: " + e);
                    if (_phase == Phase.Playing) FinishPart();
                    else if (_phase == Phase.Intro) _phase = Phase.Waiting;
                    yield break;
                }
                if (!more) yield break;
                yield return routine.Current;
            }
        }

        // ------------------------------------------------------------------------------------------
        // Enter and leave

        /// <summary>The Simulate button: room on, case loaded as the chole scene, then the fly-in.</summary>
        public void Simulate()
        {
            if (_phase != Phase.Home && _phase != Phase.Off) return;
            _error = null;
            LockHome(false);
            _phase = Phase.Loading;
            Run(Open());
        }

        IEnumerator Open()
        {
            if (Chole == null) { Fail("the chole task is not wired"); yield break; }
            TelemetryHub hub = TelemetryHub.Instance;
            if (hub != null && hub.TaskRunning) { Fail("a task is running; finish it first"); yield break; }

            SiteRoomStage stage = SiteRoomStage.Instance;
            if (stage != null && !stage.Open(SiteId)) Debug.LogWarning("[DemoFlow] no operating room: " + stage.Error);

            if (Chole.Active) Chole.Leave();
            Task<bool> enter = Chole.Enter(CaseId);
            while (!enter.IsCompleted) yield return null;
            if (enter.IsFaulted || !enter.Result || Chole.Scene == null)
            {
                Fail("could not open " + CaseId + " (see the Console; run 'git lfs pull' if meshes are missing)");
                yield break;
            }

            CholeScene scene = Chole.Scene;
            _caseRoot = scene.Case.transform;
            _targets = LoadTargets(CaseId);
            if (_targets == null) { Chole.Leave(); Fail("no usable step_targets.json for " + CaseId); yield break; }

            // From here nothing but this script moves the scene.
            Chole.PartsPaused = true;
            // Scripted straight-line moves cross organs on the way in; the tip blocker would stop them short.
            _tipBlock = TipBlocker.Enabled;
            TipBlocker.Enabled = false;
            _tipBlockSaved = true;
            Disable(DesktopInput);
            Disable(InstrumentRack.Instance);
            Disable(Chole.GetComponent<CholeHud>());
            if (Cam != null) Disable(Cam.GetComponent<ScopeCamera>());

            _body = scene.GallbladderBody;
            _bodyRestPos = _body.position;
            _bodyRestRot = _body.rotation;
            _pivot = scene.NeckPivot;
            PartsDone = 0;
            if (Left != null) _leftHome = Left.TargetPosition;

            _phase = Phase.Intro;
            if (Cam != null)
            {
                _taskCamPos = Cam.transform.position;
                _taskCamRot = Cam.transform.rotation;
                _taskFar = Cam.farClipPlane;
                Cam.farClipPlane = Mathf.Max(_taskFar, 30f);

                // Room view: patient supine, so the room's up is the case's anterior (-Z).
                Vector3 up = Dir(0f, 0f, -1f), feet = Dir(0f, -1f, 0f), side = Dir(1f, 0f, 0f);
                Vector3 from = scene.Target + up * 0.75f + feet * 1.25f + side * 0.45f;
                Quaternion look = Quaternion.LookRotation(scene.Target - from, up);
                Cam.transform.SetPositionAndRotation(from, look);

                float waited = 0f;
                while (stage != null && stage.Room != null && stage.Placed.Count == 0 && waited < 10f)
                {
                    waited += Time.unscaledDeltaTime;
                    yield return null;
                }
                yield return Wait(2.0f);
                for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 3.5f)
                {
                    float k = Ease(t);
                    Cam.transform.SetPositionAndRotation(Vector3.Lerp(from, _taskCamPos, k), Quaternion.Slerp(look, _taskCamRot, k));
                    yield return null;
                }
                Cam.transform.SetPositionAndRotation(_taskCamPos, _taskCamRot);
            }
            _phase = Phase.Waiting;
        }

        void Fail(string why)
        {
            Debug.LogError("[DemoFlow] " + why);
            _error = why;
            Restore();
            _phase = Phase.Home;
            LockHome(true);
        }

        void Stop(bool leaveScene)
        {
            if (_routine != null) { StopCoroutine(_routine); _routine = null; }
            Restore();
            if (leaveScene && Chole != null && Chole.Active) Chole.Leave();
            _phase = Phase.Home;
            LockHome(true);
        }

        void Restore()
        {
            foreach (KeyValuePair<MeshFilter, Mesh> s in _swapped) if (s.Key != null) s.Key.sharedMesh = s.Value;
            _swapped.Clear();
            foreach (GameObject go in _made) if (go != null) Destroy(go);
            _made.Clear();
            if (_body != null)
            {
                foreach (Transform p in _body) if (p.name.StartsWith("Patch_plate_")) p.gameObject.SetActive(true);
                _body.gameObject.SetActive(true);
                _body.SetPositionAndRotation(_bodyRestPos, _bodyRestRot);
            }
            _body = null;
            GameObject patches = GameObject.Find("CholeDissectionPatches");
            if (patches != null) foreach (Transform p in patches.transform) p.gameObject.SetActive(true);
            if (Cam != null && _taskFar > 0f) Cam.farClipPlane = _taskFar;
            _taskFar = 0f;
            if (Chole != null) Chole.PartsPaused = false;
            if (_tipBlockSaved) { TipBlocker.Enabled = _tipBlock; _tipBlockSaved = false; }
            foreach (Behaviour b in _disabled) if (b != null) b.enabled = true;
            _disabled.Clear();
            PartsDone = 0;
        }

        void Disable(Behaviour b)
        {
            if (b == null || !b.enabled) return;
            b.enabled = false;
            _disabled.Add(b);
        }

        // ------------------------------------------------------------------------------------------
        // The five parts

        IEnumerator Play(int part)
        {
            _phase = Phase.Playing;
            switch (part)
            {
                case 0: yield return Retract(); break;
                case 1: yield return Clear(); break;
                case 2: yield return CriticalView(); break;
                case 3: yield return Clip(); break;
                default: yield return Divide(); break;
            }
            FinishPart();
        }

        void FinishPart()
        {
            PartsDone++;
            _phase = PartsDone >= Titles.Length ? Phase.Finished : Phase.Waiting;
        }

        // 1. The left grasper goes to the fundus, then the gallbladder turns about its neck.
        IEnumerator Retract()
        {
            Vector3 fundus = Chole.Scene.FundusEnd;
            Vector3 local = _body.InverseTransformPoint(fundus);
            if (Left != null) yield return MoveTip(Left, fundus, 2.0f);
            yield return Wait(0.5f);

            Vector3 pull = Dir(_targets.sight.pull_dir);
            Vector3 axis = Vector3.Cross(fundus - _pivot, pull);
            if (axis.sqrMagnitude < 1e-12f) axis = Vector3.right;
            axis.Normalize();
            float deg = _targets.sight.pull_deg > 0f ? _targets.sight.pull_deg : 35f;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 3.5f)
            {
                Turn(axis, deg * Ease(t));
                if (Left != null) Left.TargetPosition = _body.TransformPoint(local);
                yield return null;
            }
            Turn(axis, deg);
            if (Left != null) Left.TargetPosition = _body.TransformPoint(local);
            Physics.SyncTransforms();
        }

        void Turn(Vector3 axis, float deg)
        {
            Quaternion q = Quaternion.AngleAxis(deg, axis);
            _body.SetPositionAndRotation(_pivot + q * (_bodyRestPos - _pivot), q * _bodyRestRot);
        }

        // 2. The hook sweeps the triangle; the covering patches go one by one.
        IEnumerator Clear()
        {
            InstrumentBase hook = Equip(Ids.Hook);
            var patches = new List<Transform>();
            GameObject root = GameObject.Find("CholeDissectionPatches");
            if (root != null) foreach (Transform p in root.transform) if (p.gameObject.activeSelf) patches.Add(p);
            // The cystic plate patches ride on the gallbladder, not under the patch root.
            foreach (Transform p in _body) if (p.name.StartsWith("Patch_plate_") && p.gameObject.activeSelf) patches.Add(p);

            Sweep[] sweep = _targets.steps.clear_triangle != null ? _targets.steps.clear_triangle.sweep : null;
            int stops = Mathf.Max(patches.Count, sweep != null ? sweep.Length : 0);
            for (int i = 0; i < stops; i++)
            {
                Vector3 to = i < patches.Count ? patches[i].position
                           : World(sweep[Mathf.Min(i, sweep.Length - 1)].front);
                if (hook != null) yield return MoveTip(hook, to, 1.0f);
                if (i < patches.Count)
                {
                    Transform p = patches[i];
                    Vector3 scale = p.localScale;
                    for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.7f)
                    {
                        p.localScale = scale * (1f - Ease(t));
                        yield return null;
                    }
                    p.gameObject.SetActive(false);
                    p.localScale = scale;
                }
                else yield return Wait(0.3f);
            }
            if (hook != null) yield return MoveTip(hook, hook.Home, 1.2f);
        }

        // 3. The camera moves to A's checked sight position and holds on the two structures.
        IEnumerator CriticalView()
        {
            if (Cam == null) yield break;
            Vector3 lookAt = World(_targets.steps.critical_view.look_at);
            Vector3 to = World(_targets.sight.camera);
            Vector3 fwd = lookAt - to;
            Vector3 up = Vector3.ProjectOnPlane(_taskCamRot * Vector3.up, fwd);
            if (up.sqrMagnitude < 1e-8f) up = Vector3.up;
            Quaternion rot = Quaternion.LookRotation(fwd, up);
            Vector3 from = Cam.transform.position;
            Quaternion fromRot = Cam.transform.rotation;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 4.0f)
            {
                float k = Ease(t);
                Cam.transform.SetPositionAndRotation(Vector3.Lerp(from, to, k), Quaternion.Slerp(fromRot, rot, k));
                yield return null;
            }
            Cam.transform.SetPositionAndRotation(to, rot);
            yield return Wait(2.5f);
        }

        // 4. Three clips on the duct, then three on the artery.
        IEnumerator Clip()
        {
            InstrumentBase applier = Equip(Ids.ClipApplier);
            foreach (ClipStep step in new[] { _targets.steps.clip_duct, _targets.steps.clip_artery })
            {
                if (step == null || step.clips == null) continue;
                float cutS = step == _targets.steps.clip_duct ? CutS(_targets.steps.divide_duct) : CutS(_targets.steps.divide_artery);
                foreach (Mark stop in step.clips)
                {
                    Vector3 pos = World(stop.pos);
                    if (applier != null) yield return MoveTip(applier, pos, 1.3f);
                    yield return Wait(0.35f);
                    // s runs from the gallbladder: a clip before the cut leaves with the specimen.
                    MakeClip(pos, Dir(stop.tangent), Dir(stop.approach), stop.s < cutS);
                    yield return Wait(0.35f);
                }
            }
            if (applier != null) yield return MoveTip(applier, applier.Home, 1.2f);
        }

        static float CutS(CutStep step) { return step != null && step.cut != null ? step.cut.s : -1f; }

        void MakeClip(Vector3 pos, Vector3 tangent, Vector3 approach, bool onSpecimen)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "DemoClip";
            Collider c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);
            Vector3 across = Vector3.Cross(tangent, approach);
            if (across.sqrMagnitude < 1e-8f) across = Vector3.right;
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(across.normalized, tangent));
            go.transform.localScale = new Vector3(0.0016f, 0.0012f, 0.0075f);
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.material.color = new Color(0.82f, 0.82f, 0.86f);
            if (onSpecimen && _body != null) go.transform.SetParent(_body, true);
            _made.Add(go);
        }

        // 5. Scissors cut each tube between its clips; the gallbladder leaves with its stumps.
        IEnumerator Divide()
        {
            InstrumentBase scissors = Equip(Ids.Scissors);
            CholeScene scene = Chole.Scene;
            foreach (CutStep step in new[] { _targets.steps.divide_duct, _targets.steps.divide_artery })
            {
                if (step == null || step.cut == null) continue;
                Vector3 pos = World(step.cut.pos);
                if (scissors != null) yield return MoveTip(scissors, pos, 1.6f);
                yield return Wait(0.5f);
                TubeModel tube = scene.Tube(step.structure);
                if (tube != null) Cut(tube, pos);
                yield return Wait(0.6f);
            }
            if (scissors != null) yield return MoveTip(scissors, scissors.Home, 1.2f);

            // Out toward the left port.
            Vector3 start = _body.position;
            Vector3 grab = Left != null ? Left.TargetPosition : start;
            Vector3 exit = Left != null ? Left.Pivot : start + (_taskCamPos - start) * 0.8f;
            Vector3 move = (exit - grab) * 0.85f;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 4.0f)
            {
                float k = Ease(t);
                _body.position = start + move * k;
                if (Left != null) Left.TargetPosition = grab + move * k;
                yield return null;
            }
            _body.gameObject.SetActive(false);
            if (Left != null) Left.TargetPosition = _leftHome;
        }

        // Splits the tube's meshes at the plane through 'at' across the tube. The gallbladder side
        // becomes a child of the gallbladder; a 3 mm gap is left open between the halves.
        void Cut(TubeModel tube, Vector3 at)
        {
            float s = tube.ParamOf(at);
            Vector3 n = tube.TangentAt(s);
            float side = Mathf.Sign(Vector3.Dot(tube.PointAt(0f) - at, n)); // s = 0 is the gallbladder end
            if (side == 0f) side = -1f;
            const float gap = 0.0015f;

            foreach (MeshFilter f in tube.Structure.GetComponentsInChildren<MeshFilter>())
            {
                Mesh mesh = f.sharedMesh;
                if (mesh == null || !mesh.isReadable) continue;
                Vector3[] v = mesh.vertices;
                int[] tris = mesh.triangles;
                var stay = new List<int>(tris.Length);
                var go = new List<int>(tris.Length);
                Matrix4x4 m = f.transform.localToWorldMatrix;
                for (int i = 0; i + 2 < tris.Length; i += 3)
                {
                    Vector3 c = m.MultiplyPoint3x4((v[tris[i]] + v[tris[i + 1]] + v[tris[i + 2]]) / 3f);
                    float d = Vector3.Dot(c - at, n) * side;
                    List<int> into = d > gap ? go : d < -gap ? stay : null;
                    if (into == null) continue;
                    into.Add(tris[i]); into.Add(tris[i + 1]); into.Add(tris[i + 2]);
                }

                Mesh stayMesh = Instantiate(mesh);
                stayMesh.subMeshCount = 1;
                stayMesh.triangles = stay.ToArray();
                Mesh goMesh = Instantiate(mesh);
                goMesh.subMeshCount = 1;
                goMesh.triangles = go.ToArray();

                _swapped.Add(new KeyValuePair<MeshFilter, Mesh>(f, mesh));
                f.sharedMesh = stayMesh;

                var stump = new GameObject("DemoStump_" + tube.Id);
                stump.transform.SetPositionAndRotation(f.transform.position, f.transform.rotation);
                stump.transform.localScale = f.transform.lossyScale;
                stump.AddComponent<MeshFilter>().sharedMesh = goMesh;
                Renderer src = f.GetComponent<Renderer>();
                if (src != null) stump.AddComponent<MeshRenderer>().sharedMaterials = src.sharedMaterials;
                stump.transform.SetParent(_body, true);
                _made.Add(stump);
            }
        }

        // ------------------------------------------------------------------------------------------
        // Helpers

        // The right hand's instrument, placed at the grasper's port. Null (the part still plays) if the rack refuses.
        InstrumentBase Equip(string toolId)
        {
            InstrumentRack rack = InstrumentRack.Instance;
            if (rack == null || Right == null || !rack.Equip(Right, toolId)) return null;
            InstrumentBase inst = rack.Get(toolId);
            if (inst == null) return null;
            inst.Pivot = Right.Pivot;
            inst.Home = Right.Home;
            inst.ActionHeld = false;
            if (!inst.Visible) inst.SetVisible(true);
            if (Right.gameObject.activeSelf) Right.SetVisible(false);
            return inst;
        }

        IEnumerator MoveTip(Grasper g, Vector3 to, float seconds)
        {
            Vector3 from = g.TargetPosition;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / seconds)
            {
                g.TargetPosition = Vector3.Lerp(from, to, Ease(t));
                yield return null;
            }
            g.TargetPosition = to;
        }

        IEnumerator MoveTip(InstrumentBase inst, Vector3 to, float seconds)
        {
            Vector3 from = inst.TargetPosition;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / seconds)
            {
                inst.TargetPosition = Vector3.Lerp(from, to, Ease(t));
                yield return null;
            }
            inst.TargetPosition = to;
        }

        static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime) yield return null;
        }

        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        // A's files are glTF axes; the importer negates x (pipeline/README.md). No scale, no other flip.
        Vector3 World(float[] p) { return _caseRoot.TransformPoint(new Vector3(-p[0], p[1], p[2])); }
        Vector3 Dir(float[] d) { return Dir(d[0], d[1], d[2]); }
        Vector3 Dir(float x, float y, float z) { return _caseRoot.TransformDirection(new Vector3(-x, y, z)).normalized; }

        static Targets LoadTargets(string caseId)
        {
            try
            {
                string path = Path.Combine(CaseLoader.AssetsRoot ?? "", caseId, "step_targets.json");
                if (!File.Exists(path)) return null;
                Targets t = JsonUtility.FromJson<Targets>(File.ReadAllText(path));
                bool ok = t != null && t.sight != null && Is3(t.sight.camera) && Is3(t.sight.pull_dir)
                       && t.steps != null && t.steps.critical_view != null && Is3(t.steps.critical_view.look_at);
                return ok ? t : null;
            }
            catch (Exception e)
            {
                Debug.LogError("[DemoFlow] reading step_targets.json: " + e.Message);
                return null;
            }
        }

        static bool Is3(float[] v) { return v != null && v.Length == 3; }

        [Serializable] class Targets { public Sight sight; public Steps steps; }
        [Serializable] class Sight { public float[] camera; public float[] pull_dir; public float pull_deg; }
        [Serializable] class Steps
        {
            public ClearStep clear_triangle;
            public ViewStep critical_view;
            public ClipStep clip_duct, clip_artery;
            public CutStep divide_duct, divide_artery;
        }
        [Serializable] class ClearStep { public Sweep[] sweep; }
        [Serializable] class Sweep { public float[] front; }
        [Serializable] class ViewStep { public float[] look_at; }
        [Serializable] class ClipStep { public string structure; public Mark[] clips; }
        [Serializable] class CutStep { public string structure; public Mark cut; }
        [Serializable] class Mark { public float s; public float[] pos; public float[] tangent; public float[] approach; }

        // ------------------------------------------------------------------------------------------
        // Screen

        void OnGUI()
        {
            if (_phase == Phase.Off) return;
            GUI.depth = -1000;
            if (_title == null)
            {
                _title = new GUIStyle(GUI.skin.label) { fontSize = 34, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                _text = new GUIStyle(GUI.skin.label) { fontSize = 18, alignment = TextAnchor.MiddleCenter, wordWrap = true };
                _small = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleCenter, wordWrap = true };
                _button = new GUIStyle(GUI.skin.button) { fontSize = 22 };
            }
            float w = Screen.width, h = Screen.height;

            if (_phase == Phase.Home || _phase == Phase.Loading)
            {
                Fill(new Rect(0, 0, w, h), new Color(0.05f, 0.07f, 0.10f, 1f));
                GUI.Label(new Rect(0, h * 0.24f, w, 50), "Surgical rehearsal", _title);
                GUI.Label(new Rect(0, h * 0.24f + 56, w, 30), "Laparoscopic cholecystectomy (gallbladder removal)", _text);
                if (_phase == Phase.Loading) GUI.Label(new Rect(0, h * 0.5f, w, 30), "Loading the operating room and " + CaseId + "...", _text);
                else
                {
                    if (GUI.Button(new Rect(w * 0.5f - 130, h * 0.5f - 10, 260, 60), "Simulate", _button)) Simulate();
                    if (GUI.Button(new Rect(w * 0.5f - 130, h * 0.5f + 66, 260, 34), "Free practice (peg board)")) { LockHome(false); _phase = Phase.Off; }
                    if (_error != null) GUI.Label(new Rect(w * 0.1f, h * 0.5f + 112, w * 0.8f, 44), "Could not start: " + _error, _small);
                }
                GUI.Label(new Rect(0, h - 40, w, 30), Notice, _small);
                return;
            }

            string line1, line2;
            if (_phase == Phase.Intro) { line1 = "Operating room, " + CaseId; line2 = "Moving to the laparoscope view"; }
            else if (_phase == Phase.Finished) { line1 = "Gallbladder removed"; line2 = "Space or Esc: home screen"; }
            else
            {
                int n = Mathf.Min(PartsDone, Titles.Length - 1);
                line1 = "Step " + (n + 1) + " of " + Titles.Length + ": " + Titles[n];
                line2 = _phase == Phase.Playing ? "" : PartsDone == 0 ? "Press Space to begin" : "Press Space to continue";
                if (_phase == Phase.Waiting && PartsDone > 0)
                    line1 = "Done: " + Titles[PartsDone - 1] + ".  Next, step " + (n + 1) + " of " + Titles.Length + ": " + Titles[n];
            }
            Fill(new Rect(0, h - 96, w, 96), new Color(0f, 0f, 0f, 0.55f));
            GUI.Label(new Rect(10, h - 92, w - 20, 30), line1, _text);
            GUI.Label(new Rect(10, h - 62, w - 20, 24), line2, _text);
            GUI.Label(new Rect(10, h - 34, w - 20, 30), "Scripted demonstration, not a scored attempt. " + Notice + "   Esc: home", _small);
        }

        static void Fill(Rect r, Color c)
        {
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        void OnDestroy() { Restore(); LockHome(false); }
    }
}
