# Post-completion debrief overlay: what a resident and a supervisor need (lap chole)

From B (B-William), 2026-12-05. A proposal for the debrief screen and for the numbers C would need to supply. Simulated training only. Not for clinical use. Every number is computed in code from telemetry (AGENTS.md 2.6); the LLM only words the coaching line.

## Show first: safety
- Critical view of safety shown before the first clip: yes or no, and when.
- Which structure each clip and cut hit (`clip_placed:<id>`, `cut:<id>`); any on a structure that is not the cystic duct or artery is flagged.
- Danger contacts (`critical_contact:<id>`) with time and step.
Why first: 97% of bile duct injuries are perception errors (Way 2003), so the identification record matters more than speed.

## Then
- Steps with time per step (timeline).
- Totals: time, path length, movement count (valid motion metrics, Mason 2013). Raw values only unless a target has a published source for our simulator; LAP Mentor benchmarks (Aggarwal 2009) do not transfer.
- Help used (assists) and quiz result, next to the score.
- One coaching line, written by the LLM from the computed metrics.
- Replay jumps from every flag to that moment in the session.
Feedback works when paired with expert or video coaching (Porte 2007, Augestad 2020), hence the replay.

## Supervisor additionally
- Proof: replay of the raw session, mode (practice or assessed), assists.
- Trend across attempts (only from 4 or more).
- A rater box for GOALS (5 domains, 1 to 5) filled in by the human rater, not computed.
- Case difficulty (Parkland, Nassar).
- Entrustment shown as "simulated", never as an ABS assessment (AGENTS.md 4.14).

## Charts
- Step timeline with event markers (contacts, clips, cuts, assists).
- Attempt trend line once there are 4 or more attempts.
- Full report (C): tip trace near the ducts, left versus right hand, idle time.

## Missing numbers for C
Per-step time, movement count, per-structure clip and cut counts, and a critical-view-before-first-clip flag. B already writes the events; C's scorer would compute these from the `.jsonl`.

## Sources
Way LW et al. Ann Surg 2003 (bile duct injury causes). Sanford DE, Strasberg SM. Surg Endosc 2014 (CVS at 5 of 6; per-point meaning unconfirmed). Mascagni P et al. 2020 (binary scoring per criterion more reliable). Aggarwal R et al. 2009 (LAP Mentor benchmarks). Mason JD et al. 2013 (motion metrics). Porte 2007; Augestad 2020 (feedback with coaching).
