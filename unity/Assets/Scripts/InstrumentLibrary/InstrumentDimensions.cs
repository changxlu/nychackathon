using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;
using SurgSim.Core;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Real laparoscopic instrument dimensions in meters (angles in degrees), used to build and
    /// sanity-check library instruments and the existing grasper, scissors, hook and clip applier.
    ///
    /// What it emulates: no single instrument. It is a reference table for the 5 mm and 10 mm
    /// laparoscopic family (graspers, dissectors, scissors, electrodes, clip appliers, energy devices,
    /// stapler, suction, retrieval bag, retractors), plus trocars, scopes and clips.
    /// Tasks and steps: every task (fls_peg_transfer, fls_pattern_cut, chole_cvs). Clip apertures and
    /// polymer clip vessel ranges back the chole_cvs steps clip_duct and clip_artery; jaw and blade
    /// lengths back retract_gallbladder, clear_triangle and divide_duct / divide_artery geometry.
    /// Action input: none (data only, no MonoBehaviour, no Press or Tick).
    /// Events: writes none and never touches TelemetryHub. critical_contact stays with InstrumentBase.
    ///
    /// Rules:
    /// - Every value has a source URL comment tagged primary (manufacturer, FDA) or secondary (tender
    ///   document, distributor). A value with no source is commented UNCONFIRMED with the reason.
    ///   Comments give the source's own unit; code is meters with an f suffix.
    /// - These are geometry references, NOT scoring targets or pass lines. Targets live in
    ///   contracts/tasks with their own sources (AGENTS.md 2.6).
    /// - Store diameters, never radii. Unity cylinder scale.x is the diameter (InstrumentBase's
    ///   ShaftRadiusScale 0.004 is a 4 mm diameter).
    /// - Trocar size = the largest instrument it takes, not the cannula's outer diameter.
    /// - Generic names only in code and comments. Brand names appear only inside source URLs, kept
    ///   verbatim so every number can be traced. Catalog codes are kept for the same reason.
    ///
    /// Sources (more per field below):
    ///   https://www.ethicon.com/na/epc/search/platform/access
    ///   https://www.accessdata.fda.gov/scripts/cdrh/cfdocs/cfmaude/detail.cfm?mdrfoi__id=50199914
    ///   https://www.bd.com/en-us/offerings/capabilities/surgical-instruments/laparoscopic-instruments/dorsey-fenestrated-grasper/sp8479
    ///
    /// Training only, not for clinical use.
    /// </summary>
    public static class InstrumentDimensions
    {
        // =====================================================================================
        // Shaft diameters (nominal sizes; the true outer diameter is a little under nominal).
        // =====================================================================================

        // Primary: https://bd.com/en-us/offerings/brands/snowden-pencer  (3 mm, 5 mm and 10 mm lines)
        // UNCONFIRMED: the true outer diameter of a "3 mm" shaft was not on the page; nominal used.
        public const float ShaftDiameter3mmM = 0.003f;
        // Primary: https://bd.com/en-us/offerings/brands/snowden-pencer  (5 mm line)
        // Primary: https://www.jnjmedtech.com/en-EMEA/product/harmonic-ace7-shears-advanced-hemostasis  (5 mm shaft)
        public const float ShaftDiameter5mmM = 0.005f;
        // Primary: https://bd.com/en-us/offerings/brands/snowden-pencer  (10 mm line)
        // Primary (FDA): https://www.accessdata.fda.gov/scripts/cdrh/cfdocs/cfmaude/detail.cfm?mdrfoi__id=50199914  (10 mm scope)
        // Primary (FDA GUDID): https://accessgudid.nlm.nih.gov/devices/05051223004202  (10 mm suction irrigation probe)
        public const float ShaftDiameter10mmM = 0.010f;

        // =====================================================================================
        // Working (shaft) lengths. Family lengths: the 5 mm family shares these across graspers,
        // dissectors, scissors and electrodes; product pages below are the evidence for the family.
        // The sim base shaft is a fixed 0.30 m by 4 mm (InstrumentBase, owned by the main B session):
        // do not fake the extra length in BuildExtras.
        // =====================================================================================

        // Primary: https://www.jnjmedtech.com/en-EMEA/product/harmonic-ace7-shears-advanced-hemostasis  (23 cm, HARH23)
        public const float ShaftLengthShortM = 0.23f;
        // Primary: https://www.jnjmedtech.com/en-EMEA/product/harmonic-ace7-shears-advanced-hemostasis  (36 cm, HARH36)
        // Primary: https://www.bd.com/en-us/offerings/capabilities/surgical-instruments/laparoscopic-instruments/dorsey-fenestrated-grasper/sp8479  (36 cm grasper)
        public const float ShaftLengthAdultM = 0.36f;
        // Primary: https://www.medtronic.com/en-us/healthcare-professionals/products/access-instruments/laparoscopic-access/surgical-graspers/endo-grasp-instrument.html  (5 mm, 31 cm grasper)
        public const float ShaftLengthAdultMinM = 0.31f;
        // Primary: https://www.medtronic.com/en-us/healthcare-professionals/products/surgical-energy/vessel-sealing/laparoscopic-instruments/ligasure-maryland-jaw-sealer-divider-nano-coating.html  (LF1937, 37 cm)
        // Secondary: https://mms.mckesson.com/product/1109561/Medtronic-MITG-LF1937  (5 mm x 37 cm)
        public const float ShaftLengthAdultMaxM = 0.37f;
        // Primary: https://www.jnjmedtech.com/en-EMEA/product/harmonic-ace7-shears-advanced-hemostasis  (45 cm, HARH45)
        public const float ShaftLengthBariatricM = 0.45f;
        // Secondary (tender document; the exact file per fact was not pinned): https://storage.mtender.gov.md/get/56488b68-0ce1-4bc9-91cf-fc6673e6c9c9-1774000193198  (reusable line 30/36/43 cm)
        public const float ShaftLengthBariatricAltM = 0.43f;

        // =====================================================================================
        // Trocars. Size = the largest instrument diameter the trocar takes.
        // =====================================================================================

        // Primary: https://www.ethicon.com/na/epc/search/platform/access  (bladeless trocar code table: 75, 100, 150 mm)
        // Secondary: https://www.vitalitymedical.com/endopath-xcel-bladeless-trocars-with-stability-sleeves.html
        public const float TrocarLengthShortM = 0.075f;
        public const float TrocarLengthStandardM = 0.100f;
        // UNCONFIRMED: that 150 mm is the bariatric choice is an inference from length alone.
        public const float TrocarLengthLongM = 0.150f;

        // Secondary: https://www.vitalitymedical.com/endopath-xcel-bladeless-trocars-with-stability-sleeves.html  (5 mm)
        public const float TrocarSize5mmM = 0.005f;
        // UNCONFIRMED: 8 mm is a common trocar size but is not on the pages cited.
        public const float TrocarSize8mmM = 0.008f;
        // UNCONFIRMED: 11 mm is the usual port for 10 mm instruments but is not on the pages cited.
        // Specs that take it as their port list PortSizeM as unconfirmed.
        public const float TrocarSize11mmM = 0.011f;
        // Secondary: https://www.vitalitymedical.com/endopath-xcel-bladeless-trocars-with-stability-sleeves.html  (12 mm)
        public const float TrocarSize12mmM = 0.012f;
        // UNCONFIRMED: 15 mm is implied by the 15 mm retrieval pouch below, but no trocar page lists it.
        public const float TrocarSize15mmM = 0.015f;

        // Secondary: https://www.vitalitymedical.com/endopath-xcel-bladeless-trocars-with-stability-sleeves.html
        // (universal seal takes instruments 4.7 to 12.9 mm, so a 5 mm tool passes a 12 mm trocar)
        public const float BladelessTrocarInstrumentRangeMinM = 0.0047f;
        public const float BladelessTrocarInstrumentRangeMaxM = 0.0129f;

        // =====================================================================================
        // Scopes (rigid telescopes).
        // =====================================================================================

        // Primary (FDA): https://www.accessdata.fda.gov/scripts/cdrh/cfdocs/cfmaude/detail.cfm?mdrfoi__id=50199914  (26003BA: 30 deg, 10 mm, 31 cm)
        // Primary: https://www.karlstorz.com/catalog-api/mediafiles/stream/ru_ru/343501
        public const float Scope10mmDiameterM = 0.010f;
        public const float Scope10mmLengthM = 0.31f;
        // Primary: https://www.karlstorz.com/catalog-api/mediafiles/stream/ru_ru/343501  (26046BA: 5 mm, 29 cm, 30 deg)
        public const float Scope5mmDiameterM = 0.005f;
        public const float Scope5mmLengthM = 0.29f;
        // UNCONFIRMED: no 0 deg part number was verified in the pages searched.
        public const float ScopeLensDeg0 = 0f;
        // Primary: https://www.accessdata.fda.gov/scripts/cdrh/cfdocs/cfmaude/detail.cfm?mdrfoi__id=50199914  (30 deg)
        public const float ScopeLensDeg30 = 30f;
        // UNCONFIRMED: no 45 deg part number was verified in the pages searched.
        public const float ScopeLensDeg45 = 45f;
        // UNCONFIRMED (no constant): bariatric scope length, field of view and working distance.

        // =====================================================================================
        // Titanium clips (multi-fire clip appliers).
        // =====================================================================================

        // Primary: https://www.jnjmedtech.com/sites/default/files/user_uploaded_assets/pdf_assets/2021-06/LIGAMAX-5-Endoscopic-Clip-Applier-Fact-Sheet-020099-160323.pdf  (EL5ML: 5 mm shaft, 15 medium-large clips)
        // Primary: https://www.jnjmedtech.com/sites/default/files/2021-09/ETHICON-Endoscopic-Multiple-Clip-Applier-Comparison-Overview-008298-181022.pdf  (aperture 3.6 mm, closed length 8.8 mm)
        public const float TitaniumClip5mmMlApertureM = 0.0036f;
        public const float TitaniumClip5mmMlClosedLengthM = 0.0088f;
        public const int TitaniumClip5mmMlClipCount = 15;
        // Primary document, distributor-hosted: https://henryschein.com/assets/Medical/EthiconLigationPortfolioBrochurev3.pdf  (ER320: 10 mm shaft, 20 medium-large clips, aperture 4.2 mm, closed 8.8 mm)
        public const float TitaniumClip10mmMlApertureM = 0.0042f;
        public const float TitaniumClip10mmMlClosedLengthM = 0.0088f;
        public const int TitaniumClip10mmMlClipCount = 20;
        // UNCONFIRMED (no constant): clip wire thickness and open-leg spread.

        // UNCONFIRMED: jaw length of the 5 mm titanium clip applier. It must exceed the 8.8 mm closed
        // clip, so 10 to 12 mm is inferred; the midpoint is used.
        public const float TitaniumClipApplierJawLengthM = 0.011f;
        // UNCONFIRMED: 5 mm titanium clip applier working length. Inferred from a different multi-fire
        // applier (MCL20) listed at 33.7 cm in https://www.jnjmedtech.com/sites/default/files/2021-09/ETHICON-Endoscopic-Multiple-Clip-Applier-Comparison-Overview-008298-181022.pdf
        public const float TitaniumClipApplierShaftLengthM = 0.337f;

        // =====================================================================================
        // Polymer locking clips: vessel diameter range each size is rated for (min, max).
        // Primary: https://www.teleflex.com/en/usa/productAreas/surgical/productGroups/ligation/products/polymer/
        // Primary: https://www.teleflex.com/emea/en/product-areas/surgery/ligation-solutions/weck-polymer-ligation/
        // ML clips go through the 5 mm applier; L and XL need the 10 mm applier.
        // UNCONFIRMED (no constant): the clips' physical length and width.
        // =====================================================================================

        // UNCONFIRMED (ambiguous): M range read from a garbled table on the primary page (2 to 7 mm).
        public const float PolymerClipMVesselMinM = 0.002f;
        public const float PolymerClipMVesselMaxM = 0.007f;
        // Primary (above): ML 3 to 10 mm.
        public const float PolymerClipMlVesselMinM = 0.003f;
        public const float PolymerClipMlVesselMaxM = 0.010f;
        // Primary (above): L 5 to 13 mm.
        public const float PolymerClipLVesselMinM = 0.005f;
        public const float PolymerClipLVesselMaxM = 0.013f;
        // Primary (above): XL 7 to 16 mm.
        public const float PolymerClipXlVesselMinM = 0.007f;
        public const float PolymerClipXlVesselMaxM = 0.016f;
        // Primary (above): applier shaft for ML (5 mm) and for L / XL (10 mm).
        public const float PolymerClipApplierMlShaftDiameterM = 0.005f;
        public const float PolymerClipApplierLargeShaftDiameterM = 0.010f;

        // =====================================================================================
        // Linear cutting stapler.
        // =====================================================================================

        // Primary: https://www.medtronic.com/en-us/healthcare-professionals/products/surgical-stapling/surgical-staplers/laparoscopic-staplers/endo-gia-ultra-universal-stapler.html
        // (handle shafts short 6 cm, standard 16 cm, XL 26 cm). Handle shaft only: the reload adds
        // its own length, which is UNCONFIRMED, so the true working length is longer.
        public const float StaplerShaftShortM = 0.06f;
        public const float StaplerShaftStandardM = 0.16f;
        public const float StaplerShaftXlM = 0.26f;
        // Primary: https://www.medtronic.com/covidien/en-gb/products/surgical-stapling/endo-gia-30-mm-reload.html  (30 mm reload)
        // Primary: https://www.medtronic.com/en-us/healthcare-professionals/products/surgical-stapling/surgical-staplers/laparoscopic-staplers/endo-gia-ultra-universal-stapler.html  (30, 45, 60 mm reloads)
        public const float StaplerReload30M = 0.030f;
        public const float StaplerReload45M = 0.045f;
        public const float StaplerReload60M = 0.060f;
        // UNCONFIRMED: the 12 mm port (and so a 12 mm shaft) was not on the pages searched.
        public const float StaplerPortSizeM = 0.012f;
        // UNCONFIRMED: stapler jaw width, about 10 mm, from clinical experience; no page cited.
        public const float StaplerJawWidthM = 0.010f;
        // UNCONFIRMED: linear stapler jaw opening, no source. The grasper's 60 deg would put the anvil
        // tip 30 mm off a 30 mm reload, far wider than a stapler opens, so 20 deg total (about 10 mm
        // at the tip of a 30 mm reload) is a visual placeholder, not a measured value.
        public const float PlaceholderStaplerOpenTotalDeg = 20f;

        // =====================================================================================
        // Grasper and dissector jaws.
        // =====================================================================================

        // Secondary (5 mm instrument tender catalog): https://storage.mtender.gov.md/get/b7c8c604-18ee-458c-8363-5abbceb437fd-1728289036371
        // (atraumatic 16 mm, flat 19 mm, crocodile 18 mm, Johann long 40 mm)
        public const float GrasperJawAtraumaticM = 0.016f;
        public const float GrasperJawFlatM = 0.019f;
        public const float GrasperJawCrocodileM = 0.018f;
        public const float GrasperJawJohannLongM = 0.040f;

        // UNCONFIRMED for commercial instruments: the only source is a student design target of 55 to
        // 65 deg total opening: https://bmedesign.engr.wisc.edu/public/projects/f06/grasping_instrument/file/view/5ac1b38a-082f-4965-9167-cc3ea3927e85/PDS_updated.pdf
        // Total = angle between the jaws. The tip gap depends only on this, whichever jaw moves.
        public const float GrasperOpenTotalDeg = 60f;

        // UNCONFIRMED: library default jaw length (TwoJawInstrument.JawLength), not a measured value.
        // Used only where no source gives a jaw length; every spec that uses it lists JawLengthM.
        public const float PlaceholderJawLengthM = 0.012f;

        // UNCONFIRMED (inferred): contact probe radius hint, about half the width of a 5 mm jaw.
        // Contact detection itself stays in InstrumentBase (OverlapSphere at ProbeCenter).
        public const float JawProbeRadiusHint5mmM = 0.0025f;

        // =====================================================================================
        // Bipolar Maryland vessel sealer (5 mm, LF1937).
        // Primary: https://www.medtronic.com/en-us/healthcare-professionals/products/surgical-energy/vessel-sealing/laparoscopic-instruments/ligasure-maryland-jaw-sealer-divider-nano-coating.html
        // (5 mm x 37 cm, seal plate 20.3 mm, cut length 18.5 mm, jaw curvature 22 deg, shaft rotation 350 deg)
        // The technical sheet PDF could not be text-extracted; values are from the product page summary.
        // =====================================================================================

        public const float BipolarSealerShaftLengthM = 0.37f;
        public const float BipolarSealerSealPlateM = 0.0203f;
        public const float BipolarSealerCutLengthM = 0.0185f;
        public const float BipolarSealerJawCurveDeg = 22f;
        public const float BipolarSealerShaftRotationDeg = 350f;
        // Primary: https://medtronic.com/en-us/healthcare-professionals/products/surgical-energy/vessel-sealing/laparoscopic-instruments/ligasure-xp-maryland-jaw-sealer-divider-nano-coating.html
        // (23.4 mm jaw). A DIFFERENT, larger product: do not use as the LF1937 jaw length.
        public const float BipolarSealerLargeVariantJawM = 0.0234f;
        // Secondary (tender document; file per fact not pinned): https://storage.mtender.gov.md/get/56488b68-0ce1-4bc9-91cf-fc6673e6c9c9-1774000193198
        // (reusable bipolar grasper, 5 mm, 36 and 43 cm)
        public const float BipolarReusableShaftLengthM = 0.36f;
        public const float BipolarReusableShaftBariatricM = 0.43f;

        // UNCONFIRMED for a plain Maryland dissector: curvature taken from the bipolar Maryland sealer.
        public const float MarylandJawCurveDeg = BipolarSealerJawCurveDeg;
        // UNCONFIRMED: plain Maryland dissector jaw length, inferred from the sealer's 20.3 mm seal plate.
        public const float MarylandJawLengthM = 0.020f;

        // =====================================================================================
        // Ultrasonic shears (5 mm).
        // Primary: https://www.jnjmedtech.com/en-EMEA/product/harmonic-ace7-shears-advanced-hemostasis
        // (5 mm; 23, 36, 45 cm; seals vessels up to 7 mm). Jaw length and opening: UNCONFIRMED.
        // =====================================================================================

        public const float UltrasonicSealMaxVesselM = 0.007f;
        // UNCONFIRMED: active blade and clamp arm length; no page cited (clinical estimate).
        public const float UltrasonicJawLengthM = 0.015f;
        // UNCONFIRMED: clamp arm opening against the fixed blade; no page cited. A single moving jaw
        // swinging the grasper's 60 deg would gape far wider than a real clamp arm, so 30 deg is used.
        public const float UltrasonicOpenTotalDeg = 30f;

        // =====================================================================================
        // Electrodes and scissors (current sim values given for comparison; all UNCONFIRMED).
        // =====================================================================================

        // UNCONFIRMED: laparoscopic scissors blade length (current sim code: 12 mm).
        public const float ScissorsBladeLengthM = 0.015f;
        // UNCONFIRMED: scissors total opening; this is the current sim value (24 deg per blade, both move).
        public const float ScissorsOpenTotalDeg = 48f;
        // UNCONFIRMED: L-hook electrode geometry; these mirror the current sim Hook (14 mm rod, 4 mm bend, 1.2 mm wire).
        public const float HookRodLengthM = 0.014f;
        public const float HookBendLengthM = 0.004f;
        public const float HookWireDiameterM = 0.0012f;

        // =====================================================================================
        // Suction irrigator, needle driver, retractors, retrieval bag.
        // =====================================================================================

        // Primary (FDA GUDID): https://accessgudid.nlm.nih.gov/devices/05051223004202  (10 mm suction irrigation probe, 333 mm)
        // UNCONFIRMED (no constant): a 5 mm suction irrigator length.
        public const float SuctionIrrigator10mmDiameterM = 0.010f;
        public const float SuctionIrrigator10mmLengthM = 0.333f;

        // Secondary (tender document; file per fact not pinned): https://storage.mtender.gov.md/get/5b5998ad-5507-4426-a360-63234479ae7b-1732973350450
        // (5 mm needle holder, 330 mm working length)
        public const float NeedleDriverShaftLengthM = 0.33f;
        // UNCONFIRMED: needle driver jaw length and opening; no page cited (clinical estimate). The
        // jaw is single-action, so the one moving jaw takes the full 30 deg.
        public const float NeedleDriverJawLengthM = 0.013f;
        public const float NeedleDriverOpenTotalDeg = 30f;

        // Secondary (tender document; file per fact not pinned): https://storage.mtender.gov.md/get/5b5998ad-5507-4426-a360-63234479ae7b-1732973350450
        // (Nathanson liver hook retractor, 6.5 mm shaft)
        // UNCONFIRMED: placement through a 5 mm epigastric stab without a trocar; attribution unclear:
        // https://pubmed.ncbi.nlm.nih.gov/26025138/
        public const float NathansonShaftDiameterM = 0.0065f;

        // Primary: https://www.medtronic.com/en-gb/healthcare-professionals/products/access-instruments/laparoscopic-access/specimen-retrieval/endo-catch-specimen-retrieval-pouch.html
        // 10 mm pouch (220 mL) and 15 mm pouch. CONFLICT: two pages from the same manufacturer
        // disagree on whether catalog 173050G or 173049 is the 10 mm or the 15 mm pouch.
        public const float RetrievalBag10mmDiameterM = 0.010f;
        public const float RetrievalBag10mmVolumeMl = 220f;
        public const float RetrievalBag15mmDiameterM = 0.015f;

        // =====================================================================================
        // Spec type
        // =====================================================================================

        /// <summary>
        /// One instrument's reference geometry. Meters and degrees. Read once (for example in a
        /// property getter that returns the field of a static readonly spec), never through the
        /// dictionary every frame. Unconfirmed lists the fields that have no source.
        /// </summary>
        public readonly struct InstrumentSpec
        {
            /// <summary>Class name, the lookup key for variants that share a tool ID.</summary>
            public readonly string Key;
            /// <summary>Contract ID (Ids) or proposed ID (LibraryIds); "" for the generic fallback.</summary>
            public readonly string ToolId;
            /// <summary>Nominal shaft diameter (a diameter, never a radius).</summary>
            public readonly float ShaftDiameterM;
            /// <summary>Adult working length.</summary>
            public readonly float ShaftLengthM;
            /// <summary>Bariatric working length; 0 = no bariatric version known.</summary>
            public readonly float ShaftLengthBariatricM;
            /// <summary>Jaw or blade length from hinge to tip; 0 = no jaw.</summary>
            public readonly float JawLengthM;
            /// <summary>Angle between the jaws when fully open; 0 = no jaw.</summary>
            public readonly float JawOpenTotalDeg;
            /// <summary>True for double-action jaws; false when only one jaw moves (single action).</summary>
            public readonly bool BothJawsMove;
            /// <summary>Smallest trocar size it passes (trocar size = largest instrument it takes).</summary>
            public readonly float PortSizeM;
            /// <summary>Comma list of field names with no source, "" when all are sourced. Never null.</summary>
            public readonly string Unconfirmed;

            public InstrumentSpec(string key, string toolId, float shaftDiameterM, float shaftLengthM,
                float shaftLengthBariatricM, float jawLengthM, float jawOpenTotalDeg, bool bothJawsMove,
                float portSizeM, string unconfirmed)
            {
                Key = key;
                ToolId = toolId;
                ShaftDiameterM = shaftDiameterM;
                ShaftLengthM = shaftLengthM;
                ShaftLengthBariatricM = shaftLengthBariatricM;
                JawLengthM = jawLengthM;
                JawOpenTotalDeg = jawOpenTotalDeg;
                BothJawsMove = bothJawsMove;
                PortSizeM = portSizeM;
                Unconfirmed = unconfirmed ?? "";
            }

            /// <summary>
            /// Opening of each MOVING jaw at full open, for TwoJawInstrument.JawOpenAngle (which is
            /// per moving jaw). Double action splits the total; a single-action jaw takes all of it.
            /// </summary>
            public float JawOpenPerMovingJawDeg { get { return BothJawsMove ? JawOpenTotalDeg * 0.5f : JawOpenTotalDeg; } }

            public bool HasJaw { get { return JawLengthM > 0f; } }
            public bool HasBariatricVersion { get { return ShaftLengthBariatricM > 0f; } }

            /// <summary>
            /// Gap between the jaw tips at full open: chord 2 L sin(total / 2), jaw thickness ignored.
            /// Same for single and double action, since only the angle between the jaws matters.
            /// </summary>
            public float OpenTipGapM
            {
                get
                {
                    if (JawLengthM <= 0f || JawOpenTotalDeg <= 0f) return 0f;
                    return (float)(2.0 * JawLengthM * Math.Sin(JawOpenTotalDeg * 0.5 * Math.PI / 180.0));
                }
            }

            /// <summary>True when fieldName (for example "JawLengthM") is listed in Unconfirmed. No allocation.</summary>
            public bool IsUnconfirmed(string fieldName)
            {
                string list = Unconfirmed;
                if (string.IsNullOrEmpty(list) || string.IsNullOrEmpty(fieldName)) return false;
                int start = 0;
                while (start <= list.Length)
                {
                    int end = list.IndexOf(',', start);
                    if (end < 0) end = list.Length;
                    if (end - start == fieldName.Length
                        && string.CompareOrdinal(list, start, fieldName, 0, fieldName.Length) == 0) return true;
                    start = end + 1;
                }
                return false;
            }
        }

        /// <summary>Polymer locking clip sizes, for PolymerClipVesselRange.</summary>
        public enum PolymerClipSize { M, ML, L, XL }

        // =====================================================================================
        // Pure helpers (no allocation, no physics). They use only their arguments and consts, so
        // they are safe to call from the static readonly initializers below.
        // =====================================================================================

        /// <summary>Smallest listed trocar size that takes an instrument of this diameter; 0 if none does.</summary>
        public static float SmallestTrocarFor(float instrumentDiameterM)
        {
            const float eps = 1e-6f;
            if (instrumentDiameterM <= 0f) return 0f;
            if (instrumentDiameterM <= TrocarSize5mmM + eps) return TrocarSize5mmM;
            if (instrumentDiameterM <= TrocarSize8mmM + eps) return TrocarSize8mmM;
            if (instrumentDiameterM <= TrocarSize11mmM + eps) return TrocarSize11mmM;
            if (instrumentDiameterM <= TrocarSize12mmM + eps) return TrocarSize12mmM;
            if (instrumentDiameterM <= TrocarSize15mmM + eps) return TrocarSize15mmM;
            return 0f;
        }

        /// <summary>
        /// Total jaw opening that gives this tip gap for jaws of this length: 2 asin(gap / 2L), degrees.
        /// Inverse of InstrumentSpec.OpenTipGapM. 0 for a non-positive length or gap.
        /// </summary>
        public static float OpenTotalDegForTipGap(float tipGapM, float jawLengthM)
        {
            if (jawLengthM <= 0f || tipGapM <= 0f) return 0f;
            double s = tipGapM / (2.0 * jawLengthM);
            if (s > 1.0) s = 1.0;
            return (float)(2.0 * Math.Asin(s) * 180.0 / Math.PI);
        }

        /// <summary>
        /// How far the shaft can pass beyond the cannula tip: shaft length minus trocar length,
        /// never below 0. Arithmetic, not a sourced value (about 0.26 m for 0.36 m in a 0.10 m trocar).
        /// </summary>
        public static float InsertableDepthM(float shaftLengthM, float trocarLengthM)
        {
            float d = shaftLengthM - trocarLengthM;
            return d > 0f ? d : 0f;
        }

        /// <summary>
        /// Whether a titanium clip of this aperture can close across a tube of this diameter. Measure
        /// the tube from the case GLB at runtime (for example AnatomyStructure.WorldBounds); never
        /// hard-code anatomy sizes. False for a non-positive diameter. Aperture test only: a closed clip
        /// must also span the flattened tube, about pi * d / 2 wide, within its closed length
        /// (geometry, not a sourced rule).
        /// </summary>
        public static bool TitaniumClipCloses(float tubeDiameterM, float clipApertureM)
        {
            return tubeDiameterM > 0f && clipApertureM > 0f && tubeDiameterM <= clipApertureM;
        }

        /// <summary>Rated vessel diameter range of a polymer locking clip size, meters.</summary>
        public static void PolymerClipVesselRange(PolymerClipSize size, out float minM, out float maxM)
        {
            switch (size)
            {
                case PolymerClipSize.M: minM = PolymerClipMVesselMinM; maxM = PolymerClipMVesselMaxM; return;
                case PolymerClipSize.ML: minM = PolymerClipMlVesselMinM; maxM = PolymerClipMlVesselMaxM; return;
                case PolymerClipSize.L: minM = PolymerClipLVesselMinM; maxM = PolymerClipLVesselMaxM; return;
                default: minM = PolymerClipXlVesselMinM; maxM = PolymerClipXlVesselMaxM; return;
            }
        }

        /// <summary>True when a vessel of this diameter is inside the clip size's rated range.</summary>
        public static bool PolymerClipFits(PolymerClipSize size, float vesselDiameterM)
        {
            float lo, hi;
            PolymerClipVesselRange(size, out lo, out hi);
            return vesselDiameterM >= lo && vesselDiameterM <= hi;
        }

        /// <summary>Shaft diameter of the polymer clip applier for a clip size (ML and M: 5 mm; L and XL: 10 mm).</summary>
        public static float PolymerClipApplierDiameterFor(PolymerClipSize size)
        {
            return size == PolymerClipSize.L || size == PolymerClipSize.XL
                ? PolymerClipApplierLargeShaftDiameterM
                : PolymerClipApplierMlShaftDiameterM;
        }

        // =====================================================================================
        // Specs. Contract IDs map to the family default; class names map to variants (which share
        // contract IDs per LibraryIds). grasper_L / grasper_R both map to Grasper, needle_driver_L /
        // needle_driver_R both map to NeedleDriver.
        // =====================================================================================

        /// <summary>Grasper (existing, grasper_L and grasper_R). Crocodile jaw from the secondary catalog.</summary>
        public static readonly InstrumentSpec Grasper = new InstrumentSpec(
            key: "Grasper", toolId: Ids.GrasperL,
            shaftDiameterM: ShaftDiameter5mmM, shaftLengthM: ShaftLengthAdultM, shaftLengthBariatricM: ShaftLengthBariatricM,
            jawLengthM: GrasperJawCrocodileM, jawOpenTotalDeg: GrasperOpenTotalDeg, bothJawsMove: true,
            portSizeM: TrocarSize5mmM, unconfirmed: "JawOpenTotalDeg");

        /// <summary>Atraumatic grasper variant (grasper ID by hand), 16 mm jaw (secondary catalog).</summary>
        public static readonly InstrumentSpec AtraumaticGrasper = new InstrumentSpec(
            key: "AtraumaticGrasper", toolId: Ids.GrasperL,
            shaftDiameterM: ShaftDiameter5mmM, shaftLengthM: ShaftLengthAdultM, shaftLengthBariatricM: ShaftLengthBariatricM,
            jawLengthM: GrasperJawAtraumaticM, jawOpenTotalDeg: GrasperOpenTotalDeg, bothJawsMove: true,
            portSizeM: TrocarSize5mmM, unconfirmed: "JawOpenTotalDeg");

        /// <summary>Fenestrated grasper variant (grasper ID by hand); 36 cm from the primary grasper page. Jaw UNCONFIRMED.</summary>
        public static readonly InstrumentSpec FenestratedGrasper = new InstrumentSpec(
            key: "FenestratedGrasper", toolId: Ids.GrasperL,
            shaftDiameterM: ShaftDiameter5mmM, shaftLengthM: ShaftLengthAdultM, shaftLengthBariatricM: ShaftLengthBariatricM,
            jawLengthM: GrasperJawCrocodileM, jawOpenTotalDeg: GrasperOpenTotalDeg, bothJawsMove: true,
            portSizeM: TrocarSize5mmM, unconfirmed: "JawLengthM,JawOpenTotalDeg");

        /// <summary>Maryland dissector (grasper ID by hand). Curved tip about MarylandJawCurveDeg.</summary>
        public static readonly InstrumentSpec MarylandDissector = new InstrumentSpec(
            key: "MarylandDissector", toolId: Ids.GrasperL,
            shaftDiameterM: ShaftDiameter5mmM, shaftLengthM: ShaftLengthAdultM, shaftLengthBariatricM: ShaftLengthBariatricM,
            jawLengthM: MarylandJawLengthM, jawOpenTotalDeg: GrasperOpenTotalDeg, bothJawsMove: true,
            portSizeM: TrocarSize5mmM, unconfirmed: "JawLengthM,JawOpenTotalDeg");

        /// <summary>Scissors (existing, scissors). Blade and opening UNCONFIRMED.</summary>
        public static readonly InstrumentSpec Scissors = new InstrumentSpec(
            key: "Scissors", toolId: Ids.Scissors,
            shaftDiameterM: ShaftDiameter5mmM, shaftLengthM: ShaftLengthAdultM, shaftLengthBariatricM: ShaftLengthBariatricM,
            jawLengthM: ScissorsBladeLengthM, jawOpenTotalDeg: ScissorsOpenTotalDeg, bothJawsMove: true,
            portSizeM: TrocarSize5mmM, unconfirmed: "JawLengthM,JawOpenTotalDeg");

        /// <summary>Curved scissors variant (scissors ID). Blade and opening UNCONFIRMED.</summary>
        public static readonly InstrumentSpec CurvedScissors = new InstrumentSpec(
            key: "CurvedScissors", toolId: Ids.Scissors,
            shaftDiameterM: ShaftDiameter5mmM, shaftLengthM: ShaftLengthAdultM, shaftLengthBariatricM: ShaftLengthBariatricM,
            jawLengthM: ScissorsBladeLengthM, jawOpenTotalDeg: ScissorsOpenTotalDeg, bothJawsMove: true,
            portSizeM: TrocarSize5mmM, unconfirmed: "JawLengthM,JawOpenTotalDeg");

        /// <summary>L-hook electrode (existing, hook). No jaw; hook geometry in HookRodLengthM etc. (UNCONFIRMED).</summary>
        public static readonly InstrumentSpec Hook = new InstrumentSpec(
            key: "Hook", toolId: Ids.Hook,
            shaftDiameterM: ShaftDiameter5mmM, shaftLengthM: ShaftLengthAdultM, shaftLengthBariatricM: ShaftLengthBariatricM,
            jawLengthM: 0f, jawOpenTotalDeg: 0f, bothJawsMove: false,
            portSizeM: TrocarSize5mmM, unconfirmed: "");

        /// <summary>Spatula electrode variant (hook ID). No jaw; blade dimensions UNCONFIRMED (no constant).</summary>
        public static readonly InstrumentSpec Spatula = new InstrumentSpec(
            key: "Spatula", toolId: Ids.Hook,
            shaftDiameterM: ShaftDiameter5mmM, shaftLengthM: ShaftLengthAdultM, shaftLengthBariatricM: 0f,
            jawLengthM: 0f, jawOpenTotalDeg: 0f, bothJawsMove: false,
            portSizeM: TrocarSize5mmM, unconfirmed: "");

        /// <summary>
        /// Titanium clip applier, 5 mm, medium-large clips (existing ID clip_applier, family default).
        /// The jaws open to the clip aperture at the tip (derived), and open and close as a pair.
        /// </summary>
        public static readonly InstrumentSpec ClipApplier = new InstrumentSpec(
            key: "ClipApplier", toolId: Ids.ClipApplier,
            shaftDiameterM: ShaftDiameter5mmM, shaftLengthM: TitaniumClipApplierShaftLengthM, shaftLengthBariatricM: 0f,
            jawLengthM: TitaniumClipApplierJawLengthM,
            jawOpenTotalDeg: OpenTotalDegForTipGap(TitaniumClip5mmMlApertureM, TitaniumClipApplierJawLengthM),
            bothJawsMove: true,
            portSizeM: TrocarSize5mmM, unconfirmed: "ShaftLengthM,JawLengthM,JawOpenTotalDeg,BothJawsMove");

        /// <summary>
        /// Polymer locking clip applier, ML clips through 5 mm (clip_applier ID). Opening derived so the
        /// tip gap passes the largest rated vessel (10 mm) with a placeholder jaw: UNCONFIRMED.
        /// </summary>
        public static readonly InstrumentSpec PolymerClipApplier = new InstrumentSpec(
            key: "PolymerClipApplier", toolId: Ids.ClipApplier,
            shaftDiameterM: PolymerClipApplierMlShaftDiameterM, shaftLengthM: ShaftLengthAdultM, shaftLengthBariatricM: 0f,
            jawLengthM: PlaceholderJawLengthM,
            jawOpenTotalDeg: OpenTotalDegForTipGap(PolymerClipMlVesselMaxM, PlaceholderJawLengthM),
            bothJawsMove: true,
            portSizeM: TrocarSize5mmM, unconfirmed: "ShaftLengthM,JawLengthM,JawOpenTotalDeg,BothJawsMove");

        /// <summary>Suction irrigator, 10 mm x 333 mm (primary, FDA GUDID). No jaw. Port 11 mm UNCONFIRMED.</summary>
        public static readonly InstrumentSpec SuctionIrrigator = new InstrumentSpec(
            key: "SuctionIrrigator", toolId: LibraryIds.SuctionIrrigator,
            shaftDiameterM: SuctionIrrigator10mmDiameterM, shaftLengthM: SuctionIrrigator10mmLengthM, shaftLengthBariatricM: 0f,
            jawLengthM: 0f, jawOpenTotalDeg: 0f, bothJawsMove: false,
            portSizeM: SmallestTrocarFor(SuctionIrrigator10mmDiameterM), unconfirmed: "PortSizeM");

        /// <summary>Laparoscope, 10 mm x 31 cm, 30 deg lens (scope ID, family default). No jaw. Port 11 mm UNCONFIRMED.</summary>
        public static readonly InstrumentSpec Scope = new InstrumentSpec(
            key: "Scope", toolId: LibraryIds.Scope,
            shaftDiameterM: Scope10mmDiameterM, shaftLengthM: Scope10mmLengthM, shaftLengthBariatricM: 0f,
            jawLengthM: 0f, jawOpenTotalDeg: 0f, bothJawsMove: false,
            portSizeM: SmallestTrocarFor(Scope10mmDiameterM), unconfirmed: "PortSizeM");

        /// <summary>Laparoscope, 5 mm x 29 cm, 30 deg lens (scope ID, by class name only).</summary>
        public static readonly InstrumentSpec Scope5mm = new InstrumentSpec(
            key: "Scope5mm", toolId: LibraryIds.Scope,
            shaftDiameterM: Scope5mmDiameterM, shaftLengthM: Scope5mmLengthM, shaftLengthBariatricM: 0f,
            jawLengthM: 0f, jawOpenTotalDeg: 0f, bothJawsMove: false,
            portSizeM: SmallestTrocarFor(Scope5mmDiameterM), unconfirmed: "");

        /// <summary>Needle driver, 5 mm x 330 mm (secondary). Jaw, opening and single action UNCONFIRMED.</summary>
        public static readonly InstrumentSpec NeedleDriver = new InstrumentSpec(
            key: "NeedleDriver", toolId: LibraryIds.NeedleDriverL,
            shaftDiameterM: ShaftDiameter5mmM, shaftLengthM: NeedleDriverShaftLengthM, shaftLengthBariatricM: 0f,
            jawLengthM: NeedleDriverJawLengthM, jawOpenTotalDeg: NeedleDriverOpenTotalDeg, bothJawsMove: false,
            portSizeM: TrocarSize5mmM, unconfirmed: "JawLengthM,JawOpenTotalDeg,BothJawsMove");

        /// <summary>Pre-tied loop applicator. All dimensions UNCONFIRMED (5 mm, adult length placeholders).</summary>
        public static readonly InstrumentSpec Endoloop = new InstrumentSpec(
            key: "Endoloop", toolId: LibraryIds.Endoloop,
            shaftDiameterM: ShaftDiameter5mmM, shaftLengthM: ShaftLengthAdultM, shaftLengthBariatricM: 0f,
            jawLengthM: 0f, jawOpenTotalDeg: 0f, bothJawsMove: false,
            portSizeM: TrocarSize5mmM, unconfirmed: "ShaftDiameterM,ShaftLengthM,PortSizeM");

        /// <summary>Knot pusher. All dimensions UNCONFIRMED (5 mm, adult length placeholders).</summary>
        public static readonly InstrumentSpec KnotPusher = new InstrumentSpec(
            key: "KnotPusher", toolId: LibraryIds.KnotPusher,
            shaftDiameterM: ShaftDiameter5mmM, shaftLengthM: ShaftLengthAdultM, shaftLengthBariatricM: 0f,
            jawLengthM: 0f, jawOpenTotalDeg: 0f, bothJawsMove: false,
            portSizeM: TrocarSize5mmM, unconfirmed: "ShaftDiameterM,ShaftLengthM,PortSizeM");

        /// <summary>
        /// Specimen retrieval bag, 10 mm introducer (primary; see the catalog-code conflict on
        /// RetrievalBag10mmDiameterM). Introducer length UNCONFIRMED (adult placeholder).
        /// </summary>
        public static readonly InstrumentSpec RetrievalBag = new InstrumentSpec(
            key: "RetrievalBag", toolId: LibraryIds.RetrievalBag,
            shaftDiameterM: RetrievalBag10mmDiameterM, shaftLengthM: ShaftLengthAdultM, shaftLengthBariatricM: 0f,
            jawLengthM: 0f, jawOpenTotalDeg: 0f, bothJawsMove: false,
            portSizeM: SmallestTrocarFor(RetrievalBag10mmDiameterM), unconfirmed: "ShaftLengthM,PortSizeM");

        /// <summary>
        /// Ultrasonic shears, 5 mm, 36 / 45 cm (primary). One active blade with a clamp arm, so one
        /// jaw moves (UNCONFIRMED). Jaw length and opening UNCONFIRMED.
        /// </summary>
        public static readonly InstrumentSpec UltrasonicShears = new InstrumentSpec(
            key: "UltrasonicShears", toolId: LibraryIds.UltrasonicShears,
            shaftDiameterM: ShaftDiameter5mmM, shaftLengthM: ShaftLengthAdultM, shaftLengthBariatricM: ShaftLengthBariatricM,
            jawLengthM: UltrasonicJawLengthM, jawOpenTotalDeg: UltrasonicOpenTotalDeg, bothJawsMove: false,
            portSizeM: TrocarSize5mmM, unconfirmed: "JawLengthM,JawOpenTotalDeg,BothJawsMove");

        /// <summary>
        /// Bipolar Maryland sealer, 5 mm x 37 cm (primary). Jaw length = seal plate (20.3 mm), a lower
        /// bound for the real jaw: UNCONFIRMED. Bariatric length from a reusable bipolar line (secondary).
        /// </summary>
        public static readonly InstrumentSpec BipolarGrasper = new InstrumentSpec(
            key: "BipolarGrasper", toolId: LibraryIds.BipolarGrasper,
            shaftDiameterM: ShaftDiameter5mmM, shaftLengthM: BipolarSealerShaftLengthM, shaftLengthBariatricM: BipolarReusableShaftBariatricM,
            jawLengthM: BipolarSealerSealPlateM, jawOpenTotalDeg: GrasperOpenTotalDeg, bothJawsMove: true,
            portSizeM: TrocarSize5mmM, unconfirmed: "JawLengthM,JawOpenTotalDeg,BothJawsMove");

        /// <summary>
        /// Linear cutting stapler. Handle shaft 16 cm standard, 26 cm XL (primary; the reload adds
        /// length, and XL as the bariatric choice is an inference). Jaw = 30 mm reload, the size used on
        /// a wide cystic duct in practice (choice not sourced). Anvil-only jaw motion UNCONFIRMED.
        /// </summary>
        public static readonly InstrumentSpec Stapler = new InstrumentSpec(
            key: "Stapler", toolId: LibraryIds.Stapler,
            shaftDiameterM: StaplerPortSizeM, shaftLengthM: StaplerShaftStandardM, shaftLengthBariatricM: StaplerShaftXlM,
            jawLengthM: StaplerReload30M, jawOpenTotalDeg: PlaceholderStaplerOpenTotalDeg, bothJawsMove: false,
            portSizeM: StaplerPortSizeM,
            unconfirmed: "ShaftDiameterM,ShaftLengthM,ShaftLengthBariatricM,JawOpenTotalDeg,BothJawsMove,PortSizeM");

        /// <summary>Kittner (peanut) dissector on a rod. All dimensions UNCONFIRMED (5 mm, adult placeholders).</summary>
        public static readonly InstrumentSpec Kittner = new InstrumentSpec(
            key: "Kittner", toolId: LibraryIds.Kittner,
            shaftDiameterM: ShaftDiameter5mmM, shaftLengthM: ShaftLengthAdultM, shaftLengthBariatricM: 0f,
            jawLengthM: 0f, jawOpenTotalDeg: 0f, bothJawsMove: false,
            portSizeM: TrocarSize5mmM, unconfirmed: "ShaftDiameterM,ShaftLengthM,PortSizeM");

        /// <summary>Fan liver retractor (liver_retractor, family default). All dimensions UNCONFIRMED (10 mm, adult placeholders).</summary>
        public static readonly InstrumentSpec LiverRetractor = new InstrumentSpec(
            key: "LiverRetractor", toolId: LibraryIds.LiverRetractor,
            shaftDiameterM: ShaftDiameter10mmM, shaftLengthM: ShaftLengthAdultM, shaftLengthBariatricM: 0f,
            jawLengthM: 0f, jawOpenTotalDeg: 0f, bothJawsMove: false,
            portSizeM: SmallestTrocarFor(ShaftDiameter10mmM), unconfirmed: "ShaftDiameterM,ShaftLengthM,PortSizeM");

        /// <summary>
        /// Nathanson liver hook retractor (liver_retractor ID, by class name only). 6.5 mm shaft
        /// (secondary). In practice it goes through a skin stab without a trocar (UNCONFIRMED); the port
        /// size is the smallest listed trocar it would pass. Length UNCONFIRMED (adult placeholder).
        /// </summary>
        public static readonly InstrumentSpec NathansonRetractor = new InstrumentSpec(
            key: "NathansonRetractor", toolId: LibraryIds.LiverRetractor,
            shaftDiameterM: NathansonShaftDiameterM, shaftLengthM: ShaftLengthAdultM, shaftLengthBariatricM: 0f,
            jawLengthM: 0f, jawOpenTotalDeg: 0f, bothJawsMove: false,
            portSizeM: SmallestTrocarFor(NathansonShaftDiameterM), unconfirmed: "ShaftLengthM,PortSizeM");

        /// <summary>
        /// Fallback for an unknown tool: 5 mm adult family with the library default jaw. No tool ID.
        /// </summary>
        public static readonly InstrumentSpec Generic5mm = new InstrumentSpec(
            key: "Generic5mm", toolId: "",
            shaftDiameterM: ShaftDiameter5mmM, shaftLengthM: ShaftLengthAdultM, shaftLengthBariatricM: ShaftLengthBariatricM,
            jawLengthM: PlaceholderJawLengthM, jawOpenTotalDeg: GrasperOpenTotalDeg, bothJawsMove: true,
            portSizeM: TrocarSize5mmM, unconfirmed: "JawLengthM,JawOpenTotalDeg,BothJawsMove");

        // =====================================================================================
        // Lookup. Built in the explicit static constructor below, which runs after every static
        // field initializer above, so no spec is captured zeroed.
        // =====================================================================================

        static readonly Dictionary<string, InstrumentSpec> ByName;
        static readonly InstrumentSpec[] AllSpecs;
        static string _registrationConflicts = "";

        /// <summary>Every spec in the table, in declaration order, Generic5mm last. Read-only.</summary>
        public static readonly ReadOnlyCollection<InstrumentSpec> All;

        // Class names of library instruments whose name differs from the spec key, so ForTool finds
        // the variant by class name before falling back to the shared tool ID (for example
        // SpatulaCautery would otherwise get the Hook spec through its hook ID).
        static readonly string[] AliasClassNames =
        {
            "Laparoscope", "LaparoscopeCamera", "SpatulaCautery", "MetzenbaumScissors", "JHookCautery",
            "KittnerDissector", "LiverFanRetractor", "EndoloopApplicator",
        };

        static InstrumentDimensions()
        {
            ByName = new Dictionary<string, InstrumentSpec>(64, StringComparer.OrdinalIgnoreCase);
            AllSpecs = new[]
            {
                Grasper, AtraumaticGrasper, FenestratedGrasper, MarylandDissector, Scissors, CurvedScissors,
                Hook, Spatula, ClipApplier, PolymerClipApplier, SuctionIrrigator, Scope, Scope5mm,
                NeedleDriver, Endoloop, KnotPusher, RetrievalBag, UltrasonicShears, BipolarGrasper, Stapler,
                Kittner, LiverRetractor, NathansonRetractor, Generic5mm,
            };
            All = Array.AsReadOnly(AllSpecs);

            // Class names first (variants).
            for (int i = 0; i < AllSpecs.Length; i++) Register(AllSpecs[i].Key, AllSpecs[i]);

            // Library class names that differ from the spec key (same order as AliasClassNames).
            Register(AliasClassNames[0], Scope);            // Laparoscope
            Register(AliasClassNames[1], Scope);            // LaparoscopeCamera (10 mm default)
            Register(AliasClassNames[2], Spatula);          // SpatulaCautery
            Register(AliasClassNames[3], CurvedScissors);   // MetzenbaumScissors (curved blades)
            Register(AliasClassNames[4], Hook);             // JHookCautery, same 5 mm electrode family
            Register(AliasClassNames[5], Kittner);          // KittnerDissector
            Register(AliasClassNames[6], LiverRetractor);   // LiverFanRetractor
            Register(AliasClassNames[7], Endoloop);         // EndoloopApplicator

            // Contract tool IDs -> family default.
            Register(Ids.GrasperL, Grasper);
            Register(Ids.GrasperR, Grasper);
            Register(Ids.Scissors, Scissors);
            Register(Ids.Hook, Hook);
            Register(Ids.ClipApplier, ClipApplier);

            // Proposed tool IDs (LibraryIds) -> family default.
            Register(LibraryIds.SuctionIrrigator, SuctionIrrigator);
            Register(LibraryIds.Scope, Scope);
            Register(LibraryIds.NeedleDriverL, NeedleDriver);
            Register(LibraryIds.NeedleDriverR, NeedleDriver);
            Register(LibraryIds.Endoloop, Endoloop);
            Register(LibraryIds.KnotPusher, KnotPusher);
            Register(LibraryIds.RetrievalBag, RetrievalBag);
            Register(LibraryIds.UltrasonicShears, UltrasonicShears);
            Register(LibraryIds.BipolarGrasper, BipolarGrasper);
            Register(LibraryIds.Stapler, Stapler);
            Register(LibraryIds.Kittner, Kittner);
            Register(LibraryIds.LiverRetractor, LiverRetractor);
        }

        // Same key twice is fine when it means the same spec (class "Scope" and ID "scope" under
        // OrdinalIgnoreCase); a key that would point at two different specs is kept first-wins and
        // reported by SelfCheck instead of throwing inside the static constructor.
        static void Register(string key, InstrumentSpec spec)
        {
            if (string.IsNullOrEmpty(key)) return;
            InstrumentSpec existing;
            if (ByName.TryGetValue(key, out existing))
            {
                if (existing.Key != spec.Key)
                    _registrationConflicts += key + " -> " + existing.Key + " and " + spec.Key + "; ";
                return;
            }
            ByName.Add(key, spec);
        }

        /// <summary>
        /// Looks up by class name or tool ID, case-insensitive. Contract and proposed IDs give the
        /// family default; class names give variants. Returns false for null, empty or unknown keys,
        /// and then sets spec to Generic5mm so a caller that ignores the result still gets sane values.
        /// </summary>
        public static bool TryGet(string toolIdOrClassName, out InstrumentSpec spec)
        {
            if (!string.IsNullOrEmpty(toolIdOrClassName) && ByName.TryGetValue(toolIdOrClassName, out spec))
                return true;
            spec = Generic5mm;
            return false;
        }

        /// <summary>
        /// Spec for a live instrument: its class name first (variants share tool IDs), then its tool ID,
        /// then Generic5mm. Call once (Init or Awake), not every frame.
        /// </summary>
        public static InstrumentSpec ForTool(InstrumentBase tool)
        {
            return Resolve(tool);
        }

        /// <summary>Same as ForTool(InstrumentBase), for tools that only implement ITelemetryTool (the existing Grasper).</summary>
        public static InstrumentSpec ForTool(ITelemetryTool tool)
        {
            return Resolve(tool);
        }

        static InstrumentSpec Resolve(ITelemetryTool tool)
        {
            // Reference check on purpose: a destroyed Unity object still has its type and tool ID.
            if (ReferenceEquals(tool, null)) return Generic5mm;
            InstrumentSpec spec;
            if (TryGet(tool.GetType().Name, out spec)) return spec;
            if (TryGet(tool.ToolId, out spec)) return spec;
            return Generic5mm;
        }

        // =====================================================================================
        // Self-check (editor-free). Call from a test or an editor menu; it allocates, so not per frame.
        // =====================================================================================

        static readonly string[] SpecFieldNames =
        {
            "ShaftDiameterM", "ShaftLengthM", "ShaftLengthBariatricM", "JawLengthM", "JawOpenTotalDeg",
            "BothJawsMove", "PortSizeM",
        };

        /// <summary>
        /// Checks the table: every contract and proposed tool ID and every class name resolves; every
        /// spec has positive diameter, length and port inside mm-vs-m bounds (diameter under 0.016 m,
        /// shaft under 0.6 m, jaw under 0.07 m); jaw fields agree; Unconfirmed is non-null and names
        /// real fields; no key points at two specs; cross-checks between constants hold.
        /// Returns true when all pass. report lists every failure, or a one-line OK.
        /// </summary>
        public static bool SelfCheck(out string report)
        {
            var sb = new StringBuilder();
            const float eps = 1e-6f;

            string[] contractIds = { Ids.GrasperL, Ids.GrasperR, Ids.Scissors, Ids.ClipApplier, Ids.Hook };
            for (int i = 0; i < contractIds.Length; i++)
                if (!TryGet(contractIds[i], out _)) sb.Append("contract tool ID does not resolve: ").Append(contractIds[i]).Append('\n');

            string[] proposedIds =
            {
                LibraryIds.SuctionIrrigator, LibraryIds.Scope, LibraryIds.NeedleDriverL, LibraryIds.NeedleDriverR,
                LibraryIds.Endoloop, LibraryIds.KnotPusher, LibraryIds.RetrievalBag, LibraryIds.UltrasonicShears,
                LibraryIds.BipolarGrasper, LibraryIds.Stapler, LibraryIds.Kittner, LibraryIds.LiverRetractor,
            };
            for (int i = 0; i < proposedIds.Length; i++)
            {
                if (!TryGet(proposedIds[i], out _)) sb.Append("proposed tool ID does not resolve: ").Append(proposedIds[i]).Append('\n');
                if (!LibraryIds.IsProposed(proposedIds[i])) sb.Append("not a LibraryIds ID: ").Append(proposedIds[i]).Append('\n');
            }

            InstrumentSpec g;
            if (!TryGet(Ids.GrasperR, out g) || g.Key != Grasper.Key) sb.Append("grasper_R must map to Grasper\n");
            if (!TryGet(LibraryIds.NeedleDriverR, out g) || g.Key != NeedleDriver.Key) sb.Append("needle_driver_R must map to NeedleDriver\n");
            if (TryGet(null, out _) || TryGet("", out _)) sb.Append("TryGet must be false for null or empty\n");

            for (int i = 0; i < AllSpecs.Length; i++)
            {
                InstrumentSpec s = AllSpecs[i];
                string k = string.IsNullOrEmpty(s.Key) ? "(no key #" + i + ")" : s.Key;
                if (string.IsNullOrEmpty(s.Key)) sb.Append(k).Append(": empty Key\n");
                InstrumentSpec back;
                if (!TryGet(s.Key, out back) || back.Key != s.Key) sb.Append(k).Append(": class name does not resolve to itself\n");

                bool isGeneric = s.Key == Generic5mm.Key;
                if (s.ToolId == null) sb.Append(k).Append(": null ToolId\n");
                else if (isGeneric ? s.ToolId.Length != 0 : !(Ids.IsValidTool(s.ToolId) || LibraryIds.IsProposed(s.ToolId)))
                    sb.Append(k).Append(": ToolId not in Ids or LibraryIds: ").Append(s.ToolId).Append('\n');

                if (!(s.ShaftDiameterM > 0f && s.ShaftDiameterM < 0.016f)) sb.Append(k).Append(": ShaftDiameterM out of (0, 0.016) m\n");
                if (!(s.ShaftLengthM > 0f && s.ShaftLengthM < 0.6f)) sb.Append(k).Append(": ShaftLengthM out of (0, 0.6) m\n");
                if (s.ShaftLengthM <= TrocarLengthStandardM) sb.Append(k).Append(": ShaftLengthM does not reach past a standard trocar\n");
                if (s.ShaftLengthBariatricM != 0f && !(s.ShaftLengthBariatricM >= s.ShaftLengthM && s.ShaftLengthBariatricM < 0.6f))
                    sb.Append(k).Append(": ShaftLengthBariatricM must be 0 or in [ShaftLengthM, 0.6) m\n");
                if (!(s.PortSizeM > 0f && s.PortSizeM <= TrocarSize15mmM + eps)) sb.Append(k).Append(": PortSizeM out of (0, 0.015] m\n");
                if (s.PortSizeM + eps < s.ShaftDiameterM) sb.Append(k).Append(": PortSizeM smaller than the shaft\n");
                if (!(s.JawLengthM >= 0f && s.JawLengthM < 0.07f)) sb.Append(k).Append(": JawLengthM out of [0, 0.07) m\n");
                if (!(s.JawOpenTotalDeg >= 0f && s.JawOpenTotalDeg < 180f)) sb.Append(k).Append(": JawOpenTotalDeg out of [0, 180)\n");
                if ((s.JawLengthM > 0f) != (s.JawOpenTotalDeg > 0f)) sb.Append(k).Append(": JawLengthM and JawOpenTotalDeg must both be 0 or both be set\n");
                if (!s.HasJaw && s.BothJawsMove) sb.Append(k).Append(": BothJawsMove set without a jaw\n");

                if (s.Unconfirmed == null) sb.Append(k).Append(": null Unconfirmed\n");
                else if (s.Unconfirmed.Length > 0)
                {
                    string[] parts = s.Unconfirmed.Split(',');
                    for (int p = 0; p < parts.Length; p++)
                        if (Array.IndexOf(SpecFieldNames, parts[p]) < 0)
                            sb.Append(k).Append(": Unconfirmed names an unknown field: '").Append(parts[p]).Append("'\n");
                }
            }

            if (_registrationConflicts.Length > 0) sb.Append("key registered for two specs: ").Append(_registrationConflicts).Append('\n');

            // Cross-checks between constants.
            if (!(ClipApplier.JawLengthM > TitaniumClip5mmMlClosedLengthM)) sb.Append("titanium clip applier jaw must exceed the closed clip length\n");
            if (!(ClipApplier.OpenTipGapM + eps >= TitaniumClip5mmMlApertureM)) sb.Append("titanium clip applier tip gap must reach the clip aperture\n");
            if (!(PolymerClipApplier.OpenTipGapM + eps >= PolymerClipMlVesselMaxM)) sb.Append("polymer clip applier tip gap must reach the ML maximum vessel\n");
            for (int c = 0; c <= (int)PolymerClipSize.XL; c++)
            {
                float lo, hi;
                PolymerClipVesselRange((PolymerClipSize)c, out lo, out hi);
                if (!(lo > 0f && lo < hi && hi <= 0.02f)) sb.Append("polymer clip range bad: ").Append(((PolymerClipSize)c).ToString()).Append('\n');
            }
            // These compare constants only, so the compiler folds them and flags the append as
            // unreachable while the table is right. Editing a constant wrongly makes them live again.
#pragma warning disable CS0162
            if (!(BladelessTrocarInstrumentRangeMinM < ShaftDiameter5mmM && BladelessTrocarInstrumentRangeMaxM >= TrocarSize12mmM))
                sb.Append("bladeless trocar instrument range must take 5 to 12 mm\n");
            if (!(TrocarLengthShortM < TrocarLengthStandardM && TrocarLengthStandardM < TrocarLengthLongM)) sb.Append("trocar lengths out of order\n");
            if (!(StaplerReload30M < StaplerReload45M && StaplerReload45M < StaplerReload60M && StaplerReload60M < 0.07f)) sb.Append("stapler reloads out of order or not in meters\n");
            if (!(ShaftLengthShortM < ShaftLengthAdultMinM && ShaftLengthAdultMinM <= ShaftLengthAdultM
                  && ShaftLengthAdultM <= ShaftLengthAdultMaxM && ShaftLengthAdultMaxM < ShaftLengthBariatricAltM
                  && ShaftLengthBariatricAltM <= ShaftLengthBariatricM)) sb.Append("shaft length family out of order\n");
#pragma warning restore CS0162
            if (!(InsertableDepthM(ShaftLengthAdultM, TrocarLengthStandardM) > 0.2f)) sb.Append("adult shaft should pass well beyond a standard trocar\n");
            if (SmallestTrocarFor(ShaftDiameter5mmM) != TrocarSize5mmM || SmallestTrocarFor(ShaftDiameter10mmM) != TrocarSize11mmM)
                sb.Append("SmallestTrocarFor gives wrong sizes\n");
            if (Math.Abs(OpenTotalDegForTipGap(Grasper.OpenTipGapM, Grasper.JawLengthM) - Grasper.JawOpenTotalDeg) > 0.01f)
                sb.Append("OpenTotalDegForTipGap is not the inverse of OpenTipGapM\n");
            if (!(NeedleDriver.JawOpenPerMovingJawDeg == NeedleDriver.JawOpenTotalDeg && Grasper.JawOpenPerMovingJawDeg == Grasper.JawOpenTotalDeg * 0.5f))
                sb.Append("JawOpenPerMovingJawDeg must split only for double-action jaws\n");
            if (!(MarylandDissector.IsUnconfirmed("JawLengthM") && !MarylandDissector.IsUnconfirmed("JawLength") && !Hook.IsUnconfirmed("JawLengthM")))
                sb.Append("IsUnconfirmed token match is wrong\n");

            bool ok = sb.Length == 0;
            report = ok
                ? "InstrumentDimensions self-check OK: " + AllSpecs.Length + " specs, " + ByName.Count + " keys"
                : sb.ToString();
            return ok;
        }
    }
}
