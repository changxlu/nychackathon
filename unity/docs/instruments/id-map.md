# Instrument library: tool ID map

Library classes live in `unity/Assets/Scripts/InstrumentLibrary/` (namespace `SurgSim.InstrumentLibrary`). None are registered in `InstrumentRack` yet. Training only, not for clinical use.

## Classes on the current five tool IDs (usable now)

These report an existing ID from `Ids.cs`, so `TelemetryHub` and `validate_session.py` accept them once the main session adds a Registry line.

| Tool ID | Library classes |
|---|---|
| `grasper_L` / `grasper_R` (set `HandToolId`) | `MarylandDissector`, `FenestratedGrasper`, `RatchetedFundusGrasper`, `BabcockGrasper`, `ToothedGrasper` |
| `scissors` | `MetzenbaumScissors`, `HookScissors` |
| `clip_applier` | `PolymerLockingClipApplier` (variant; main owns the standard `ClipApplier`) |
| `hook` | `SpatulaCautery`, `JHookCautery` |

## Classes on proposed IDs (inert until William approves)

`TelemetryHub.RegisterTool` refuses these IDs and the validator rejects them. Approval means B adds the ID to `/contracts/ids.json` and `Ids.cs` and bumps `schema_version` (AGENTS.md 2.5).

| Proposed ID (`LibraryIds`) | Class |
|---|---|
| `bipolar_grasper` | `BipolarGrasper` |
| `ultrasonic_shears` | `UltrasonicShears` |
| `stapler` | `LinearStapler` |
| `suction_irrigator` | `SuctionIrrigator` |
| `retrieval_bag` | `RetrievalBag` |
| `liver_retractor` | `LiverFanRetractor` |
| `kittner` | `KittnerDissector` |
| `scope` | `LaparoscopeCamera` (instrument model only; camera control belongs to the Fill in Gaps lane) |
| `needle_driver_L` / `needle_driver_R` | `NeedleDriver` |
| `endoloop` | `EndoloopApplicator` |
| `knot_pusher` | `KnotPusher` |

## Not instruments

| Class | Role |
|---|---|
| `TrocarPort` | Port visual plus insertion depth and fulcrum ratio. No telemetry. |
| `InstrumentDimensions` | Real dimensions with sources. Static data. |

Totals: 10 classes on current IDs, 11 on proposed IDs, 2 helpers.
