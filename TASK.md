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

## Why this procedure wins tonight

| Candidate | What the audience can see and measure | When to choose it |
|---|---|---|
| Laparoscopic cholecystectomy | The trainee identifies scan-derived organs, inspects two views and explains what visual evidence is still missing. The same case can later support instrument contact and step replay. | First choice given the existing s0306 assets, the team's chole_cvs task and the SAGES criteria. The current two-organ viewer covers orientation. |
| Partial nephrectomy | The learner localizes a tumor on CT and in 3D. [C4KC-KiTS](https://wiki.cancerimagingarchive.net/pages/viewpage.action?pageId=179569209) supplies paired scans and segmentations. A [92-patient randomized study](https://pubmed.ncbi.nlm.nih.gov/31532520/) evaluated supplemental 3D models in surgical planning. | Best second case if the next pilot tests how learners understand case-specific anatomy. A trainee-localization study would be a separate evaluation. |
| Peg transfer or robotic suturing | Drops, completion time and tool travel are easy to replay. [JIGSAWS](https://cirl.lcsr.jhu.edu/research/hmm/datasets/jigsaws_release/) pairs robotic bench-task video and motion with gesture labels. | Use B's existing peg-transfer plan if the audience wants a live control or telemetry demonstration. A bench task alone won't show what the CT pipeline contributes. |

## Ninety-second walkthrough

1. **0–20 seconds.** Show the source CT slice and labels, then the same case in 3D. Name the structures that came from the scan.
2. **20–45 seconds.** Give a learner the mouse. Ask them to expose the gallbladder by orbiting and adjusting liver opacity, then reset and ask them to find it again unaided.
3. **45–70 seconds.** In B's scene once available, demonstrate grasp and release. For the reviewed CVS exercise, show two complementary views and ask which criteria are visible or still unassessable. SAGES describes clearance of the hepatocystic triangle, exposure of the lower third of the cystic plate and exactly two structures entering the gallbladder. A view lacking evidence should remain incomplete.
4. **70–90 seconds.** In C's replay once integrated, jump to the learner's recorded choice or contact, show the exact event and time, and replay after feedback. Score only events the running build actually recorded.

## Prompts for the next handoff

**Devin (workstream A).** Read AGENTS.md, PLAN.md, TASKS.md and this file at the current feature-branch head. Start from the existing case_001 bundle and viewer. On your own A branch, propose a single-file-owner slice of work before editing. For a new case, preserve the scan affine, one shared origin and the Contract 1 IDs. Provide a source-mask overlay, right/left check, triangle counts, license and a repeatable desktop run. Hand B relative GLB paths, units and provenance. Push only to your isolated branch and leave it unmerged.

**Adam (asset request for B).** Create one generic laparoscopic atraumatic grasper for an educational desktop simulator. Return a neutral closed assembly and separate shaft, left jaw and right jaw parts. Include unit scale, tip point, local forward direction, hinge centers and axes, jaw-open range, and a low-poly export plus editable CAD. Show a closed and open view from the same camera for B to verify articulation. Deliver the asset package to B for import under the project's grasper IDs. Defer scissors and the clip applier until jaw placement and grasp/release work with the first tool.
