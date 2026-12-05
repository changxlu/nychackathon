# Instrument library: tool ID map

Library classes live in `unity/Assets/Scripts/InstrumentLibrary/` (namespace `SurgSim.InstrumentLibrary`). None are registered in `InstrumentRack` yet. Training only, not for clinical use.

## Classes on the current tool IDs (usable now)

These report an existing ID from `Ids.cs`, so `TelemetryHub` and `validate_session.py` accept them once the main session adds a Registry line.

| Tool ID | Library classes |
|---|---|
| `grasper_L` / `grasper_R` (set `HandToolId`) | `MarylandDissector`, `FenestratedGrasper`, `RatchetedFundusGrasper`, `BabcockGrasper`, `ToothedGrasper` |
| `scissors` | `MetzenbaumScissors`, `HookScissors` |
| `clip_applier` | `PolymerLockingClipApplier` (variant; main owns the standard `ClipApplier`) |
| `hook` | `SpatulaCautery`, `JHookCautery` |
| `suction_irrigator` | `SuctionIrrigator` |
| `retrieval_bag` | `RetrievalBag` |
| `liver_retractor` | `LiverFanRetractor` |
| `scope` | `LaparoscopeCamera` (instrument model only; camera control belongs to the Fill in Gaps lane) |

## Classes on proposed IDs (inert until William approves)

`TelemetryHub.RegisterTool` refuses these IDs and the validator rejects them. Approval means B adds the ID to AGENTS.md 2.3, `/contracts/ids.json` ("tools"), the `tool_id` enum in `contracts/telemetry.schema.json`, `Ids.cs` and the validator. Readers take extra tools at schema_version 1, so no bump (as for the four approved on 2026-12-05).

| Proposed ID (`LibraryIds`) | Class |
|---|---|
| `bipolar_grasper` | `BipolarGrasper` |
| `ultrasonic_shears` | `UltrasonicShears` |
| `stapler` | `LinearStapler` |
| `kittner` | `KittnerDissector` |
| `needle_driver_L` / `needle_driver_R` | `NeedleDriver` |
| `endoloop` | `EndoloopApplicator` |
| `knot_pusher` | `KnotPusher` |

## Not instruments

| Class | Role |
|---|---|
| `TrocarPort` | Port visual plus insertion depth and fulcrum ratio. No telemetry. |
| `InstrumentDimensions` | Real dimensions with sources. Static data. |

Totals: 14 classes on current IDs, 7 on proposed IDs, 2 helpers.
