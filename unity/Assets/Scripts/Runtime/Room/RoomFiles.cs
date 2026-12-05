using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace SurgSim.Room
{
    /// <summary>Result of looking up and checking a site's room folder.</summary>
    public enum RoomFileStatus { Ok, BadId, NoRoot, MissingFolder, MissingManifest, BadManifest, MissingFile, LfsPointer }

    /// <summary>
    /// contracts/environment.md, schema_version 1, field for field. Filled by JsonUtility, so field names match the JSON keys.
    /// </summary>
    [Serializable]
    public class SiteManifest
    {
        public int schema_version;
        public string site_id;
        public string mesh;
        public string source;
        public string license;
        public string credit;
        public string kind;
        public bool scale_verified;
        public float[] size_m;
        public int triangles;
    }

    /// <summary>A site room that passed every check in RoomFiles.Load.</summary>
    public sealed class SiteRoom
    {
        public string SiteId;
        /// <summary>The folder the room was loaded from.</summary>
        public string Dir;
        /// <summary>Absolute path of the mesh named in the manifest.</summary>
        public string GlbPath;
        public SiteManifest Manifest;
        /// <summary>True when the room came from the git-ignored sites/ folder (a trainee's own scan).</summary>
        public bool FromPrivateScan;
        /// <summary>A shared room folder with the same site_id that was skipped because sites/ has one, else null.</summary>
        public string ShadowedDir;
        /// <summary>A sites/ folder with this id that was skipped because it has no manifest.json (an unfinished scan), else null.</summary>
        public string SkippedPrivateDir;

        /// <summary>The manifest's credit line, or null when the manifest says null or leaves it empty.</summary>
        public string Credit
        {
            get { return Manifest == null || string.IsNullOrWhiteSpace(Manifest.credit) ? null : Manifest.credit.Trim(); }
        }

        public bool ScaleVerified { get { return Manifest != null && Manifest.scale_verified; } }

        /// <summary>
        /// The lines the contract says to show wherever the room is shown: the credit when there is one, and a note
        /// when the room size was never measured. Empty when there is nothing to show.
        /// </summary>
        public string Notice
        {
            get
            {
                var sb = new StringBuilder();
                if (Credit != null) sb.Append(Credit);
                if (!ScaleVerified)
                {
                    if (sb.Length > 0) sb.Append('\n');
                    sb.Append("Room size not measured: scale is an estimate.");
                }
                return sb.ToString();
            }
        }
    }

    /// <summary>
    /// Finds and checks operating-room ("site") folders as contracts/environment.md defines them: one folder per site holding
    /// manifest.json and the mesh it names. Two roots, looked up in this order:
    ///   1. &lt;repo&gt;/sites/&lt;site_id&gt;/ : a trainee's own room scan, git-ignored, never committed;
    ///   2. &lt;assets&gt;/environments/&lt;site_id&gt;/ : shared rooms that may be committed (honours -assetsDir).
    /// A trainee's own scan wins over a shared room with the same site_id; SiteRoom.ShadowedDir says when that happened.
    /// A sites/ folder without manifest.json (an unfinished scan) is skipped in favour of the shared room (SkippedPrivateDir).
    /// Names are matched by the host file system: macOS and Windows ignore case, Linux does not.
    /// Pure file logic: no glTFast, no scene objects, nothing runs on its own. Never throws.
    /// </summary>
    public static class RoomFiles
    {
        public const string ManifestName = "manifest.json";
        public const int SchemaVersion = 1;
        /// <summary>contracts/environment.md: at most 30,000 triangles, so room, table, case with body and two tools stay under 100k.</summary>
        public const int MaxTriangles = 30000;

        const string LfsPrefix = "version https://git-lfs";
        const int LfsMaxBytes = 1024;

        /// <summary>&lt;CaseLoader.AssetsRoot&gt;/environments (honours -assetsDir), or null when there is no assets root.</summary>
        public static string SharedRoot
        {
            get
            {
                string assets = CaseLoader.AssetsRoot;
                return string.IsNullOrEmpty(assets) ? null : Path.Combine(assets, "environments");
            }
        }

        /// <summary>&lt;repo root&gt;/sites, the git-ignored folder for a trainee's own scans, or null when the repo root is unknown.</summary>
        public static string PrivateRoot
        {
            get
            {
                string repo = RepoPaths.RepoRoot;
                return string.IsNullOrEmpty(repo) ? null : Path.Combine(repo, "sites");
            }
        }

        /// <summary>True when siteId is non-empty and only [a-z0-9_] (rejects path traversal and separators).</summary>
        public static bool IsValidSiteId(string siteId)
        {
            if (string.IsNullOrEmpty(siteId)) return false;
            foreach (char ch in siteId)
            {
                bool ok = (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '_';
                if (!ok) return false;
            }
            return true;
        }

        /// <summary>
        /// Looks the site up in sites/ and then in assets/environments/ and checks it against the contract.
        /// Ok fills room; every other status leaves room null and says why in reason.
        /// The roots can be passed in for tests; null means the real ones.
        /// </summary>
        public static RoomFileStatus Load(string siteId, out SiteRoom room, out string reason,
                                          string privateRoot = null, string sharedRoot = null)
        {
            room = null;
            if (!IsValidSiteId(siteId))
            {
                reason = "site id is missing or not of the form [a-z0-9_]+";
                return RoomFileStatus.BadId;
            }
            try
            {
                return LoadChecked(siteId, out room, out reason, privateRoot, sharedRoot);
            }
            catch (Exception e)
            {
                room = null;
                reason = "could not check site '" + siteId + "': " + e.Message;
                return RoomFileStatus.BadManifest;
            }
        }

        static RoomFileStatus LoadChecked(string siteId, out SiteRoom room, out string reason, string privateRoot, string sharedRoot)
        {
            room = null;

            string priv = privateRoot ?? PrivateRoot;
            string shared = sharedRoot ?? SharedRoot;
            if (string.IsNullOrEmpty(priv) && string.IsNullOrEmpty(shared))
            {
                reason = "repo root not found and no -assetsDir, so there is neither a sites/ nor an environments/ folder";
                return RoomFileStatus.NoRoot;
            }

            string privDir = string.IsNullOrEmpty(priv) ? null : Path.Combine(priv, siteId);
            string sharedDir = string.IsNullOrEmpty(shared) ? null : Path.Combine(shared, siteId);
            bool privHas = DirExists(privDir);
            bool sharedHas = DirExists(sharedDir);
            if (!privHas && !sharedHas)
            {
                reason = "no folder for site '" + siteId + "' in " + Describe(privDir, sharedDir);
                return RoomFileStatus.MissingFolder;
            }

            // An unfinished private scan (folder but no manifest yet) does not hide a good shared room.
            string skippedPrivate = null;
            if (privHas && sharedHas && !FileExists(Path.Combine(privDir, ManifestName)))
            {
                skippedPrivate = privDir;
                privHas = false;
            }

            string dir = privHas ? privDir : sharedDir;
            string manifestPath = Path.Combine(dir, ManifestName);
            if (!FileExists(manifestPath))
            {
                reason = "no " + ManifestName + " in " + dir;
                return RoomFileStatus.MissingManifest;
            }

            string json;
            try { json = File.ReadAllText(manifestPath); }
            catch (Exception e)
            {
                reason = "cannot read " + manifestPath + ": " + e.Message;
                return RoomFileStatus.BadManifest;
            }

            SiteManifest manifest;
            string problem;
            if (!TryParseManifest(json, siteId, out manifest, out problem))
            {
                reason = manifestPath + ": " + problem;
                return RoomFileStatus.BadManifest;
            }

            string glb = Path.Combine(dir, manifest.mesh);
            if (!FileExists(glb))
            {
                reason = "the manifest names " + manifest.mesh + " but there is no such file in " + dir;
                return RoomFileStatus.MissingFile;
            }
            if (IsLfsPointer(glb))
            {
                reason = glb + " is a Git LFS pointer, not the model. Run 'git lfs pull' in the repo to fetch it.";
                return RoomFileStatus.LfsPointer;
            }

            room = new SiteRoom
            {
                SiteId = siteId,
                Dir = dir,
                GlbPath = glb,
                Manifest = manifest,
                FromPrivateScan = privHas,
                ShadowedDir = privHas && sharedHas ? sharedDir : null,
                SkippedPrivateDir = skippedPrivate,
            };
            reason = null;
            return RoomFileStatus.Ok;
        }

        /// <summary>
        /// Parses and checks a manifest against contracts/environment.md. folderSiteId is the folder's name, which the
        /// manifest's site_id must match. False with a plain reason on the first problem. Never throws.
        /// </summary>
        public static bool TryParseManifest(string json, string folderSiteId, out SiteManifest manifest, out string reason)
        {
            manifest = null;
            if (string.IsNullOrWhiteSpace(json)) { reason = "manifest is empty"; return false; }

            SiteManifest m;
            try { m = JsonUtility.FromJson<SiteManifest>(json); }
            catch (Exception e) { reason = "manifest is not valid JSON (" + e.Message + ")"; return false; }
            if (m == null) { reason = "manifest is not a JSON object"; return false; }

            if (m.schema_version != SchemaVersion)
            { reason = "schema_version is " + m.schema_version + ", expected " + SchemaVersion; return false; }
            if (m.site_id != folderSiteId)
            { reason = "site_id '" + m.site_id + "' does not match its folder '" + folderSiteId + "'"; return false; }
            if (!IsPlainGlbName(m.mesh))
            { reason = "mesh must be a .glb file name inside the site folder, got '" + m.mesh + "'"; return false; }
            if (m.kind != "scan" && m.kind != "modeled")
            { reason = "kind must be scan or modeled, got '" + m.kind + "'"; return false; }
            if (string.IsNullOrWhiteSpace(m.source))
            { reason = "source is empty: say who made the room and how"; return false; }
            if (string.IsNullOrWhiteSpace(m.license))
            { reason = "license is empty"; return false; }
            if (m.size_m == null || m.size_m.Length != 3 || !(m.size_m[0] > 0f && m.size_m[1] > 0f && m.size_m[2] > 0f))
            { reason = "size_m must be three positive numbers in meters"; return false; }
            if (m.triangles <= 0)
            { reason = "triangles must be a positive count"; return false; }
            if (m.triangles > MaxTriangles)
            { reason = "triangles is " + m.triangles + ", over the contract limit of " + MaxTriangles; return false; }

            manifest = m;
            reason = null;
            return true;
        }

        /// <summary>True when the file is at most 1024 bytes and starts with "version https://git-lfs". Any IO error gives false.</summary>
        public static bool IsLfsPointer(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return false;
                var info = new FileInfo(path);
                if (!info.Exists || info.Length > LfsMaxBytes) return false;
                byte[] head = new byte[LfsPrefix.Length];
                int read = 0;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    while (read < head.Length)
                    {
                        int n = fs.Read(head, read, head.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                }
                if (read < head.Length) return false;
                return Encoding.ASCII.GetString(head, 0, read) == LfsPrefix;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>&lt;project&gt;/config/rooms: B's own placement files for each site (Application.dataPath/../config/rooms).</summary>
        public static string ConfigDir
        {
            get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "config", "rooms")); }
        }

        /// <summary>
        /// &lt;ConfigDir&gt;/&lt;siteId&gt;.json, or null for an invalid id. That folder is committed: use it for shared rooms only.
        /// For a room from sites/, use PlacementPath(room), which stays inside the git-ignored scan folder.
        /// </summary>
        public static string ConfigPath(string siteId)
        {
            return IsValidSiteId(siteId) ? Path.Combine(ConfigDir, siteId + ".json") : null;
        }

        /// <summary>
        /// Where B's placement for this room lives: beside a private scan (sites/&lt;id&gt;/placement.json, git-ignored, so a
        /// trainee's room never reaches a committed file), else ConfigPath(site_id). Null for a null room.
        /// </summary>
        public static string PlacementPath(SiteRoom room)
        {
            if (room == null) return null;
            return room.FromPrivateScan ? Path.Combine(room.Dir, "placement.json") : ConfigPath(room.SiteId);
        }

        static bool IsPlainGlbName(string mesh)
        {
            if (string.IsNullOrEmpty(mesh)) return false;
            if (mesh.IndexOf('/') >= 0 || mesh.IndexOf('\\') >= 0 || mesh.IndexOf(':') >= 0 || mesh.Contains("..")) return false;
            if (mesh.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
            return mesh.EndsWith(".glb", StringComparison.OrdinalIgnoreCase);
        }

        static bool DirExists(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return false;
            try { return Directory.Exists(dir); } catch (Exception) { return false; }
        }

        static bool FileExists(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            try { return File.Exists(path); } catch (Exception) { return false; }
        }

        static string Describe(string privDir, string sharedDir)
        {
            if (privDir != null && sharedDir != null) return privDir + " or " + sharedDir;
            return privDir ?? sharedDir;
        }
    }
}
