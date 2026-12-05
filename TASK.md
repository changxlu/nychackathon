# Chang · Workstream A

Chang owns scan reconstruction, case assets and the upload explorer. The project roster ID is `A-Chang`. [AGENTS.md](AGENTS.md) defines ownership and interfaces, [PLAN.md](PLAN.md) defines the build order, and [TASKS.md](TASKS.md) tracks current assignments.

## First demo

Use laparoscopic cholecystectomy. Introduce case_001 by showing how CT labels became aligned liver and gallbladder surfaces. In the desktop scene a learner orbits, isolates the gallbladder and restores the liver to see their relationship. B can then demonstrate grasp and retraction. After a surgical educator reviews the separately labeled teaching anatomy and views, add the three-criterion critical view of safety (CVS) exercise. Keep the source CT geometry and every hand-modeled teaching structure identifiable on screen. Show “Not for clinical use”.

| Owner | Deliverable and acceptance check |
|---|---|
| Chang / A | Reuse the s0306 surfaces. Ship one GLB per organ, an attributed version-1 manifest, a repeatable mask-to-mesh pipeline, and a desktop case viewer. Check physical units, patient right and shared origin. |
| Devin on A | Work in pipeline and assets on a separate owner-A branch after checking TASKS.md. Start with case preparation or viewer integration as assigned. Compare the mesh with the source label before accepting a new case. |
| Adam with B | Model one generic atraumatic grasper with separate shaft and moving jaws. Deliver editable CAD, mesh units, local tip, hinge axis and jaw travel to B. B owns instrument import, physics and controls. |
| B and C | B implements interaction and emits Contract 2 telemetry. C scores recorded attempts and provides feedback and replay. Use measured contact, timing and assists with their definitions. |

## Demo references

- [SAGES safe cholecystectomy program](https://www.sages.org/safe-cholecystectomy-program/) defines all three CVS criteria and illustrates complementary views. A missing or obscured criterion is a legitimate teaching outcome.
- [LAP Mentor](https://surgicalscience.com/simulators/lap-mentor/cholecystectomy-full-procedure-module/) is the reference for retraction, camera view and anatomy variation. [Touch Surgery trial](https://pubmed.ncbi.nlm.nih.gov/30527477/) is the reference for a short screen-based cognitive rehearsal.
- [Endoscapes](https://physionet.org/content/endoscapes-2023/1.0.0/) provides expert assessments for comparing teaching views. Its restricted license needs separate review before any footage goes into a public demo.
- [Seymour et al.](https://pubmed.ncbi.nlm.nih.gov/12368674/) tested transfer of a specific trained skill to the OR. This project's educational metrics require their own validation.

## Handoff and next case

A delivers surface geometry. B generates colliders and physics meshes. Label modeled duct and artery with Contract 1 provenance and obtain teaching review before a CVS exercise. The existing case's gallbladder long-axis landmarks alone cannot establish those structures' courses. Further work includes a source-slice overlay, reviewed teaching geometry, and de-identified upload exploration. Keep the feature branch unmerged.
