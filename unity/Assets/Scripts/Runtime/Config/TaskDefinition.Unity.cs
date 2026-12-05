// Unity side of TaskDefinition: finds contracts/tasks/<task_id>.json and logs problems.
using System.Collections.Generic;
using UnityEngine;

namespace SurgSim.Config
{
    public sealed partial class TaskDefinition
    {
        static readonly HashSet<string> _loggedWarnings = new HashSet<string>();

        /// <summary>Loads ConfigPaths.TaskFile(taskId). Throws ConfigException.</summary>
        public static TaskDefinition Load(string taskId)
        {
            if (!ConfigRules.IsSnakeId(taskId))
                throw new ConfigException("task id '" + taskId + "' must be lowercase letters, digits and '_'. Tell C.");
            string path = ConfigPaths.TaskFile(taskId);
            if (path == null)
                throw new ConfigException("no tasks folder: repo root not found and no -tasksDir given, so " + taskId + ".json cannot be read. Tell C.");
            return LoadFile(path, taskId);
        }

        /// <summary>Like Load but never throws. Logs the error, and each warning once, with prefix [TaskDefinition].</summary>
        public static bool TryLoad(string taskId, out TaskDefinition def, out string error)
        {
            def = null;
            error = null;
            try
            {
                def = Load(taskId);
            }
            catch (ConfigException e)
            {
                error = e.Message;
            }
            catch (System.Exception e)
            {
                error = "unexpected error loading task '" + taskId + "': " + e.Message;
            }
            if (def == null)
            {
                Debug.LogError("[TaskDefinition] " + error);
                return false;
            }
            foreach (string w in def.Warnings)
                if (_loggedWarnings.Add(w)) Debug.LogWarning("[TaskDefinition] " + w);
            return true;
        }
    }
}
