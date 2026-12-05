# Rehearse: business model

*Working draft, December 2026. "Rehearse" is a working name. Bracketed numbers point to the sources at the end.*

## In one paragraph

Malpractice insurers already lower premiums for doctors who train. The usual credit is 3–5% for a risk-management course, and CRICO (Harvard's captive insurer) gives 10–19% for simulation training. Rehearse makes that practice measurable: surgeons rehearse cases, including on their own patients' scans, and insurers get objective evidence to grant credits. The buyer is whoever pays the premium, usually a hospital or its captive insurer, and Rehearse is paid a share of the savings it unlocks. Revenue grows in three layers: software, insurer credit programs, and eventually underwriting as a managing general agent (MGA).

---

## 1. Who pays for malpractice today

- **The market.** Insurers that mainly write medical liability wrote $9.4B in direct premiums in 2025 and lost $712M on underwriting, relying on investment income to stay profitable [1]. (Milliman's narrower group of 160 specialty insurers puts the figure at about $8.6B [2].)
- **Employed surgeons:** the employer pays. Large health systems insure themselves for big layers of risk, often keeping claims of $50M–$100M on their own books [3]. Maryland hospitals keep $28M of each claim on average before excess insurance pays [4].
- **Captives fund much of that layer.** Among nonprofit health systems that carry a self-insured layer, about half fund it through a captive, and a 2015 estimate counted 400–500 captives owned by nonprofit systems [5].
- **Why captives are the best first buyer.** A captive pays its own losses, based mainly on its own claims history [6]. Every claim it avoids is its own money saved, so it can justify paying for prevention.
- **Independent surgeons** buy from commercial or physician-owned insurers. There, discounts and credits are regulated by each state.

## 2. How insurers already reward training

| Mechanism | Typical size | Examples |
|---|---|---|
| Risk-management course credit | 3–5% | New York lets insurers file credits of up to 5% for an approved program [8]. MLMIC gives 5% for two policy years, plus CME and MOC (board certification maintenance) credit [9]. TMLT gives about 3% for a 2-hour course [10]. Nevada law requires risk-management programs that earn a premium discount [11]. |
| Discretionary ("schedule rating") credit | Up to 25% in most states, up to 70% in a few [12] | A 2025 Indiana rate document says Medical Protective used an average schedule credit of 14.7% [13]. Illinois has rejected schedule-rating plans built on subjective, unverifiable criteria [14]. |
| A captive's internal discount | ~15% | URMC's captive gives a 15% premium differential for risk-management education [7]. |
| Simulation-specific discount | 10–19% | CRICO started at 6% for anesthesiologists in 2000 and later raised it to 19% [15]. Obstetrics gets a 10% rebate for two straight years, and participants pay the course costs [16]. Surgeons in general surgery, neurosurgery, orthopedics and other specialties can earn a yearly rebate over a three-year cycle through CRICO's OR team training with simulation [17]. |
| Direct funding | Grants | CRICO funded part of the initial anesthesia training [15]. The Doctors Company Foundation sponsored Michigan Medicine's extended-reality (XR) procedural simulation [21]. Coverys funds patient-safety pilots through its foundation [22]. An insurer organized multicenter OR team simulation training across four Harvard-affiliated programs [20]. |

**Evidence that it works.**
- Among 292 OB/GYNs insured by the same company, claims fell from 11.2 to 5.7 per 100 physician coverage years after simulation training [19]. That study compared each doctor before and after training, with no separate control group.
- Surgical skill rated from operating video predicts complications [23]. Note this was real operating video, not simulator scores.
- CRICO's average obstetrics payment is over $1.2M, with several jury awards above $10M [18].

## 3. How Rehearse makes money

**The flow:** the surgeon rehearses → the insurer or captive grants a credit → Rehearse is paid a share of the savings.

**Three revenue layers, added in order**

1. **Software (from day one).** A per-surgeon or per-case license, paid by health systems and captives out of risk or patient-safety budgets.
2. **Credit programs and risk data (years 1–2).** Insurers pay to run premium-credit programs on Rehearse data and to license aggregate skill-risk models. Insurer foundations can fund the first pilots.
3. **Insurance (later).** Rehearse becomes an MGA: it underwrites on a partner carrier's policies and earns a commission, often with profit-sharing [29][30].

**Who pays**

| Payer | What they buy | Budget it comes from | Benchmarks |
|---|---|---|---|
| Health system captives (first customer) | Enterprise license, plus a participation credit for surgeons | Risk management, patient safety | URMC and CRICO already run participation discounts [7][16]. Avoiding one average CRICO OB payment (over $1.2M [18]) would pay for about 120 licenses at an illustrative $10K each. |
| Commercial and mutual insurers | Credit programs, risk models | Loss prevention, foundations | See the credits table above. |
| Individual surgeons | Individual subscription | CME allowance: about 70% of physicians have one, median $4,000 a year [24] | PrecisionOS charges individuals $999 a year [25]. |
| Residency programs | Program license | Department or GME (graduate medical education) budget | The American Board of Surgery requires residents to pass the Fundamentals of Endoscopic Surgery curriculum and exam [27]. One 2026 estimate puts a 20-surgeon VR program at $68K–$142K in year one [26]. |
| Medicare and other payers | Per-case scan processing only | Hospital outpatient billing | Medicare pays $131.46 in 2026 for 3D segmentation (C8001). The codes for 3D-printed models and guides pay about $136 [28]. I found no code that pays for rehearsal itself. |

## 4. Market size (the math on the pitch slide)

| Step | Value |
|---|---|
| US medical liability premiums, 2025 [1] | $9.4B |
| × most states' cap on discretionary credits [12] | 25% |
| = Credit pool per year | **$2.35B** |
| × Rehearse's share of the savings it unlocks (**assumption**) | 20–40% |
| ≈ Yearly revenue opportunity | **$0.47B–$0.94B** |

**Caveats to state up front**
- **25% is a ceiling, and insurers already use part of it** [13]. The pitch isn't "unlock money nobody is using." It's "insurers grant these credits on judgment today, and Rehearse gives them evidence."
- **The $9.4B counts only insurers that specialize in medical liability.** It leaves out the losses health systems pay through their own captives [3][4], which is upside.
- **The 20–40% share is an assumption,** and it moves the result more than any other number. It needs testing with real insurers and captives.
- **Training budgets are not included** (residency programs, medical schools). That's also upside.

## 5. What this means for the product

- **Reward participation, not scores.** CRICO rewards completing activities, not grades [16][17]. Keep individual scores private to each surgeon and share only participation and group-level trends.
- **Credits expire, which builds in repeat use.** MLMIC's credit lasts two policy years [9]. CRICO's obstetrics rebate runs two years, then participants can requalify [16]. The OR program runs on a three-year cycle [17].
- **Credits start at the next policy renewal** [8], so time pilots around renewal dates.
- **Employed surgeons don't see the premium savings; their employer does.** Give surgeons their own reasons to take part: CME and MOC credit (as MLMIC does [9]) plus private coaching.
- **Objective data helps rate filings.** Regulators push back on subjective criteria [14], and measured skill data addresses that.
- **Legal protection (to verify with counsel).** Routing skill data through a Patient Safety Organization may protect it from being used in lawsuits. Courts have tested that protection, so get a legal review before launch.

## 6. Open questions to validate

1. Which skill dimensions line up with which kinds of malpractice claims? (Yohan's rubric.)
2. What share of the savings will a captive or insurer actually pay?
3. Which specialty first (spine, orthopedics or OB), and which captive as the first partner?
4. Can a credit based on simulation data be filed in the first target states?
5. How to design the pilot with a control group, measuring complications rather than waiting years for claims.

---

## Sources

1. AM Best, via Captive.com. "US MPL Insurers Face Losses as Claims Severity Rises." May 7, 2026. https://www.captive.com/news/us-mpl-insurers-face-losses-as-claims-severity-rises
2. Milliman. "MPL Insurance Industry Update: 2025Q4." April 2026. https://www.milliman.com/fr-FR/insight/mpl-insurance-industry-update-2025q4
3. Captive.com. "Medical Professional Liability Pressures Shape Captive Insurance Strategies for Healthcare Providers." https://www.captive.com/news/medical-professional-liability-pressures-shape-captive-insurance-strategies-for-healthcare-providers
4. Maryland Hospital Association. "Affordability and Availability of Medical Professional Liability Insurance," public hearing presentation, July 29, 2026. https://insurance.maryland.gov/Documents/newscenter/legislativeinformation/Maryland-Hospital-Association-Presentation-Affordability-and-Availability-of-Medical-Professional-Liability-Insurance-Public-Hearing.pdf
5. University of Minnesota School of Public Health. "MHA Executive Interview: Paul Haskin." 2015. https://www.sph.umn.edu/news/mha-executive-interview-paul-haskin
6. University of Rochester Medical Center (URMC). "Malpractice Premium Differential." https://urmc.rochester.edu/quality/malpractice-differential
7. URMC. "15% Malpractice Premium Differential for Risk Management Education." 2018. https://www.urmc.rochester.edu/MediaLibraries/URMCMedia/quality/urmc-premium-diff-letter_2.pdf
8. New York Codes, Rules and Regulations, 11 NYCRR §152.5, "Amount and application of risk management premium credits." https://regulations.justia.com/states/new-york/title-11/chapter-v/subchapter-b/part-152/section-152-5
9. MLMIC. "CME and Proactive Risk Management Programs." https://mlmic.com/why-mlmic/cme
10. TMLT. Risk management CME catalog. https://tmlt.inreachce.com/
11. Nevada Division of Insurance. "2014 Annual Loss Prevention Report." https://doi.nv.gov/uploadedFiles/doinvgov/_public-documents/Insurers/2014-Annual-Loss-Prevention-Report.pdf
12. MDedge. "Five ways docs may qualify for discounts on medical malpractice premiums." https://mdedge.com/content/five-ways-docs-may-qualify-discounts-medical-malpractice-premiums
13. Indiana Department of Insurance. Medical malpractice rate document (2026), noting Medical Protective's average schedule credit. https://www.in.gov/idoi/files/20260625160555123.pdf
14. Illinois Department of Insurance. Company Bulletin 2011-05, "Medical Professional Liability Insurance Schedule Rating Plan Guidelines." https://insuranceqa.illinois.gov/cb/2011/cb2011-05.pdf
15. McCarthy J, Cooper JB. "Malpractice Insurance Carrier Provides Premium Incentive for Simulation-Based Training and Believes It Has Made a Difference." Anesthesia Patient Safety Foundation. https://www.apsf.org/article/malpractice-insurance-carrier-provides-premium-incentive-for-simulation-based-training-and-believes-it-has-made-a-difference/
16. CRICO. "OB Patient Safety Program for CRICO-insured Certified Nurse Midwives and Family Practitioners." https://www.rmf.harvard.edu/Clinician-Resources/Article/2012/OB-Risk-Reduction-Program-CNMs-and-FPs
17. CRICO. "CRICO OR Team Training Program with Simulation." https://www.rmf.harvard.edu/Risk-Prevention-and-Education/Article-Catalog-Page/Articles/2014/or-team-training-incentive/
18. CRICO/RMF Forum. "An Essential Tool for Patient Safety" (simulation and obstetrics). https://www.rmf.harvard.edu/-/media/Files/_Global/KC/Forums/Forum_v26_4_lavalley.pdf
19. Clinician.com. "Medical Simulators Can Prevent Med Mal Claims." November 1, 2021. https://www.clinician.com/articles/148669-medical-simulators-can-prevent-med-mal-claims
20. "Pilot testing of a model for insurer-driven, large-scale multicenter simulation training for operating room teams." Annals of Surgery, 2014. https://pubmed.ncbi.nlm.nih.gov/24263327/
21. The Doctors Company. "Foundation News: Michigan Medicine XR Procedural Simulation." 2023. https://www.thedoctors.com/the-doctors-advocate/third-quarter-2023/spotlight-foundation-grants-michigan-medicine
22. Business Wire. "I-PASS Institute and Coverys Collaborate to Bring Patient Safety Solution to Hospitals Nationwide." September 6, 2023. https://www.businesswire.com/news/home/20230906527412/en/
23. Birkmeyer JD, et al. "Surgical Skill and Complication Rates after Bariatric Surgery." New England Journal of Medicine, 2013. https://doi.org/10.1056/NEJMsa1300625
24. Becker's ASC. "$4K CME perk missing from 93% of physician job ads." https://www.beckersasc.com/leadership/4k-cme-perk-missing-from-93-of-physician-job-ads/
25. PrecisionOS. "Pricing Plans." https://support.precisionostech.com/knowledge/precisionos-pricing-plans
26. FrameSixty. "What Does VR Surgical Training Cost?" November 2026 (citing Fora Soft, 2026). https://framesixty.com/vr-surgical-training/
27. University of Utah Department of Surgery. "Fundamentals of Endoscopic Surgery." https://medicine.utah.edu/surgery/general-surgery/residency/clinical/fundamentals-endoscopic-surgery
28. American College of Radiology. "CY2026 HOPPS Final Rule: Detailed Summary." https://edge.sitecorecloud.io/americancoldf5f-acrorgf92a-productioncb02-3650/media/ACR/Files/Medicare-Medicaid/HOPPS/CY2026-HOPPS-Final-Rule-ACR-Detailed-Summary.pdf
29. DLA Piper. "The MGA Model." https://intelligence.dlapiper.com/managing-general-agents/the-mga-model.html
30. National Association of Insurance Commissioners. State Licensing Handbook, Chapter 24: Managing General Agents. https://content.naic.org/sites/default/files/inline-files/chapter-24-draft-9.10.26.pdf
