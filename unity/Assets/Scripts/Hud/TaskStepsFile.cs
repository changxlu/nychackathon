using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SurgSim.Hud
{
    /// <summary>
    /// Reads the step list of a task from contracts/tasks/&lt;task_id&gt;.json (Contract 3, owned by C). Read only.
    /// Only the "steps" array and an optional "task_id" are used. Never throws.
    /// </summary>
    public static class TaskStepsFile
    {
        const int MaxFileBytes = 1 << 20;
        const int MaxSteps = 64;
        const int MaxIdLength = 64;

        [Serializable]
        class TaskFileDto
        {
            public string task_id;
            public string[] steps;
        }

        static readonly HashSet<string> warned = new HashSet<string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            warned.Clear();
        }

        /// <summary>
        /// True and a non-empty list of distinct, non-empty step names when the task file exists and is valid.
        /// False and an empty array otherwise (missing file is not an error: chole_cvs.json may not exist yet).
        /// The id may contain only letters, digits, '_' and '-': anything else (including "..", '/', '\')
        /// is refused so the path cannot leave contracts/tasks.
        /// </summary>
        public static bool TryLoadSteps(string taskId, out string[] steps)
        {
            steps = new string[0];
            try
            {
                if (!IsSafeId(taskId))
                {
                    Warn("id:" + taskId, "refusing task id '" + Printable(taskId) + "': only letters, digits, '_' and '-' are allowed.");
                    return false;
                }
                string root = RepoPaths.RepoRoot;
                if (root == null) return false;
                string path = Path.Combine(Path.Combine(Path.Combine(root, "contracts"), "tasks"), taskId + ".json");

                var info = new FileInfo(path);
                if (!info.Exists) return false;
                if (info.Length > MaxFileBytes)
                {
                    Warn("big:" + taskId, path + " is larger than " + MaxFileBytes + " bytes; ignored.");
                    return false;
                }

                TaskFileDto dto = JsonUtility.FromJson<TaskFileDto>(File.ReadAllText(path));
                if (dto == null || dto.steps == null || dto.steps.Length == 0)
                {
                    Warn("empty:" + taskId, path + " has no steps array. Tell C.");
                    return false;
                }
                if (!string.IsNullOrEmpty(dto.task_id) && dto.task_id != taskId)
                {
                    Warn("mismatch:" + taskId, path + " has task_id '" + Printable(dto.task_id) + "', expected '" + taskId + "'. Tell C.");
                    return false;
                }
                if (dto.steps.Length > MaxSteps)
                {
                    Warn("many:" + taskId, path + " lists more than " + MaxSteps + " steps; ignored.");
                    return false;
                }

                var seen = new HashSet<string>();
                for (int i = 0; i < dto.steps.Length; i++)
                {
                    string s = dto.steps[i];
                    if (string.IsNullOrEmpty(s) || !seen.Add(s))
                    {
                        Warn("badstep:" + taskId, path + " has an empty or repeated step name at index " + i + ". Tell C.");
                        return false;
                    }
                }
                steps = (string[])dto.steps.Clone();
                return true;
            }
            catch (Exception e)
            {
                steps = new string[0];
                Warn("ex:" + taskId, "could not read the task file for '" + Printable(taskId) + "': " + e.Message);
                return false;
            }
        }

        static bool IsSafeId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > MaxIdLength) return false;
            for (int i = 0; i < id.Length; i++)
            {
                char c = id[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-';
                if (!ok) return false;
            }
            return true;
        }

        static string Printable(string s)
        {
            if (s == null) return "(null)";
            return s.Length <= 40 ? s : s.Substring(0, 40) + "...";
        }

        static void Warn(string key, string message)
        {
            if (warned.Count < 32 && warned.Add(key)) Debug.LogWarning("[TaskStepsFile] " + message);
        }
    }
}
