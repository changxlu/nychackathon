// Pure C#. No UnityEngine references, so this file compiles in Unity and in the plain dotnet
// test runner under unity/cs-tests/catalog.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace SurgSim.Catalog
{
    /// <summary>
    /// The closed list of structure IDs from contracts/ids.json (AGENTS.md 2.3: new IDs go in
    /// /contracts/ids.json first).
    ///
    /// Why the catalog reads it: a structure ID is the same string in the manifest, in telemetry
    /// "contact", in "critical_contact:" events and in the task file (AGENTS.md section 4 item 9).
    /// A case whose manifest invents an ID would load and look fine, and then the scorer would not
    /// know its contacts. Checking against this list turns that into a loud error before the case is
    /// offered to anyone.
    ///
    /// Parse is all or nothing on purpose. A half-read list would wrongly reject or wrongly accept
    /// IDs, so any problem gives null and the caller reports that IDs could not be confirmed.
    /// IDs match exactly, including case ("Liver" is not "liver").
    /// </summary>
    public sealed class KnownIds
    {
        /// <summary>The only schema_version of contracts/ids.json this build reads (AGENTS.md 2.5).</summary>
        public const int ExpectedSchemaVersion = 1;

        public int SchemaVersion;
        public readonly HashSet<string> Structures = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Parses the text of contracts/ids.json. Never throws.
        /// Returns null and sets error to one plain sentence when the text is not a JSON object,
        /// "structures" is missing or is not an array of strings, or schema_version is missing or not 1.
        /// On success error is null. Fields this build does not know are ignored, because the owner of
        /// the file may add lists (tools, tasks) later.
        /// </summary>
        public static KnownIds Parse(string idsJson, out string error)
        {
            error = null;

            if (string.IsNullOrWhiteSpace(idsJson))
            {
                error = "ids.json is empty";
                return null;
            }

            object root;
            try
            {
                root = CatalogJson.Parse(idsJson);
            }
            catch (Exception e)
            {
                // CatalogJsonException carries "(line L, column C)" at the end of its message.
                error = "ids.json is not valid JSON: " + e.Message;
                return null;
            }

            var o = root as Dictionary<string, object>;
            if (o == null)
            {
                error = "ids.json holds " + Describe(root) + " at the top level (expected an object)";
                return null;
            }

            object raw;
            if (!o.TryGetValue("schema_version", out raw))
            {
                error = "ids.json has no schema_version (expected " + Text(ExpectedSchemaVersion) + ")";
                return null;
            }
            int version;
            if (!CatalogJson.TryGetInt(o, "schema_version", out version))
            {
                error = "ids.json schema_version is " + Describe(raw)
                    + " (expected the whole number " + Text(ExpectedSchemaVersion) + ")";
                return null;
            }
            if (version != ExpectedSchemaVersion)
            {
                error = "ids.json schema_version is " + Text(version)
                    + " (this build reads version " + Text(ExpectedSchemaVersion) + ")";
                return null;
            }

            if (!o.TryGetValue("structures", out raw))
            {
                error = "ids.json has no structures list";
                return null;
            }
            List<object> list;
            if (!CatalogJson.TryGetArray(o, "structures", out list) || list == null)
            {
                error = "ids.json structures is " + Describe(raw) + " (expected an array of strings)";
                return null;
            }

            var ids = new KnownIds { SchemaVersion = version };
            for (int i = 0; i < list.Count; i++)
            {
                var id = list[i] as string;
                if (id == null)
                {
                    error = "ids.json structures[" + Text(i) + "] is " + Describe(list[i]) + " (expected a string)";
                    return null;
                }
                ids.Structures.Add(id);
            }
            return ids;
        }

        /// <summary>True when the ID is in the list. Exact match. Null is never known.</summary>
        public bool Contains(string structureId)
        {
            return structureId != null && Structures.Contains(structureId);
        }

        // "an array", "a string", "null": reads naturally after "is".
        // A number is shown as written (1.5, 2) because "is a number (expected the whole number 1)"
        // would not tell the reader what is wrong.
        static string Describe(object value)
        {
            if (value is double)
                return ((double)value).ToString("R", CultureInfo.InvariantCulture);

            string type = CatalogJson.TypeName(value);
            switch (type)
            {
                case "null": return "null";
                case "object": return "an object";
                case "array": return "an array";
                default: return "a " + type;
            }
        }

        // Invariant so the sentence reads the same on every machine (tests run under de-DE).
        static string Text(int n)
        {
            return n.ToString(CultureInfo.InvariantCulture);
        }
    }
}
