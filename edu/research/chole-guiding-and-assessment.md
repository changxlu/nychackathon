# Laparoscopic cholecystectomy: guiding, assessment, realism, liability cost and pricing

Owner C (C-Yohan). Draft for Yohan's review, December 2026. Nothing here is implemented yet.
Training only. Not for clinical use. This is content for a simulator, not clinical advice.

How to read it:
- A number in square brackets points to the source list at the end. I took each figure from the source's abstract, page or open full text, not from memory. Section 10 says which sources I read in full.
- **[Assumption]** marks a value or choice that is mine or Yohan's and has no published source. Under AGENTS.md 2.6 an assumption can be shown, but it cannot become a pass line.
- **[No source found]** marks something I looked for and did not find.

## 1. Summary

- **Operation:** laparoscopic cholecystectomy. Over 750,000 a year in the United States [1]. Its main danger is a judgment error (mistaking the common bile duct for the cystic duct), which a simulator that records decisions can show.
- **Why injuries happen:** in 252 analysed injuries the main cause was a visual misperception in 97% and a fault in technical skill in 3% [35]. The simulator should therefore train and grade recognition and decisions at least as much as hand movement.
- **Guiding:** the AI attending follows a step table. Each step has a goal, a completion signal from telemetry, the errors watched, and what the attending says. Decision points are shown as overlay cards the learner must answer, so they are recorded without new event types. Every kind of card is a setting that can be switched on or off (section 3.4).
- **Assessment:** five areas with Yohan's weights (30/30/20/10/10). Every sub-measure is computed in code. Inside the virtual scene the ground truth is known (which structure, where the tips are, what is exposed), so most items a human rater scores by eye can be computed exactly.
- **Honest limits today:** no expert baseline exists for our simulator, telemetry force can be null, and nothing yet records speech as scored behaviour. About half of the 100 points can be computed from what B sends today (section 4.7).
- **Equipment:** section 11 lists the instruments, equipment and materials the operation needs, with what the repo already has and what A and B would add.
- **Liability:** bile duct injury is about 3 per 1,000 cases [1]. It makes up about 20% of general surgery malpractice claims [20]. Average payment when the plaintiff is paid was $723,844 in 2019 [19].
- **Pricing finding:** the avoidable loss from this one operation is roughly $200 per case (section 7.3, built on two assumptions). That is too small to carry the price alone. The price has to rest on the premium credit and on several procedures, as D's business model already says.

## 2. The operation

### 2.1 Steps and their published basis

| # | Step | What is done | Source |
|---|---|---|---|
| 0 | Brief and consent | Confirm patient, plan and risks with the team; consent conversation beforehand | NOTSS categories [15]; consent content **[No source found]** |
| 1 | Expose | If a distended gallbladder blocks the view, decompress it | TG18 step 1 [2] |
| 2 | Retract | Retract the gallbladder to open the hepatocystic triangle and show its borders | TG18 step 2 [2] |
| 3 | Open the peritoneum | Start on the posterior leaf at the gallbladder neck, above Rouvière's sulcus | TG18 step 3 [2] |
| 4 | Clear the triangle | Remove fat and fibrous tissue, staying on the gallbladder surface | TG18 step 4 [2]; CVS criterion 1 [1] |
| 5 | Expose the cystic plate | Free at least the lower third of the gallbladder from the liver bed | TG18 step 5 [2]; CVS criterion 2 [1] |
| 6 | Critical view of safety | Two and only two structures enter the gallbladder | TG18 step 6 [2]; CVS criterion 3 [1] |
| 7 | Momentary pause | Stop and confirm the view from the front and the back (doublet view) before any clip or cut | SAGES strategy 4 [1]; doublet view [11] |
| 8 | Clip and divide | Clip and divide the cystic duct and the cystic artery only | SAGES strategy 1 [1] |
| 9 | Remove | Take the gallbladder off the liver bed and out | Standard finish; not in TG18's six steps |

Our task file today has eight steps that match 2, 4, 5, 6 and 8 (clip and divide are four separate steps). Steps 0, 1, 3, 7 and 9 are missing.

### 2.2 Decisions during the case

| Decision point | Guidance | Source |
|---|---|---|
| Before any clip or cut | Momentary pause; confirm all three criteria in two views | [1] [11] |
| Anatomy looks unusual | Expect variants in every case | SAGES strategy 2 [1] |
| Anatomy unclear, or injury suspected | Image the bile ducts. Strong recommendation in the multi-society guideline | [3] |
| Dissection stalls (bleeding, inflammation, scarring) | Recognise the zone of risk and stop before entering it | SAGES strategy 5 [1] |
| Critical view cannot be reached | Bail out: subtotal cholecystectomy, drainage tube, or conversion to open | [1] [2] |
| Persistent bleeding | Compress first; avoid heavy cautery or clipping | [2] |
| Conditions are difficult | Call a second surgeon | SAGES strategy 6 [1] |
| Bile duct injury confirmed or suspected | Refer to an experienced hepatobiliary team. Strong recommendation | [3] |
| Whether to image routinely | Cholangiography and fluorescence imaging are useful when anatomy is unclear; routine use to lower injuries is not yet recommended | WSES 2020 [36] |

### 2.3 Why injuries happen

| Finding | Value | Source |
|---|---|---|
| Main cause was a visual perceptual illusion | 97% of 252 injuries | [35] |
| Fault in technical skill | 3% | [35] |
| Most common pattern: common bile duct believed to be the cystic duct and cut on purpose, not recognised | 61% (class III) | [35] |
| Recognised at the first operation | 25%; early enough to limit the injury in 6% | [35] |
| Recognised during the operation, other series | 25 to 40% | [37] |
| Surgeons' notes said the critical view was reached; video agreed | 92% against 76% | [7] |
| Critical view could not be displayed in a 1,060-case series | 15.8% of cases, with no injuries and no conversions | [38] |

What this means for the design: the learner who cuts the wrong duct usually believes it is the right one. Hints about hand technique do not address that. The pause card, the "two structures only" check and variant anatomy cases do.

### 2.4 Injury types and case difficulty

- **Injury types (Strasberg):** A, leak from the cystic duct or small ducts in the liver bed, the most common; B and C, an aberrant right hepatic duct occluded or cut; D, a side injury to a main duct; E, injury to the main ducts, graded by level [39]. The simulator can label each simulated injury with its type from the structure and the action.
- **Case difficulty:** the Nassar scale grades operative difficulty 1 to 4 from the gallbladder, cystic pedicle and adhesions [40]. The Parkland scale grades inflammation 1 to 5 from the operative view [41]. Either can label our cases so that scores are compared within a difficulty level.
- **Bail-out results:** after subtotal cholecystectomy, bile leak was 14.1% with the fenestrating technique and 7.9% with the reconstituting technique [42]. A bail-out has its own cost, which the debrief should say.
- **Fluorescence imaging:** in a randomized trial it raised detection of the cystic duct before dissection from 36.6% to 66.6% [43]. It could be an optional view in the simulator.

## 3. Guiding: how the AI attending leads the learner

### 3.1 One step table drives everything

Each step becomes one record in a data file (`edu/data/guides/chole_cvs.json`). The attending, the quiz cards and the scorer all read the same record, so guiding and grading cannot drift apart.

| Field | Meaning | Example for "Clear the triangle" |
|---|---|---|
| `goal` | What the learner must achieve | Triangle free of fat and fibrous tissue |
| `done_when` | Signal from telemetry that ends the step | `step_complete:clear_triangle` from B |
| `watch` | Errors that matter in this step | `critical_contact:common_bile_duct`, hook used below the sulcus line |
| `say_on_enter` | Line shown when the step starts (practice only) | "Stay on the gallbladder surface." |
| `say_on_error` | Line for each watched error | "That was the common bile duct. Work higher." |
| `check` | Optional card the learner must answer | "Which triangle are you clearing?" |
| `source` | Published basis for the step | TG18 step 4; SAGES strategy 1 |

### 3.2 Three levels of help

| Mode | What the attending does | Counted |
|---|---|---|
| Guided practice | Announces each step, shows cards, corrects errors as they happen | Every prompt counted as an assist |
| Practice | Silent unless asked or a watched error happens | Hints and answers counted |
| Assessed | Controls and safety answers only (existing rule in Contract 4) | Nothing to count |

"Guided practice" is new. It would be the existing `practice` mode with a guidance flag in C's attending, so the telemetry header does not change.

### 3.3 Decisions are overlay cards

A decision is shown as an overlay card with choices, and the learner's pick comes back as the existing `overlay_answer` event. No new event type is needed, so B's closed event list is unchanged.

- **Momentary pause:** when the learner reaches the critical view, a card asks them to confirm each of the three criteria. A clip before the card is answered breaks the existing rule `cvs_before_clip_or_cut`.
- **Bail-out:** in a difficult scenario the card offers "keep dissecting", "image the ducts", "call for help", "subtotal", "convert to open". The scenario's data file names the acceptable choices, each with its source.
- **In assessed mode** the same cards appear as plain decision prompts with no hints. Contract 4 currently says no quiz cards in assessed mode, so this needs a small contract change by C: a new overlay kind `decision`.

### 3.4 Cards are settings that can be switched on or off

Each kind of card is one setting. A session starts with a settings object, and the attending shows only what is on.

| Setting | Default in guided practice | Default in practice | Default in assessed | Can be changed by |
|---|---|---|---|---|
| Step announcements | On | Off | Off (locked) | Learner or instructor |
| Quiz cards | On | On | Off (locked) | Learner or instructor |
| Hint cards on errors | On | On | Off (locked) | Learner or instructor |
| Structure labels | On | Off | Off (locked) | Learner or instructor |
| Captions for spoken answers | On | On | On, safety and controls only | Learner or instructor |
| Pause card before clipping | On | On | On | Instructor only |
| Bail-out decision card | On | On | On | Instructor only |
| Complication scenarios | Off | Off | Set by the assessment | Instructor only |

Rules:
- The settings in force are written into the attending's log beside the session, so a score can always be read with the help that was available. Two attempts with different settings are not compared as equals.
- "Locked" rows cannot be turned on in assessed mode. That keeps the existing rule that assessed attempts get no hints.
- Turning the pause card off does not turn the safety rule off. Clipping before the critical view still breaks the rule.
- The launch command gains an optional `settings` field **[Assumption: needs C to change Contract 4]**. B does nothing new: B still draws whatever cards C sends.

### 3.5 What C can detect without waiting for an event from B

From pose lines and the case manifest C can already compute: which tool is active, contact structure, time in each step, path length, smoothness, idle time, and whether a tool tip crossed a plane (for the Rouvière's sulcus line, if A marks the sulcus in the case).

## 4. Assessment: the five areas

### 4.1 Principles

- Every sub-measure is computed in code from the session file. The model words the feedback and never produces a number (AGENTS.md 2.6).
- The weights 30/30/20/10/10 are a product decision by Yohan **[Assumption]**. No published scale uses them. The report says so beside the total.
- The total is called a "simulated performance index". It is not a pass line. Pass and fail stay with sourced limits and safety rules.
- A sub-measure with no reference value is shown raw and left out of its area's points. The area then says how much of it could be measured.

### 4.2 Technical skill (30%)

| Sub-measure | Computed from | Reference value | Published basis | Today |
|---|---|---|---|---|
| Time per step | Time between `step_complete` events | Expert recordings in our simulator **[Assumption: we must collect them]** | Proficiency set from expert performance is the standard method [13] | Computable; no reference yet |
| Economy of motion | Path length per tool | Same expert recordings | Motion metrics separate novices from experts, but not every metric does [12] | Computable; no reference yet |
| Smoothness | SPARC per tool (already built) | None published for this task | [14] | Computable; descriptive only |
| Bimanual use | Share of time both tools move usefully | Expert recordings | GOALS item "bimanual dexterity" [9] | Computable from pose lines |
| Tissue-handling force | Telemetry `force` | **[No source found]** for a safe-force limit on the gallbladder. Known: perforation happens in 13 to 40% of operations and about 25% of perforations come from the grasper [44]; bowel perforates at about 10 to 13.5 N [45], which is bowel, not gallbladder | GOALS item "tissue handling" [9] | Blocked: force can be null |

GOALS rates five items by eye: depth perception, bimanual dexterity, efficiency, tissue handling and autonomy. Its inter-rater agreement was 0.89 [9]. Our sub-measures are computed stand-ins for the first four; autonomy maps to the assist count.

Why this area matters: across studies, surgeons in the top quarter for rated technical skill had fewer reoperations (odds ratio 0.44) and fewer medical complications (odds ratio 0.23) than the bottom quarter [46].

### 4.3 Errors and safety (30%)

| Sub-measure | Computed from | Published basis | Today |
|---|---|---|---|
| Error count by step | `critical_contact`, `drop`, clips and cuts on the wrong structure | OCHRA: 11.0 errors per operation, 4.0 of them consequential; most in the triangle dissection [10] | Computable |
| Severity | Structure touched and action: contact < clip < cut; common bile duct weighted highest | OCHRA's consequential and inconsequential split [10]. The exact weights are **[Assumption]** | Computable |
| Critical view achieved | Geometry: triangle cleared, lower third off the liver, two structures only | Three CVS criteria [1]. Satisfactory CVS photos went with fewer injuries: 0.3% against 1.0% [8] | Needs B to report exposure, or A to mark regions |
| Pause before clip | Pause card answered before the first clip | SAGES strategy 4 [1] | Computable once the card exists |
| Catch and recover | After an error: stopped, named it, corrected within a time window | 80% of litigated injuries were not recognised at the first operation [17] | Needs complication scenarios (section 5) |

Real-practice baseline worth showing learners: surgeons' notes claimed the critical view in 92% of cases and video review found it in 76% [7].

### 4.4 Decision-making and planning (20%)

| Sub-measure | Computed from | Published basis | Today |
|---|---|---|---|
| Plan fits the anatomy | Pre-case card: learner names the variant present in this case | Conventional anatomy in only 86% (artery) and 89% (duct) of cases [5] | Needs variant cases from A |
| Decision correctness | `overlay_answer` on decision cards against the scenario's acceptable choices | SAGES strategies [1], TG18 bail-outs [2], multi-society guideline [3] | Computable once cards exist |
| Response time | Time from the trigger (bleed, unclear anatomy) to the decision | **[No source found]** for a target time; shown raw | Computable once scenarios exist |
| Rule order | Existing rules: view before clip; clip and cut only cystic structures | [1] | Computable now |

### 4.5 Communication and leadership (10%)

| Sub-measure | Computed from | Published basis | Today |
|---|---|---|---|
| Team brief | Pre-case speech contains the required items (patient, plan, expected difficulty, concerns) | NOTSS: communication and teamwork, leadership [15] | Not built |
| Clear calls | Learner announces the pause and names both structures aloud before clipping | SAGES strategy 4 [1] | Not built |
| Speaking up and asking for help | Help requested when the scenario calls for it | SAGES strategy 6 [1] | Not built |
| Consent conversation | Pre-case talk with a simulated patient covers the required risks | A UK audit used seven: bile duct injury, bleeding, infection, retained stones, conversion to open, bile leak, thromboembolism [47]. Hospital forms list 4 to 18 risks and only bile duct injury is on all of them [48]. This is an audit standard, not a guideline, so a clinician should confirm the list | Not built |

Why this area matters: in a large US claims database, communication was a contributing factor in 30% of surgery cases and clinical judgment in 51% [49].

How it stays honest: the browser transcribes the learner's speech (already built). The model only labels each sentence with one tag from a closed list (for example `names_structure`, `announces_pause`, `asks_for_help`). Code counts the tags against the checklist. The transcript is saved beside the session so the count can be re-checked. This is a rule change worth Yohan's approval, because the model's label then feeds a number.

### 4.6 Learning and retention (10%)

| Sub-measure | Computed from | Published basis | Today |
|---|---|---|---|
| Attempts to benchmark | Count of attempts until the reference is met on consecutive attempts | Proficiency-based curricula [13]. Training to a set benchmark cut errors by 60% and time by 15% against conventional training in a meta-analysis [50] | Computable from attempt history once a reference exists |
| Retention at 30 and 90 days | Scheduled re-test compared with the learner's own level at proficiency | Skills held to about 7 months after an early drop of 17 to 45% [16a]; ongoing practice gave 95% against 90% retention at 6 months [16b] | Needs scheduling in the app; the 30 and 90 day points are **[Assumption]** |

### 4.7 What can be computed today

| Area | Weight | Computable from today's telemetry | Blocked on |
|---|---|---|---|
| Technical skill | 30 | Time, path, smoothness, bimanual use (raw, no reference) | Expert recordings; force from B |
| Errors and safety | 30 | Error counts, severity, rule order | Exposure for the critical view; scenarios |
| Decision-making | 20 | Rule order only | Decision cards; variant cases; scenarios |
| Communication | 10 | Nothing | Speech tagging; brief and consent scenes |
| Learning and retention | 10 | Attempt counts | Reference values; scheduling |

One more blocker: B's Unity build completes only step 1 of the task, so no real recording reaches the end.

## 5. Complications to simulate

| Complication | How often | What the scenario tests | Needs |
|---|---|---|---|
| Bile duct injury | 0.32 to 0.52% pooled [4]; about 3 per 1,000 [1]; 0.1% needing operative repair in a US insured cohort [20] | Recognise it, stop, do not attempt a repair, refer [3] | B: cut and clip on the common bile duct already produce events |
| Bile leak | 0.50% [6] | Check the cystic duct stump and clip security | B: clip state |
| Bleeding from the cystic artery or liver bed | Postoperative bleeding 0.9% in one acute-care series [21] | Compress first, avoid blind clips or cautery [2] | B: bleeding effect and a "compress" action |
| Gallbladder perforation and spilled stones | Retained stones 1.1% [21] | Gentle retraction; retrieve stones | B: perforation on excess force |
| Injury to bowel or other organs | 1.1% [21]; bowel injury caused most deaths in one claims series [18] | Keep instrument tips in view | B: contact events on stomach, colon, duodenum (meshes exist) |
| Conversion to open | 4.7% in developed countries [4]; 6% in acute care [21] | A sound decision, not a failure [23] | Decision card only |
| Cannot reach the critical view (inflammation, scarring) | Not a rate; the trigger for bail-out [2] | Choose a bail-out instead of pushing on | A: an inflamed case; decision card |
| Variant anatomy | Duplicate cystic artery 7.18%; caterpillar hump of the right hepatic artery 6.26%; aberrant right hepatic duct in the triangle 1.03% [5] | Spot a third structure before clipping | A: hand-modelled variants |
| Death | 0.08 to 0.14% [4] | Not simulated | |

## 6. Realism data

| What | Value | Source | Use in the simulator |
|---|---|---|---|
| Operating time, resident alone / resident with attending / attending alone | 64.4 / 62.2 / 44.7 minutes | [24] | Context only. Our task covers the dissection and clipping, not the whole operation |
| Extra time with a resident | 16.6 minutes | [25] | Context only |
| Operating time in acute cases | 77.9 ± 50.2 minutes | [21] | Difficult scenarios should run longer |
| Conventional anatomy | Artery 86.15%, duct 89.02% | [5] | Share of normal cases in a learner's case mix |
| Cystic artery inside the triangle | 83.83% | [26] | Variant modelling for A |
| Errors per real operation | 11.0 total, 4.0 consequential | [10] | Sanity check on how many errors the simulator records |
| VR-trained residents in the real operating room | Errors 1.19 against 7.38 per case; dissection 29% faster | [27] | The evidence that simulator practice transfers |
| AI judging the critical view from video | 71.9% mean average precision | [28] | Why computing it from scene geometry is the stronger approach here |
| Safe tissue force | **[No source found]** for a threshold | [22] measures forces but I did not extract a limit | Ask B to report force; show raw until sourced |

## 7. Malpractice cost for this operation

### 7.1 Claims

| Finding | Value | Source |
|---|---|---|
| Share of general surgery malpractice claims | About 20%, and about half of laparoscopic claims | [20] |
| Average plaintiff payment, United States, 2019 | $723,844 ± $1,119,457 | [19] |
| Average settlement, United States, 2019 | $1,350,000 ± $563,471 | [19] |
| Median plaintiff verdict | $500,842 | [19] |
| 745 cholecystectomy claims, including 397 bile duct injuries, 1995 to 2015 | $128M in total, about $172,000 per claim | [19] |
| Litigated main bile duct lacerations ending in a plaintiff verdict | 60% | [19] |
| Verdicts in 231 gallbladder cases | Plaintiff 19.5%, defendant 53%, settled 12% | [29] |
| Reason cited | Procedural error in 49% | [29] |
| Litigated injuries in elective cases with no inflammation | 72% | [17] |
| Litigated injuries not detected at the first operation | 80% | [17] |
| Phase most often litigated and hardest to defend | Intraoperative performance: 47.6% of claims, 21% defence verdicts | [30] |
| General surgeons facing a claim each year | 15.3%; across all specialties 78% of claims end with no payment and the mean payment was $274,887 | [51] |
| Surgery's share of all malpractice cases, and how many close with payment | More than a quarter; 28% | [49] |
| Premium trend | Illinois general surgeons' mean premium rose 46% from 2013 to 2023 (10% after inflation) | [19] |

### 7.2 Cost of the injury itself

| Finding | Value | Source |
|---|---|---|
| Extra cost of the first admission | $18,771 against $12,345 (+$6,426) | [31] |
| Extra cost of the first admission, another dataset | $21,189 against $9,555 (+$11,634) | [32] |
| Death within one year | 7.2% against 1.3% | [6] |
| Long-term risk of death | Hazard ratio 1.57 | [20] |
| Later biliary complications after repair | 40% over 10.7 years | [33] |
| Cost by who repairs and when (England) | £27,133 for immediate specialist repair, £49,109 for delayed non-specialist repair | [33] |

### 7.3 Expected cost per 1,000 operations

| Line | Value | Basis |
|---|---|---|
| Bile duct injuries | 3 | [1] |
| Extra first-admission cost | $19,000 to $35,000 | 3 × ($6,426 to $11,634) [31] [32] |
| Claims | 1 | **[Assumption A1]** one injury in three leads to a claim |
| Cost of that claim | $172,000 | [19], not adjusted for inflation |
| **Total** | **about $190,000 to $210,000, or about $200 per operation** | |

This undercounts: it leaves out readmissions, later repairs, defence costs and the other complications in section 5.

## 8. How training lowers the cost, and a pricing model

### 8.1 The chain of evidence, and where it is thin

1. Simulator practice lowers errors in the real operating room: 1.19 against 7.38 errors per case in a randomized trial [27].
2. Better measured skill goes with fewer complications: bottom-quartile surgeons had 14.5% complications against 5.2% for the top quartile (bariatric surgery, rated from video) [34].
3. A documented critical view goes with fewer bile duct injuries: 0.3% against 1.0% [8].
4. Training to a set benchmark, which is how this product trains, cut errors by 60% and time by 15% against conventional training across randomized studies [50].
5. Simulation training has gone with fewer claims: 11.2 to 5.7 per 100 physician-years in obstetrics (see `docs/business/business-model.md`).

**The gap:** no study shows that VR training lowers bile duct injuries or claims for this operation. Step 3 is an association, and step 5 is another specialty. The product has to build that evidence, as PLAN.md already says.

### 8.2 Savings on this operation

| Line | Value | Basis |
|---|---|---|
| Expected cost per 1,000 operations | about $200,000 | Section 7.3 |
| Reduction in injuries from training | 10 to 30% | **[Assumption A2]** no published figure |
| Saving per 1,000 operations | $20,000 to $60,000 | |
| A hospital doing 500 a year | $10,000 to $30,000 a year | |

So this one operation does not justify a large price by avoided loss alone. The price has to rest on three things together: the training budget, the premium credit, and more procedures.

### 8.3 Pricing model

All prices below are **[Assumption]** and need testing with buyers. Benchmarks are from D's business model: PrecisionOS at $999 a year for individuals, and $68K to $142K in year one for a 20-surgeon VR programme.

| Buyer | What they pay for | Price shape | Example |
|---|---|---|---|
| Residency programme or simulation centre | Seats, the AI attending, programme reports | Per resident per year | $1,500 to $3,000 a seat; 30 residents is $45K to $90K a year |
| Hospital or its captive insurer | Seats for practising surgeons, plus the simulated skill record for its risk team | Base licence plus a share of the premium credit it unlocks | Price ≤ share × (premium × credit % + expected avoided loss). Credits run 3 to 19% in D's sources; share 20 to 40% is D's assumption |
| Commercial insurer | Participation records for a credit programme | Per covered surgeon per year | To be set with a pilot insurer |

Selling points that come out of this research:
- **For the captive:** 72% of litigated injuries were in routine elective cases [17] and intraoperative performance is the hardest phase to defend [30]. A dated record of practised safety steps addresses exactly that phase.
- **For the programme:** objective, repeatable numbers per resident for the operation residents do most.
- **Reward participation, not scores,** as D's model says CRICO does. Individual scores stay with the learner and the programme.

### 8.4 Estimate by simulator-score quartile

`chole_risk_model/` runs sections 7 and 8.1 as a Monte Carlo chain over published ranges: bottom against top simulator-score quartile is about $335 more per operation (90% range $84 to $1,049) and 0.40 more claims per 1,000 operations (0.09 to 1.18). It rests on one **[Assumption]**, the correlation between simulator score and operative skill, and is not validated. See its README before quoting it.

## 9. How I would build it (C's side), in order

| Phase | What | Depends on |
|---|---|---|
| 1 | Step table data file with sources; attending reads it; guided-practice level | C only |
| 2 | Decision cards for the pause and the bail-out; `decision` overlay kind in Contract 4 | C; B draws the same card |
| 3 | Five-area scoring from today's telemetry, raw values where no reference exists; "simulated performance index" with the weights labelled as a product choice | C only |
| 4 | Attempt history: learning curve, retention re-tests at 30 and 90 days | C only |
| 5 | Full eight-step generated recording so all of the above can be shown before B finishes | C only; labelled generated |
| 6 | Speech tagging for communication; brief and consent scenes | Yohan's approval of the tagging rule; a clinician for the consent list |
| 7 | Complication scenarios and variant cases | B (bleeding, perforation, exposure, force) and A (variants, inflamed case, sulcus marker) |
| 8 | Expert recordings to set reference values | Access to experienced surgeons |

## 10. Assumptions and gaps, in one place

- **A1:** one bile duct injury in three leads to a claim. No source when written; two referral-centre studies since found give 19% and 36.7% (`chole_risk_model/README.md`).
- **A2:** training lowers injuries by 10 to 30%. No source.
- **Weights 30/30/20/10/10:** Yohan's product decision.
- **Severity weights** for errors: mine, to be set with a clinician.
- **Retention points at 30 and 90 days:** Yohan's choice; the studies used 2 weeks to about 7 months.
- **All prices:** mine, anchored on D's benchmarks.
- **No source found:** a safe tissue-force limit for the gallbladder, a target decision time, expert reference values for our simulator, the share of injuries that lead to a claim, and a single figure for a general surgeon's premium (it ranges from under $10,000 to over $200,000 by specialty and state).
- **Consent elements:** from a UK audit [47], not a guideline.
- **Read in full:** [1], [4], [19], [30]. **Read in part (opening pages):** [2], [3], [5], [6], [7], [20], [21]. **Abstract or summary only:** all others. GOALS item names and NOTSS category names are as commonly described and should be checked against the originals before they are quoted in the product.
- **Dollar figures are not adjusted for inflation,** and the UK figures are in pounds.

## 11. Instruments, equipment and materials

What the real operation uses, and where the repo stands. "Core" means needed for our critical-view task; "Later" means needed only for the full operation or a complication scenario.

### 11.1 Instruments in the surgeon's hands

| Item | Used for | Source | Priority | In the repo today | Owner of the gap |
|---|---|---|---|---|---|
| Laparoscope, 5 or 10 mm, 0° or 30°, with light source and camera | The only view of the field | [23] | Core | The Unity camera stands in; no scope model, no 30° angle, no assistant holding it | B (view); A (model, if shown) |
| Atraumatic graspers, two | One lifts the fundus toward the right shoulder, one moves the neck of the gallbladder | [23] | Core | Tool IDs `grasper_L`, `grasper_R`; A's grasper model with frames and physics profile | Done |
| Maryland dissector | Blunt dissection in the triangle | [23] | Core | No tool ID, no model | B approves a new ID; A models it |
| Hook or spatula electrocautery | Opening the peritoneum, taking the gallbladder off the liver | [23] | Core | Tool ID `hook`; no model in `assets/instruments` | A |
| Clip applier and clips | Closing the cystic duct and artery. Metal clips are used in over 80% of operations [52] | [23] [52] | Core | Tool ID `clip_applier`; A's model with frames and physics profile | Clip count and position per structure: B |
| Scissors | Dividing the duct and artery between clips | [23] | Core | Tool ID `scissors`; no model in `assets/instruments` | A |
| Suction and irrigation | Clearing blood and bile to keep the view | Standard; not in [23]'s list **[Assumption]** | Later (bleeding scenario) | Nothing | B, A |
| Gauze | Compression for bleeding | Compression first [2] | Later (bleeding scenario) | Nothing | B, A |
| Retrieval pouch | Taking the gallbladder out through the umbilical port | [23] | Later (removal step) | Nothing | B, A |
| Energy device (harmonic scalpel) | Alternative for the liver-bed dissection | [23] | Later | Nothing | Optional |
| Cholangiography catheter and X-ray | Imaging the ducts when anatomy is unclear | [3] [36] | Later; a decision card can stand in | Nothing | C (card); A (an image per case) |
| Fluorescence camera mode | Shows the ducts before dissection | [43] | Optional | Nothing | B (a view toggle) |
| Drain | After a subtotal cholecystectomy | [42] | Later | Nothing | Optional |

### 11.2 Access and set-up

| Item | Detail | Source | In the repo today |
|---|---|---|---|
| Ports (trocars) | Four: one 10 to 12 mm above the umbilicus for the camera, one below the breastbone for dissecting, two 5 mm in the right upper abdomen for the graspers | [23] | No port positions. Tools pivot freely, not about a fixed entry point |
| Entry | Open (Hasson) or closed (optical trocar, with or without a Veress needle) | [53] | Not simulated; out of scope for the task |
| Gas | Carbon dioxide to 15 mmHg. Dropped to 8 mmHg for about 2 minutes at the end to reveal venous bleeding | [23] | Not simulated |
| Patient position | On the back, head up (reverse Trendelenburg), tilted to the left so other organs fall away | [23] | A's operating table and body props; tilt not applied |
| Conversion tray | Scalpel, forceps, needle holders, retractors, sutures, kept ready for conversion to open | [23] | Not needed; conversion is a decision card |
| Antibiotics | Given within 30 minutes of incision, per local protocol | [23] | A line in the team brief |

### 11.3 Anatomy and materials the scene needs

| Item | Why | In the repo today | Owner |
|---|---|---|---|
| Liver, gallbladder, cystic duct, cystic artery, common bile duct | The task | Cases 001 and 004 | Done |
| Common hepatic duct and right hepatic artery | They form the triangle's border and are the structures injured by mistake [35] | Not in `contracts/ids.json` | A (new IDs first) |
| Fat and peritoneum covering the triangle | "Clearing the triangle" is removing this; without it there is nothing to clear | A added `hepatocystic_fat.glb` to cases 001 and 004 (manifest `dissection`) | B (removal in Unity) |
| Cystic plate (liver bed surface) | Criterion 2 of the critical view | A added `cystic_plate.glb` to cases 001 and 004 | B (exposure in Unity) |
| Tube centrelines | Measuring where along the duct or artery a clip or cut lands | A added `centerlines.json` to cases 001 and 004 | B (report position) |
| Rouvière's sulcus marker | The "stay above this line" rule [2] | Not marked | A |
| Abdominal wall with port positions | Fixes where instruments enter | Abdominal wall textures exist; no ports | A, B |
| Variant anatomy cases | Duplicate cystic artery 7.18%, caterpillar hump 6.26%, aberrant right hepatic duct 1.03% [5] | None | A |
| An inflamed, scarred case | Triggers the bail-out decision; can carry a Nassar or Parkland grade [40] [41] | None | A |
| Tissue textures | Realistic look | Liver, stomach, colon, pancreas, small intestine, abdominal wall | Gallbladder and fat textures: A |

### 11.4 People in the room

Surgeon, assistant holding the camera, scrub nurse, circulating nurse and anaesthetist **[Assumption: standard team; not taken from a cited list]**. The AI attending can voice the assistant and nurse in the team brief (section 4.5).

The instrument used in each of the eight task steps, with sources, is in `edu/data/steps/chole_cvs.json`.

### 11.5 Suggested order for A and B

1. Maryland dissector ID and model; hook and scissors models.
2. Removal of the fat layer and exposure of the cystic plate in Unity (A's meshes are in).
3. Fixed port positions so tools pivot at the abdominal wall.
4. Common hepatic duct and right hepatic artery in the cases.
5. Bleeding, suction and gauze; retrieval pouch.
6. One variant case and one inflamed case.

## Sources

1. SAGES Safe Cholecystectomy Program. https://www.sages.org/safe-cholecystectomy-program/
2. Wakabayashi et al. Tokyo Guidelines 2018: safe steps in laparoscopic cholecystectomy for acute cholecystitis. https://doi.org/10.1002/jhbp.517
3. Brunt et al. Safe cholecystectomy multi-society practice guideline. https://www.sages.org/publications/guidelines/safe-cholecystectomy-multi-society-practice-guideline/
4. Pucher et al. Outcome trends and safety measures after 30 years of laparoscopic cholecystectomy (151 studies, 505,292 patients). https://pmc.ncbi.nlm.nih.gov/articles/PMC5897463/
5. Intraoperative variations of cystic artery and duct in laparoscopic cholecystectomy: systematic review (27 studies, 9,618 patients). https://pmc.ncbi.nlm.nih.gov/articles/PMC13536192/
6. Fong et al. Diminished survival in patients with bile leak and ductal injury (711,454 cholecystectomies). https://pmc.ncbi.nlm.nih.gov/articles/PMC6053912/
7. Singh and Brunt. Critical view of safety: its feasibility and efficacy (reviewing Nijssen et al.). https://ales.amegroups.org/article/view/4293/html
8. The critical view of safety and bile duct injuries: a photo evaluation study (1,532 patients). https://www.hpbonline.org/article/S1365-182X(21)00117-9/fulltext
9. Vassiliou et al. A global assessment tool for evaluation of intraoperative laparoscopic skills (GOALS). https://europepmc.org/article/MED/15972181
10. Tang, Hanna, Cuschieri. Technical errors by Observational Clinical Human Reliability Assessment (OCHRA) during laparoscopic cholecystectomy. https://pubmed.ncbi.nlm.nih.gov/15545569/
11. Sanford and Strasberg. Doublet photography of the critical view of safety. https://doi.org/10.1016/j.jamcollsurg.2013.11.003
12. LapMentor metrics possess limited construct validity. https://doi.org/10.1097/sih.0b013e31816366b9
13. Aggarwal et al. Development of a virtual reality training curriculum for laparoscopic cholecystectomy. https://doi.org/10.1002/bjs.6679
14. Balasubramanian et al. Spectral arc length (SPARC). https://doi.org/10.1186/s12984-015-0090-9
15. NOTSS handbook (Non-Technical Skills for Surgeons). https://research.abdn.ac.uk/wp-content/uploads/sites/14/2019/03/NOTSS-Handbook-2012.pdf
16. (a) Stefanidis et al. Skill retention following proficiency-based laparoscopic simulator training. https://www.surgjournal.com/article/S0039-6060(05)00272-2/abstract (b) Stefanidis et al. Proficiency maintenance. https://doi.org/10.1016/j.jamcollsurg.2005.12.018
17. Common bile duct injuries during laparoscopic cholecystectomy that result in litigation. https://link.springer.com/article/10.1007/s004649900660
18. Kern. Malpractice litigation involving laparoscopic cholecystectomy: cost, cause, and consequences (1997). https://jamanetwork.com/journals/jamasurgery/article-abstract/596797
19. Bile duct injury and litigation in laparoscopic cholecystectomy: a global review. https://pmc.ncbi.nlm.nih.gov/articles/PMC12727301/
20. Elser et al. Common bile duct injury requiring operative repair among privately insured individuals, 2003 to 2020 (769,782 patients). https://pmc.ncbi.nlm.nih.gov/articles/PMC10431520/
21. Laparoscopic cholecystectomy in the acute care surgery model (547 patients). https://tsaco.bmj.com/content/4/1/e000312
22. Barrie et al. Real-time measurement of the tool-tissue interaction in minimally invasive abdominal surgery. https://journals.sagepub.com/doi/10.1177/1553350616646475
23. Laparoscopic cholecystectomy, StatPearls. https://www.ncbi.nlm.nih.gov/books/NBK448145/
24. The resident as surgeon: an analysis of ACS-NSQIP. https://www.journalofsurgicalresearch.com/article/S0022-4804(11)02041-5/abstract
25. Assessing trainee impact on operative time in ACS-NSQIP (115,535 cases). https://pubmed.ncbi.nlm.nih.gov/22365858/
26. Surgical anatomy of the cystic artery: systematic review with meta-analysis. https://pubmed.ncbi.nlm.nih.gov/39369802/
27. Seymour et al. Virtual reality training improves operating room performance: randomized, double-blinded study. https://pmc.ncbi.nlm.nih.gov/articles/PMC1422600/
28. Mascagni et al. Artificial intelligence for surgical safety: automatic assessment of the critical view of safety. https://pubmed.ncbi.nlm.nih.gov/33201104/
29. Inside the courtroom: an analysis of malpractice litigation in gallbladder surgery (231 cases). https://www.surgjournal.com/article/S0039-6060(20)30190-2/abstract
30. Injuries during laparoscopic cholecystectomy: a scoping review of claims and civil action judgements (14 studies, 2,406 patients). https://pmc.ncbi.nlm.nih.gov/articles/PMC8622805/
31. Adverse outcomes and short-term cost implications of bile duct injury during cholecystectomy (1,168,288 cholecystectomies). https://www.springermedicine.com/cholecystectomy/adverse-outcomes-and-short-term-cost-implications-of-bile-duct-i/21151852
32. Is routine intraoperative cholangiogram necessary in the twenty-first century? A national view. https://pmc.ncbi.nlm.nih.gov/articles/PMC4570242/
33. A comprehensive evaluation of the long-term economic impact of major bile duct injury. https://www.hpbonline.org/article/S1365-182X(19)30078-4/fulltext
34. Birkmeyer et al. Surgical skill and complication rates after bariatric surgery. https://www.nejm.org/doi/full/10.1056/NEJMsa1300625
35. Way et al. Causes and prevention of laparoscopic bile duct injuries: analysis of 252 cases from a human factors and cognitive psychology perspective. https://pubmed.ncbi.nlm.nih.gov/12677139/
36. 2020 WSES guidelines for the detection and management of bile duct injury during cholecystectomy. https://pmc.ncbi.nlm.nih.gov/articles/PMC8190978/
37. Bile duct injury in laparoscopic cholecystectomy: a clinical practice review. https://ales.amegroups.org/article/view/11469/html
38. Achieving the critical view of safety in the difficult laparoscopic cholecystectomy (1,060 cases). https://pmc.ncbi.nlm.nih.gov/articles/PMC8523408/
39. Bile duct injury, StatPearls (Strasberg classification). https://www.ncbi.nlm.nih.gov/books/NBK546703/
40. Predicting the difficult laparoscopic cholecystectomy: a pre-operative risk score using the Nassar operative difficulty scale. https://pubmed.ncbi.nlm.nih.gov/31732855/
41. The Parkland grading scale for cholecystitis. https://www.americanjournalofsurgery.com/article/S0002-9610(17)30565-2/abstract
42. Meta-analysis of fenestrating versus reconstituting subtotal cholecystectomy. https://www.hpbonline.org/article/S1365-182X(23)01924-X/fulltext
43. Dip et al. Randomized trial of near-infrared incisionless fluorescent cholangiography. https://doi.org/10.1097/sla.0000000000003178
44. Design and validation of a grasping-force-measuring add-on for laparoscopic graspers (cites the perforation figures). https://pmc.ncbi.nlm.nih.gov/articles/PMC12772989/
45. Inter- and intraindividual variabilities of perforation forces of human and pig bowel tissue. https://europepmc.org/article/med/14569456
46. Association between surgical technical skills and clinical outcomes: systematic review and meta-analysis. https://pmc.ncbi.nlm.nih.gov/articles/PMC9913064/
47. Standardising risk disclosure in laparoscopic cholecystectomy: a prospective study. https://doi.org/10.1093/bjs/znaf270.226
48. Current use of procedure specific consent forms for laparoscopic cholecystectomy. https://pmc.ncbi.nlm.nih.gov/articles/PMC6111902/
49. CRICO. Risks in surgery: contributing factors (67,134 cases, 2008 to 2017). https://www.rmf.harvard.edu/Risk-Prevention-and-Education/Article-Catalog-Page/Articles/2019/Safety-First-Surgery-Contributing-Factors
50. Mazzone et al. Systematic review and meta-analysis on the impact of proficiency-based progression simulation training. https://doi.org/10.1097/sla.0000000000004650
51. Jena et al. Malpractice risk according to physician specialty. https://www.nejm.org/doi/full/10.1056/NEJMsa1012370
52. Bile leakage and the number of metal clips on the cystic duct during laparoscopic cholecystectomy (124,818 patients). https://journals.sagepub.com/doi/full/10.1177/14574969221102284
53. Laparoscopic cholecystectomy, UpToDate (reprint). https://www.northstarsurgery.com/src/pdfs/Laparoscopic%20cholecystectomy%20-%20UpToDate.pdf
