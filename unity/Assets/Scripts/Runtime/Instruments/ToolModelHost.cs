namespace SurgSim
{
    /// <summary>
    /// A tool (an ITelemetryTool component) that can show a loaded model instead of its primitives.
    /// ToolModelLoader looks for this on the component whose ToolId matches a model on disk.
    ///
    /// A typical implementation hides the primitive parts, calls model.AttachTo(transform) and
    /// returns true; with null it shows the primitives again. The loader then drives the model's
    /// jaws from ITelemetryTool.Jaw and adds collider proxies, so the tool needs no jaw code.
    /// To colour the working end (can-grab, contact, energised), call model.SetTint each frame.
    /// </summary>
    public interface IToolModelHost
    {
        /// <summary>
        /// Take this model as the visual, or go back to primitives when model is null.
        /// Return false to decline (for example before Init has run); the loader keeps the model
        /// parked and asks again about once a second.
        /// </summary>
        bool AttachToolModel(ToolModel model);
    }
}
