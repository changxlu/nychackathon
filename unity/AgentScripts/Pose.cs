using SurgSim;
using UnityEngine;
public static class Pose
{
    public static string Mid()
    {
        var task = Object.FindFirstObjectByType<PegTransferTask>();
        if (task.Current == PegTransferTask.Phase.Idle) task.StartTask();
        var gs = Object.FindObjectsByType<Grasper>(FindObjectsSortMode.None);
        foreach (var g in gs)
            g.TargetPosition = g.ToolId == "grasper_L" ? new Vector3(-0.035f, 0.035f, 0.0f) : new Vector3(0.02f, 0.045f, 0.0f);
        return "ok " + gs.Length;
    }
}
