using SurgSim.Core;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// The one place for what is specific to the chole_cvs task and is not a mechanic's own tuning:
    /// which structures it needs, which case it opens, where camera, ports and tools go, which keys
    /// it uses. Nothing here is measured from a mesh: every position is an offset from Target, the
    /// point CholeScene computes from the loaded case (the gallbladder neck pivot), so the same
    /// values work on another case that has the required structures.
    ///
    /// Not here: mechanic tuning (public fields on GallbladderRetraction and on each later part),
    /// step names from C (contracts/tasks/chole_cvs.json, read by CholeCvsTask), structure flags
    /// (critical, tissue, origin: the case manifest).
    ///
    /// Simulated training layout. Camera and port positions are layout proxies, not clinical port
    /// sites, and no number here is a clinical threshold.
    /// </summary>
    public sealed class CholeConfig
    {
        public const string TaskId = Ids.CholeCvs;

        // Structure IDs this task cannot run without. A case that lacks one is refused with an
        // error (AGENTS.md 4.9), never played with a piece missing.
        public const string Liver = "liver";
        public const string Gallbladder = "gallbladder";
        public const string CysticDuct = "cystic_duct";
        public const string CysticArtery = "cystic_artery";
        public static readonly string[] RequiredStructures = { Liver, Gallbladder, CysticDuct, CysticArtery };

        /// <summary>Case the task opens. "-case &lt;case_id&gt;" next to "-task chole_cvs" overrides it for that run.</summary>
        public string CaseId = "case_001";

        // ---- camera (fixed in the task: the left mouse button is the tool action, so no orbit) ----
        /// <summary>Camera position minus Target, world meters (+X patient left, +Y superior, +Z posterior).</summary>
        public Vector3 CameraOffset = new Vector3(0.05f, -0.10f, -0.05f);
        public float CameraFov = 40f;
        /// <summary>Sight lines tested per cystic tube when checking that the liver does not hide them.</summary>
        public int SightSamplesPerTube = 5;

        // ---- ports and reach ----
        /// <summary>Left-hand port pivot minus Target, world meters.</summary>
        public Vector3 LeftPivotOffset = new Vector3(-0.10f, -0.04f, -0.12f);
        /// <summary>Right-hand port pivot minus Target, world meters.</summary>
        public Vector3 RightPivotOffset = new Vector3(0.10f, -0.02f, -0.12f);
        /// <summary>
        /// Place the two ports beside the camera instead of at the fixed offsets above: each side takes
        /// the widest spread in PortSpreadM (with each lift in PortLiftM) whose line to the cystic tubes
        /// and Target the liver does not block, so a shaft never has to pass through the liver. The fixed
        /// offsets are used when every candidate is blocked.
        /// </summary>
        public bool PortsBesideCamera = true;
        /// <summary>Sideways distance of a port from the camera, meters, widest first.</summary>
        public float[] PortSpreadM = { 0.10f, 0.08f, 0.06f, 0.045f, 0.03f };
        /// <summary>Up (+) or down (-) offset of a port from the camera, meters, tried in this order.</summary>
        public float[] PortLiftM = { -0.01f, 0.02f, -0.04f };
        /// <summary>Half-size of the box the tips can reach, centred on Target, world axes, meters.</summary>
        public Vector3 ReachHalfExtents = new Vector3(0.06f, 0.05f, 0.06f);
        /// <summary>Start position of the left tip minus Target, in camera axes (x right, y up, z away from the camera), meters.</summary>
        public Vector3 LeftHomeInView = new Vector3(-0.035f, -0.012f, -0.035f);
        /// <summary>Start position of the right tip minus Target, in camera axes, meters.</summary>
        public Vector3 RightHomeInView = new Vector3(0.035f, -0.012f, -0.035f);
        /// <summary>A start position closer than this to any anatomy collider is moved toward the camera, meters.</summary>
        public float HomeClearance = 0.006f;
        /// <summary>Mouse travel of one screen height moves the tip this many times the height visible at Target.</summary>
        public float MouseTravelPerView = 1.15f;

        // ---- tools ----
        /// <summary>The tool that retracts the gallbladder (design 2.1). Its slips are written as drop with this tool ID.</summary>
        public string RetractorToolId = Ids.GrasperL;
        /// <summary>What the right hand holds when the scene opens. The rack keys change it.</summary>
        public string RightStartTool = Ids.Hook;

        // ---- colliders (B-generated from A's surface meshes, AGENTS.md 2.2) ----
        public int GallbladderCapsules = 3;
        public int TubeCapsules = 8;
        /// <summary>Segments of each tube centreline.</summary>
        public int CentrelineSegments = 24;
        /// <summary>contactOffset for every collider that takes part while the task is shown, meters (owner A's contact advice).</summary>
        public float ContactOffset = 0.0003f;

        // ---- keys (Tab, Q, E, mouse, W, S, G, H, X, T and 1 to 9 are DesktopInput, InstrumentRack and the overlay) ----
        public KeyCode EnterSceneKey = KeyCode.F2;
        public KeyCode LeaveSceneKey = KeyCode.F1;
        public KeyCode EndTaskKey = KeyCode.Return;
        public KeyCode RestartKey = KeyCode.R;
        public KeyCode ModeKey = KeyCode.M;
        public KeyCode ExploreKey = KeyCode.V;
    }

    /// <summary>
    /// Step names B proposed for chole_cvs (design section 3). Contract 3 is C's: once
    /// contracts/tasks/chole_cvs.json exists its "steps" array is the list, and these constants
    /// are only the names B's code completes. A name C did not adopt is refused by
    /// CholeCvsTask.Complete with one error, never written.
    /// </summary>
    public static class CholeSteps
    {
        public const string RetractGallbladder = "retract_gallbladder";
        public const string ClearTriangle = "clear_triangle";
        public const string ExposeCysticPlate = "expose_cystic_plate";
        public const string CriticalView = "critical_view";
        public const string ClipDuct = "clip_duct";
        public const string ClipArtery = "clip_artery";
        public const string DivideDuct = "divide_duct";
        public const string DivideArtery = "divide_artery";

        /// <summary>The proposed list, in the order of design section 3. Used while C's task file does not exist.</summary>
        public static readonly string[] Proposed =
        {
            RetractGallbladder, ClearTriangle, ExposeCysticPlate, CriticalView,
            ClipDuct, ClipArtery, DivideDuct, DivideArtery,
        };
    }
}
