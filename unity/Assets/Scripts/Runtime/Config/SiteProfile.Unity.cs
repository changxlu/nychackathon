using System;
using UnityEngine;

namespace SurgSim.Config
{
    /// <summary>
    /// Unity side of SiteProfile: "-profile &lt;file or profile_id&gt;" on the command line picks one profile.
    /// Off by default: without -profile nothing loads and nothing is logged. Independent of -noBootstrap.
    /// Other code reads SiteProfile.Current (null when not requested or invalid). Nothing here applies the
    /// values yet; adoption patches for Bootstrap, CaseView and PegTransferTask are in unity/docs/customization.md.
    /// </summary>
    public sealed partial class SiteProfile
    {
        static bool _resolved;
        static SiteProfile _current;
        static string _error;
        static string _path;

        /// <summary>True when the command line contains -profile.</summary>
        public static bool Requested { get { return RepoPaths.HasFlag("-profile"); } }

        /// <summary>The profile, resolved once on first access; null when not requested or invalid.</summary>
        public static SiteProfile Current { get { Resolve(); return _current; } }

        /// <summary>Why the requested profile failed, or null.</summary>
        public static string Error { get { Resolve(); return _error; } }

        static void Resolve()
        {
            if (_resolved) return;
            _resolved = true;
            if (!Requested) return;
            try
            {
                string arg = RepoPaths.Arg("-profile");
                if (string.IsNullOrEmpty(arg) || arg.StartsWith("-", StringComparison.Ordinal))
                {
                    _error = "-profile needs a file path or profile id";
                    return;
                }
                _path = ConfigPaths.ResolveProfileArg(arg);
                if (string.IsNullOrEmpty(_path))
                {
                    _error = "-profile '" + arg + "': could not resolve a file path";
                    return;
                }
                _current = LoadFile(_path, ConfigPaths.TasksDir, ConfigPaths.AssetsDir);
            }
            catch (ConfigException e) { _current = null; _error = e.Message; }
            catch (Exception e) { _current = null; _error = (_path ?? "-profile") + ": " + e.GetType().Name + ": " + e.Message; }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Announce()
        {
            try
            {
                if (!Requested) return;
                SiteProfile p = Current;
                if (p == null)
                {
                    Debug.LogError("[SiteProfile] " + (_error ?? "profile could not be loaded"));
                    return;
                }
                Debug.Log("[SiteProfile] " + p.ProfileId + " from " + _path + ": " + p.Summary());
                foreach (string w in p.Warnings) Debug.LogWarning("[SiteProfile] " + w);
            }
            catch (Exception e)
            {
                Debug.LogError("[SiteProfile] announce failed: " + e.Message);
            }
        }
    }
}
