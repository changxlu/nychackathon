// Pure C#. No UnityEngine. Compiled by Unity and by the dotnet config tests.
//
// Reads a Contract 3 task file, contracts/tasks/<task_id>.json. Contract 3 is owned by C; B only reads it.
// - Fails loudly: every problem throws ConfigException naming the file and ending "Tell C." Nothing is skipped.
// - AGENTS.md 2.6: a target or max without a source is dropped and a warning recorded, so the metric is
//   shown raw without a pass line.
// - Contract 3 v1 has no field that carries a structure ID, so there is nothing to check against
//   contracts/ids.json here. IDs are checked where they appear: task_id and step names.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SurgSim.Core;

namespace SurgSim.Config
{
    /// <summary>One metric from a task file. Target and Max are null when absent or dropped for having no source.</summary>
    public sealed class MetricSpec
    {
        public string Name { get; }
        public double? Target { get; }
        public double? Max { get; }
        /// <summary>Published source text, or null when missing or blank.</summary>
        public string Source { get; }
        public bool HasPassLine => Target.HasValue || Max.HasValue;

        public MetricSpec(string name, double? target, double? max, string source)
        {
            Name = name;
            Target = target;
            Max = max;
            Source = source;
        }
    }

    /// <summary>A validated, read-only task definition (Contract 3).</summary>
    public sealed partial class TaskDefinition
    {
        public const int SchemaVersion = 1;

        public string TaskId { get; }
        /// <summary>File path or label used in messages.</summary>
        public string Origin { get; }
        public IReadOnlyList<string> Steps { get; }
        /// <summary>Metric names in file order.</summary>
        public IReadOnlyList<string> MetricNames { get; }
        public IReadOnlyDictionary<string, MetricSpec> Metrics { get; }
        public IReadOnlyList<string> Warnings { get; }

        TaskDefinition(string taskId, string origin, List<string> steps, List<string> metricNames,
                       Dictionary<string, MetricSpec> metrics, List<string> warnings)
        {
            TaskId = taskId;
            Origin = origin;
            Steps = steps.AsReadOnly();
            MetricNames = metricNames.AsReadOnly();
            Metrics = new System.Collections.ObjectModel.ReadOnlyDictionary<string, MetricSpec>(metrics);
            Warnings = warnings.AsReadOnly();
        }

        /// <summary>The step_complete:&lt;step&gt; event for Steps[index].</summary>
        public string StepCompleteEvent(int index)
        {
            if (index < 0 || index >= Steps.Count)
                throw new ArgumentOutOfRangeException(nameof(index), "step index " + index + " out of range 0.." + (Steps.Count - 1));
            return Ids.StepComplete(Steps[index]);
        }

        /// <summary>Index of the step, or -1 if absent.</summary>
        public int IndexOfStep(string step)
        {
            for (int i = 0; i < Steps.Count; i++)
                if (string.Equals(Steps[i], step, StringComparison.Ordinal)) return i;
            return -1;
        }

        /// <summary>Reads a task file from disk. expectedTaskId is the file name stem. Throws ConfigException.</summary>
        public static TaskDefinition LoadFile(string path, string expectedTaskId)
        {
            if (string.IsNullOrEmpty(path)) throw new ConfigException("task file path is empty. Tell C.");
            if (!File.Exists(path)) throw new ConfigException(path + ": task file not found. Tell C.");
            string json;
            try { json = File.ReadAllText(path); }
            catch (Exception e) { throw new ConfigException(path + ": could not read task file (" + e.Message + "). Tell C."); }
            return Parse(json, expectedTaskId, path);
        }

        /// <summary>Validates task file text. expectedTaskId null skips the name match only. Throws ConfigException.</summary>
        public static TaskDefinition Parse(string json, string expectedTaskId, string origin)
        {
            if (string.IsNullOrEmpty(origin)) origin = "task file";
            object rootValue;
            try { rootValue = ConfigJson.Parse(json); }
            catch (ConfigException e) { throw Fail(origin, e.Message); }

            var root = rootValue as ConfigJsonObject;
            if (root == null) throw Fail(origin, "root must be a JSON object");
            var warnings = new List<string>();

            // schema_version
            root.TryGetValue("schema_version", out object sv);
            if (!(sv is double svd) || svd != SchemaVersion)
                throw Fail(origin, "schema_version is " + Describe(sv, root.ContainsKey("schema_version"))
                                   + "; this build reads " + SchemaVersion);

            // task_id
            root.TryGetValue("task_id", out object tidValue);
            string taskId = tidValue as string;
            if (taskId == null) throw Fail(origin, "task_id is " + Describe(tidValue, root.ContainsKey("task_id")) + "; expected a string");
            if (!ConfigRules.IsSnakeId(taskId)) throw Fail(origin, "task_id '" + taskId + "' must be lowercase letters, digits and '_'");
            if (expectedTaskId != null && taskId != expectedTaskId)
                throw Fail(origin, "task_id '" + taskId + "' does not match the file name '" + expectedTaskId + "'");
            if (!ConfigRules.IsKnownTaskId(taskId))
                throw Fail(origin, "task_id '" + taskId + "' is not in AGENTS.md 2.3 task list");

            // steps
            root.TryGetValue("steps", out object stepsValue);
            var stepsList = stepsValue as List<object>;
            if (stepsList == null) throw Fail(origin, "steps is " + Describe(stepsValue, root.ContainsKey("steps")) + "; expected an array of step names");
            if (stepsList.Count == 0) throw Fail(origin, "steps is empty; expected at least one step");
            var steps = new List<string>(stepsList.Count);
            for (int i = 0; i < stepsList.Count; i++)
            {
                string step = stepsList[i] as string;
                if (step == null) throw Fail(origin, "steps[" + i + "] is " + Describe(stepsList[i], true) + "; expected a string");
                if (!ConfigRules.IsSnakeId(step) || !Ids.IsValidEvent(Ids.StepComplete(step)))
                    throw Fail(origin, "steps[" + i + "] '" + step + "' must be lowercase letters, digits and '_'");
                if (steps.Contains(step)) throw Fail(origin, "steps[" + i + "] '" + step + "' is a duplicate");
                steps.Add(step);
            }

            // metrics
            root.TryGetValue("metrics", out object metricsValue);
            var metricsObj = metricsValue as ConfigJsonObject;
            if (metricsObj == null) throw Fail(origin, "metrics is " + Describe(metricsValue, root.ContainsKey("metrics")) + "; expected an object");
            var names = new List<string>();
            var metrics = new Dictionary<string, MetricSpec>();
            foreach (string name in metricsObj.KeyOrder)
            {
                if (!ConfigRules.IsSnakeId(name)) throw Fail(origin, "metric name '" + name + "' must be lowercase letters, digits and '_'");
                var m = metricsObj[name] as ConfigJsonObject;
                if (m == null) throw Fail(origin, "metric '" + name + "' is " + Describe(metricsObj[name], true) + "; expected an object");
                double? target = ReadLimit(origin, name, m, "target");
                double? max = ReadLimit(origin, name, m, "max");

                string source = null;
                if (m.TryGetValue("source", out object srcValue) && srcValue != null)
                {
                    source = srcValue as string;
                    if (source == null) throw Fail(origin, "metric '" + name + "' source is " + Describe(srcValue, true) + "; expected a string");
                    if (source.Trim().Length == 0) source = null;
                }
                if (source == null)
                {
                    if (target.HasValue) { warnings.Add(NoSource(origin, name, "target")); target = null; }
                    if (max.HasValue) { warnings.Add(NoSource(origin, name, "max")); max = null; }
                }
                foreach (string key in m.KeyOrder)
                    if (key != "target" && key != "max" && key != "source")
                        warnings.Add(origin + ": metric '" + name + "' has unknown key '" + key + "'; ignored");

                names.Add(name);
                metrics.Add(name, new MetricSpec(name, target, max, source));
            }

            foreach (string key in root.KeyOrder)
                if (key != "schema_version" && key != "task_id" && key != "steps" && key != "metrics")
                    warnings.Add(origin + ": unknown top-level key '" + key + "'; ignored");

            return new TaskDefinition(taskId, origin, steps, names, metrics, warnings);
        }

        static double? ReadLimit(string origin, string metric, ConfigJsonObject m, string key)
        {
            if (!m.TryGetValue(key, out object v)) return null;
            if (!(v is double d)) throw Fail(origin, "metric '" + metric + "' " + key + " is " + Describe(v, true) + "; expected a number");
            if (double.IsNaN(d) || double.IsInfinity(d)) throw Fail(origin, "metric '" + metric + "' " + key + " is not finite");
            if (d < 0) throw Fail(origin, "metric '" + metric + "' " + key + " is " + Num(d) + "; must be 0 or more");
            return d;
        }

        static string NoSource(string origin, string metric, string key)
        {
            return origin + ": metric '" + metric + "' " + key + " has no source; shown as raw metric without a pass line (AGENTS.md 2.6)";
        }

        static ConfigException Fail(string origin, string what)
        {
            return new ConfigException(origin + ": " + what + ". Tell C.");
        }

        static string Num(double d) { return d.ToString("R", CultureInfo.InvariantCulture); }

        static string Describe(object v, bool present)
        {
            if (!present) return "missing";
            if (v == null) return "null";
            if (v is string s) return "the string \"" + s + "\"";
            if (v is double d) return Num(d);
            if (v is bool b) return b ? "true" : "false";
            if (v is List<object>) return "an array";
            if (v is ConfigJsonObject) return "an object";
            return v.GetType().Name;
        }
    }
}
