using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace SurgSim.Catalog
{
    /// <summary>
    /// The app's one view of every case under &lt;repo&gt;/assets. Cases are data: an institution adds a
    /// case by dropping a folder with a manifest.json (Contract 1) there, and it shows up here at the
    /// next scan with no code change.
    ///
    /// This class only finds the three inputs (assets folder, contracts/ids.json, task requirements)
    /// and logs the result. All reading and checking is in the pure classes (CatalogScanner,
    /// ManifestValidator), so the same rules run in the dotnet tests without Unity.
    ///
    /// It fails loudly: every manifest error is a console error, because a case that is quietly
    /// skipped here would be missing from the session menu with no reason given. A valid repo logs
    /// one plain line and no error, so the Play mode tests that fail on any console error still pass.
    ///
    /// Call from the main thread only (it uses Resources and Debug).
    /// </summary>
    public static class CaseCatalog
    {
        /// <summary>Resources path of the built-in task requirements file (no extension).</summary>
        public const string RequirementsResource = "SurgSimCatalog/task_requirements";

        static CatalogSnapshot _current;
        static bool _scanning;

        /// <summary>The folder that is scanned: CaseLoader.AssetsRoot, so the catalog and the loader can never disagree. May be null.</summary>
        public static string AssetsRoot
        {
            get { return CaseLoader.AssetsRoot; }
        }

        /// <summary>"-idsFile &lt;path&gt;" from the command line if given, else &lt;repo root&gt;/contracts/ids.json, else null.</summary>
        public static string IdsPath
        {
            get
            {
                string overridePath = RepoPaths.Arg("-idsFile");
                if (!string.IsNullOrEmpty(overridePath)) return overridePath;
                string root = RepoPaths.RepoRoot;
                return root != null ? Path.Combine(Path.Combine(root, "contracts"), "ids.json") : null;
            }
        }

        /// <summary>The last scan. Scans on first use. Never null.</summary>
        public static CatalogSnapshot Current
        {
            get { return _current ?? Rescan(); }
        }

        /// <summary>
        /// Raised after every scan, with the new snapshot. Subscribe at or after scene load (Awake,
        /// OnEnable): listeners are dropped when Play mode starts, so none survives from an earlier run.
        /// </summary>
        public static event Action<CatalogSnapshot> Changed;

        /// <summary>Scans the assets folder again, logs what it found, sets Current and raises Changed. Never null.</summary>
        public static CatalogSnapshot Rescan()
        {
            // A Changed listener that asks for a rescan would otherwise loop for ever.
            if (_scanning) return _current ?? Broken("a case catalog scan is already running");

            _scanning = true;
            try
            {
                string requirementsProblem;
                string requirements = ReadRequirements(out requirementsProblem);

                CatalogSnapshot snapshot;
                try
                {
                    snapshot = CatalogScanner.Scan(AssetsRoot, IdsPath, requirements);
                    if (snapshot == null) snapshot = Broken("the case catalog scan returned nothing");
                }
                catch (Exception e)
                {
                    // The scanner promises not to throw. If it does, the app still gets an (empty) catalog and a loud reason.
                    snapshot = Broken("the case catalog scan failed: " + e.Message);
                }

                // No requirements text means no task can be matched to a case. Say why, next to the scanner's own problems.
                if (requirementsProblem != null && !snapshot.Problems.Contains(requirementsProblem))
                    snapshot.Problems.Add(requirementsProblem);

                _current = snapshot;
                Log(snapshot);
                Raise(snapshot);
                return snapshot;
            }
            finally
            {
                _scanning = false;
            }
        }

        /// <summary>
        /// One line for the console or a menu footer, for example
        /// "3 cases: case_001 ok (CT), case_002 ok (CT), case_003 ok (MRI, low confidence)".
        /// </summary>
        public static string Summary(CatalogSnapshot snapshot)
        {
            if (snapshot == null) return "no catalog";

            int count = snapshot.Cases.Count;
            var sb = new StringBuilder();
            sb.Append(count).Append(count == 1 ? " case" : " cases");
            if (count == 0)
            {
                string root = snapshot.AssetsRoot;
                sb.Append(" (assets folder: ").Append(string.IsNullOrEmpty(root) ? "not found" : root).Append(")");
                return sb.ToString();
            }

            sb.Append(": ");
            for (int i = 0; i < count; i++)
            {
                if (i > 0) sb.Append(", ");
                AppendCase(sb, snapshot.Cases[i]);
            }
            return sb.ToString();
        }

        static void AppendCase(StringBuilder sb, CaseEntry entry)
        {
            if (entry == null) { sb.Append("(missing entry)"); return; }
            sb.Append(entry.CaseId);

            ValidationReport report = entry.Report;
            if (!entry.Loadable)
            {
                int errors = report != null ? report.ErrorCount : 0;
                sb.Append(" not loadable (").Append(errors).Append(errors == 1 ? " error)" : " errors)");
                return;
            }

            ModalityInfo modality = entry.Modality;
            sb.Append(" ok (").Append(modality != null && !string.IsNullOrEmpty(modality.Label) ? modality.Label : "unknown imaging type");
            if (modality == null || modality.LowConfidence) sb.Append(", low confidence");
            int warnings = report != null ? report.WarningCount : 0;
            if (warnings > 0) sb.Append(", ").Append(warnings).Append(warnings == 1 ? " warning" : " warnings");
            sb.Append(")");
        }

        // Where the requirements text comes from: a file named on the command line (a site can swap its
        // own curriculum in without a rebuild), else the file built into the app.
        static string ReadRequirements(out string problem)
        {
            problem = null;

            string overridePath = RepoPaths.Arg("-taskRequirements");
            if (!string.IsNullOrEmpty(overridePath))
            {
                try
                {
                    return File.ReadAllText(overridePath);
                }
                catch (Exception e)
                {
                    // No quiet fall back to the built-in file: whoever passed the switch wanted different rules.
                    problem = "the task requirements file given with -taskRequirements could not be read (" + overridePath + "): " + e.Message;
                    return null;
                }
            }

            TextAsset asset = null;
            try { asset = Resources.Load<TextAsset>(RequirementsResource); }
            catch (Exception) { asset = null; }
            if (asset == null)
            {
                problem = "the built-in task requirements file is missing (Resources/" + RequirementsResource + ".json), so no task can be matched to a case";
                return null;
            }
            return asset.text;
        }

        static CatalogSnapshot Broken(string problem)
        {
            var snapshot = new CatalogSnapshot();
            snapshot.AssetsRoot = AssetsRoot;
            snapshot.IdsPath = IdsPath;
            snapshot.Problems.Add(problem);
            return snapshot;
        }

        static void Log(CatalogSnapshot snapshot)
        {
            Debug.Log("[CaseCatalog] " + Summary(snapshot));

            for (int i = 0; i < snapshot.Cases.Count; i++)
            {
                CaseEntry entry = snapshot.Cases[i];
                if (entry == null || entry.Report == null) continue;
                for (int k = 0; k < entry.Report.Issues.Count; k++)
                {
                    CatalogIssue issue = entry.Report.Issues[k];
                    if (issue == null) continue;
                    string line = "[CaseCatalog] " + entry.CaseId + ": " + issue.Code + ": " + issue.Message;
                    if (issue.Severity == CatalogSeverity.Error) Debug.LogError(line);
                    else if (issue.Severity == CatalogSeverity.Warning) Debug.LogWarning(line);
                    // Notes (for example a field the contract does not list yet) stay in the report.
                }
            }

            // No cases at all is normal for a standalone build moved away from the repo: a warning.
            // With cases present, a catalog-level problem (for example no ids.json) blocks real work: an error.
            bool anyCases = snapshot.Cases.Count > 0;
            for (int i = 0; i < snapshot.Problems.Count; i++)
            {
                string line = "[CaseCatalog] " + snapshot.Problems[i];
                if (anyCases) Debug.LogError(line);
                else Debug.LogWarning(line);
            }
        }

        // One listener that throws must not stop the others from hearing about the new catalog.
        static void Raise(CatalogSnapshot snapshot)
        {
            Action<CatalogSnapshot> handlers = Changed;
            if (handlers == null) return;
            Delegate[] list = handlers.GetInvocationList();
            for (int i = 0; i < list.Length; i++)
            {
                try
                {
                    ((Action<CatalogSnapshot>)list[i])(snapshot);
                }
                catch (Exception e)
                {
                    Debug.LogError("[CaseCatalog] a Changed listener threw: " + e);
                }
            }
        }

        // With "Enter Play Mode" domain reload switched off, statics keep their values between runs.
        // A snapshot from the last run could name cases that are gone, and old listeners point at destroyed objects.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            _current = null;
            _scanning = false;
            Changed = null;
        }
    }
}
