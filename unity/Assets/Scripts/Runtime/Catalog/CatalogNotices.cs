// Pure C#. No UnityEngine references, so the wording is unit-tested with plain dotnet (unity/cs-tests/catalog).
using System;
using System.Collections.Generic;
using System.Text;

namespace SurgSim.Catalog
{
    /// <summary>
    /// The imaging type of a case, as far as the notices care. Contract 1 writes it as free text
    /// ("CT", "MR"), so everything that is not clearly CT or MRI is Unknown instead of being guessed.
    /// </summary>
    public enum ModalityKind { CT, MRI, Unknown }

    /// <summary>
    /// What <see cref="CatalogNotices.Classify"/> worked out from a manifest's "modality" text.
    /// One object carries the label, the low-confidence flag and the notice, so the banner, the log
    /// line and a case menu cannot disagree about the same case.
    /// </summary>
    public sealed class ModalityInfo
    {
        public ModalityKind Kind;
        /// <summary>As written in the manifest. May be null.</summary>
        public string Raw;
        /// <summary>"CT", "MRI", or "unknown imaging type".</summary>
        public string Label;
        /// <summary>True for MRI and Unknown: the anatomy is shown with a low-confidence notice.</summary>
        public bool LowConfidence;
        /// <summary>The sentence to show with the case. Null for CT.</summary>
        public string Notice;
    }

    /// <summary>
    /// Every sentence the app shows next to scan-derived anatomy, in one place.
    ///
    /// Why one place: these lines are the product's promise about what the anatomy is and is not.
    /// AGENTS.md says every screen that shows scan-derived anatomy carries "Not for clinical use",
    /// section 2.8 allows only public de-identified scans (so the source is always named on screen),
    /// and section 4 item 6 says automatic segmentation is weaker on MRI and needs a low-confidence
    /// notice. If each screen wrote its own wording, one of them would drift.
    ///
    /// Wording rules (AGENTS.md 2.6): training only, never clinical. Nothing here may imply a
    /// certification, clinical validity or review by a clinician. The MRI sentence restates section 4
    /// item 6 and makes no other claim. Do not add claims here.
    /// </summary>
    public static class CatalogNotices
    {
        public const string NotForClinicalUse = "Not for clinical use";
        public const string TrainingOnly = "Training only. Simulated.";
        public const string MriLowConfidence = "MRI case: automatic segmentation is weaker on MRI than on CT. Treat this anatomy as low confidence.";
        public const string UnknownModality = "Imaging type not recognised. Treat this anatomy as low confidence.";
        public const string SourcePrefix = "Source: ";
        public const string SourceNotStated = "Source: not stated";
        public const string HandModeledPrefix = "Hand-modeled, not from the scan: ";

        const string LabelCt = "CT";
        const string LabelMri = "MRI";
        const string LabelUnknown = "unknown imaging type";

        // Contract 1 value of "origin" for a structure that A built by hand (AGENTS.md section 4 item 3).
        const string OriginHandModeled = "hand_modeled";

        // Shown in the hand-modeled list when a structure has no usable id, so the line still says
        // that something on screen did not come from the scan.
        const string UnnamedStructure = "unnamed structure";

        /// <summary>
        /// Sorts a manifest's "modality" text into CT, MRI or Unknown. Leading and trailing white space
        /// and letter case are ignored: "CT" is CT; "MR" and "MRI" are MRI. Null, empty and anything
        /// else are Unknown. Never returns null.
        ///
        /// Unknown is low confidence on purpose: when we cannot tell how the anatomy was made, the
        /// honest default is the cautious notice, not silence. The comparison is ordinal, so the result
        /// does not change with the machine's language (a Turkish locale upper-cases "i" differently).
        /// </summary>
        public static ModalityInfo Classify(string modality)
        {
            ModalityInfo info = new ModalityInfo();
            info.Raw = modality;

            string m = modality == null ? "" : modality.Trim();
            if (string.Equals(m, "CT", StringComparison.OrdinalIgnoreCase))
            {
                info.Kind = ModalityKind.CT;
                info.Label = LabelCt;
                info.LowConfidence = false;
                info.Notice = null;
            }
            else if (string.Equals(m, "MR", StringComparison.OrdinalIgnoreCase)
                || string.Equals(m, "MRI", StringComparison.OrdinalIgnoreCase))
            {
                info.Kind = ModalityKind.MRI;
                info.Label = LabelMri;
                info.LowConfidence = true;
                info.Notice = MriLowConfidence;
            }
            else
            {
                info.Kind = ModalityKind.Unknown;
                info.Label = LabelUnknown;
                info.LowConfidence = true;
                info.Notice = UnknownModality;
            }
            return info;
        }

        /// <summary>
        /// A structure ID as a learner reads it: "cystic_duct" becomes "cystic duct". Underscores and
        /// white space become single spaces; letters are left as they are. Null or empty gives "".
        /// For display only: telemetry and events keep the exact ID (AGENTS.md section 4 item 9).
        /// </summary>
        public static string DisplayName(string structureId)
        {
            if (string.IsNullOrEmpty(structureId)) return "";

            StringBuilder sb = new StringBuilder(structureId.Length);
            bool gap = false;
            for (int i = 0; i < structureId.Length; i++)
            {
                char c = structureId[i];
                if (c == '_' || char.IsWhiteSpace(c))
                {
                    gap = sb.Length > 0;
                    continue;
                }
                if (gap) sb.Append(' ');
                gap = false;
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>
        /// The on-screen credit for where the scan came from: "Source: " plus the manifest's source with
        /// the white space trimmed. When there is no manifest or the source is empty it says
        /// "Source: not stated", because a blank credit would look like the source was simply left off.
        /// </summary>
        public static string Attribution(CaseManifest m)
        {
            if (m == null || m.Source == null) return SourceNotStated;
            string source = m.Source.Trim();
            if (source.Length == 0) return SourceNotStated;
            return SourcePrefix + source;
        }

        /// <summary>
        /// The banner text for a case, in display order. Never null, never empty.
        ///   [0] "Not for clinical use"   [1] "Training only. Simulated."   [2] the source credit
        ///   then the imaging-type notice when there is one (MRI or not recognised),
        ///   then one line naming the hand-modeled structures, in manifest order, when there are any.
        /// A null manifest gives the first three lines with "Source: not stated" plus the
        /// not-recognised notice: with nothing known about the case, the banner takes the cautious wording.
        ///
        /// The hand-modeled line is there because those structures were drawn by a person, not taken
        /// from the scan (AGENTS.md section 4 item 3), and a learner should not read them as this
        /// patient's real anatomy.
        /// </summary>
        public static List<string> BannerLines(CaseManifest m)
        {
            List<string> lines = new List<string>();
            lines.Add(NotForClinicalUse);
            lines.Add(TrainingOnly);
            lines.Add(Attribution(m));

            ModalityInfo modality = Classify(m == null ? null : m.Modality);
            if (modality.Notice != null) lines.Add(modality.Notice);

            if (m != null && m.Structures != null)
            {
                StringBuilder names = null;
                for (int i = 0; i < m.Structures.Count; i++)
                {
                    CaseStructure s = m.Structures[i];
                    if (s == null) continue;
                    if (!string.Equals(s.Origin, OriginHandModeled, StringComparison.Ordinal)) continue;

                    string name = DisplayName(s.Id);
                    if (name.Length == 0) name = UnnamedStructure;

                    if (names == null) names = new StringBuilder();
                    else names.Append(", ");
                    names.Append(name);
                }
                if (names != null) lines.Add(HandModeledPrefix + names.ToString());
            }
            return lines;
        }
    }
}
