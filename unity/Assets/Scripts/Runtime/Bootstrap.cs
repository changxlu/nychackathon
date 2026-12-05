using System;
using SurgSim.Core;
using SurgSim.Overlay;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Builds the whole peg transfer scene from code after any scene loads (an empty scene is enough),
    /// and the task that can replace it with a case scene (CholeCvsTask).
    /// Skips itself if a TelemetryHub already exists, so a hand-built scene can take over later,
    /// or when the command line contains -noBootstrap.
    /// </summary>
    public static class Bootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Build()
        {
            if (TelemetryHub.Instance != null) return;
            if (RepoPaths.HasFlag("-noBootstrap")) return;

            Application.runInBackground = true; // keep streaming telemetry when the window loses focus

            // PhysX defaults assume meter-sized bodies. Set from code because no ProjectSettings
            // asset is committed; these must be set before any collider is created.
            Physics.defaultContactOffset = 0.0005f;       // default 1 cm is larger than our 6 mm objects
            Physics.defaultSolverIterations = 10;         // default 6
            Physics.defaultSolverVelocityIterations = 4;  // default 1
            Physics.sleepThreshold = 0.001f;              // default 0.005 lets a body moving at 10 cm/s fall asleep
            Time.fixedDeltaTime = 0.01f;                  // default 0.02: a dropped object moves 2 cm per step at 1 m/s

            var root = new GameObject("SurgSim");

            Camera cam = SetupCamera();
            if (cam.GetComponent<ScopeCamera>() == null) cam.gameObject.AddComponent<ScopeCamera>(); // right-drag pan, right+scroll zoom
            SetupAudioListener(cam);
            SetupLight();

            var hub = root.AddComponent<TelemetryHub>();

            var boardGo = new GameObject("PegTransferBoard");
            var board = boardGo.AddComponent<PegTransferSceneBuilder>();
            board.Build();

            // Ports sit above and behind the board on the camera side, like trocars either side of the scope.
            Grasper left = MakeGrasper(Ids.GrasperL, new Vector3(-0.10f, 0.20f, -0.14f), new Vector3(-0.03f, 0.05f, 0f), new Color(0.25f, 0.60f, 0.95f));
            Grasper right = MakeGrasper(Ids.GrasperR, new Vector3(0.10f, 0.20f, -0.14f), new Vector3(0.03f, 0.05f, 0f), new Color(0.95f, 0.45f, 0.30f));
            hub.RegisterTool(left);
            hub.RegisterTool(right);

            var task = root.AddComponent<PegTransferTask>();
            task.Board = board;
            task.Tools = new[] { left, right };

            var input = root.AddComponent<DesktopInput>();
            input.Left = left;
            input.Right = right;
            input.Task = task;

            OverlayRenderer overlay = WireOverlay(hub);

            // Anatomy view of A's cases (V key, or -case <case_id>). The overlay anchors to its structures.
            var view = root.AddComponent<CaseView>();
            view.Board = board;
            view.Task = task;
            view.DesktopInput = input;
            view.Tools = new[] { left, right };
            view.Cam = cam;
            if (overlay != null && !RepoPaths.HasFlag("-overlayDebug")) overlay.ResolveStructure = view.Resolve;

            // chole_cvs on one of A's cases (F2, or "-task chole_cvs"). Idle while the peg board is shown.
            var chole = root.AddComponent<CholeCvsTask>();
            chole.View = view;
            chole.PegTask = task;
            chole.DesktopInput = input;
            chole.Left = left;
            chole.Right = right;
            chole.Cam = cam;

            // Contract 4 task_launch from the web app, behind "-taskLaunch" until B and C have tested it together.
            var launch = root.AddComponent<TaskLaunch>();
            launch.Hub = hub;
            launch.Peg = task;
            launch.Chole = chole;
            launch.View = view;

            // Operating room around any loaded case ("-site <site_id>", contracts/environment.md). Display only.
            root.AddComponent<SurgSim.Room.SiteRoomStage>();

            // Dextra shell (Home, HUD, Dex, menus, debrief), unless "-legacyHud" keeps the old IMGUI text.
            // On this comparison branch DemoFlow's home screen is the default; "-shell" or any launch switch gives main's behaviour. One home screen at a time.
            if (DemoFlow.Wanted())
            {
                // Home screen and the spacebar-stepped scripted demonstration ("-noHome" skips it). Writes no session.
                var demo = root.AddComponent<DemoFlow>();
                demo.Chole = chole;
                demo.DesktopInput = input;
                demo.Left = left;
                demo.Right = right;
                demo.Cam = cam;
            }
            else if (!RepoPaths.HasFlag(SurgSim.Shell.AppShell.LegacySwitch)) InstallShell(root, hub, overlay, task, chole, view, input, launch);
        }

        static void InstallShell(GameObject root, TelemetryHub hub, OverlayRenderer overlay, PegTransferTask peg,
            CholeCvsTask chole, CaseView view, DesktopInput input, TaskLaunch launch)
        {
            try
            {
                if (overlay != null) overlay.bottomInsetPixels = 112f; // cards stay above the bottom dock
                var shell = root.AddComponent<SurgSim.Shell.AppShell>();
                shell.Hub = hub;
                shell.Overlay = overlay;
                shell.Peg = peg;
                shell.Chole = chole;
                shell.View = view;
                shell.Desktop = input;
                shell.Launch = launch;
            }
            catch (Exception e)
            {
                Debug.LogError("[Bootstrap] shell install failed, continuing without it: " + e);
            }
        }

        static Grasper MakeGrasper(string toolId, Vector3 pivot, Vector3 home, Color color)
        {
            var go = new GameObject(toolId);
            var g = go.AddComponent<Grasper>();
            g.Init(toolId, pivot, home, color);
            return g;
        }

        static Camera SetupCamera()
        {
            Camera cam = Camera.main;
            if (cam == null && Camera.allCamerasCount > 0) cam = Camera.allCameras[0]; // an untagged camera
            if (cam == null)
            {
                var go = new GameObject("Main Camera");
                go.tag = "MainCamera";
                cam = go.AddComponent<Camera>();
            }
            cam.transform.position = new Vector3(0f, 0.17f, -0.20f);
            cam.transform.LookAt(new Vector3(0f, 0.012f, 0f));
            cam.fieldOfView = 40f;
            cam.nearClipPlane = 0.02f;
            cam.farClipPlane = 10f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.07f, 0.08f, 0.10f);
            return cam;
        }

        // Unity warns every frame when a scene has zero or several enabled AudioListeners.
        static void SetupAudioListener(Camera cam)
        {
            AudioListener keep = null;
            Camera[] cameras = Camera.allCameras;
            for (int i = 0; i < cameras.Length; i++)
            {
                if (cameras[i] == null) continue;
                AudioListener listener = cameras[i].GetComponent<AudioListener>();
                if (listener == null || !listener.enabled) continue;
                if (keep == null) keep = listener;
                else listener.enabled = false;
            }
            if (keep != null || cam == null) return;

            AudioListener own = cam.GetComponent<AudioListener>();
            if (own != null) own.enabled = true;
            else cam.gameObject.AddComponent<AudioListener>();
        }

        static void SetupLight()
        {
            // Flat ambient so the side of an object facing away from the key light is not black.
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.45f, 0.48f);

            // The default scene already has a directional light; a second one would wash the board out.
            Light existing = UnityEngine.Object.FindAnyObjectByType<Light>();
            if (existing != null)
            {
                // Default shadow settings are tuned for meter-scale scenes and only add artifacts here.
                if (existing.type == LightType.Directional) existing.shadows = LightShadows.None;
                return;
            }

            var go = new GameObject("Key Light");
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.shadows = LightShadows.None; // tip discs on the board are the depth cue
            go.transform.rotation = Quaternion.Euler(55f, 20f, 0f);
        }

        /// <summary>
        /// Contract 4 wiring: socket commands go to the overlay, answers and push-to-talk come back
        /// as telemetry events. The overlay draws what C sends; nothing here contains quiz content.
        /// The overlay creates the scene's single EventSystem itself if none exists.
        /// </summary>
        static OverlayRenderer WireOverlay(TelemetryHub hub)
        {
            try
            {
                OverlayRenderer overlay = UnityEngine.Object.FindAnyObjectByType<OverlayRenderer>();
                if (overlay == null)
                {
                    var go = new GameObject("Overlay");
                    overlay = go.AddComponent<OverlayRenderer>();
                }

                hub.CommandReceived += overlay.HandleCommand;
                overlay.Answered += hub.LogOverlayAnswer;   // overlay_answer
                overlay.TalkChanged += hub.LogTalk;         // talk_start / talk_end


                // Hand-test keys (F1-F4 inject sample commands). Off unless asked for.
                if (RepoPaths.HasFlag("-overlayDebug") && overlay.GetComponent<OverlayDebugKeys>() == null)
                    overlay.gameObject.AddComponent<OverlayDebugKeys>();
                return overlay;
            }
            catch (Exception e)
            {
                Debug.LogError("[Bootstrap] overlay wiring failed, continuing without it: " + e);
                return null;
            }
        }
    }
}
