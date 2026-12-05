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
    /// Emulates: no single instrument. A reference table for the 5 mm and 10 mm laparoscopic
    /// instrument family, trocars, scopes and ligation clips, built from manufacturer and FDA pages
    /// (tagged "primary") and tender or distributor catalogs (tagged "secondary").
    /// Tasks and steps: serves every task (fls_peg_transfer, fls_pattern_cut, chole_cvs) as geometry
    /// reference; it owns no task and completes no step.
    /// Action input: none. Data only: no MonoBehaviour, no Press or Tick, never queries physics.
    /// Events: writes no events and never touches TelemetryHub.
    ///
    /// Rules for this table:
    /// - Every value has a source URL comment above it, tagged primary or secondary, with the
    ///   source's original unit. Values with no source are marked "UNCONFIRMED" with the reason.
    ///   Source URLs are quoted verbatim; descriptive text uses generic instrument names.
    /// - These are geometry references, NOT scoring targets or pass lines. Targets belong in
    ///   contracts/tasks with their own published sources (AGENTS.md 2.6).
    /// - All lengths are DIAMETERS or full lengths, never radii. Unity's cylinder primitive has
    ///   diameter 1 and height 2: scale.x = scale.z = diameter, scale.y = length / 2.
    /// - Trocar "size" is the largest instrument the trocar takes, not the cannula's outer diameter.
    /// - Anatomy sizes (cystic duct, artery) are never stored here: measure them from the case GLB.
    /// - Read values once (or through property getters returning these fields), never through the
    ///   dictionary every frame.
    ///
    /// Main sources:
    ///   https://www.jnjmedtech.com/en-EMEA/product/harmonic-ace7-shears-advanced-hemostasis
    ///   https://www.vitalitymedical.com/endopath-xcel-bladeless-trocars-with-stability-sleeves.html
    ///   https://www.accessdata.fda.gov/scripts/cdrh/cfdocs/cfmaude/detail.cfm?mdrfoi__id=50199914
    ///
    /// Training only, not for clinical use.
    /// </summary>
    public static class InstrumentDimensions
    {
        // =====================================================================================
        // Shaft diameters
        // =====================================================================================

        // Source (primary, manufacturer: instrument lines sold in 3, 5 and 10 mm):
        //   https://bd.com/en-us/offerings/brands/snowden-pencer
        // UNCONFIRMED: nominal size only; the true outer diameter of a "3 mm" shaft was not found.
        public const float ShaftDiameter3mmM = 0.003f;

        // Source (primary, manufacturer: ultrasonic shears "5 mm" shaft):
        //   https://www.jnjmedtech.com/en-EMEA/product/harmonic-ace7-shears-advanced-hemostasis
        // Source (primary, manufacturer: grasper "5 mm"):
        //   https://www.medtronic.com/en-us/healthcare-professionals/products/access-instruments/laparoscopic-access/surgical-graspers/endo-grasp-instrument.html
        public const float ShaftDiameter5mmM = 0.005f;

        // Source (primary, FDA record: 30 deg scope "10 mm"):
        //   https://www.accessdata.fda.gov/scripts/cdrh/cfdocs/cfmaude/detail.cfm?mdrfoi__id=50199914
        // Source (primary, FDA GUDID: suction irrigation probe "10 mm"):
        //   https://accessgudid.nlm.nih.gov/devices/05051223004202
        public const float ShaftDiameter10mmM = 0.010f;

        // =====================================================================================
        // Shaft (working) lengths
        // =====================================================================================

        // Source (primary, manufacturer: ultrasonic shears, "23 cm" short version, code HARH23):
        //   https://www.jnjmedtech.com/en-EMEA/product/harmonic-ace7-shears-advanced-hemostasis
        public const float ShaftLengthShortM = 0.23f;

        // Source (primary, manufacturer: ultrasonic shears "36 cm", code HARH36):
        //   https://www.jnjmedtech.com/en-EMEA/product/harmonic-ace7-shears-advanced-hemostasis
        // Source (primary, manufacturer: fenestrated grasper "36 cm"):
        //   https://www.bd.com/en-us/offerings/capabilities/surgical-instruments/laparoscopic-instruments/dorsey-fenestrated-grasper/sp8479
        public const float ShaftLengthAdultM = 0.36f;

        // Source (primary, manufacturer: disposable 5 mm grasper "31 cm"):
        //   https://www.medtronic.com/en-us/healthcare-professionals/products/access-instruments/laparoscopic-access/surgical-graspers/endo-grasp-instrument.html
        public const float ShaftLengthAdultMinM = 0.31f;

        // Source (primary, manufacturer: ultrasonic shears "45 cm", code HARH45):
        //   https://www.jnjmedtech.com/en-EMEA/product/harmonic-ace7-shears-advanced-hemostasis
        public const float ShaftLengthBariatricM = 0.45f;

        // Source (secondary, tender catalog: reusable modular instruments "30/36/43 cm"; the exact
        // tender file for this fact was not pinned):
        //   https://storage.mtender.gov.md/get/56488b68-0ce1-4bc9-91cf-fc6673e6c9c9-1774000193198
        public const float ShaftLengthBariatricAltM = 0.43f;

        // =====================================================================================
        // Trocars (cannula lengths and sizes)
        // =====================================================================================

        // Source (secondary, distributor: bladeless trocars "75 mm, 100 mm, 150 mm"):
        //   https://www.vitalitymedical.com/endopath-xcel-bladeless-trocars-with-stability-sleeves.html
        // Source (primary, manufacturer product code table, trocar lengths):
        //   https://www.ethicon.com/na/epc/search/platform/access
        public const float TrocarLengthShortM = 0.075f;
        public const float TrocarLengthStandardM = 0.100f;
        // UNCONFIRMED: that the 150 mm trocar is the bariatric choice is an inference from length alone.
        public const float TrocarLengthLongM = 0.150f;

        // Size = largest instrument the trocar takes, NOT the cannula's outer diameter.
        // Source (secondary, distributor: "5 mm" and "12 mm" trocars):
        //   https://www.vitalitymedical.com/endopath-xcel-bladeless-trocars-with-stability-sleeves.html
        public const float TrocarSize5mmM = 0.005f;
        // UNCONFIRMED: 8 mm is a common trocar size but is not on the pages cited.
        public const float TrocarSize8mmM = 0.008f;
        // UNCONFIRMED: 11 mm is the common port for 10 mm instruments but is not on the pages cited.
        public const float TrocarSize11mmM = 0.011f;
        // Source (secondary, distributor: "12 mm"):
        //   https://www.vitalitymedical.com/endopath-xcel-bladeless-trocars-with-stability-sleeves.html
        public const float TrocarSize12mmM = 0.012f;
        // UNCONFIRMED: 15 mm is implied by the 15 mm retrieval pouch below but no trocar page was cited.
        public const float TrocarSize15mmM = 0.015f;

        // Source (secondary, distributor: universal seal takes instruments "4.7 mm to 12.9 mm", so a
        // 5 mm instrument passes a 12 mm trocar without a reducer):
        //   https://www.vitalitymedical.com/endopath-xcel-bladeless-trocars-with-stability-sleeves.html
        public const float TrocarUniversalSealMinM = 0.0047f;
        public const float TrocarUniversalSealMaxM = 0.0129f;

        // =====================================================================================
        // Scopes
        // =====================================================================================

        // Source (primary, FDA record: rod-lens scope code 26003BA, "30 degree, 10 mm, 31 cm"):
        //   https://www.accessdata.fda.gov/scripts/cdrh/cfdocs/cfmaude/detail.cfm?mdrfoi__id=50199914
        // Source (primary, manufacturer catalog, code 26003BA):
        //   https://www.karlstorz.com/catalog-api/mediafiles/stream/ru_ru/343501
        public const float Scope10mmDiameterM = 0.010f;
        public const float Scope10mmLengthM = 0.31f;

        // Source (primary, manufacturer catalog: code 26046BA, "5 mm, 29 cm, 30 degree"):
        //   https://www.karlstorz.com/catalog-api/mediafiles/stream/ru_ru/343501
        public const float Scope5mmDiameterM = 0.005f;
        public const float Scope5mmLengthM = 0.29f;

        // UNCONFIRMED: 0 deg scopes exist but no part number was verified for this table.
        public const float ScopeLensDeg0 = 0f;
        // Source (primary, FDA record and manufacturer catalog above: "30 degree").
        public const float ScopeLensDeg30 = 30f;
        // UNCONFIRMED: 45 deg scopes exist but no part number was verified for this table.
        public const float ScopeLensDeg45 = 45f;
        // UNCONFIRMED (no value stored): bariatric scope length, scope field of view, working distance.

        // =====================================================================================
        // Titanium ligation clips (multi-fire appliers)
        // =====================================================================================

        // Source (primary, manufacturer fact sheet: 5 mm applier code EL5ML, "15" medium-large clips):
        //   https://www.jnjmedtech.com/sites/default/files/user_uploaded_assets/pdf_assets/2021-06/LIGAMAX-5-Endoscopic-Clip-Applier-Fact-Sheet-020099-160323.pdf
        // Source (primary, manufacturer comparison overview: clip aperture and closed length):
        //   https://www.jnjmedtech.com/sites/default/files/2021-09/ETHICON-Endoscopic-Multiple-Clip-Applier-Comparison-Overview-008298-181022.pdf
        public const float TitaniumClipMlApertureM = 0.0036f;       // "3.6 mm"
        public const float TitaniumClipMlClosedLengthM = 0.0088f;   // "8.8 mm"
        public const float TitaniumClipMlApplierShaftM = 0.005f;    // "5 mm"
        public const int TitaniumClipMlCount = 15;

        // Source (primary, manufacturer ligation brochure: 10 mm applier code ER320, medium-large,
        // "20" clips, aperture "4.2 mm", closed length "8.8 mm"):
        //   https://henryschein.com/assets/Medical/EthiconLigationPortfolioBrochurev3.pdf
        public const float TitaniumClipMl10mmApertureM = 0.0042f;
        public const float TitaniumClipMl10mmClosedLengthM = 0.0088f;
        public const float TitaniumClipMl10mmApplierShaftM = 0.010f;
        public const int TitaniumClipMl10mmCount = 20;
        // UNCONFIRMED (no value stored): titanium clip wire thickness and open-leg spread.

        // =====================================================================================
        // Polymer locking ligation clips: vessel diameter ranges each size closes on
        // =====================================================================================

        // Source (primary, manufacturer: clip sizes, vessel ranges, 5 mm and 10 mm appliers):
        //   https://www.teleflex.com/en/usa/productAreas/surgical/productGroups/ligation/products/polymer/
        //   https://www.teleflex.com/emea/en/product-areas/surgery/ligation-solutions/weck-polymer-ligation/
        // UNCONFIRMED: the M range "2-7 mm" was read from a garbled table; treat it as ambiguous.
        public const float PolymerClipMVesselMinM = 0.002f;
        public const float PolymerClipMVesselMaxM = 0.007f;
        // ML "3-10 mm", fits the 5 mm applier.
        public const float PolymerClipMlVesselMinM = 0.003f;
        public const float PolymerClipMlVesselMaxM = 0.010f;
        // L "5-13 mm", needs the 10 mm applier.
        public const float PolymerClipLVesselMinM = 0.005f;
        public const float PolymerClipLVesselMaxM = 0.013f;
        // XL "7-16 mm", needs the 10 mm applier.
        public const float PolymerClipXlVesselMinM = 0.007f;
        public const float PolymerClipXlVesselMaxM = 0.016f;
        // Same manufacturer pages: ML through the 5 mm applier; L and XL through the 10 mm applier.
        public const float PolymerClipSmallApplierShaftM = 0.005f;
        public const float PolymerClipLargeApplierShaftM = 0.010f;
        // UNCONFIRMED (no value stored): polymer clip physical length and width; applier shaft length.

        // =====================================================================================
        // Linear cutting stapler
        // =====================================================================================

        // Source (primary, manufacturer: universal stapler handle shafts "6, 16, 26 cm"):
        //   https://www.medtronic.com/en-us/healthcare-professionals/products/surgical-stapling/surgical-staplers/laparoscopic-staplers/endo-gia-ultra-universal-stapler.html
        public const float StaplerShaftShortM = 0.06f;
        public const float StaplerShaftStandardM = 0.16f;
        public const float StaplerShaftXlM = 0.26f;

        // Source (primary, manufacturer: reload "30 mm"):
        //   https://www.medtronic.com/covidien/en-gb/products/surgical-stapling/endo-gia-30-mm-reload.html
        // Source (primary, manufacturer stapler page above: "45 mm" and "60 mm" reloads).
        // Reload length is the staple line; the physical jaw is somewhat longer.
        public const float StaplerReload30M = 0.030f;
        public const float StaplerReload45M = 0.045f;
        public const float StaplerReload60M = 0.060f;

        // UNCONFIRMED: 12 mm shaft and port are not on the pages searched (common practice).
        public const float StaplerShaftDiameterM = 0.012f;
        // UNCONFIRMED: jaw width, about 10 mm, from experience; no page cited.
        public const float StaplerJawWidthM = 0.010f;

        // =====================================================================================
        // Grasper and dissector jaws
        // =====================================================================================

        // Source (secondary, tender catalog of 5 mm instruments: jaw lengths "16, 18, 19, 40 mm"):
        //   https://storage.mtender.gov.md/get/b7c8c604-18ee-458c-8363-5abbceb437fd-1728289036371
        public const float GrasperJawAtraumaticM = 0.016f;
        public const float GrasperJawFlatM = 0.019f;
        public const float GrasperJawCrocodileM = 0.018f;
        public const float GrasperJawJohannLongM = 0.040f;

        // UNCONFIRMED for commercial instruments: total opening (both jaws together). The only
        // source is a student design target of "55 to 65 degrees":
        //   https://bmedesign.engr.wisc.edu/public/projects/f06/grasping_instrument/file/view/5ac1b38a-082f-4965-9167-cc3ea3927e85/PDS_updated.pdf
        public const float GrasperOpenTotalDeg = 60f;

        // UNCONFIRMED: plain Maryland dissector jaw, inferred from the bipolar sealer's 20.3 mm seal plate.
        public const float MarylandJawM = 0.020f;
        // UNCONFIRMED for a plain dissector: tip curvature taken from the bipolar sealer's "22 degree" jaw.
        public const float MarylandTipCurveDeg = 22f;

        // UNCONFIRMED: hint for InstrumentBase.ProbeRadius, about half a 5 mm jaw's width (inferred).
        public const float ProbeRadiusHint5mmM = 0.0025f;

        // =====================================================================================
        // Scissors, hook and spatula electrodes
        // =====================================================================================

        // UNCONFIRMED: scissors blade length; no page cited (current sim code uses 0.012 m).
        public const float ScissorsBladeM = 0.015f;
        // UNCONFIRMED: total opening of a double-action scissors (current sim code: 24 deg per blade).
        public const float ScissorsOpenTotalDeg = 48f;

        // UNCONFIRMED: L-hook electrode geometry, copied from the current sim Hook (no page cited).
        public const float HookWireDiameterM = 0.0012f;
        public const float HookBendM = 0.004f;
        public const float HookRodM = 0.014f;
        // UNCONFIRMED (no value stored): spatula electrode blade dimensions.

        // =====================================================================================
        // Clip applier
        // =====================================================================================

        // UNCONFIRMED: inferred from a different multi-clip applier listed at "33.7 cm".
        public const float ClipApplierShaftLengthM = 0.33f;
        // UNCONFIRMED: must exceed the 8.8 mm closed clip, so 10 to 12 mm is inferred.
        public const float ClipApplierJawM = 0.011f;
        // UNCONFIRMED: total opening that just holds the 3.6 mm clip aperture at the jaw tip:
        // 2 * atan(1.8 / 11) = about 19 deg (inferred, rounded up).
        public const float ClipApplierOpenTotalDeg = 20f;

        // =====================================================================================
        // Bipolar sealer (Maryland jaw) and reusable bipolar grasper
        // =====================================================================================

        // Source (primary, manufacturer: code LF1937, "5 mm, 37 cm", seal plate "20.3 mm", cut length
        // "18.5 mm", jaw curvature "22 degrees", shaft rotation "350 degrees"):
        //   https://www.medtronic.com/en-us/healthcare-professionals/products/surgical-energy/vessel-sealing/laparoscopic-instruments/ligasure-maryland-jaw-sealer-divider-nano-coating.html
        // Source (secondary, distributor listing: code LF1937 "5 mm x 37 cm"):
        //   https://mms.mckesson.com/product/1109561/Medtronic-MITG-LF1937
        // The technical sheet PDF could not be text-extracted; values come from the page summaries.
        public const float BipolarSealerShaftLengthM = 0.37f;
        public const float BipolarSealerSealPlateM = 0.0203f;
        public const float BipolarSealerCutLengthM = 0.0185f;
        public const float BipolarSealerJawCurveDeg = 22f;
        public const float BipolarSealerShaftRotationDeg = 350f;
        // A different product of the same family lists a "23.4 mm" jaw; not used here:
        //   https://medtronic.com/en-us/healthcare-professionals/products/surgical-energy/vessel-sealing/laparoscopic-instruments/ligasure-xp-maryland-jaw-sealer-divider-nano-coating.html

        // Source (secondary, tender catalog: reusable bipolar grasper "5 mm", "36/43 cm"; exact file
        // not pinned):
        //   https://storage.mtender.gov.md/get/56488b68-0ce1-4bc9-91cf-fc6673e6c9c9-1774000193198
        public const float ReusableBipolarShaftLengthM = 0.36f;
        public const float ReusableBipolarShaftLengthBariatricM = 0.43f;

        // =====================================================================================
        // Ultrasonic shears
        // =====================================================================================

        // Source (primary, manufacturer: "5 mm" shaft, "23, 36, 45 cm", seals vessels "up to 7 mm"):
        //   https://www.jnjmedtech.com/en-EMEA/product/harmonic-ace7-shears-advanced-hemostasis
        public const float UltrasonicMaxVesselM = 0.007f;
        // UNCONFIRMED: jaw (blade and clamp arm) length; no page cited.
        public const float UltrasonicJawM = 0.015f;
        // UNCONFIRMED: clamp arm opening; no page cited.
        public const float UltrasonicOpenTotalDeg = 30f;

        // =====================================================================================
        // Needle driver, suction irrigator, retractors, retrieval pouch
        // =====================================================================================

        // Source (secondary, tender catalog: 5 mm needle holder "330 mm" working length; exact file
        // not pinned):
        //   https://storage.mtender.gov.md/get/5b5998ad-5507-4426-a360-63234479ae7b-1732973350450
        public const float NeedleDriverWorkingLengthM = 0.33f;
        // UNCONFIRMED: needle driver jaw length and opening; no page cited.
        public const float NeedleDriverJawM = 0.013f;
        public const float NeedleDriverOpenTotalDeg = 30f;

        // Source (primary, FDA GUDID: 10 mm suction irrigation probe, "333 mm"):
        //   https://accessgudid.nlm.nih.gov/devices/05051223004202
        public const float SuctionIrrigator10mmLengthM = 0.333f;
        // UNCONFIRMED (no value stored): a 5 mm suction irrigator length.

        // Source (secondary, tender catalog: hook-shaped liver retractor "6.5 mm" shaft; exact file
        // not pinned):
        //   https://storage.mtender.gov.md/get/5b5998ad-5507-4426-a360-63234479ae7b-1732973350450
        public const float HookRetractorShaftDiameterM = 0.0065f;
        // UNCONFIRMED: placement through a 5 mm epigastric stab incision; source attribution unclear:
        //   https://pubmed.ncbi.nlm.nih.gov/26025138/

        // Source (primary, manufacturer: specimen retrieval pouch, 10 mm code 173050G "220 mL" and
        // 15 mm code 173049):
        //   https://www.medtronic.com/en-gb/healthcare-professionals/products/access-instruments/laparoscopic-access/specimen-retrieval/endo-catch-specimen-retrieval-pouch.html
        // CONFLICT: two manufacturer pages disagree on which code is the 10 mm and which the 15 mm.
        // The sizes themselves agree.
        public const float RetrievalPouchSmallShaftM = 0.010f;
        public const float RetrievalPouchSmallVolumeMl = 220f;
        public const float RetrievalPouchLargeShaftM = 0.015f;

        // Arithmetic, not sourced: insertable depth past the cannula tip = shaft length minus trocar
        // length, about 0.26 m for a 0.36 m shaft in a 0.10 m trocar.

        // Note: InstrumentBase builds its own fixed 0.30 m x 4 mm shaft (owned by the main B session).
        // Library classes must not add a second shaft to reach these lengths; they are reference only.

        // =====================================================================================
        // Per-instrument specs
        // =====================================================================================

        /// <summary>
        /// One instrument's reference geometry. Meters and degrees. Immutable.
        /// Unconfirmed lists, comma-separated, the fields with no published source ("" = all sourced).
        /// </summary>
        public readonly struct InstrumentSpec
        {
            /// <summary>Class name, e.g. "MarylandDissector".</summary>
            public readonly string Key;
            /// <summary>Contract tool ID (Ids) or proposed ID (LibraryIds); "" for the generic fallback.</summary>
            public readonly string ToolId;
            public readonly float ShaftDiameterM;
            public readonly float ShaftLengthM;
            /// <summary>0 = no bariatric (long) version known.</summary>
            public readonly float ShaftLengthBariatricM;
            /// <summary>Hinge to tip, 0 = no jaw.</summary>
            public readonly float JawLengthM;
            /// <summary>Total opening between the jaws at Jaw = 1, 0 = no jaw.</summary>
            public readonly float JawOpenTotalDeg;
            /// <summary>True for double-action jaws, false when only one jaw moves.</summary>
            public readonly bool BothJawsMove;
            /// <summary>Smallest trocar size it passes (largest-instrument size, not cannula OD).</summary>
            public readonly float PortSizeM;
            public readonly string Unconfirmed;

            public InstrumentSpec(string key, string toolId, float shaftDiameterM, float shaftLengthM,
                float shaftLengthBariatricM, float jawLengthM, float jawOpenTotalDeg, bool bothJawsMove,
                float portSizeM, string unconfirmed)
            {
                Key = key ?? "";
                ToolId = toolId ?? "";
                ShaftDiameterM = shaftDiameterM;
                ShaftLengthM = shaftLengthM;
                ShaftLengthBariatricM = shaftLengthBariatricM;
                JawLengthM = jawLengthM;
                JawOpenTotalDeg = jawOpenTotalDeg;
                BothJawsMove = bothJawsMove;
                PortSizeM = portSizeM;
                Unconfirmed = unconfirmed ?? "";
            }

            public bool HasJaw { get { return JawLengthM > 0f && JawOpenTotalDeg > 0f; } }

            /// <summary>
            /// Opening of EACH moving jaw, the value TwoJawInstrument.JawOpenAngle expects:
            /// half the total for double-action jaws, the full total when only one jaw moves.
            /// </summary>
            public float JawOpenPerMovingJawDeg
            {
                get { return BothJawsMove ? JawOpenTotalDeg * 0.5f : JawOpenTotalDeg; }
            }
        }

        // ---- existing instruments ----

        // Representative 5 mm grasper: crocodile jaw 18 mm (secondary), adult 36 / bariatric 45 cm.
        public static readonly InstrumentSpec Grasper = new InstrumentSpec(
            "Grasper", Ids.GrasperL, ShaftDiameter5mmM, ShaftLengthAdultM, ShaftLengthBariatricM,
            GrasperJawCrocodileM, GrasperOpenTotalDeg, true, TrocarSize5mmM,
            "JawOpenTotalDeg");

        public static readonly InstrumentSpec Scissors = new InstrumentSpec(
            "Scissors", Ids.Scissors, ShaftDiameter5mmM, ShaftLengthAdultM, ShaftLengthBariatricM,
            ScissorsBladeM, ScissorsOpenTotalDeg, true, TrocarSize5mmM,
            "JawLengthM,JawOpenTotalDeg");

        // L-hook electrode: no jaw. Electrode geometry is in HookWireDiameterM / HookBendM / HookRodM.
        public static readonly InstrumentSpec Hook = new InstrumentSpec(
            "Hook", Ids.Hook, ShaftDiameter5mmM, ShaftLengthAdultM, ShaftLengthBariatricM,
            0f, 0f, false, TrocarSize5mmM,
            "");

        // Titanium ML clip applier, 5 mm, 15 clips.
        public static readonly InstrumentSpec ClipApplier = new InstrumentSpec(
            "ClipApplier", Ids.ClipApplier, TitaniumClipMlApplierShaftM, ClipApplierShaftLengthM, 0f,
            ClipApplierJawM, ClipApplierOpenTotalDeg, true, TrocarSize5mmM,
            "ShaftLengthM,JawLengthM,JawOpenTotalDeg,BothJawsMove");

        // ---- library variants that share contract IDs (look these up by class name) ----

        // Uses the ID of the hand that holds it (grasper_L or grasper_R).
        public static readonly InstrumentSpec MarylandDissector = new InstrumentSpec(
            "MarylandDissector", Ids.GrasperL, ShaftDiameter5mmM, ShaftLengthAdultM, ShaftLengthBariatricM,
            MarylandJawM, GrasperOpenTotalDeg, true, TrocarSize5mmM,
            "JawLengthM,JawOpenTotalDeg");

        public static readonly InstrumentSpec CurvedScissors = new InstrumentSpec(
            "CurvedScissors", Ids.Scissors, ShaftDiameter5mmM, ShaftLengthAdultM, ShaftLengthBariatricM,
            ScissorsBladeM, ScissorsOpenTotalDeg, true, TrocarSize5mmM,
            "JawLengthM,JawOpenTotalDeg");

        // Spatula electrode: no jaw; blade dimensions UNCONFIRMED (not stored).
        public static readonly InstrumentSpec Spatula = new InstrumentSpec(
            "Spatula", Ids.Hook, ShaftDiameter5mmM, ShaftLengthAdultM, 0f,
            0f, 0f, false, TrocarSize5mmM,
            "");

        // Polymer clip applier, 5 mm version for ML clips (L and XL need the 10 mm applier).
        // Jaw 12 mm and total 45 deg are inferred so the jaw tip opens about 10 mm (ML max vessel).
        public static readonly InstrumentSpec PolymerClipApplier = new InstrumentSpec(
            "PolymerClipApplier", Ids.ClipApplier, PolymerClipSmallApplierShaftM, ClipApplierShaftLengthM, 0f,
            0.012f, 45f, true, TrocarSize5mmM,
            "ShaftLengthM,JawLengthM,JawOpenTotalDeg,BothJawsMove");

        // ---- library instruments with proposed IDs (LibraryIds; not valid for telemetry yet) ----

        public static readonly InstrumentSpec SuctionIrrigator = new InstrumentSpec(
            "SuctionIrrigator", LibraryIds.SuctionIrrigator, ShaftDiameter10mmM, SuctionIrrigator10mmLengthM, 0f,
            0f, 0f, false, TrocarSize11mmM,
            "PortSizeM");

        // 10 mm, 30 deg scope by default. Lens angle: ScopeLensDeg30.
        public static readonly InstrumentSpec Scope = new InstrumentSpec(
            "Scope", LibraryIds.Scope, Scope10mmDiameterM, Scope10mmLengthM, 0f,
            0f, 0f, false, TrocarSize11mmM,
            "PortSizeM");

        public static readonly InstrumentSpec Scope5mm = new InstrumentSpec(
            "Scope5mm", LibraryIds.Scope, Scope5mmDiameterM, Scope5mmLengthM, 0f,
            0f, 0f, false, TrocarSize5mmM,
            "");

        // Single-action jaw (from experience).
        public static readonly InstrumentSpec NeedleDriver = new InstrumentSpec(
            "NeedleDriver", LibraryIds.NeedleDriverL, ShaftDiameter5mmM, NeedleDriverWorkingLengthM, 0f,
            NeedleDriverJawM, NeedleDriverOpenTotalDeg, false, TrocarSize5mmM,
            "JawLengthM,JawOpenTotalDeg,BothJawsMove");

        // All dimensions are placeholders (5 mm family values): no page cited.
        public static readonly InstrumentSpec Endoloop = new InstrumentSpec(
            "Endoloop", LibraryIds.Endoloop, ShaftDiameter5mmM, ShaftLengthAdultM, 0f,
            0f, 0f, false, TrocarSize5mmM,
            "ShaftDiameterM,ShaftLengthM,PortSizeM");

        public static readonly InstrumentSpec KnotPusher = new InstrumentSpec(
            "KnotPusher", LibraryIds.KnotPusher, ShaftDiameter5mmM, ShaftLengthAdultM, 0f,
            0f, 0f, false, TrocarSize5mmM,
            "ShaftDiameterM,ShaftLengthM,PortSizeM");

        // 10 mm pouch (220 mL). Introducer length not found. See the code CONFLICT note above.
        public static readonly InstrumentSpec RetrievalBag = new InstrumentSpec(
            "RetrievalBag", LibraryIds.RetrievalBag, RetrievalPouchSmallShaftM, ShaftLengthAdultM, 0f,
            0f, 0f, false, TrocarSize11mmM,
            "ShaftLengthM,PortSizeM");

        // Fixed active blade with a moving clamp arm: one moving jaw (from experience).
        public static readonly InstrumentSpec UltrasonicShears = new InstrumentSpec(
            "UltrasonicShears", LibraryIds.UltrasonicShears, ShaftDiameter5mmM, ShaftLengthAdultM, ShaftLengthBariatricM,
            UltrasonicJawM, UltrasonicOpenTotalDeg, false, TrocarSize5mmM,
            "JawLengthM,JawOpenTotalDeg,BothJawsMove");

        // 5 mm x 37 cm bipolar sealer; bariatric length from the reusable bipolar grasper (secondary).
        // Jaw length taken as the 20.3 mm seal plate (inferred).
        public static readonly InstrumentSpec BipolarGrasper = new InstrumentSpec(
            "BipolarGrasper", LibraryIds.BipolarGrasper, ShaftDiameter5mmM, BipolarSealerShaftLengthM,
            ReusableBipolarShaftLengthBariatricM,
            BipolarSealerSealPlateM, GrasperOpenTotalDeg, true, TrocarSize5mmM,
            "JawLengthM,JawOpenTotalDeg,BothJawsMove");

        // Standard 16 cm shaft; "bariatric" = the 26 cm XL shaft (inference). Jaw = 45 mm reload.
        // Anvil moves against a fixed cartridge (from experience); opening not cited.
        public static readonly InstrumentSpec Stapler = new InstrumentSpec(
            "Stapler", LibraryIds.Stapler, StaplerShaftDiameterM, StaplerShaftStandardM, StaplerShaftXlM,
            StaplerReload45M, 25f, false, TrocarSize12mmM,
            "ShaftDiameterM,ShaftLengthBariatricM,JawOpenTotalDeg,BothJawsMove,PortSizeM");

        // Blunt sponge dissector on a rod; placeholders, no page cited.
        public static readonly InstrumentSpec Kittner = new InstrumentSpec(
            "Kittner", LibraryIds.Kittner, ShaftDiameter5mmM, ShaftLengthAdultM, 0f,
            0f, 0f, false, TrocarSize5mmM,
            "ShaftDiameterM,ShaftLengthM,PortSizeM");

        // Fan-type liver retractor; placeholders, no page cited.
        public static readonly InstrumentSpec LiverRetractor = new InstrumentSpec(
            "LiverRetractor", LibraryIds.LiverRetractor, ShaftDiameter10mmM, ShaftLengthAdultM, 0f,
            0f, 0f, false, TrocarSize11mmM,
            "ShaftDiameterM,ShaftLengthM,PortSizeM");

        // Fallback for anything not in the table: a plain 5 mm adult instrument without a jaw.
        public static readonly InstrumentSpec Generic5mm = new InstrumentSpec(
            "Generic5mm", "", ShaftDiameter5mmM, ShaftLengthAdultM, ShaftLengthBariatricM,
            0f, 0f, false, TrocarSize5mmM,
            "");

        // =====================================================================================
        // Lookup. Built in the static constructor AFTER every field above has been initialized
        // (field initializers run in textual order before the constructor body). The constructor
        // must never throw: a throwing static constructor disables the whole class for the session.
        // =====================================================================================

        static readonly Dictionary<string, InstrumentSpec> ByName;
        static readonly InstrumentSpec[] AllSpecs;

        /// <summary>Every spec in the table, Generic5mm last. Read-only.</summary>
        public static readonly ReadOnlyCollection<InstrumentSpec> All;

        static InstrumentDimensions()
        {
            AllSpecs = new[]
            {
                Grasper, Scissors, Hook, ClipApplier,
                MarylandDissector, CurvedScissors, Spatula, PolymerClipApplier,
                SuctionIrrigator, Scope, Scope5mm, NeedleDriver, Endoloop, KnotPusher, RetrievalBag,
                UltrasonicShears, BipolarGrasper, Stapler, Kittner, LiverRetractor,
                Generic5mm,
            };
            All = Array.AsReadOnly(AllSpecs);

            ByName = new Dictionary<string, InstrumentSpec>(64, StringComparer.OrdinalIgnoreCase);

            // Class names (variants resolve only here).
            for (int i = 0; i < AllSpecs.Length; i++) Put(AllSpecs[i].Key, AllSpecs[i]);
            Put("Laparoscope", Scope);

            // Contract tool IDs map to the family default.
            Put(Ids.GrasperL, Grasper);
            Put(Ids.GrasperR, Grasper);
            Put(Ids.Scissors, Scissors);
            Put(Ids.Hook, Hook);
            Put(Ids.ClipApplier, ClipApplier);

            // Proposed library IDs.
            Put(LibraryIds.SuctionIrrigator, SuctionIrrigator);
            Put(LibraryIds.Scope, Scope);
            Put(LibraryIds.NeedleDriverL, NeedleDriver);
            Put(LibraryIds.NeedleDriverR, NeedleDriver);
            Put(LibraryIds.Endoloop, Endoloop);
            Put(LibraryIds.KnotPusher, KnotPusher);
            Put(LibraryIds.RetrievalBag, RetrievalBag);
            Put(LibraryIds.UltrasonicShears, UltrasonicShears);
            Put(LibraryIds.BipolarGrasper, BipolarGrasper);
            Put(LibraryIds.Stapler, Stapler);
            Put(LibraryIds.Kittner, Kittner);
            Put(LibraryIds.LiverRetractor, LiverRetractor);
        }

        // Indexer assignment, not Add: a duplicate key overwrites instead of throwing.
        static void Put(string key, InstrumentSpec spec)
        {
            if (!string.IsNullOrEmpty(key)) ByName[key] = spec;
        }

        /// <summary>
        /// Looks up a spec by class name ("MarylandDissector") or tool ID ("grasper_R", "scope"),
        /// case-insensitive. Returns false for null, empty or unknown keys, and then sets spec to
        /// Generic5mm so a caller that ignores the result still gets sane values.
        /// </summary>
        public static bool TryGet(string toolIdOrClassName, out InstrumentSpec spec)
        {
            if (!string.IsNullOrEmpty(toolIdOrClassName) && ByName.TryGetValue(toolIdOrClassName, out spec))
                return true;
            spec = Generic5mm;
            return false;
        }

        /// <summary>
        /// Spec for a live instrument: its class name first (variants share contract IDs), then its
        /// tool ID, then Generic5mm. Null-safe. Call once (in Awake or Init), not per frame.
        /// </summary>
        public static InstrumentSpec ForTool(InstrumentBase tool)
        {
            if (tool == null) return Generic5mm;   // Unity-aware null check (destroyed objects too)
            return Resolve(tool.GetType().Name, tool.ToolId);
        }

        /// <summary>Same as ForTool(InstrumentBase), for tools such as Grasper that are not InstrumentBase.</summary>
        public static InstrumentSpec ForTool(ITelemetryTool tool)
        {
            if (tool == null) return Generic5mm;
            return Resolve(tool.GetType().Name, tool.ToolId);
        }

        static InstrumentSpec Resolve(string className, string toolId)
        {
            InstrumentSpec spec;
            if (TryGet(className, out spec)) return spec;
            if (TryGet(toolId, out spec)) return spec;
            return Generic5mm;
        }

        // =====================================================================================
        // Self-check (editor-free, call from a test or a debug menu; never per frame)
        // =====================================================================================

        /// <summary>
        /// Verifies the table: every contract tool ID and every proposed library ID resolves; every
        /// spec has positive diameter, length and port; bounds that catch mm-vs-m slips (diameter
        /// under 0.016 m, shaft under 0.6 m, jaw under 0.07 m); jaw length and opening agree; and
        /// every class name round-trips. Returns true when everything passes; report lists failures.
        /// </summary>
        public static bool SelfCheck(out string report)
        {
            var sb = new StringBuilder();

            string[] ids =
            {
                Ids.GrasperL, Ids.GrasperR, Ids.Scissors, Ids.ClipApplier, Ids.Hook,
                LibraryIds.SuctionIrrigator, LibraryIds.Scope, LibraryIds.NeedleDriverL,
                LibraryIds.NeedleDriverR, LibraryIds.Endoloop, LibraryIds.KnotPusher,
                LibraryIds.RetrievalBag, LibraryIds.UltrasonicShears, LibraryIds.BipolarGrasper,
                LibraryIds.Stapler, LibraryIds.Kittner, LibraryIds.LiverRetractor,
            };
            InstrumentSpec found;
            for (int i = 0; i < ids.Length; i++)
            {
                if (!TryGet(ids[i], out found)) sb.Append("tool ID does not resolve: ").Append(ids[i]).Append('\n');
                else if (found.ToolId != ids[i] && !SameFamily(found.ToolId, ids[i]))
                    sb.Append("tool ID ").Append(ids[i]).Append(" resolves to a spec with ID ").Append(found.ToolId).Append('\n');
            }

            for (int i = 0; i < AllSpecs.Length; i++)
            {
                InstrumentSpec s = AllSpecs[i];
                string k = string.IsNullOrEmpty(s.Key) ? "(no key #" + i + ")" : s.Key;
                if (string.IsNullOrEmpty(s.Key)) sb.Append(k).Append(": empty Key\n");
                if (s.ToolId == null) sb.Append(k).Append(": null ToolId\n");
                if (s.Unconfirmed == null) sb.Append(k).Append(": null Unconfirmed\n");
                if (!(s.ShaftDiameterM > 0f && s.ShaftDiameterM < 0.016f)) sb.Append(k).Append(": diameter out of range ").Append(s.ShaftDiameterM).Append('\n');
                if (!(s.ShaftLengthM > 0f && s.ShaftLengthM < 0.6f)) sb.Append(k).Append(": shaft length out of range ").Append(s.ShaftLengthM).Append('\n');
                if (!(s.ShaftLengthBariatricM >= 0f && s.ShaftLengthBariatricM < 0.6f)) sb.Append(k).Append(": bariatric length out of range ").Append(s.ShaftLengthBariatricM).Append('\n');
                if (!(s.PortSizeM > 0f && s.PortSizeM <= 0.016f)) sb.Append(k).Append(": port out of range ").Append(s.PortSizeM).Append('\n');
                if (s.PortSizeM + 1e-6f < s.ShaftDiameterM) sb.Append(k).Append(": port smaller than shaft\n");
                if (!(s.JawLengthM >= 0f && s.JawLengthM < 0.07f)) sb.Append(k).Append(": jaw length out of range ").Append(s.JawLengthM).Append('\n');
                if (!(s.JawOpenTotalDeg >= 0f && s.JawOpenTotalDeg <= 180f)) sb.Append(k).Append(": jaw opening out of range ").Append(s.JawOpenTotalDeg).Append('\n');
                if ((s.JawLengthM > 0f) != (s.JawOpenTotalDeg > 0f)) sb.Append(k).Append(": jaw length and opening disagree\n");
                if (!string.IsNullOrEmpty(s.Key) && (!TryGet(s.Key, out found) || found.Key != s.Key))
                    sb.Append(k).Append(": class name does not round-trip\n");
            }

            if (TryGet(null, out found) || TryGet("", out found) || TryGet("no_such_tool", out found))
                sb.Append("TryGet accepted a null, empty or unknown key\n");
            if (found.Key != Generic5mm.Key) sb.Append("TryGet miss does not return Generic5mm\n");

            report = sb.Length == 0 ? "InstrumentDimensions self-check passed (" + AllSpecs.Length + " specs)" : sb.ToString();
            return sb.Length == 0;
        }

        // grasper_R and needle_driver_R share the left-hand family spec.
        static bool SameFamily(string specId, string askedId)
        {
            return (specId == Ids.GrasperL && askedId == Ids.GrasperR)
                || (specId == LibraryIds.NeedleDriverL && askedId == LibraryIds.NeedleDriverR);
        }
    }
}
