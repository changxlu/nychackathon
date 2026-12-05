using SurgSim.Core;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Two-jaw instrument held in one hand that reports under that hand's tool ID. The contract has
    /// one ID per grasping hand (grasper_L, grasper_R), so grasper-family variants (Maryland dissector,
    /// fenestrated or ratcheted grasper) use the ID of the hand that holds them.
    /// Set HandToolId BEFORE InstrumentBase.Init (Init names the GameObject after ToolId).
    /// </summary>
    public abstract class HandedTwoJawInstrument : TwoJawInstrument
    {
        /// <summary>grasper_L or grasper_R for grasper-family variants; a proposed handed ID for others.</summary>
        public string HandToolId = Ids.GrasperL;

        public override string ToolId { get { return HandToolId; } }
    }
}
