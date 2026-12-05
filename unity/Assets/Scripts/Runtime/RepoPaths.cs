using System;
using System.IO;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Locates the repo root (folder holding AGENTS.md) by walking up from Application.dataPath,
    /// and reads command-line switches (-sessionsDir &lt;path&gt;, -mode &lt;practice|assessed&gt;, -noBootstrap).
    /// </summary>
    public static class RepoPaths
    {
        static string _root;
        static bool _searched;
        static string[] _args;

        /// <summary>Absolute repo root, or null when not found (for example in a standalone build moved elsewhere).</summary>
        public static string RepoRoot
        {
            get
            {
                if (!_searched)
                {
                    _searched = true;
                    try
                    {
                        var dir = new DirectoryInfo(Application.dataPath);
                        while (dir != null)
                        {
                            if (File.Exists(Path.Combine(dir.FullName, "AGENTS.md"))) { _root = dir.FullName; break; }
                            dir = dir.Parent;
                        }
                    }
                    catch (Exception e)
                    {
                        Debug.LogWarning("[RepoPaths] repo root search failed: " + e.Message);
                    }
                }
                return _root;
            }
        }

        /// <summary>
        /// "-sessionsDir &lt;path&gt;" from the command line if given, else &lt;repo root&gt;/sessions,
        /// else persistentDataPath/sessions.
        /// </summary>
        public static string SessionsDir
        {
            get
            {
                string overrideDir = Arg("-sessionsDir");
                if (!string.IsNullOrEmpty(overrideDir)) return overrideDir;

                string root = RepoRoot;
                return root != null
                    ? Path.Combine(root, "sessions")
                    : Path.Combine(Application.persistentDataPath, "sessions");
            }
        }

        /// <summary>True if the command line contains the switch (case-insensitive).</summary>
        public static bool HasFlag(string flag)
        {
            string[] args = Args();
            for (int i = 0; i < args.Length; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>The argument that follows the switch, or null.</summary>
        public static string Arg(string flag)
        {
            string[] args = Args();
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }

        static string[] Args()
        {
            if (_args == null)
            {
                try { _args = Environment.GetCommandLineArgs(); }
                catch (Exception) { _args = null; }
                if (_args == null) _args = new string[0];
            }
            return _args;
        }
    }
}
