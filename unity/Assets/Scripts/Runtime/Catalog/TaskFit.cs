// Pure C#. No UnityEngine references, so it also compiles under plain dotnet (unity/cs-tests/catalog).
using System;
using System.Collections.Generic;

namespace SurgSim.Catalog
{
    /// <summary>
    /// What one task needs from a scan case. One entry of task_requirements.json.
    /// </summary>
    public sealed class TaskRequirement
    {
        /// <summary>Task ID exactly as in AGENTS.md 2.3, for example "chole_cvs".</summary>
        public string TaskId;

        /// <summary>False for a task that runs on its own props and loads no scan case (the two FLS tasks).</summary>
        public bool UsesCase;

        /// <summary>Structure IDs the case must hold, in the order the data file lists them. Empty when UsesCase is false.</summary>
        public readonly List<string> Requires = new List<string>();

        /// <summary>Where the requirement comes from, in plain words. May be null.</summary>
        public string Note;
    }

    /// <summary>
    /// Which task can run on which case. Cases are data (an institution drops a folder under assets/), so
    /// "can chole_cvs run here?" has to be answered from the manifest and not from a hard-coded case name.
    /// Without this check a case with no cystic_duct would start chole_cvs and the learner could never
    /// finish it, with no message saying why.
    ///
    /// The requirements live in a B-side data file (Resources/SurgSimCatalog/task_requirements.json) until
    /// C adds a field for them to the task files (Contract 3). When that lands, only Parse changes.
    ///
    /// IDs are compared exactly (Ordinal): AGENTS.md section 4 item 9 says the same string must appear in
    /// the manifest, in telemetry and in the task file, so "Cystic_Duct" does not satisfy "cystic_duct".
    /// </summary>
    public sealed class TaskRequirements
    {
        /// <summary>The only schema_version this reader accepts (AGENTS.md 2.5).</summary>
        public const int SupportedSchemaVersion = 1;

        public int SchemaVersion;

        public readonly Dictionary<string, TaskRequirement> Tasks =
            new Dictionary<string, TaskRequirement>(StringComparer.Ordinal);

        /// <summary>
        /// Reads the text of task_requirements.json. Never throws. Returns null and sets
        /// <paramref name="error"/> to one plain sentence on any problem, because a half-read requirements
        /// file would quietly allow or forbid the wrong task. A field this reader does not know is ignored
        /// (the file may grow). "note" may be left out.
        /// </summary>
        public static TaskRequirements Parse(string json, out string error)
        {
            error = null;
            try
            {
                return ParseOrFail(json, out error);
            }
            catch (CatalogJsonException e)
            {
                error = "the task requirements file is not valid JSON: " + e.Message;
                return null;
            }
            catch (Exception e)
            {
                // Not expected. Kept so a surprise in the parser can never stop the app from starting.
                error = "the task requirements file could not be read: " + e.Message;
                return null;
            }
        }

        /// <summary>The entry for a task, or null when the file does not list it.</summary>
        public TaskRequirement Find(string taskId)
        {
            if (taskId == null) return null;
            TaskRequirement found;
            return Tasks.TryGetValue(taskId, out found) ? found : null;
        }

        /// <summary>
        /// Null when the case can run the task. Otherwise one plain sentence that says why not, ready to show
        /// next to a greyed-out menu entry. This looks only at which structures the manifest lists; whether
        /// the case itself is valid is the validator's job (see CatalogSnapshot.WhyNot).
        /// </summary>
        public string WhyNot(string taskId, CaseManifest manifest)
        {
            TaskRequirement requirement = Find(taskId);
            if (requirement == null) return "no requirements are recorded for task '" + (taskId ?? "") + "'";
            if (!requirement.UsesCase) return requirement.TaskId + " does not use a scan case";
            if (manifest == null) return "the case manifest could not be read";

            var present = new HashSet<string>(StringComparer.Ordinal);
            if (manifest.Structures != null)
            {
                for (int i = 0; i < manifest.Structures.Count; i++)
                {
                    CaseStructure s = manifest.Structures[i];
                    if (s != null && s.Id != null) present.Add(s.Id);
                }
            }

            var missing = new List<string>();
            for (int i = 0; i < requirement.Requires.Count; i++)
            {
                string id = requirement.Requires[i];
                if (!present.Contains(id) && !missing.Contains(id)) missing.Add(id);
            }
            if (missing.Count == 0) return null;

            string caseName = string.IsNullOrEmpty(manifest.CaseId) ? "this case" : manifest.CaseId;
            return caseName + " has no " + string.Join(", ", missing.ToArray()) + ", which " + requirement.TaskId + " needs";
        }

        /// <summary>True when <see cref="WhyNot"/> has nothing to say.</summary>
        public bool CanRun(string taskId, CaseManifest manifest)
        {
            return WhyNot(taskId, manifest) == null;
        }

        /// <summary>
        /// One plain sentence for every required structure ID that is not in the given set (pass
        /// KnownIds.Structures, the list from contracts/ids.json). Empty when all are known. AGENTS.md 2.3
        /// says a new ID goes into contracts/ids.json first, so a requirement that names an unlisted ID is a
        /// typo no case could ever satisfy. Sorted by task ID so the output is the same on every run.
        /// </summary>
        public List<string> UnknownIdProblems(ICollection<string> knownStructureIds)
        {
            var problems = new List<string>();
            if (knownStructureIds == null) return problems;

            var taskIds = new List<string>(Tasks.Keys);
            taskIds.Sort(StringComparer.Ordinal);
            for (int t = 0; t < taskIds.Count; t++)
            {
                TaskRequirement requirement = Tasks[taskIds[t]];
                for (int i = 0; i < requirement.Requires.Count; i++)
                {
                    string id = requirement.Requires[i];
                    if (!knownStructureIds.Contains(id))
                    {
                        problems.Add(requirement.TaskId + " requires '" + id + "', which is not in contracts/ids.json");
                    }
                }
            }
            return problems;
        }

        // ---- parsing ----

        static TaskRequirements ParseOrFail(string json, out string error)
        {
            error = null;
            if (json == null || json.Trim().Length == 0)
            {
                error = "the task requirements file is empty";
                return null;
            }

            object root = CatalogJson.Parse(json);
            var top = root as Dictionary<string, object>;
            if (top == null)
            {
                error = "the task requirements file is " + Describe(root) + " (expected an object)";
                return null;
            }

            var result = new TaskRequirements();

            object raw;
            if (!top.TryGetValue("schema_version", out raw))
            {
                error = "schema_version is missing (expected " + SupportedSchemaVersion + ")";
                return null;
            }
            int version;
            if (!CatalogJson.TryGetInt(top, "schema_version", out version))
            {
                error = "schema_version is " + Describe(raw) + " (expected a whole number)";
                return null;
            }
            if (version != SupportedSchemaVersion)
            {
                error = "schema_version is " + version + " (this build reads version " + SupportedSchemaVersion + ")";
                return null;
            }
            result.SchemaVersion = version;

            if (!top.TryGetValue("tasks", out raw))
            {
                error = "tasks is missing (expected an object keyed by task ID)";
                return null;
            }
            var tasks = raw as Dictionary<string, object>;
            if (tasks == null)
            {
                error = "tasks is " + Describe(raw) + " (expected an object keyed by task ID)";
                return null;
            }

            foreach (KeyValuePair<string, object> pair in tasks)
            {
                TaskRequirement requirement = ParseTask(pair.Key, pair.Value, out error);
                if (requirement == null) return null;
                result.Tasks[requirement.TaskId] = requirement;
            }
            return result;
        }

        static TaskRequirement ParseTask(string taskId, object value, out string error)
        {
            error = null;
            if (!IsIdentifier(taskId))
            {
                error = "tasks has the key '" + taskId + "', which is not a task ID (letters, digits and underscores only)";
                return null;
            }

            string path = "tasks." + taskId;
            var o = value as Dictionary<string, object>;
            if (o == null)
            {
                error = path + " is " + Describe(value) + " (expected an object)";
                return null;
            }

            var requirement = new TaskRequirement { TaskId = taskId };

            object raw;
            if (!o.TryGetValue("uses_case", out raw))
            {
                error = path + ".uses_case is missing (expected true or false)";
                return null;
            }
            if (!(raw is bool))
            {
                error = path + ".uses_case is " + Describe(raw) + " (expected true or false)";
                return null;
            }
            requirement.UsesCase = (bool)raw;

            if (!o.TryGetValue("requires", out raw))
            {
                error = path + ".requires is missing (expected a list of structure IDs)";
                return null;
            }
            var list = raw as List<object>;
            if (list == null)
            {
                error = path + ".requires is " + Describe(raw) + " (expected a list of structure IDs)";
                return null;
            }
            for (int i = 0; i < list.Count; i++)
            {
                string id = list[i] as string;
                if (id == null)
                {
                    error = path + ".requires[" + i + "] is " + Describe(list[i]) + " (expected a structure ID)";
                    return null;
                }
                if (!IsIdentifier(id))
                {
                    error = path + ".requires[" + i + "] is '" + id + "', which is not a structure ID (letters, digits and underscores only)";
                    return null;
                }
                if (requirement.Requires.Contains(id))
                {
                    error = path + ".requires lists '" + id + "' twice";
                    return null;
                }
                requirement.Requires.Add(id);
            }
            if (!requirement.UsesCase && requirement.Requires.Count > 0)
            {
                // The two statements disagree. Guessing which one is right would hide a mistake in the file.
                error = path + " says it uses no scan case but lists required structures";
                return null;
            }

            if (o.TryGetValue("note", out raw))
            {
                string note = raw as string;
                if (note == null)
                {
                    error = path + ".note is " + Describe(raw) + " (expected text)";
                    return null;
                }
                requirement.Note = note;
            }
            return requirement;
        }

        /// <summary>Same character set Ids.IsValidEvent allows after an event prefix: [A-Za-z0-9_], at least one.</summary>
        static bool IsIdentifier(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_';
                if (!ok) return false;
            }
            return true;
        }

        /// <summary>"a string", "an object", "null": the JSON type of a value with its article, for messages.</summary>
        static string Describe(object value)
        {
            string type = CatalogJson.TypeName(value);
            if (type == "null") return "null";
            return (type == "object" || type == "array" ? "an " : "a ") + type;
        }
    }
}
