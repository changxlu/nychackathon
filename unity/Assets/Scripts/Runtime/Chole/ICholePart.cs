namespace SurgSim
{
    /// <summary>
    /// One mechanic of the chole_cvs task that lives in its own file: hook dissection patches, the
    /// CVS proxies, clips, cutting. CholeCvsTask owns the parts and is the only caller.
    ///
    /// Registering, from the part's own file (no edit to CholeCvsTask):
    ///   [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    ///   static void Register() { CholeCvsTask.RegisterPart(() => new MyPart()); }
    /// RegisterPart adds to CholeCvsTask.PartFactories and ignores a factory that is already there
    /// (statics survive between Play sessions when domain reload is off). The task creates one
    /// instance per factory each time its scene is built and skips a second instance of a type.
    ///
    /// What a part can read: task.Scene (CholeScene: Gallbladder, GallbladderBody, Liver, Tubes and
    /// Tube(id), CysticDuct, CysticArtery, NeckPivot, Target, TaskCamera, GallbladderAxis, FundusEnd,
    /// NeckEnd and their Current* forms), task.Retraction (AngleDeg, IsHeld, RetractMinDeg),
    /// task.State, Mode, Running, Steps, IsComplete(step), Complete(step), EndTask(), and the tools
    /// through InstrumentRack.Instance.Get(toolId), task.Left and task.Right (TipPosition, TipRadius).
    ///
    /// Lifecycle, all on the main thread:
    ///   Build      once when the chole scene has been built (case loaded, colliders, camera and
    ///              tools placed, GallbladderRetraction ready). Create GameObjects here; parent what
    ///              must follow the gallbladder to scene.GallbladderBody. No task is running yet.
    ///   Tick       every frame while the scene is shown, in LateUpdate after the instruments have
    ///              moved and refreshed their contacts, whether a task is running or not. dt is
    ///              unscaled seconds. Write events only through task.Complete and TelemetryHub
    ///              (both ignore calls while no task is running).
    ///   ResetPart  on restart (R): back to the state right after Build. The session, if any, was
    ///              already aborted.
    ///   Dispose    when the scene is left: destroy what Build created and undo static hooks
    ///              (InstrumentBase.CutGuards, event subscriptions). The case objects are destroyed
    ///              right after, so children of case structures need no extra care.
    ///
    /// Parts are built in registration order after GallbladderRetraction, ticked in that order,
    /// and disposed in reverse. A part that throws is reported once and no longer ticked.
    /// </summary>
    public interface ICholePart
    {
        void Build(CholeScene scene, CholeCvsTask task);
        void ResetPart();
        void Tick(float dt);
        void Dispose();
        /// <summary>
        /// Short text for the practice HUD (one or two lines), or null. Shown in practice mode only:
        /// in assessed mode no part text is drawn (Contract 4, no hints). No scores, no pass or fail.
        /// </summary>
        string HudText { get; }
    }
}
