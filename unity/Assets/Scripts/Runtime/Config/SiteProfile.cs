using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SurgSim.Core;

namespace SurgSim.Config
{
    /// <summary>
    /// One site profile: unity/config/profiles/&lt;profile_id&gt;.json, B's own format, schema_version 1.
    /// Names the case, task, room and mode a site starts with. Pure C# (no UnityEngine); the Unity side
    /// (command-line switch -profile, static Current) is in SiteProfile.Unity.cs.
    ///
    /// Shape:
    ///   {"schema_version":1,"profile_id":"example_peg","site":"Example site (fictional)",
    ///    "case_id":"case_000","task_id":"fls_peg_transfer","room_id":"or_default","mode":"practice"}
    /// schema_version and profile_id are required; at least one of case_id, task_id, room_id, mode.
    /// Any other key is an error (typo guard). Tool lists are not data yet (see unity/docs/customization.md).
    ///
    /// Parse does format checks only. LoadFile adds cross checks: the task file must load through
    /// TaskDefinition, box-trainer tasks pair with case_000 and chole_cvs with a scan case, and a scan
    /// case needs assets/&lt;case_id&gt;/manifest.json. Room existence is SurgSim.Room's job, not checked here.
    ///
    /// Note: contracts/tasks/ is not on main yet, so example_peg and example_chole pass the cross checks
    /// only once C merges the task files, or with -tasksDir pointing at a folder that holds them.
    /// </summary>
    public sealed partial class SiteProfile
    {
        public const int SchemaVersion = 1;

        static readonly string[] AllowedKeys = { "schema_version", "profile_id", "site", "case_id", "task_id", "room_id", "mode" };

        public string ProfileId { get; private set; }
        public string Site { get; private set; }
        public string CaseId { get; private set; }
        public string TaskId { get; private set; }
        public string RoomId { get; private set; }
        public string Mode { get; private set; }
        /// <summary>File path or label used in messages.</summary>
        public string Origin { get; private set; }
        /// <summary>Loaded by LoadFile when TaskId is set; null after Parse alone or when TaskId is unset.</summary>
        public TaskDefinition Task { get; private set; }
        public IReadOnlyList<string> Warnings { get { return _warnings; } }

        readonly List<string> _warnings = new List<string>();

        SiteProfile() { }

        /// <summary>Format checks only. expectedProfileId null skips the file-name check. Throws ConfigException.</summary>
        public static SiteProfile Parse(string json, string expectedProfileId, string origin)
        {
            if (string.IsNullOrEmpty(origin)) origin = "site profile";
            if (json == null) throw Err(origin, "no content");

            object rootObj;
            try { rootObj = ConfigJson.Parse(json); }
            catch (ConfigException e) { throw Err(origin, "not valid JSON (" + e.Message + ")"); }

            var root = rootObj as Dictionary<string, object>;
            if (root == null) throw Err(origin, "root must be a JSON object");

            foreach (string key in root.Keys)
                if (Array.IndexOf(AllowedKeys, key) < 0)
                    throw Err(origin, "unknown key '" + key + "'; allowed: " + string.Join(", ", AllowedKeys));

            // schema_version: the number 1.
            object ver;
            if (!root.TryGetValue("schema_version", out ver) || ver == null)
                throw Err(origin, "schema_version is missing; this build reads " + SchemaVersion);
            if (!(ver is double) || (double)ver != SchemaVersion)
                throw Err(origin, "schema_version is " + Describe(ver) + "; this build reads " + SchemaVersion);

            var p = new SiteProfile { Origin = origin };

            p.ProfileId = RequiredString(root, "profile_id", origin);
            if (!ConfigRules.IsSnakeId(p.ProfileId))
                throw Err(origin, "profile_id '" + p.ProfileId + "' must be lowercase letters, digits and underscores");
            if (expectedProfileId != null && p.ProfileId != expectedProfileId)
                throw Err(origin, "profile_id '" + p.ProfileId + "' must equal the file name '" + expectedProfileId + "'");

            p.Site = OptionalString(root, "site", origin);
            p.CaseId = OptionalString(root, "case_id", origin);
            p.TaskId = OptionalString(root, "task_id", origin);
            p.RoomId = OptionalString(root, "room_id", origin);
            p.Mode = OptionalString(root, "mode", origin);

            if (p.CaseId == null && p.TaskId == null && p.RoomId == null && p.Mode == null)
                throw Err(origin, "names nothing; set at least one of case_id, task_id, room_id, mode");

            if (p.CaseId != null && !ConfigRules.IsCaseId(p.CaseId))
                throw Err(origin, "case_id '" + p.CaseId + "' must look like case_000 (AGENTS.md 2.3)");
            if (p.TaskId != null)
            {
                if (!ConfigRules.IsSnakeId(p.TaskId))
                    throw Err(origin, "task_id '" + p.TaskId + "' must be lowercase letters, digits and underscores");
                if (Array.IndexOf(ConfigRules.KnownTaskIds, p.TaskId) < 0)
                    throw Err(origin, "task_id '" + p.TaskId + "' is not in the AGENTS.md 2.3 task list (" + string.Join(", ", ConfigRules.KnownTaskIds) + ")");
            }
            if (p.RoomId != null && !ConfigRules.IsSnakeId(p.RoomId))
                throw Err(origin, "room_id '" + p.RoomId + "' must be lowercase letters, digits and underscores");
            if (p.Mode != null && !ConfigRules.IsMode(p.Mode))
                throw Err(origin, "mode '" + p.Mode + "' must be '" + Ids.ModePractice + "' or '" + Ids.ModeAssessed + "'");

            return p;
        }

        /// <summary>
        /// Reads the file, runs Parse (expected profile_id = file name without .json), then the cross checks.
        /// tasksDir and assetsDir may be null; a check that needs one then fails. Throws ConfigException.
        /// </summary>
        public static SiteProfile LoadFile(string path, string tasksDir, string assetsDir)
        {
            if (string.IsNullOrEmpty(path)) throw new ConfigException("site profile: no path given");
            string json;
            try
            {
                if (!File.Exists(path)) throw Err(path, "file not found");
                json = File.ReadAllText(path);
            }
            catch (ConfigException) { throw; }
            catch (Exception e) { throw Err(path, "cannot read file (" + e.Message + ")"); }

            string stem = Path.GetFileNameWithoutExtension(path);
            SiteProfile p = Parse(json, stem, path);

            // Task and case must fit together.
            bool boxTask = p.TaskId != null && Array.IndexOf(ConfigRules.BoxTrainerTaskIds, p.TaskId) >= 0;
            if (boxTask && p.CaseId != null && p.CaseId != ConfigRules.BoxTrainerCaseId)
                throw Err(path, "task_id '" + p.TaskId + "' is a box-trainer task and needs case_id '" + ConfigRules.BoxTrainerCaseId + "', got '" + p.CaseId + "'");
            if (p.TaskId == Ids.CholeCvs && p.CaseId == ConfigRules.BoxTrainerCaseId)
                throw Err(path, "task_id '" + Ids.CholeCvs + "' needs a scan case, not '" + ConfigRules.BoxTrainerCaseId + "' (the box trainer)");

            // Scan case: A's manifest must exist.
            if (p.CaseId != null && p.CaseId != ConfigRules.BoxTrainerCaseId)
            {
                if (string.IsNullOrEmpty(assetsDir))
                    throw Err(path, "case_id '" + p.CaseId + "' needs the assets folder, which was not found. Ask A.", false);
                string manifest = Path.Combine(assetsDir, p.CaseId, "manifest.json");
                if (!File.Exists(manifest))
                    throw Err(path, "case_id '" + p.CaseId + "' has no manifest at " + manifest + ". Ask A.", false);
            }

            // Task file must load (Contract 3).
            if (p.TaskId != null)
            {
                if (string.IsNullOrEmpty(tasksDir))
                    throw Err(path, "task_id '" + p.TaskId + "' needs the tasks folder (contracts/tasks or -tasksDir), which was not found");
                p.Task = TaskDefinition.LoadFile(Path.Combine(tasksDir, p.TaskId + ".json"), p.TaskId);
                p._warnings.AddRange(p.Task.Warnings);
            }

            return p;
        }

        /// <summary>One line: "case=.. task=.. room=.. mode=..", "-" for unset.</summary>
        public string Summary()
        {
            return "case=" + Dash(CaseId) + " task=" + Dash(TaskId) + " room=" + Dash(RoomId) + " mode=" + Dash(Mode);
        }

        static string Dash(string s) { return string.IsNullOrEmpty(s) ? "-" : s; }

        static string RequiredString(Dictionary<string, object> root, string key, string origin)
        {
            object v;
            if (!root.TryGetValue(key, out v) || v == null) throw Err(origin, key + " is missing");
            var s = v as string;
            if (s == null) throw Err(origin, key + " must be a string, got " + Describe(v));
            if (s.Length == 0) throw Err(origin, key + " is empty");
            return s;
        }

        /// <summary>Absent or null -> null. Present must be a non-empty string.</summary>
        static string OptionalString(Dictionary<string, object> root, string key, string origin)
        {
            object v;
            if (!root.TryGetValue(key, out v) || v == null) return null;
            var s = v as string;
            if (s == null) throw Err(origin, key + " must be a string, got " + Describe(v));
            if (s.Trim().Length == 0) throw Err(origin, key + " is empty; remove the key instead");
            return s;
        }

        static string Describe(object v)
        {
            if (v == null) return "null";
            if (v is string) return "the string \"" + v + "\"";
            if (v is double) return ((double)v).ToString("R", CultureInfo.InvariantCulture);
            if (v is bool) return (bool)v ? "true" : "false";
            if (v is List<object>) return "an array";
            if (v is Dictionary<string, object>) return "an object";
            return v.GetType().Name;
        }

        static ConfigException Err(string origin, string what, bool addPeriod = true)
        {
            return new ConfigException(origin + ": " + what + (addPeriod ? "." : ""));
        }
    }
}
