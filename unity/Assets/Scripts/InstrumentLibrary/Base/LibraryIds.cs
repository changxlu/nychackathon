namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Tool IDs PROPOSED for library instruments that are not on the AGENTS.md 2.3 list
    /// (grasper_L, grasper_R, scissors, clip_applier, hook). They are not valid telemetry tool IDs:
    /// TelemetryHub.RegisterTool refuses them, so these instruments write nothing until the owner
    /// approves a contract change (new IDs in AGENTS.md 2.3, the validator and C's scorer).
    /// Library variants of existing instruments (Maryland dissector, spatula, curved scissors,
    /// polymer clip applier) use the existing IDs and are not listed here.
    /// </summary>
    public static class LibraryIds
    {
        public const string SuctionIrrigator = "suction_irrigator";
        public const string Scope = "scope";
        public const string NeedleDriverL = "needle_driver_L";
        public const string NeedleDriverR = "needle_driver_R";
        public const string Endoloop = "endoloop";
        public const string KnotPusher = "knot_pusher";
        public const string RetrievalBag = "retrieval_bag";
        public const string UltrasonicShears = "ultrasonic_shears";
        public const string BipolarGrasper = "bipolar_grasper";
        public const string Stapler = "stapler";
        public const string Kittner = "kittner";
        public const string LiverRetractor = "liver_retractor";

        static readonly string[] All =
        {
            SuctionIrrigator, Scope, NeedleDriverL, NeedleDriverR, Endoloop, KnotPusher,
            RetrievalBag, UltrasonicShears, BipolarGrasper, Stapler, Kittner, LiverRetractor,
        };

        /// <summary>True for an ID proposed here and not yet approved for telemetry.</summary>
        public static bool IsProposed(string toolId)
        {
            for (int i = 0; i < All.Length; i++) if (All[i] == toolId) return true;
            return false;
        }
    }
}
