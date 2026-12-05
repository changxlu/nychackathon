namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Tool IDs PROPOSED for library instruments that are not on the AGENTS.md 2.3 list. The four
    /// approved ones (suction_irrigator, scope, retrieval_bag, liver_retractor) are kept here as aliases of
    /// SurgSim.Core.Ids so library classes compile unchanged; they are valid telemetry tool IDs and
    /// IsProposed is false for them. The rest are not valid telemetry tool IDs:
    /// TelemetryHub.RegisterTool refuses them, so these instruments write nothing until the owner
    /// approves a contract change (new IDs in AGENTS.md 2.3, the validator and C's scorer).
    /// Library variants of existing instruments (Maryland dissector, spatula, curved scissors,
    /// polymer clip applier) use the existing IDs and are not listed here.
    /// </summary>
    public static class LibraryIds
    {
        public const string SuctionIrrigator = SurgSim.Core.Ids.SuctionIrrigator; // approved
        public const string Scope = SurgSim.Core.Ids.Scope;                       // approved
        public const string NeedleDriverL = "needle_driver_L";
        public const string NeedleDriverR = "needle_driver_R";
        public const string Endoloop = "endoloop";
        public const string KnotPusher = "knot_pusher";
        public const string RetrievalBag = SurgSim.Core.Ids.RetrievalBag;         // approved
        public const string UltrasonicShears = "ultrasonic_shears";
        public const string BipolarGrasper = "bipolar_grasper";
        public const string Stapler = "stapler";
        public const string Kittner = "kittner";
        public const string LiverRetractor = SurgSim.Core.Ids.LiverRetractor;     // approved

        static readonly string[] All =
        {
            NeedleDriverL, NeedleDriverR, Endoloop, KnotPusher, UltrasonicShears, BipolarGrasper, Stapler, Kittner,
        };

        /// <summary>True for an ID proposed here and not yet approved for telemetry.</summary>
        public static bool IsProposed(string toolId)
        {
            for (int i = 0; i < All.Length; i++) if (All[i] == toolId) return true;
            return false;
        }
    }
}
