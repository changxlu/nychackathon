# Clip-applier review checkpoint

**For Chang, B-William and Devin. Stop here before the hook.** [TOOL_SPEC.md](TOOL_SPEC.md) was the [first commit on this branch](https://github.com/changxlu/nychackathon/commit/1122879cd850a1900951158c5926c84d1d949bde). Select one visual per instrument, not the grasper’s static and animated versions simultaneously. The two new visual GLBs are transported on GitHub as **one-file ZIPs**; extract before import. There are no new standalone LFS pointers to resolve. Each companion separately includes its real proxy GLB.

| Instrument | Visual | Companion | Where to start |
|---|---|---|---|
| Grasper | [Baked open/close GLB, zipped](grasper/grasper_animated.glb.zip) | [Complete frames/contact ZIP](grasper/grasper-frames-contact-companion.zip) | [Six-frame overlay](grasper/companion-v2/tool-frames/frame_overlay.png) · [William’s guide](grasper/companion-v2/START_HERE_B-William.md) |
| Clip applier | [Loaded, detachable-clip GLB, zipped](clip_applier/clip_applier.glb.zip) | [Clip-applier companion ZIP](clip_applier/clip-applier-companion.zip) | [Loaded versus formed seat view](clip_applier/companion/visual/clip_seat_detail.png) · [William’s guide](clip_applier/companion/START_HERE_B-William.md) |

### Verified offline

- **Grasper integrity:** 195,484 bytes; SHA-256 `742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e`. The [frozen visual](https://media.githubusercontent.com/media/changxlu/nychackathon/005ee1f61af5ace7f665e88eb42f02e9efda2db1/assets/instruments/grasper/grasper_closed.glb) is unchanged; the derivative reuses all 189,336 original BIN bytes. At both closed frames, all 4,500 stored vertex positions and 27,024 indexed corners match in the tool root. No renames or reparenting. Two seconds, 30 Hz, ±25° per jaw about local X. [Exact comparisons and second-loader replay](grasper/companion-v2/motion-render/README.md).
- **Grasper shaft and render cost:** Ø5.000 mm × 325.5 mm straight shaft; 330.0 mm is the hinge station. An exact 5.000 mm bore has **no positive clearance**. The triangulated centred closed envelope is 5.000000195 mm, a sub-nanometre float discrepancy. 9,008 triangles; five unbatched primitive submissions per applicable pass, not a Unity Frame Debugger reading. The frozen and animated PBR GLBs each have zero Khronos errors or warnings; neither exceeds the [reference budget](TOOL_SPEC.md), so no LOD was required. [Geometry, materials and raw validator reports](grasper/companion-v2/motion-render/README.md).
- **Native case reach:** one straight, closed-tool approach reaches a real vertex/face contact in each case. CT anterior boundary to gallbladder contact is **39.02 mm in 001**, **54.16 mm in 002**. A different 001 aim encounters a colon-labeled source voxel **3.14 mm before target contact**, despite clearing the liver mesh. The replay and unchanged hashes cover both manifests, seven anatomy meshes, four CT/mask inputs and the frozen instrument. This is geometric reach in a particular model/pose, not clinical access validation or a tissue grasp. [Fixtures and limitations](grasper/companion-v2/case-reach/README.md).
- **Clip applier:** 5,586 visible triangles, six indexed primitives and a separately mounted, morphable clip. Each jaw travels **7.5°** from authored open (upper/left `+`, lower/right `−` about local +X); **15° is relative travel, not the final seat angle**. Seat angle changes from 20.408° to 5.408°. The formed clip retains a **1.693 mm inner tip gap**; it is not an occlusion model. The Ø6.70 mm housing cannot pass a 5 mm bore. No LOD needed. The visual passed Khronos validation with zero issues. [Visual QA](clip_applier/companion/visual/README.md).
- **Clip seats and proxies:** two separately named, finite [seat polygons](clip_applier/companion/clip_applier_contact_reference.json), 15 convex [proxy meshes](clip_applier/companion/proxy_spec.json) and separate loaded/empty [pose rows](clip_applier/companion/geometry/pose_gaps.csv). Clip-seat contact alone never authorizes deployment. The visual clip has small intermediate jaw penetration and its morph does not conserve volume. [Offline tests and integration limits](clip_applier/companion/START_HERE_B-William.md).

### Untested in Unity / OpenXR

- Importer hierarchy and handedness, jaw and morph binding, actual draw calls and VR frame time.
- Collider cooking, contact filtering and retention through jaw motion; tissue split, sliding, deformation or sealing.
- Controller-grip calibration, trocar constraint in motion, and passage through a modeled cannula of known internal diameter and tolerance.
- One-shot clip deployment/reload, attachment persistence on moving tissue, and end-to-end rehearsal of either case.

Review the clip seats, residual opening and release gates before authorizing any hook work. No `/unity` or case files are part of this change.
