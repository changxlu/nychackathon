# B-William: which instrument targets come from each scan?

Training only. **No observed procedures or validated tool–tissue interactions are represented here.** [Coverage CSV](coverage.csv) joins task targets to manifest provenance; the separate `synthetic_*` columns describe one generated test stream, not the scan or the learner. This is not a change to the runtime [case-catalog design](https://github.com/changxlu/nychackathon/blob/bf6eaa46b7836df921676f13284b5b4e39f05c62/unity/cs-tests/catalog/DESIGN.md).

| Case | Grasper: retract gallbladder | Clip applier and scissors: cystic duct and artery |
|---|---|---|
| [001 · CT](https://github.com/changxlu/nychackathon/blob/abc5cee72777a89f287eaa29eaac6747214c2062/assets/case_001/manifest.json) | Scan-derived target label | Both hand-modeled: teaching props only. Block scan-specific clip/cut claims. The common bile duct is also a teaching prop, **not** an intended target. |
| [002 · CT](https://github.com/changxlu/nychackathon/blob/abc5cee72777a89f287eaa29eaac6747214c2062/assets/case_002/manifest.json) | Scan-derived target label | Neither target listed. Block both steps for both instruments; a labeled portal/splenic vein is not a substitute. |
| [003 · MR](https://github.com/changxlu/nychackathon/blob/abc5cee72777a89f287eaa29eaac6747214c2062/assets/case_003/manifest.json) | AMOS22 gallbladder label; retain [MRI low-confidence notice](https://github.com/changxlu/nychackathon/blob/abc5cee72777a89f287eaa29eaac6747214c2062/AGENTS.md) | Neither target listed. The five listed labels are liver, gallbladder, stomach, duodenum and pancreas. No inference from nearby organs. |

`auto` copies the manifest's origin field; here it distinguishes a dataset-derived surface from a locally modeled prop, not how the source dataset was annotated. Missing means **not labeled**, not anatomically absent. A gallbladder label establishes neither retraction mechanics nor successful grasp. Keep the [educator-review gate](https://github.com/changxlu/nychackathon/blob/abc5cee72777a89f287eaa29eaac6747214c2062/TASK.md) for the CVS exercise.

**Task evidence.** [B’s design](https://github.com/changxlu/nychackathon/blob/abc5cee72777a89f287eaa29eaac6747214c2062/unity/docs/chole-cvs-design.md) assigns retraction to `grasper_L`, clipping to `clip_applier`, division to `scissors`. [C’s task on open PR #48](https://github.com/changxlu/nychackathon/blob/82320a817f213c3a29a17556060706886107793c/contracts/tasks/chole_cvs.json) matches [main’s fixture stub](https://github.com/changxlu/nychackathon/blob/abc5cee72777a89f287eaa29eaac6747214c2062/unity/tools/samples/tasks/chole_cvs_fixture_stub.json) except for its warning. Five of eight steps concern these target pairs; clearing, exposure and critical-view confirmation are **not assessed** here.

**Fixture boundary.** The [clean synthetic fixture](https://github.com/changxlu/nychackathon/blob/abc5cee72777a89f287eaa29eaac6747214c2062/unity/tools/samples/s_chole_clean_synthetic.jsonl.gz) is generated, not recorded in Unity ([sample documentation](https://github.com/changxlu/nychackathon/blob/abc5cee72777a89f287eaa29eaac6747214c2062/unity/tools/samples/README.md)). `pose_contact` counts repeated left-grasper pose records, **not grasps**; `clip_placed` and `cut` count simulated events for each named target. Empty counts mean the fixture header names a different case, not zero observed events. No task transfer from CT to MR.

**No new fit numbers.** The [PR #51 instrument checkpoint](https://github.com/changxlu/nychackathon/blob/8fcb827f38f6fd930948f30734a6c4ea7c76ab54/assets/instruments/TOOL_REVIEW.md) already reports model-specific grasper approach tests for the two CT cases; neither those results nor clip-jaw dimensions establish MR access, tissue seal or safe division. Do not use these rows as a fit score or task launch flag.

**Reproduce** from a checkout at this PR (Python 3 stdlib; no Unity, LFS payloads, scans or meshes):

```sh
q=assets/instruments/qa/case-coverage
python3 "$q/build.py" > /tmp/chole-coverage.csv && diff -u "$q/coverage.csv" /tmp/chole-coverage.csv
```

**Acceptance for B:** 15 rows: 3 scan-label-only retraction targets, 4 teaching-proxy clip/divide rows (001), 8 blocked rows (002/003). No scan-derived duct or artery target for clip/divide in this snapshot. A changed label or changed clean fixture should prompt review, not silently promote clinical evidence.
