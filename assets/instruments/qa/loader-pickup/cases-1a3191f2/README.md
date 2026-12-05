# #147 case amendment: four pinned cut stations

**Use this result for [case cohort `1a3191f2`](https://github.com/changxlu/nychackathon/commit/1a3191f2f9a827593aa061f896d4e989dba5c05e) only. Do not use these poses on later main.** The [observed comparison](https://github.com/changxlu/nychackathon/compare/1a3191f2f9a827593aa061f896d4e989dba5c05e...022329e8b68292cb21cda15ffbb95b5f36e4437c) changes 11 case files—including both centerlines and playback targets—and the playback generator. The [byte-level drift ledger](MAIN_DRIFT.json) lists the affected inputs. This is a case-only addendum to the [immutable four-tool delivery](https://github.com/changxlu/nychackathon/blob/759708f4aec2a2b7e97b97acbeb28f33fddf5df2/assets/instruments/PICKUP_STATUS.md); it does not requalify or replace any model, loader, frame, or rollback artifact.

## Scissors and clips

All four final conditional stations fit a pair of clips after modeled fat removal. Both finite cutting lands of **#147 full and its matched LOD** cross the intended target there; both tiers clear the opposite tube and both retained formed clips throughout the listed close. The **stock scissors sphere misses its intended target at all four**. The stock *clip* probe is a different comparison: it predicts both clip sites for three targets. [Exact machine ledger](MANIFEST.json) · [sealed clip QA](cases/action-handoff-current.zip) · [sealed scissors QA](cases/scissors_147_current_1a3191f2_qa.zip).

| Target | Guarded clip span (mm) | Both stock clip sites? | Each blade, start→end | Opposite tube, entire close (mm) | Retained clip 1 / 2, entire close (mm) | Stock scissors gap to target (mm) |
|---|---:|---|---|---:|---:|---:|
| 001 duct | 8.112 | yes | 22°→0° | ≥1.627 | ≥0.083 / ≥0.746 | +1.027 (miss) |
| 001 artery | 6.352 | **no**: second misses by 2.090 mm | 11°→0° | ≥5.754 | ≥0.172 / ≥0.390 | +1.686 (miss) |
| 004 duct | 10.501 | yes | 11°→0° | ≥2.669 | ≥0.621 / ≥0.222 | +0.947 (miss) |
| 004 artery | 8.637 | yes | 22°→0° | ≥1.008 | ≥0.917 / ≥0.152 | +1.623 (miss) |

**004 duct correction:** `s=0.36304393785210126`, **11°→0° per blade** (`Jaw=0.5→0`); opposite cystic artery **≥2.669 mm**; retained formed clips **≥0.621 / ≥0.222 mm**; stock cystic-duct probe **+0.947 mm (miss)**. The earlier 22° candidate intersected clip 2 and is **not** the recommendation. The +2.049 mm section reserve is a separate 2D metric, not the opposite-tube clearance. For 001 artery and 004 duct, nothing here certifies the unused 22°→11° interval. [Final transforms, per-tier bounds, exact clip distances and replay](#pickup-and-verification).

## Full-scene and event limits

**None of the four roots clears the entire undeformed scene.** The table lists non-fat anatomy hit at the indicated fixed-angle snapshots; a lack of another reported hit is not a trajectory certificate. The intact-fat guarded exposed span is 0 mm for all four; fat removal is a condition, not an observed action. The 004 artery stock sphere additionally overlaps the **off-target right hepatic artery by 0.374 mm**. No Unity/PhysX selection, cut, successful event, live exposure, scoring, insertion path, deformation or clinical suitability was shown. These are simulated geometry fixtures only. [Detailed pose, metal and context receipts](cases/scissors_147_current_1a3191f2_qa.zip) · [pinned stock probe implementation](https://github.com/changxlu/nychackathon/blob/1a3191f2f9a827593aa061f896d4e989dba5c05e/unity/Assets/Scripts/Runtime/Instruments/Scissors.cs#L22-L35).

| Target | Additional non-fat contacts witnessed on the full mesh |
|---|---|
| 001 duct | colon at 22°, 11°, 0°; duodenum at 22°, 11°, 0°; liver at 11° |
| 001 artery | cystic_plate at 11°, 5°, 0°; liver at 11°, 5°, 0° |
| 004 duct | cystic_plate at 11°, 5°, 0°; liver at 11°, 5°, 0° |
| 004 artery | cystic_plate at 22°, 11°, 0°; liver at 22°, 11°, 0° |

## Pickup and verification

The single transfer `four-tool-pickup-with-cases-1a3191f2.zip` holds **one exact copy** of each ZIP below plus four small review/verification files. It does not rebuild or duplicate the 14 model payloads or the historical #139 rollback. Only the two **case QA** ZIPs (no case/tool binaries), the review files and a detached outer digest belong in regular Git; the original model ZIP remains Chang's separate authorized handoff. [Machine binding](MANIFEST.json) · [previous immutable pickup](https://github.com/changxlu/nychackathon/blob/759708f4aec2a2b7e97b97acbeb28f33fddf5df2/assets/instruments/PICKUP_STATUS.md) · [rollback tree](https://github.com/changxlu/nychackathon/tree/759708f4aec2a2b7e97b97acbeb28f33fddf5df2/assets/instruments/qa/loader-pickup/historical-139/original).

| Component | Path in transfer | Bytes | SHA-256 |
|---|---|---:|---|
| original four tool immutable | `original/four-tool-loader-pickup-final.zip` | 7,081,461 | `58af2921b907f70292c828037074c72dece68d819091cbe41429de6e26ed2138` |
| final clip cases | `cases/action-handoff-current.zip` | 132,845 | `cb73a1a32030734e263a3440bbc84a0cac7116a5b58ffa0c91ef20fb52c1327f` |
| final scissors cases | `cases/scissors_147_current_1a3191f2_qa.zip` | 245,893 | `6dc61c179e2f60406e05401e5517924bcdc4e2c3e045165b7436a2c1e35fff66` |

1. Verify the transferred archive against the SHA-256 in the #147 review header or sibling `TRANSFER.sha256`; for an independent second check use `python3 verify_pickup.py --archive /path/to/four-tool-pickup-with-cases-1a3191f2.zip --expect OUTER_SHA`.
2. To rebuild the exact transfer from the committed amendment and Chang's original ZIP: `python3 verify_pickup.py --original /path/to/four-tool-loader-pickup-final.zip --out /tmp/four-tool-pickup-with-cases-1a3191f2.zip --expect OUTER_SHA`. The verifier checks every inner manifest entry, the 14 actual base GLBs and #139 rollback, shared seeds, four cuts and scope; it never extracts into a working repository or contacts GitHub.
3. For case QA, open `ACCEPTANCE_CURRENT.md` inside either case ZIP. Each is self-contained. The scissors ZIP also has `POSES_CURRENT.json`, `reports/retained-clip-clearance-current.json`, `reports/context-snapshots/` and the offline/numerical replay instructions. Only these **case findings** supersede the original `e21b5d95` rows for `1a3191f2`. Previous reports remain valid for their own pins. @A-devin: gate reuse on the exact case-data pin. @B-William: do not use geometric intersection as stock event evidence.
