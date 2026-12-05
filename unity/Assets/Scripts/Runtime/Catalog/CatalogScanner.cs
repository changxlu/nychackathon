// Pure C#. No UnityEngine references, so the scan runs under plain dotnet in unity/cs-tests/catalog.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SurgSim.Catalog
{
    /// <summary>
    /// One case folder as the scan found it on disk: the manifest (Contract 1), every problem the
    /// validator found, and the notices that must be on screen whenever this anatomy is shown.
    ///
    /// A bad case still gets an entry. It is listed with its errors and Loadable is false, so a
    /// menu can say why a case is missing instead of the case just not being there.
    /// </summary>
    public sealed class CaseEntry
    {
        /// <summary>The folder name. This is the ID the app loads by, even when the manifest disagrees.</summary>
        public string CaseId;
        /// <summary>Absolute path of the case folder.</summary>
        public string FolderPath;
        public string ManifestPath;
        /// <summary>Null when the file is not a JSON object or could not be read.</summary>
        public CaseManifest Manifest;
        /// <summary>Never null.</summary>
        public ValidationReport Report;
        /// <summary>Never null. Unknown (low confidence) when the manifest could not be read.</summary>
        public ModalityInfo Modality;
        /// <summary>Never null, never empty. Text for the banner, in display order (CatalogNotices.BannerLines).</summary>
        public List<string> BannerLines;
        /// <summary>Structure IDs in manifest order. Entries without an ID are left out; a repeated ID is listed once.</summary>
        public readonly List<string> StructureIds = new List<string>();
        public readonly List<string> CriticalIds = new List<string>();
        public readonly List<string> HandModeledIds = new List<string>();
        /// <summary>True when the validator found no error. Warnings and notes do not block a load.</summary>
        public bool Loadable { get { return Report != null && Report.Ok; } }
    }

    /// <summary>
    /// The result of one scan of the assets folder. It is a plain value: nothing in it changes after
    /// Scan returns, so a menu can hold one snapshot while a rescan builds the next.
    /// </summary>
    public sealed class CatalogSnapshot
    {
        public string AssetsRoot;
        public string IdsPath;
        /// <summary>Null when contracts/ids.json could not be read. Then no case is loadable.</summary>
        public KnownIds Ids;
        /// <summary>Null when no requirements text was given or it could not be read.</summary>
        public TaskRequirements Requirements;
        /// <summary>Sorted by CaseId, ordinal.</summary>
        public readonly List<CaseEntry> Cases = new List<CaseEntry>();
        /// <summary>Problems with the catalog as a whole (not with one case), one plain sentence each.</summary>
        public readonly List<string> Problems = new List<string>();

        /// <summary>The entry for a case folder name, or null when there is none.</summary>
        public CaseEntry Find(string caseId)
        {
            if (caseId == null) return null;
            for (int i = 0; i < Cases.Count; i++)
                if (Cases[i] != null && string.Equals(Cases[i].CaseId, caseId, StringComparison.Ordinal)) return Cases[i];
            return null;
        }

        /// <summary>
        /// The cases a task can run on: loadable, and holding every structure the task needs.
        /// Empty when Requirements is null, because then nothing says what a task needs and
        /// guessing could offer a case that has no cystic duct for chole_cvs.
        /// </summary>
        public List<CaseEntry> CasesFor(string taskId)
        {
            var result = new List<CaseEntry>();
            if (Requirements == null || taskId == null) return result;
            for (int i = 0; i < Cases.Count; i++)
            {
                CaseEntry entry = Cases[i];
                if (entry == null || !entry.Loadable) continue;
                if (Requirements.CanRun(taskId, entry.Manifest)) result.Add(entry);
            }
            return result;
        }

        /// <summary>
        /// Null when the task can run on the case, otherwise one sentence saying why not.
        /// It is null exactly when CasesFor(taskId) contains the case.
        /// </summary>
        public string WhyNot(string taskId, string caseId)
        {
            if (string.IsNullOrEmpty(caseId)) return "no case was named";
            CaseEntry entry = Find(caseId);
            if (entry == null) return "case '" + caseId + "' is not in the catalog";
            if (!entry.Loadable)
            {
                string first = entry.Report != null ? entry.Report.FirstError() : null;
                return caseId + " cannot be loaded: " + (string.IsNullOrEmpty(first) ? "its manifest has an error" : first);
            }
            if (taskId == null) return "no task was named";
            if (Requirements == null) return "task requirements are not available, so it is not known which task runs on which case";
            return Requirements.WhyNot(taskId, entry.Manifest);
        }
    }

    /// <summary>
    /// Reads every case under the assets folder and checks it, without loading a single mesh.
    ///
    /// A case is a folder DIRECTLY under the assets folder that holds a manifest.json. Folders
    /// without one (assets/environments, assets/instruments) are not cases and are skipped.
    ///
    /// Scan never throws. This runs at app start and on a rescan while a session-setup menu is open:
    /// one broken folder dropped in by an institution must show up as one entry with an error, not
    /// take the other cases (or the app) down with it.
    /// </summary>
    public static class CatalogScanner
    {
        public const string ManifestFileName = "manifest.json";

        const string HandModeled = "hand_modeled";

        // Strict: bytes that are not UTF-8 throw instead of turning into U+FFFD. A silently replaced
        // character would end up in the source attribution shown on screen (AGENTS.md 2.2: UTF-8).
        static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        /// <summary>
        /// Never throws. assetsRoot null or missing: Problems gets one sentence, Cases is empty.
        /// idsJsonPath null or unreadable: Ids is null, Problems gets one sentence and every case gets
        /// Error "ids_unavailable". taskRequirementsJson is the TEXT of the requirements file (may be null).
        /// A manifest that cannot be read from disk gives an entry with Manifest null and Error
        /// "not_json" or "unreadable".
        /// </summary>
        public static CatalogSnapshot Scan(string assetsRoot, string idsJsonPath, string taskRequirementsJson)
        {
            var snapshot = new CatalogSnapshot();
            snapshot.AssetsRoot = assetsRoot;
            snapshot.IdsPath = idsJsonPath;
            try
            {
                snapshot.Ids = LoadIds(idsJsonPath, snapshot.Problems);
                snapshot.Requirements = LoadRequirements(taskRequirementsJson, snapshot.Ids, snapshot.Problems);
                ScanCases(assetsRoot, snapshot);
            }
            catch (Exception e)
            {
                // Last resort. Every step above catches its own failures; this keeps the promise anyway.
                snapshot.Problems.Add("the case scan stopped early: " + e.Message);
            }
            try
            {
                snapshot.Cases.Sort(CompareByCaseId);
            }
            catch (Exception e)
            {
                snapshot.Problems.Add("the case list could not be sorted: " + e.Message);
            }
            return snapshot;
        }

        static int CompareByCaseId(CaseEntry a, CaseEntry b)
        {
            return string.CompareOrdinal(a != null ? a.CaseId : null, b != null ? b.CaseId : null);
        }

        // ---- contracts/ids.json ----------------------------------------------------------------

        static KnownIds LoadIds(string idsJsonPath, List<string> problems)
        {
            const string consequence = ", so structure IDs cannot be confirmed and no case is loadable";
            if (string.IsNullOrEmpty(idsJsonPath))
            {
                problems.Add("no structure ID list (contracts/ids.json) was given" + consequence);
                return null;
            }

            string text;
            string readError;
            if (!TryReadText(idsJsonPath, out text, out readError))
            {
                problems.Add("the structure ID list " + idsJsonPath + " " + readError + consequence);
                return null;
            }

            try
            {
                string error;
                KnownIds ids = KnownIds.Parse(text, out error);
                if (ids != null) return ids;
                problems.Add("the structure ID list " + idsJsonPath + " is not usable: "
                    + (string.IsNullOrEmpty(error) ? "it could not be parsed" : error) + consequence);
            }
            catch (Exception e)
            {
                problems.Add("the structure ID list " + idsJsonPath + " is not usable: " + e.Message + consequence);
            }
            return null;
        }

        // ---- task requirements -----------------------------------------------------------------

        static TaskRequirements LoadRequirements(string json, KnownIds ids, List<string> problems)
        {
            // Null means the caller has no requirements file. That is allowed; CasesFor is then empty.
            if (json == null) return null;

            TaskRequirements requirements;
            try
            {
                string error;
                requirements = TaskRequirements.Parse(json, out error);
                if (requirements == null)
                {
                    problems.Add("the task requirements could not be read: "
                        + (string.IsNullOrEmpty(error) ? "the text could not be parsed" : error)
                        + ", so no task can be matched to a case");
                    return null;
                }
            }
            catch (Exception e)
            {
                problems.Add("the task requirements could not be read: " + e.Message + ", so no task can be matched to a case");
                return null;
            }

            // AGENTS.md section 4 item 9: IDs must match exactly, and an unknown ID fails loudly. A
            // misspelt ID here would make its task unrunnable on every case with no other sign of why.
            if (ids != null)
            {
                try
                {
                    var taskIds = new List<string>(requirements.Tasks.Keys);
                    taskIds.Sort(StringComparer.Ordinal);
                    foreach (string taskId in taskIds)
                    {
                        TaskRequirement requirement = requirements.Tasks[taskId];
                        if (requirement == null) continue;
                        foreach (string structureId in requirement.Requires)
                        {
                            if (structureId != null && ids.Contains(structureId)) continue;
                            problems.Add("the task requirements say " + taskId + " needs '" + structureId
                                + "', which is not in contracts/ids.json; add it there first (AGENTS.md 2.3)");
                        }
                    }
                }
                catch (Exception e)
                {
                    problems.Add("the task requirements could not be checked against contracts/ids.json: " + e.Message);
                }
            }
            return requirements;
        }

        // ---- case folders ----------------------------------------------------------------------

        static void ScanCases(string assetsRoot, CatalogSnapshot snapshot)
        {
            if (string.IsNullOrEmpty(assetsRoot))
            {
                snapshot.Problems.Add("no assets folder was given, so there are no cases to list");
                return;
            }

            string[] folders;
            try
            {
                if (!Directory.Exists(assetsRoot))
                {
                    snapshot.Problems.Add("the assets folder was not found at " + assetsRoot + ", so there are no cases to list");
                    return;
                }
                folders = Directory.GetDirectories(Path.GetFullPath(assetsRoot));
            }
            catch (Exception e)
            {
                snapshot.Problems.Add("the assets folder " + assetsRoot + " could not be listed: " + e.Message);
                return;
            }

            foreach (string folder in folders)
            {
                try
                {
                    string manifestPath = Path.Combine(folder, ManifestFileName);
                    if (!File.Exists(manifestPath))
                    {
                        // Not a case. But File.Exists is also false for a folder this user may not open,
                        // and a case that vanishes without a word is the failure this catalog exists to stop.
                        string closed = WhyFolderIsClosed(folder);
                        if (closed != null)
                            snapshot.Problems.Add("the folder " + folder + " could not be opened (" + closed
                                + "), so it is not known whether it holds a case");
                        continue;
                    }
                    snapshot.Cases.Add(ReadCase(folder, manifestPath, snapshot.Ids));
                }
                catch (Exception e)
                {
                    snapshot.Problems.Add("the folder " + folder + " could not be checked: " + e.Message);
                }
            }
        }

        static string WhyFolderIsClosed(string folder)
        {
            try
            {
                using (IEnumerator<string> entries = Directory.EnumerateFileSystemEntries(folder).GetEnumerator())
                {
                    entries.MoveNext();
                }
                return null;
            }
            catch (Exception e)
            {
                return e.Message;
            }
        }

        static CaseEntry ReadCase(string folder, string manifestPath, KnownIds ids)
        {
            var entry = new CaseEntry();
            entry.Report = new ValidationReport();
            entry.CaseId = FolderName(folder);
            entry.FolderPath = folder;
            entry.ManifestPath = manifestPath;

            try
            {
                string text;
                string readError;
                if (!TryReadText(manifestPath, out text, out readError))
                {
                    entry.Report.Error("unreadable", ManifestFileName + " " + readError);
                }
                else
                {
                    entry.Manifest = CaseManifest.Parse(text, entry.Report);
                    // Parse reports "not_json" itself. This line only holds if it ever returns null without saying why.
                    if (entry.Manifest == null && entry.Report.Ok)
                        entry.Report.Error("not_json", ManifestFileName + " is not a JSON object");
                }

                ManifestValidator.Validate(entry.Manifest, entry.Report, entry.CaseId, entry.FolderPath, ids);

                // "Every case" includes one whose manifest could not be read: the validator adds
                // nothing for a null manifest, and without the ID list no case may count as checked.
                if (ids == null && !entry.Report.Has("ids_unavailable"))
                    entry.Report.Error("ids_unavailable",
                        "structure IDs cannot be confirmed because contracts/ids.json could not be read, so this case is not loadable");

                if (entry.Manifest != null)
                {
                    foreach (CaseStructure structure in entry.Manifest.Structures)
                    {
                        if (structure == null || string.IsNullOrEmpty(structure.Id)) continue;
                        AddOnce(entry.StructureIds, structure.Id);
                        if (structure.Critical) AddOnce(entry.CriticalIds, structure.Id);
                        if (string.Equals(structure.Origin, HandModeled, StringComparison.Ordinal))
                            AddOnce(entry.HandModeledIds, structure.Id);
                    }
                }

                entry.Modality = CatalogNotices.Classify(entry.Manifest != null ? entry.Manifest.Modality : null);
                entry.BannerLines = CatalogNotices.BannerLines(entry.Manifest);
            }
            catch (Exception e)
            {
                // A fault in the checking code itself. The case must not pass as loadable because its check crashed.
                entry.Report.Error("scan_failed", "the case could not be checked: " + e.Message);
            }

            // The banner is drawn from these two, so they are never left null: when in doubt the
            // entry says the imaging type is unknown and the anatomy is low confidence.
            if (entry.Modality == null)
            {
                var unknown = new ModalityInfo();
                unknown.Kind = ModalityKind.Unknown;
                unknown.Raw = entry.Manifest != null ? entry.Manifest.Modality : null;
                unknown.Label = "unknown imaging type";
                unknown.LowConfidence = true;
                unknown.Notice = CatalogNotices.UnknownModality;
                entry.Modality = unknown;
            }
            if (entry.BannerLines == null || entry.BannerLines.Count == 0)
            {
                entry.BannerLines = new List<string>
                {
                    CatalogNotices.NotForClinicalUse,
                    CatalogNotices.TrainingOnly,
                    CatalogNotices.SourceNotStated,
                    CatalogNotices.UnknownModality
                };
            }
            return entry;
        }

        // ---- helpers ---------------------------------------------------------------------------

        static string FolderName(string folder)
        {
            return Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        }

        static void AddOnce(List<string> list, string value)
        {
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], value, StringComparison.Ordinal)) return;
            list.Add(value);
        }

        /// <summary>
        /// Reads a UTF-8 text file. Returns false and a short reason that reads on after the file
        /// name ("was not found", "could not be read: ...") instead of throwing.
        /// </summary>
        static bool TryReadText(string path, out string text, out string error)
        {
            text = null;
            error = null;
            try
            {
                if (!File.Exists(path))
                {
                    error = "was not found";
                    return false;
                }
                byte[] bytes = File.ReadAllBytes(path);
                // A UTF-8 byte order mark is allowed and is not part of the text.
                int start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
                text = StrictUtf8.GetString(bytes, start, bytes.Length - start);
                return true;
            }
            catch (DecoderFallbackException)
            {
                error = "is not UTF-8 text";
                return false;
            }
            catch (Exception e)
            {
                error = "could not be read: " + e.Message;
                return false;
            }
        }
    }
}
