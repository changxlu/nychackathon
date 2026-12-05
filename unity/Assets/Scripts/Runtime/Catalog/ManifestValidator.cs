// Pure C#. No UnityEngine references, so this file compiles in Unity and in the plain dotnet
// test runner under unity/cs-tests/catalog.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SurgSim.Core;

namespace SurgSim.Catalog
{
    /// <summary>
    /// Judges the values of a case manifest (Contract 1) after CaseManifest.Parse has read it: is the
    /// schema version one this build reads, does every structure ID exist in contracts/ids.json, are
    /// the tissue and origin names real, and is every mesh a real file inside the case folder.
    ///
    /// Why it exists next to CaseLoader's own checks: CaseLoader stops at the first problem and only
    /// when someone tries to load the case. The catalog needs the answer for every case up front, so a
    /// menu never offers a case that will not load, and an institution adding a case sees every mistake
    /// in one pass. Every reason CaseLoader.LoadAsync refuses a manifest (its checks before the first
    /// GLB import) is an Error here with the same meaning, so "no Error" means those checks pass too.
    /// If CaseLoader gains a check, add it here as well.
    ///
    /// This class is stricter than CaseLoader in four places, on purpose:
    ///   - a structure ID that is not in contracts/ids.json is an Error (AGENTS.md 2.3 and section 4
    ///     item 9: the scorer must fail loudly on an unknown ID, so the case must not reach it);
    ///   - an empty source is an Error (the source is the on-screen credit for the scan, AGENTS.md 2.8);
    ///   - an absolute mesh path is an Error even when it points into the case folder (paths in a
    ///     manifest are relative to the manifest file, AGENTS.md section 4 item 11);
    ///   - a mesh file that exists but cannot be read is an Error here, where CaseLoader would only
    ///     find out when the import fails.
    ///
    /// What it does not check: the inside of a GLB. A file that is not a real GLB, or has no triangles,
    /// passes here and fails in CaseLoader when glTFast reads it.
    ///
    /// One mistake gives one error: a field CaseManifest.Parse already reported as missing or
    /// wrong-typed is not judged again. Messages start with the field path ("structures[1].tissue"),
    /// the same way the parser's messages do. Tests and callers match on the codes, never on the text.
    /// </summary>
    public static class ManifestValidator
    {
        public const int SchemaVersion = 1;
        public static readonly string[] Tissues = { "soft", "duct", "vessel", "bone", "rigid" };
        public static readonly string[] Origins = { "auto", "hand_modeled" };

        // Stable codes. Errors unless marked as a warning.
        public const string CodeSchemaVersion = "schema_version";
        public const string CodeCaseIdMismatch = "case_id_mismatch";
        public const string CodeNoStructures = "no_structures";
        public const string CodeBadStructureId = "bad_structure_id";
        /// <summary>Warning.</summary>
        public const string CodeIdStyle = "id_style";
        public const string CodeDuplicateStructureId = "duplicate_structure_id";
        public const string CodeUnknownStructureId = "unknown_structure_id";
        public const string CodeIdsUnavailable = "ids_unavailable";
        public const string CodeUnknownTissue = "unknown_tissue";
        public const string CodeUnknownOrigin = "unknown_origin";
        public const string CodeMeshEmpty = "mesh_empty";
        public const string CodeMeshOutsideFolder = "mesh_outside_folder";
        public const string CodeMeshNotFound = "mesh_not_found";
        public const string CodeMeshLfsPointer = "mesh_lfs_pointer";
        /// <summary>Warning.</summary>
        public const string CodeMeshNotGlb = "mesh_not_glb";
        /// <summary>Warning.</summary>
        public const string CodeDuplicateMesh = "duplicate_mesh";
        public const string CodeNoSource = "no_source";
        /// <summary>Warning.</summary>
        public const string CodeUnknownModality = "unknown_modality";
        /// <summary>
        /// Not one of the manifest rules: the checking code itself failed. Should never happen. It is
        /// an Error so a case can never count as checked because its check crashed.
        /// </summary>
        public const string CodeValidatorError = "validator_error";

        // Same test as CaseLoader.IsLfsPointer: a small text file that starts with this line is the
        // Git LFS stand-in for a mesh that was never downloaded.
        const string LfsSignature = "version https://git-lfs";
        const int LfsPointerMaxBytes = 1024;

        // Stand-in parent folder used to resolve mesh paths when the caller gave no case folder, so
        // "../x.glb" is still caught. Nothing is read from or written to it.
        const string NoFolderRoot = "surgsim_case_check";

        const int ShownValueMaxLength = 80;

        /// <summary>
        /// Adds issues to report (the same report CaseManifest.Parse filled). Never throws.
        /// manifest may be null: then nothing is added, because the parser already said why.
        /// folderName: the folder that holds the manifest; case_id must equal it, as CaseLoader requires.
        /// caseDir: absolute path of that folder, or null to skip the checks that need the disk
        /// (mesh_not_found, mesh_lfs_pointer). A mesh path that leaves the folder is still caught.
        /// knownIds: null means contracts/ids.json could not be read. The manifest then gets one
        /// "ids_unavailable" Error, because a case whose IDs nobody could confirm must not load.
        /// </summary>
        public static void Validate(CaseManifest manifest, ValidationReport report, string folderName, string caseDir, KnownIds knownIds)
        {
            if (manifest == null || report == null) return;
            try
            {
                Check(manifest, report, folderName, caseDir, knownIds);
            }
            catch (Exception e)
            {
                // Should be unreachable: every disk and path call below has its own catch.
                report.Error(CodeValidatorError, "the manifest could not be checked: " + e.Message);
            }
        }

        static void Check(CaseManifest manifest, ValidationReport report, string folderName, string caseDir, KnownIds knownIds)
        {
            // Order follows CaseLoader.LoadAsync, so the first Error here is the reason CaseLoader would give.
            if (manifest.WasRead("schema_version") && manifest.SchemaVersion != SchemaVersion)
                report.Error(CodeSchemaVersion, "schema_version is " + Text(manifest.SchemaVersion)
                    + " (this build reads version " + Text(SchemaVersion) + ")");

            string folder = FolderNameOf(folderName, caseDir);
            if (manifest.WasRead("case_id"))
            {
                if (string.IsNullOrEmpty(manifest.CaseId))
                    report.Error(CodeCaseIdMismatch, "case_id is " + Shown(manifest.CaseId)
                        + (folder != null ? " (expected the folder name '" + folder + "')" : " (expected the name of the case folder)"));
                else if (folder != null && !string.Equals(manifest.CaseId, folder, StringComparison.Ordinal))
                    report.Error(CodeCaseIdMismatch, "case_id is " + Shown(manifest.CaseId) + " but the manifest sits in folder '"
                        + folder + "' (they must be the same)");
            }

            // An array whose every entry was skipped by the parser is not "empty": those entries
            // already have their own errors.
            if (manifest.Structures.Count == 0 && manifest.WasRead("structures") && !AnyEntrySkipped(manifest))
                report.Error(CodeNoStructures, "structures is empty (a case needs at least one structure)");

            string dir = null;
            string dirPrefix = null;
            string dirProblem = null;
            try
            {
                dir = ResolveCaseFolder(caseDir, folder);
                dirPrefix = WithOneSeparator(dir);
            }
            catch (Exception e)
            {
                dir = null;
                dirProblem = e.Message;
            }

            var firstUseOfId = new Dictionary<string, int>(StringComparer.Ordinal);
            var firstUseOfMesh = new Dictionary<string, int>(StringComparer.Ordinal);

            for (int k = 0; k < manifest.Structures.Count; k++)
            {
                CaseStructure s = manifest.Structures[k];
                // The position in the file, which can be later than k when the parser skipped an entry.
                int n = s != null && s.Index >= 0 ? s.Index : k;

                if (s == null)
                {
                    report.Error(CodeBadStructureId, CaseManifest.StructurePath(n, null) + " is not set, so it has no id");
                    continue;
                }

                CheckId(manifest, report, s, n, knownIds, firstUseOfId);

                string tissuePath = CaseManifest.StructurePath(n, "tissue");
                if (manifest.WasRead(tissuePath) && Array.IndexOf(Tissues, s.Tissue) < 0)
                    report.Error(CodeUnknownTissue, tissuePath + " is " + Shown(s.Tissue)
                        + " (expected one of " + string.Join(", ", Tissues) + ")");

                string originPath = CaseManifest.StructurePath(n, "origin");
                if (manifest.WasRead(originPath) && Array.IndexOf(Origins, s.Origin) < 0)
                    report.Error(CodeUnknownOrigin, originPath + " is " + Shown(s.Origin)
                        + " (expected " + string.Join(" or ", Origins) + ")");

                CheckMesh(manifest, report, s, n, caseDir != null, dir, dirPrefix, dirProblem, firstUseOfMesh);
            }

            if (knownIds == null)
                report.Error(CodeIdsUnavailable,
                    "structure IDs cannot be confirmed because contracts/ids.json could not be read, so this case is not loadable");

            if (manifest.WasRead("source") && string.IsNullOrWhiteSpace(manifest.Source))
                report.Error(CodeNoSource, "source is " + Shown(manifest.Source)
                    + " (say where the scan came from: it is shown on screen with the case)");

            if (manifest.WasRead("modality"))
            {
                ModalityInfo modality = CatalogNotices.Classify(manifest.Modality);
                if (modality == null || modality.Kind == ModalityKind.Unknown)
                    report.Warning(CodeUnknownModality, "modality is " + Shown(manifest.Modality)
                        + " (expected CT or MR). The case is shown with the low-confidence notice.");
            }
        }

        static void CheckId(CaseManifest manifest, ValidationReport report, CaseStructure s, int n, KnownIds knownIds,
            Dictionary<string, int> firstUseOfId)
        {
            string path = CaseManifest.StructurePath(n, "id");
            if (!manifest.WasRead(path)) return;

            if (string.IsNullOrEmpty(s.Id))
            {
                report.Error(CodeBadStructureId, path + " is " + Shown(s.Id) + " (every structure needs an ID, for example liver)");
                return;
            }

            // The same test CaseLoader uses: an ID must be usable in an event name, or contact with
            // the structure could never be reported (AGENTS.md 2.3, closed event list).
            if (!Ids.IsValidEvent(Ids.CriticalContact(s.Id)))
            {
                report.Error(CodeBadStructureId, path + " is " + Shown(s.Id)
                    + ", which cannot be used in an event name (use lowercase letters, digits and underscores only)");
                return;
            }

            if (HasUpperCase(s.Id))
                report.Warning(CodeIdStyle, path + " is " + Shown(s.Id)
                    + " (structure IDs are lowercase with underscores, AGENTS.md 2.3)");

            int first;
            if (firstUseOfId.TryGetValue(s.Id, out first))
            {
                // Not checked against ids.json again: the first use already was.
                report.Error(CodeDuplicateStructureId, path + " is " + Shown(s.Id) + ", which "
                    + CaseManifest.StructurePath(first, null) + " already uses (each structure ID may appear once)");
                return;
            }
            firstUseOfId.Add(s.Id, n);

            if (knownIds != null && !knownIds.Contains(s.Id))
            {
                string lower = s.Id.ToLowerInvariant();
                string hint = lower != s.Id && knownIds.Contains(lower) ? " Did you mean '" + lower + "'?" : "";
                report.Error(CodeUnknownStructureId, path + " is " + Shown(s.Id)
                    + ", which is not in contracts/ids.json. Add it to contracts/ids.json first (AGENTS.md 2.3)." + hint);
            }
        }

        static void CheckMesh(CaseManifest manifest, ValidationReport report, CaseStructure s, int n, bool checkDisk,
            string dir, string dirPrefix, string dirProblem, Dictionary<string, int> firstUseOfMesh)
        {
            string path = CaseManifest.StructurePath(n, "mesh");
            if (!manifest.WasRead(path)) return;

            if (string.IsNullOrEmpty(s.Mesh))
            {
                report.Error(CodeMeshEmpty, path + " is " + Shown(s.Mesh) + " (expected the name of a GLB file in the case folder)");
                return;
            }

            if (!s.Mesh.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
                report.Warning(CodeMeshNotGlb, path + " is " + Shown(s.Mesh)
                    + " (expected a .glb file: one GLB per structure, AGENTS.md 2.2)");

            // Paths in a manifest are relative to the manifest file and stay inside its folder.
            if (LooksAbsolute(s.Mesh))
            {
                report.Error(CodeMeshOutsideFolder, path + " is " + Shown(s.Mesh)
                    + ", an absolute path (mesh paths are relative to the manifest and stay inside the case folder)");
                return;
            }

            string full;
            try
            {
                if (dir == null) throw new IOException("the case folder path cannot be used: " + dirProblem);
                full = Path.GetFullPath(Path.Combine(dir, s.Mesh));
            }
            catch (Exception e)
            {
                report.Error(CodeMeshNotFound, path + " is " + Shown(s.Mesh) + ", which cannot be turned into a file path: " + e.Message);
                return;
            }

            if (!full.StartsWith(dirPrefix, StringComparison.Ordinal))
            {
                report.Error(CodeMeshOutsideFolder, path + " is " + Shown(s.Mesh)
                    + ", which points outside the case folder (mesh paths are relative to the manifest and stay inside the case folder)");
                return;
            }

            int first;
            if (firstUseOfMesh.TryGetValue(full, out first))
                report.Warning(CodeDuplicateMesh, path + " is " + Shown(s.Mesh) + ", which "
                    + CaseManifest.StructurePath(first, null) + " already uses (expected one GLB per structure, AGENTS.md 2.2)");
            else
                firstUseOfMesh.Add(full, n);

            if (!checkDisk) return;
            try
            {
                if (!File.Exists(full))
                {
                    report.Error(CodeMeshNotFound, path + " is " + Shown(s.Mesh) + ", but there is no file at " + full);
                    return;
                }
                if (IsLfsPointer(full))
                    report.Error(CodeMeshLfsPointer, path + " is " + Shown(s.Mesh) + ", but " + full
                        + " is a Git LFS pointer, not the mesh. Run 'git lfs pull' in the repo.");
            }
            catch (Exception e)
            {
                // The file is there but cannot be opened. CaseLoader would fail on it at import.
                report.Error(CodeMeshNotFound, path + " is " + Shown(s.Mesh) + ", but " + full + " could not be read: " + e.Message);
            }
        }

        /// <summary>
        /// Same rule as CaseLoader.IsLfsPointer (a file of 1024 bytes or less that starts with the LFS
        /// signature), except that a read failure is thrown to the caller instead of counting as "not a
        /// pointer".
        /// </summary>
        static bool IsLfsPointer(string fullPath)
        {
            var info = new FileInfo(fullPath);
            if (info.Length > LfsPointerMaxBytes) return false;
            return File.ReadAllText(fullPath).StartsWith(LfsSignature, StringComparison.Ordinal);
        }

        /// <summary>
        /// An absolute path on any system, not only the one this runs on: a manifest is shared between
        /// machines, and "C:\scans\liver.glb" is just as wrong when it is read on a Mac.
        /// </summary>
        static bool LooksAbsolute(string mesh)
        {
            char c = mesh[0];
            if (c == '/' || c == '\\') return true;
            if (mesh.Length >= 2 && mesh[1] == ':' && ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z'))) return true;
            try
            {
                return Path.IsPathRooted(mesh);
            }
            catch (Exception)
            {
                // Characters a path cannot hold. The resolve step reports that.
                return false;
            }
        }

        /// <summary>The folder name to compare case_id with: the one given, else the last part of caseDir, else null.</summary>
        static string FolderNameOf(string folderName, string caseDir)
        {
            if (!string.IsNullOrEmpty(folderName)) return folderName;
            if (string.IsNullOrEmpty(caseDir)) return null;
            try
            {
                string name = Path.GetFileName(caseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                return string.IsNullOrEmpty(name) ? null : name;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// Full path of the case folder. With no caseDir it is a made-up folder with the same name, so
        /// a mesh path resolves the way it would in the real folder and one that climbs out is caught.
        /// </summary>
        static string ResolveCaseFolder(string caseDir, string folder)
        {
            if (caseDir != null) return Path.GetFullPath(caseDir);

            string name = folder;
            if (string.IsNullOrEmpty(name) || name == "." || name == ".."
                || name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0 || name.IndexOf('\0') >= 0)
                name = "case";
            char sep = Path.DirectorySeparatorChar;
            return Path.GetFullPath(sep + NoFolderRoot + sep + name);
        }

        /// <summary>
        /// The folder path ending in exactly one separator, to compare with the start of a mesh path.
        /// Without the separator, "case_001x/liver.glb" would count as inside "case_001".
        /// </summary>
        static string WithOneSeparator(string dir)
        {
            int end = dir.Length;
            while (end > 1 && IsSeparator(dir[end - 1])) end--;
            string trimmed = dir.Substring(0, end);
            if (trimmed.Length > 0 && IsSeparator(trimmed[trimmed.Length - 1])) return trimmed;
            return trimmed + Path.DirectorySeparatorChar;
        }

        static bool IsSeparator(char c)
        {
            return c == Path.DirectorySeparatorChar || c == Path.AltDirectorySeparatorChar;
        }

        /// <summary>True when the parser dropped at least one "structures" entry that was not an object.</summary>
        static bool AnyEntrySkipped(CaseManifest manifest)
        {
            foreach (string path in manifest.Unread)
                if (path != null && path.StartsWith("structures[", StringComparison.Ordinal)) return true;
            return false;
        }

        // ASCII only: an ID that reaches this test has already passed the [A-Za-z0-9_] check.
        static bool HasUpperCase(string id)
        {
            for (int i = 0; i < id.Length; i++)
                if (id[i] >= 'A' && id[i] <= 'Z') return true;
            return false;
        }

        /// <summary>
        /// A value as it appears in a message: quoted, "empty" for "" or white space, "not set" for
        /// null. Long values are cut and control characters replaced so one bad manifest cannot flood
        /// or garble the log.
        /// </summary>
        static string Shown(string value)
        {
            if (value == null) return "not set";
            if (value.Trim().Length == 0) return "empty";

            int length = Math.Min(value.Length, ShownValueMaxLength);
            var chars = new char[length];
            for (int i = 0; i < length; i++) chars[i] = char.IsControl(value[i]) ? '?' : value[i];
            return "'" + new string(chars) + (value.Length > length ? "..." : "") + "'";
        }

        // Invariant so the sentence reads the same on every machine (tests run under de-DE).
        static string Text(int n)
        {
            return n.ToString(CultureInfo.InvariantCulture);
        }
    }
}
