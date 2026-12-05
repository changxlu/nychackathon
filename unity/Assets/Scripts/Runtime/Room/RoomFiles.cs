using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace SurgSim.Room
{
    /// <summary>Result of checking a room folder on disk.</summary>
    public enum RoomFileStatus { Ok, BadId, NoRoot, MissingFolder, MissingFile, LfsPointer }

    /// <summary>
    /// Paths and file checks for operating-room environments under &lt;assets&gt;/environments/&lt;env_id&gt;/,
    /// plus reading the licence credit line as data (credit.txt first, else the README's Credit paragraph).
    /// Pure file logic: no glTFast, no scene objects. Never throws from ReadCredit or IsLfsPointer.
    /// </summary>
    public static class RoomFiles
    {
        public const string GlbName = "environment.glb";
        public const string CreditFile = "credit.txt";
        const string ReadmeName = "README.md";
        const string LfsPrefix = "version https://git-lfs";
        const int LfsMaxBytes = 1024;

        static readonly Regex Whitespace = new Regex(@"\s+");

        /// <summary>&lt;CaseLoader.AssetsRoot&gt;/environments (honours -assetsDir), or null when there is no assets root.</summary>
        public static string EnvironmentsRoot
        {
            get
            {
                string assets = CaseLoader.AssetsRoot;
                return string.IsNullOrEmpty(assets) ? null : Path.Combine(assets, "environments");
            }
        }

        /// <summary>True when envId is non-empty and only [a-z0-9_] (rejects path traversal and separators).</summary>
        public static bool IsValidEnvId(string envId)
        {
            if (string.IsNullOrEmpty(envId)) return false;
            foreach (char ch in envId)
            {
                bool ok = (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '_';
                if (!ok) return false;
            }
            return true;
        }

        /// <summary>&lt;root&gt;/&lt;envId&gt;, using EnvironmentsRoot when root is null. Null for an invalid id or no root.</summary>
        public static string RoomDir(string envId, string environmentsRoot = null)
        {
            if (!IsValidEnvId(envId)) return null;
            string root = environmentsRoot ?? EnvironmentsRoot;
            return string.IsNullOrEmpty(root) ? null : Path.Combine(root, envId);
        }

        /// <summary>
        /// Checks the room folder. roomDir null means the id was bad or there is no root (reason says which).
        /// Ok sets glbPath to the GLB; every other status leaves glbPath null.
        /// </summary>
        public static RoomFileStatus Check(string roomDir, out string glbPath, out string reason)
        {
            glbPath = null;
            if (string.IsNullOrEmpty(roomDir))
            {
                if (string.IsNullOrEmpty(EnvironmentsRoot))
                {
                    reason = "no assets folder found (repo root not found and no -assetsDir), so there is no environments folder";
                    return RoomFileStatus.NoRoot;
                }
                reason = "room id is missing or not of the form [a-z0-9_]+";
                return RoomFileStatus.BadId;
            }

            bool folderExists;
            try { folderExists = Directory.Exists(roomDir); }
            catch (Exception) { folderExists = false; }
            if (!folderExists)
            {
                reason = "no room folder at " + roomDir;
                return RoomFileStatus.MissingFolder;
            }

            string path = Path.Combine(roomDir, GlbName);
            bool fileExists;
            try { fileExists = File.Exists(path); }
            catch (Exception) { fileExists = false; }
            if (!fileExists)
            {
                reason = "no " + GlbName + " in " + roomDir;
                return RoomFileStatus.MissingFile;
            }

            if (IsLfsPointer(path))
            {
                reason = path + " is a Git LFS pointer, not the model. Run 'git lfs pull' in the repo to fetch it.";
                return RoomFileStatus.LfsPointer;
            }

            glbPath = path;
            reason = null;
            return RoomFileStatus.Ok;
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

        /// <summary>
        /// The credit line for the room: credit.txt beside the GLB (trimmed, newlines collapsed) when present and non-empty,
        /// else the README.md Credit paragraph, else null. Never throws.
        /// </summary>
        public static string ReadCredit(string roomDir)
        {
            if (string.IsNullOrEmpty(roomDir)) return null;
            try
            {
                string creditPath = Path.Combine(roomDir, CreditFile);
                if (File.Exists(creditPath))
                {
                    string text = Collapse(File.ReadAllText(creditPath));
                    if (!string.IsNullOrEmpty(text)) return text;
                }
            }
            catch (Exception) { /* fall through to README */ }

            try
            {
                string readmePath = Path.Combine(roomDir, ReadmeName);
                if (File.Exists(readmePath)) return ParseReadmeCredit(File.ReadAllText(readmePath));
            }
            catch (Exception) { /* no credit */ }
            return null;
        }

        /// <summary>
        /// Finds the first line that (with '*' and '_' removed, trimmed) starts with "Credit", takes it and the following
        /// lines up to a blank line or a heading, joins them, strips ** and __, drops the "Credit ...:" label, and collapses
        /// whitespace. URLs are kept. Null when there is no such paragraph or it is empty.
        /// </summary>
        public static string ParseReadmeCredit(string markdown)
        {
            if (string.IsNullOrEmpty(markdown)) return null;
            string[] lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

            int start = -1;
            for (int i = 0; i < lines.Length; i++)
            {
                string bare = lines[i].Replace("*", "").Replace("_", "").Trim();
                if (bare.StartsWith("Credit", StringComparison.OrdinalIgnoreCase)) { start = i; break; }
            }
            if (start < 0) return null;

            var sb = new StringBuilder();
            for (int i = start; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (i > start && (line.Length == 0 || line.StartsWith("#"))) break;
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(line);
            }

            string text = sb.ToString().Replace("**", "").Replace("__", "");
            int colon = text.IndexOf(':');
            if (colon >= 0 && text.Substring(0, colon).IndexOf("credit", StringComparison.OrdinalIgnoreCase) >= 0)
                text = text.Substring(colon + 1);

            text = Collapse(text);
            return string.IsNullOrEmpty(text) ? null : text;
        }

        /// <summary>&lt;project&gt;/config/rooms, B's placement files (Application.dataPath/../config/rooms).</summary>
        public static string ConfigDir
        {
            get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "config", "rooms")); }
        }

        /// <summary>&lt;ConfigDir&gt;/&lt;envId&gt;.json, or null for an invalid id.</summary>
        public static string ConfigPath(string envId)
        {
            return IsValidEnvId(envId) ? Path.Combine(ConfigDir, envId + ".json") : null;
        }

        static string Collapse(string s)
        {
            return s == null ? null : Whitespace.Replace(s, " ").Trim();
        }
    }
}
