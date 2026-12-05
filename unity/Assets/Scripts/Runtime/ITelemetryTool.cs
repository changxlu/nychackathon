using UnityEngine;

namespace SurgSim
{
    /// <summary>Anything that produces a Contract 2 pose line. Sampled by TelemetryHub at 30 Hz.</summary>
    public interface ITelemetryTool
    {
        string ToolId { get; }        // "grasper_L", "grasper_R", ...
        Vector3 Position { get; }     // Unity world space, meters
        Quaternion Rotation { get; }  // world rotation, written as [x,y,z,w]
        float Jaw { get; }            // 0 = closed, 1 = fully open
        string Contact { get; }       // structure ID or null
        float? Force { get; }         // newtons, or null (always null with built-in physics)
    }
}
