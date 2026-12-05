// Where config files live. Unity side only (uses Application, RepoPaths and CaseLoader).
using System.IO;
using UnityEngine;

namespace SurgSim.Config
{
    public static class ConfigPaths
    {
        /// <summary>"-tasksDir &lt;path&gt;" if given, else &lt;repo&gt;/contracts/tasks, else null.</summary>
        public static string TasksDir
        {
            get
            {
                string overrideDir = RepoPaths.Arg("-tasksDir");
                if (!string.IsNullOrEmpty(overrideDir)) return overrideDir;
                string root = RepoPaths.RepoRoot;
                return root != null ? Path.Combine(root, "contracts", "tasks") : null;
            }
        }

        /// <summary>unity/config/profiles (next to the Assets folder).</summary>
        public static string ProfilesDir => Path.Combine(Path.GetDirectoryName(Application.dataPath), "config", "profiles");

        /// <summary>Same as CaseLoader.AssetsRoot: -assetsDir override, else &lt;repo&gt;/assets, else null.</summary>
        public static string AssetsDir => CaseLoader.AssetsRoot;

        /// <summary>&lt;TasksDir&gt;/&lt;taskId&gt;.json, or null when there is no tasks folder or no id.</summary>
        public static string TaskFile(string taskId)
        {
            string dir = TasksDir;
            if (dir == null || string.IsNullOrEmpty(taskId)) return null;
            return Path.Combine(dir, taskId + ".json");
        }

        /// <summary>
        /// Turns a -profile argument into a file path. A path (has '/' or '\' or ends ".json") is used as is when
        /// rooted, else relative to the repo root if that file exists, else relative to the current folder.
        /// A bare id maps to ProfilesDir/&lt;id&gt;.json. Null or empty gives null.
        /// </summary>
        public static string ResolveProfileArg(string arg)
        {
            if (string.IsNullOrEmpty(arg)) return null;
            bool isPath = arg.IndexOf('/') >= 0 || arg.IndexOf('\\') >= 0
                          || arg.EndsWith(".json", System.StringComparison.OrdinalIgnoreCase);
            if (!isPath) return Path.Combine(ProfilesDir, arg + ".json");
            if (Path.IsPathRooted(arg)) return arg;
            string root = RepoPaths.RepoRoot;
            if (root != null)
            {
                string fromRoot = Path.Combine(root, arg);
                if (File.Exists(fromRoot)) return Path.GetFullPath(fromRoot);
            }
            return Path.GetFullPath(arg);
        }
    }
}
