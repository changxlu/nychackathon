# Case catalog and notices: binding design (lane b/case-catalog)

Worktree: <projects>/nychackathon-impl/catalog  (branch b/case-catalog, based on origin/main)
Lead: B-William. Owner B = the Unity project under /unity.

## Purpose
Cases are data. An institution adds a case by dropping a folder with a manifest.json (Contract 1) under <repo>/assets.
This lane gives B's app: (1) a catalog that scans every case at runtime, (2) a validator that fails loudly on a bad
manifest, including a structure ID that is not in contracts/ids.json, (3) modality handling so an MRI case (A's
case_003 in PR 34 has "modality":"MR") shows a low-confidence notice (AGENTS.md section 4 item 6), (4) a uGUI banner
that shows "Not for clinical use" plus the source attribution on every screen that shows scan-derived anatomy
(AGENTS.md top rule and 2.8), (5) which task can run on which case, for a session-setup menu another lane builds.

## Hard limits
- NEW FILES ONLY. Never edit, move or delete a file that exists on origin/main. CaseLoader.cs, CaseView.cs, Bootstrap.cs,
  RepoPaths.cs, OverlayRenderer.cs belong to the main session: read them, call their public members, never change them.
- Allowed places for new files, nothing else:
  - unity/Assets/Scripts/Runtime/Catalog/**          (C# and one JSON data file under Resources/)
  - unity/cs-tests/catalog/**                        (tests, fixtures, scripts)
  - unity/docs/case-catalog.md
- Do NOT create .meta files. The lead generates them with Unity afterwards.
- Do NOT run any git command that changes anything (no add, commit, checkout, branch, stash, merge, pull, push,
  worktree, reset, clean). Read-only git (status, diff, log, show, ls-files) is fine.
- Do NOT start Unity or the `unity` CLI unless your task says so. Other sessions are running editors on this machine.
- Never write AGENTS.md, TASKS.md, COMMUNICATION.md or anything under /contracts or /assets. Never message anyone.
- No downloads, no new packages. Packages/manifest.json has: glTFast, com.unity.pipeline, ugui, and engine modules
  animation, audio, imgui, jsonserialize, physics, ui. Therefore do NOT reference UnityEngine.XR, UnityEngine.InputSystem,
  TextMeshPro, System.Text.Json or Newtonsoft.
- Language: C# 9, netstandard2.1, nullable disabled, no implicit usings, no records, no top-level statements.
  Unity 6000.3.30f1. Match the style of the existing files (4 spaces, braces on new lines, XML doc comments that
  explain why).
- Wording rules (AGENTS.md 2.6, 2.8): training only, never clinical. Nothing may imply certification, clinical
  validity or clinician review. Every notice is plain, short, readable from across a loud room.

## Facts about the repo (verified by the lead)
- Contract 1 manifest (assets/<case_id>/manifest.json):
  {"schema_version":1,"case_id":"case_001","source":"TCIA <collection>","modality":"CT",
   "structures":[{"id":"gallbladder","mesh":"gallbladder.glb","critical":false,"tissue":"soft","origin":"auto"}]}
  tissue is one of soft, duct, vessel, bone, rigid. origin is one of auto, hand_modeled. Mesh paths are relative to
  the manifest file. schema_version is 1.
- contracts/ids.json on main: {"schema_version":1,"structures":["liver","gallbladder","cystic_duct","cystic_artery","common_bile_duct"]}
- Cases on main: assets/case_001 (CT; liver, gallbladder auto; cystic_duct, cystic_artery, common_bile_duct hand_modeled
  and critical), assets/case_002 (CT; liver, gallbladder). PR 34 (not merged) adds assets/case_003: modality "MR",
  source "AMOS22 MRI amos_0545, Ji et al., https://doi.org/10.5281/zenodo.7155725", liver and gallbladder only.
- assets/ also holds non-case folders (assets/environments, assets/instruments). A case is a folder DIRECTLY under
  assets/ that contains manifest.json.
- Existing public API you may call (namespace SurgSim): CaseLoader.AssetsRoot (static string, may be null; honours
  "-assetsDir <path>"), CaseLoader.ListCases(), instance CaseLoader.CaseId / Source / Modality / Loaded / Error,
  RepoPaths.RepoRoot (may be null in a standalone build), RepoPaths.Arg(flag), RepoPaths.HasFlag(flag).
  SurgSim.Core.Ids.IsValidEvent(string), Ids.CriticalContact(id), Ids.CholeCvs, Ids.FlsPegTransfer, Ids.FlsPatternCut.
- GLB files are in Git LFS. A file under 1024 bytes that starts with "version https://git-lfs" is a pointer, not a mesh.
- Existing notices: OverlayRenderer draws "Not for clinical use" bottom-left on a canvas with sortingOrder 100.
  CaseView draws IMGUI text top-left in the explore view only; in a task scene it draws nothing. IMGUI and
  Screen Space Overlay canvases are not visible inside a headset (unity/docs/vr-input.md).
- DesktopInput ignores a mouse click when EventSystem.current.IsPointerOverGameObject() is true. The banner must
  therefore never be a raycast target and must not add a GraphicRaycaster or an EventSystem.
- unity/cs-tests/playtest.sh fails when the Unity console has any error. Valid cases must log zero errors.
- Font: Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") (Unity 6), fall back to "Arial.ttf" in a try/catch,
  as OverlayRenderer.cs does near line 190.
- chole_cvs plays on liver, gallbladder, cystic_duct, cystic_artery (unity/docs/chole-cvs-design.md line 9).
  The two FLS tasks use no scan case.

## Files and binding API
Namespace for everything: SurgSim.Catalog. Signatures below are binding: other agents are writing code against them
right now. You may add private members and small public helpers, never rename or re-type what is listed.

"PURE" files must compile with plain `dotnet` and no Unity: no `using UnityEngine`, no SurgSim types except
SurgSim.Core.Ids (unity/Assets/Scripts/Core/Ids.cs is pure too). Use System, System.Collections.Generic,
System.Globalization, System.IO, System.Text only.

### 1. CatalogJson.cs (PURE)
    public sealed class CatalogJsonException : Exception
    {   public int Line; public int Column;                    // 1-based
        public CatalogJsonException(string message, int line, int column); }   // Message ends with " (line L, column C)"
    public static class CatalogJson
    {
        // Strict RFC 8259. Returns Dictionary<string, object>, List<object>, string, double, bool or null.
        // Throws CatalogJsonException on: syntax error, trailing content, duplicate key inside one object,
        // nesting deeper than 64, unescaped control character in a string, bad escape, number that is not finite.
        // A single leading U+FEFF is skipped. Numbers parse with CultureInfo.InvariantCulture.
        public static object Parse(string text);
        public static bool TryGetString(Dictionary<string, object> o, string key, out string value);   // present AND a string
        public static bool TryGetBool(Dictionary<string, object> o, string key, out bool value);       // present AND true/false
        public static bool TryGetInt(Dictionary<string, object> o, string key, out int value);         // present, number, integral, fits int
        public static bool TryGetArray(Dictionary<string, object> o, string key, out List<object> value);
        public static bool TryGetObject(Dictionary<string, object> o, string key, out Dictionary<string, object> value);
        public static string TypeName(object value);   // "object","array","string","number","boolean","null"
    }
Dictionaries use StringComparer.Ordinal.

### 2. CatalogReport.cs (PURE)
    public enum CatalogSeverity { Error, Warning, Note }
    public sealed class CatalogIssue
    {   public CatalogSeverity Severity; public string Code; public string Message;
        public override string ToString();   // "[error] unknown_structure_id: message"  (lower-case severity)
    }
    public sealed class ValidationReport
    {
        public readonly List<CatalogIssue> Issues = new List<CatalogIssue>();
        public bool Ok { get; }             // true when there is no Error
        public int ErrorCount { get; }  public int WarningCount { get; }
        public void Add(CatalogSeverity severity, string code, string message);
        public void Error(string code, string message);  public void Warning(string code, string message);  public void Note(string code, string message);
        public bool Has(string code);       // any issue with that code
        public string FirstError();         // message of the first Error, or null
        public string Summary();            // "ok", "ok, 1 warning", or "2 errors, 1 warning: <first error message>"
    }

### 3. KnownIds.cs (PURE)
    public sealed class KnownIds
    {
        public int SchemaVersion;
        public readonly HashSet<string> Structures = new HashSet<string>(StringComparer.Ordinal);
        // Parses the text of contracts/ids.json. Returns null and sets error (plain sentence) when the text is not a JSON
        // object, "structures" is missing or not an array of strings, or schema_version is missing or not 1.
        public static KnownIds Parse(string idsJson, out string error);
        public bool Contains(string structureId);
    }

### 4. CaseManifest.cs (PURE)
    public sealed class CaseStructure { public string Id; public string Mesh; public bool Critical; public string Tissue; public string Origin; }
    public sealed class CaseManifest
    {
        public int SchemaVersion; public string CaseId; public string Source; public string Modality;
        public readonly List<CaseStructure> Structures = new List<CaseStructure>();
        // Never throws. Returns null when the text is not a JSON object (report gets Error "not_json" with the parser
        // message). Otherwise returns the manifest with whatever could be read; every problem is added to report:
        //   Error "missing_field": a Contract 1 field is absent. Message starts with the field path, for example
        //                          "structures[1].critical is missing (expected true or false)".
        //   Error "wrong_type":    present with the wrong JSON type, for example
        //                          "schema_version is a string (expected a whole number)".
        //   Note  "unknown_field": a field Contract 1 does not list (the contract may grow; not an error).
        // Required top-level fields: schema_version (int), case_id, source, modality (strings), structures (array of objects).
        // Required per structure: id, mesh, tissue, origin (strings), critical (boolean).
        // A structures entry that is not an object is Error "wrong_type" and is skipped.
        public static CaseManifest Parse(string json, ValidationReport report);
    }
Why a strict parser instead of JsonUtility: JsonUtility silently turns a missing "critical" into false, and a
missing critical flag would silently drop a critical_contact event. Say this in the class comment.

### 5. ManifestValidator.cs (PURE)
    public static class ManifestValidator
    {
        public const int SchemaVersion = 1;
        public static readonly string[] Tissues = { "soft", "duct", "vessel", "bone", "rigid" };
        public static readonly string[] Origins = { "auto", "hand_modeled" };
        // Adds issues to report (the same report CaseManifest.Parse filled). manifest may be null (then nothing is added).
        // folderName: the folder that holds the manifest. caseDir: absolute path of that folder, or null to skip file checks.
        // knownIds: null means contracts/ids.json could not be read.
        public static void Validate(CaseManifest manifest, ValidationReport report, string folderName, string caseDir, KnownIds knownIds);
    }
Checks and stable codes (tests assert on the codes). Skip a check when the field it needs was already reported
missing or wrong-typed, so one mistake gives one error:
    Error   schema_version          schema_version is not 1
    Error   case_id_mismatch        case_id differs from folderName
    Error   no_structures           structures is empty
    Error   bad_structure_id        id is empty or not usable in an event name: !Ids.IsValidEvent(Ids.CriticalContact(id))
    Warning id_style                id has an upper-case letter (AGENTS.md 2.3 says lowercase with underscores)
    Error   duplicate_structure_id  the same id twice
    Error   unknown_structure_id    id is not in contracts/ids.json. Message names the id and says: add it to contracts/ids.json first (AGENTS.md 2.3).
    Error   ids_unavailable         knownIds is null: added ONCE per manifest; IDs cannot be confirmed, so the case is not loadable
    Error   unknown_tissue          tissue not in Tissues
    Error   unknown_origin          origin not in Origins
    Error   mesh_empty              mesh is ""
    Error   mesh_outside_folder     the resolved mesh path leaves the case folder (use Path.GetFullPath; compare with the folder path plus separator, Ordinal). Also for an absolute path.
    Error   mesh_not_found          (caseDir != null) the file does not exist
    Error   mesh_lfs_pointer        (caseDir != null) file under 1024 bytes starting with "version https://git-lfs". Message says: run 'git lfs pull'.
    Warning mesh_not_glb            extension is not .glb (case-insensitive) (AGENTS.md 2.2: one GLB per structure)
    Warning duplicate_mesh          two structures name the same mesh file
    Error   no_source               source is empty or white space: attribution is required and shown on screen
    Warning unknown_modality        CatalogNotices.Classify(modality).Kind == ModalityKind.Unknown
A manifest with modality "MR" and valid IDs has ZERO errors and ZERO warnings: MRI is a valid case that carries a notice.
Never throw: wrap file access in try/catch and report Error "mesh_not_found" with the exception message.

### 6. CatalogNotices.cs (PURE)
    public enum ModalityKind { CT, MRI, Unknown }
    public sealed class ModalityInfo
    {   public ModalityKind Kind; public string Raw;      // as written in the manifest, may be null
        public string Label;                              // "CT", "MRI", or "unknown imaging type"
        public bool LowConfidence;                        // true for MRI and Unknown
        public string Notice;                             // null for CT
    }
    public static class CatalogNotices
    {
        public const string NotForClinicalUse = "Not for clinical use";
        public const string TrainingOnly = "Training only. Simulated.";
        public const string MriLowConfidence = "MRI case: automatic segmentation is weaker on MRI than on CT. Treat this anatomy as low confidence.";
        public const string UnknownModality = "Imaging type not recognised. Treat this anatomy as low confidence.";
        public const string SourcePrefix = "Source: ";
        public const string SourceNotStated = "Source: not stated";
        public const string HandModeledPrefix = "Hand-modeled, not from the scan: ";
        public static ModalityInfo Classify(string modality);   // trim, ignore case: "CT" -> CT; "MR" or "MRI" -> MRI; null, "" or anything else -> Unknown. Never null.
        public static string DisplayName(string structureId);    // "cystic_duct" -> "cystic duct"
        public static string Attribution(CaseManifest m);        // SourcePrefix + trimmed source, or SourceNotStated when m is null or source is empty
        // Banner text in display order. Never null, never empty.
        //   [0] NotForClinicalUse   [1] TrainingOnly   [2] Attribution(m)
        //   then the modality notice when there is one, then HandModeledPrefix + display names of hand_modeled
        //   structures in manifest order joined with ", " when there is at least one.
        // m == null gives [NotForClinicalUse, TrainingOnly, SourceNotStated, UnknownModality].
        public static List<string> BannerLines(CaseManifest m);
    }
The MRI wording restates AGENTS.md section 4 item 6 ("Auto-segmentation is weaker on MRI"). Do not add any other
clinical claim.

### 7. TaskFit.cs (PURE) and Resources/SurgSimCatalog/task_requirements.json
    public sealed class TaskRequirement
    {   public string TaskId; public bool UsesCase; public readonly List<string> Requires = new List<string>(); public string Note; }
    public sealed class TaskRequirements
    {
        public int SchemaVersion;
        public readonly Dictionary<string, TaskRequirement> Tasks = new Dictionary<string, TaskRequirement>(StringComparer.Ordinal);
        public static TaskRequirements Parse(string json, out string error);   // null plus a plain-sentence error on any problem
        public TaskRequirement Find(string taskId);                             // null when not listed
        // null when the case can run the task; otherwise one plain sentence, for example
        // "case_003 has no cystic_duct, cystic_artery, which chole_cvs needs".
        // Unknown task: "no requirements are recorded for task '<id>'". UsesCase false: "<task> does not use a scan case".
        // manifest null: "the case manifest could not be read".
        public string WhyNot(string taskId, CaseManifest manifest);
        public bool CanRun(string taskId, CaseManifest manifest);              // WhyNot(...) == null
    }
Data file unity/Assets/Scripts/Runtime/Catalog/Resources/SurgSimCatalog/task_requirements.json:
    {"schema_version":1,
     "tasks":{
       "fls_peg_transfer":{"uses_case":false,"requires":[],"note":"..."},
       "fls_pattern_cut":{"uses_case":false,"requires":[],"note":"..."},
       "chole_cvs":{"uses_case":true,"requires":["liver","gallbladder","cystic_duct","cystic_artery"],"note":"..."}}}
Every ID in "requires" must be in contracts/ids.json. The note for chole_cvs cites unity/docs/chole-cvs-design.md.
This file is B-side data until C adds a field to the task files (Contract 3): say so in the note.

### 8. CatalogScanner.cs (PURE, uses System.IO)
    public sealed class CaseEntry
    {
        public string CaseId;                 // the folder name
        public string FolderPath; public string ManifestPath;
        public CaseManifest Manifest;         // null when the file is not a JSON object or could not be read
        public ValidationReport Report;       // never null
        public ModalityInfo Modality;         // never null
        public List<string> BannerLines;      // never null (CatalogNotices.BannerLines)
        public readonly List<string> StructureIds = new List<string>();
        public readonly List<string> CriticalIds = new List<string>();
        public readonly List<string> HandModeledIds = new List<string>();
        public bool Loadable { get { return Report != null && Report.Ok; } }
    }
    public sealed class CatalogSnapshot
    {
        public string AssetsRoot; public string IdsPath;
        public KnownIds Ids;                                   // null when unreadable
        public TaskRequirements Requirements;                  // null when not given or unreadable
        public readonly List<CaseEntry> Cases = new List<CaseEntry>();        // sorted by CaseId, Ordinal
        public readonly List<string> Problems = new List<string>();           // catalog-level problems, plain sentences
        public CaseEntry Find(string caseId);                  // null when absent
        public List<CaseEntry> CasesFor(string taskId);        // Loadable and Requirements.CanRun; empty when Requirements is null
        public string WhyNot(string taskId, string caseId);    // null when it can run; else one sentence (unknown case, not loadable with first error, or TaskRequirements.WhyNot)
    }
    public static class CatalogScanner
    {
        // Never throws. assetsRoot null or missing: Problems gets one sentence, Cases is empty.
        // idsJsonPath null or unreadable: Ids null, Problems gets one sentence, every case gets Error "ids_unavailable".
        // taskRequirementsJson is the TEXT of the requirements file (may be null).
        // A manifest that cannot be read from disk gives an entry with Manifest null and Error "not_json" or "unreadable".
        public static CatalogSnapshot Scan(string assetsRoot, string idsJsonPath, string taskRequirementsJson);
    }

### 9. CaseCatalog.cs (Unity)
    public static class CaseCatalog
    {
        public static string AssetsRoot { get; }       // CaseLoader.AssetsRoot
        public static string IdsPath { get; }          // RepoPaths.Arg("-idsFile"), else <RepoPaths.RepoRoot>/contracts/ids.json, else null
        public static CatalogSnapshot Current { get; } // scans on first use, never null
        public static event Action<CatalogSnapshot> Changed;
        public static CatalogSnapshot Rescan();        // scans, logs, sets Current, raises Changed
    }
Requirements text: file from RepoPaths.Arg("-taskRequirements") when given, else Resources.Load<TextAsset>("SurgSimCatalog/task_requirements").
Logging in Rescan (fail loudly, but never an error for a valid repo):
    one Debug.Log line: "[CaseCatalog] 3 cases: case_001 ok (CT), case_002 ok (CT), case_003 ok (MRI, low confidence)"
    each Error issue:   Debug.LogError("[CaseCatalog] <case_id>: <code>: <message>")
    each Warning issue: Debug.LogWarning(same shape)
    catalog Problems:   Debug.LogWarning when there are no cases at all (standalone build with no repo), Debug.LogError when there are cases
No statics that survive a domain reload in a wrong state: reset them in a [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] method.

> DEFERRED (merge of PR #73): sections 10 and 11 are not built. CatalogBootstrap.cs was removed because it ran by default
> and duplicated the notice main's CaseView.OnGUI already draws on desktop. If the banner comes back for the headset, make it
> opt-in (RepoPaths.HasFlag("-caseBanner")) and have it stay hidden while CaseView is showing on desktop.

### 10. ClinicalUseBanner.cs (Unity, uGUI)
    public class ClinicalUseBanner : MonoBehaviour
    {
        public enum CanvasMode { ScreenSpaceOverlay, CameraAttachedWorldSpace }
        public static ClinicalUseBanner Instance { get; }
        public static ClinicalUseBanner Ensure();        // creates GameObject "ClinicalUseBanner" once (DontDestroyOnLoad in Play mode), hidden
        public void Show(CaseEntry entry);               // null hides
        public void ShowLines(IList<string> lines, bool lowConfidence);
        public void Hide();
        public bool Visible { get; }
        public IList<string> Lines { get; }              // the text on screen now, empty when hidden
        public bool LowConfidence { get; }
        public CanvasMode Mode { get; }
        public void SetMode(CanvasMode mode, Camera cam);   // world-space mode pins the panel in front of cam (for a headset; the VR lane calls this)
    }
Layout rules: a small panel in the BOTTOM-RIGHT corner, text right-aligned, at most 40 percent of the screen width and
18 percent of its height, semi-transparent dark background (alpha about 0.6), white text, first line bold. When
LowConfidence, an amber bar on the panel's left edge and the notice line in amber. It never covers the centre of the
operative field or the instrument tips (Contract 4 rule), and it does not overlap the overlay's bottom-left notice.
Its canvas sortingOrder is 90 (the overlay's cards at 100 draw over it). Every Graphic has raycastTarget = false; no
GraphicRaycaster, no EventSystem. Long source text wraps or shrinks (Text.resizeTextForBestFit with a floor) and is
never cut silently. Builds its own Canvas and CanvasScaler (ScaleWithScreenSize, reference 1920x1080, match 0.5).
World-space mode: canvas parented to the camera, about 1.2 m in front, lower right of the view, readable size.
Command-line switch "-caseBannerWorld" selects world-space mode at start (Camera.main).

### 11. CatalogBootstrap.cs (Unity)
    Self-installs so no existing file needs an edit:
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] static void Install()
      - returns at once when RepoPaths.HasFlag("-noBootstrap") or RepoPaths.HasFlag("-noCaseCatalog")
      - CaseCatalog.Rescan()
      - unless RepoPaths.HasFlag("-noCaseBanner"): creates a hidden DontDestroyOnLoad GameObject with CaseBannerWatcher
    public class CaseBannerWatcher : MonoBehaviour
      - every 0.25 s (unscaled time) looks for an active CaseLoader with Loaded == true
        (Object.FindObjectsByType<CaseLoader>(FindObjectsSortMode.None)); when one is showing, shows the banner for
        CaseCatalog.Current.Find(loader.CaseId); when the catalog has no entry for it, builds lines from
        loader.Source and loader.Modality (same wording via CatalogNotices) so the banner never lies or goes blank;
        when none is showing, hides the banner.
      - public string ShownCaseId { get; }   // for tests
    Both classes may live in CatalogBootstrap.cs.

### 12. Tests: unity/cs-tests/catalog/
    CatalogTests.csproj   console app like unity/cs-tests/Tests/SurgSim.Core.Tests.csproj (same TargetFramework line, LangVersion 9.0,
                          Nullable disable, ImplicitUsings disable, TreatWarningsAsErrors true, no NuGet packages). Links
                          ..\..\Assets\Scripts\Core\Ids.cs and the eight PURE files by explicit path.
    Program.cs            no test framework (same style as unity/cs-tests/Tests/Program.cs: Eq/True helpers, "passed=N failed=M",
                          exit code 1 on failure, runs under de-DE culture). Modes:
                            dotnet run                                   -> unit tests
                            dotnet run -- scan <assetsRoot> <idsJsonPath> <requirementsJsonPath>
                                                                         -> one line per case, exit 1 when any case has an Error
    fixtures/             small hand-written case folders and ids files for the tests (tiny fake .glb files are fine: the
                          validator only checks existence and the LFS-pointer signature). Must include an MR case like case_003.
    run.sh                runs the unit tests, then the scan mode on the real repo (assets/, contracts/ids.json and the
                          Resources requirements file). Exit 0 only when both pass. Prints "CATALOG TESTS PASS" or "CATALOG TESTS FAIL".
    playmode/CatalogCheck.cs   a script for `unity command script eval --file` (see unity/cs-tests/playmode/CaseImport.cs for the
                          shape): in Play mode, calls CaseCatalog.Rescan(), loads the first loadable case with CaseLoader,
                          waits for CaseBannerWatcher to show the banner, returns JSON with cases, issues, banner lines,
                          low-confidence flag, the banner's screen rectangle as fractions of the screen, and whether
                          EventSystem.current.IsPointerOverGameObject() stays false over the banner.
    playcheck.sh          starts a headless editor on this project with "-noBootstrap" NOT set and "-wsPort" unsupported on
                          main, so it must document that it needs port 8765 free OR a tree that has the -wsPort switch;
                          it takes the port as $WS_PORT and passes "-wsPort $WS_PORT" (harmless when unsupported).
                          Modelled on unity/cs-tests/playtest.sh. The lead runs it, not you.

### 13. unity/docs/case-catalog.md
Plain language. Sections: what it is; how an institution adds a case; what the validator rejects (table of codes);
notices and where each rule comes from (AGENTS.md section numbers); which task runs on which case; command-line
switches; how to run the tests; wiring notes for the main session (what self-installs, the calls to make instead if
it prefers explicit wiring: CaseCatalog.Rescan() in Bootstrap, ClinicalUseBanner.Ensure().Show(entry) after a load);
"Changes for code owners" (A: modality values; C: a requires field in task files; main: optional wiring; VR lane:
SetMode). First line under the title: "Training only. Not for clinical use."

## Run commands (verified on this machine)
- Pure tests:      cd unity/cs-tests/catalog && dotnet run
- Unity typecheck: cd unity && cs-tests/typecheck.sh --editor     (needs unity/Library/ScriptAssemblies; the lead has linked it)
- dotnet is /opt/homebrew/bin/dotnet (SDK 11). There is no system mono; Unity's Mono is inside the editor app.
