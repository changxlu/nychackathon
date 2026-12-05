// Pure C#. No UnityEngine references, so this file compiles in Unity and in the plain dotnet
// test runner under unity/cs-tests/catalog.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace SurgSim.Catalog
{
    /// <summary>
    /// One entry of a manifest's "structures" array (Contract 1), exactly as the file wrote it.
    /// A field the file did not give, or gave with the wrong JSON type, keeps its default (null or
    /// false) and has an Error in the report; it is never filled in with a guess.
    /// </summary>
    public sealed class CaseStructure
    {
        public string Id;
        public string Mesh;
        public bool Critical;
        public string Tissue;
        public string Origin;

        /// <summary>
        /// Position of this entry in the file's "structures" array, or -1 when the object was not made
        /// by <see cref="CaseManifest.Parse"/>. It can be larger than the position in
        /// <see cref="CaseManifest.Structures"/>, because an entry that is not a JSON object is skipped.
        /// Use it so a later message names the same "structures[n]" the person sees in the file.
        /// </summary>
        public int Index = -1;
    }

    /// <summary>
    /// A case's manifest.json (Contract 1, AGENTS.md section 3), read strictly.
    ///
    /// Why a strict reader instead of JsonUtility: JsonUtility silently turns a missing "critical" into
    /// false. A structure that should be critical would then load as not critical, and its
    /// critical_contact event would silently never be sent, so the score would miss it. Here a missing
    /// or wrong-typed field is an Error that names the field, and the case does not load until the
    /// file is fixed.
    ///
    /// This class only reads: is each Contract 1 field present, and is it the right JSON type? Whether
    /// the values make sense (schema version, known structure IDs, tissue names, mesh files on disk) is
    /// ManifestValidator's job, on the same report.
    ///
    /// Every "missing_field", "wrong_type" and "unknown_field" message starts with the field path and a
    /// space, for example "structures[1].critical is missing (expected true or false)". Other code may
    /// rely on that to find what was said about one field.
    /// </summary>
    public sealed class CaseManifest
    {
        /// <summary>The text is not a JSON object at all. Parse returns null.</summary>
        public const string CodeNotJson = "not_json";
        /// <summary>A field Contract 1 requires is absent.</summary>
        public const string CodeMissingField = "missing_field";
        /// <summary>A field is present with the wrong JSON type.</summary>
        public const string CodeWrongType = "wrong_type";
        /// <summary>A field Contract 1 does not list. A Note, not an error: the contract may grow.</summary>
        public const string CodeUnknownField = "unknown_field";

        public int SchemaVersion;
        public string CaseId;
        public string Source;
        public string Modality;
        public readonly List<CaseStructure> Structures = new List<CaseStructure>();

        /// <summary>
        /// Field paths that Parse reported as missing or wrong-typed, for example "schema_version" or
        /// "structures[1].critical". Those fields hold a default (0, null or false), not a value from
        /// the file. Empty for a manifest that was built in code.
        /// </summary>
        public readonly HashSet<string> Unread = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// False when Parse already reported this field path as missing or wrong-typed. A later check
        /// on that field should be skipped, so one mistake gives one error.
        /// </summary>
        public bool WasRead(string fieldPath)
        {
            return fieldPath == null || !Unread.Contains(fieldPath);
        }

        /// <summary>"structures[1]" for a null or empty field, otherwise "structures[1].critical".</summary>
        public static string StructurePath(int index, string field)
        {
            string head = "structures[" + index.ToString(CultureInfo.InvariantCulture) + "]";
            return string.IsNullOrEmpty(field) ? head : head + "." + field;
        }

        static readonly string[] TopLevelFields = { "schema_version", "case_id", "source", "modality", "structures" };
        static readonly string[] StructureFields = { "id", "mesh", "critical", "tissue", "origin" };

        const string ExpectedWholeNumber = "a whole number";
        const string ExpectedString = "a string";
        const string ExpectedBoolean = "true or false";
        const string ExpectedArray = "an array of objects";
        const string ExpectedObject = "an object";

        /// <summary>
        /// Never throws. Returns null when the text is not a JSON object (the report gets Error
        /// "not_json" with the parser's message). Otherwise returns the manifest with whatever could be
        /// read, and every problem is added to the report:
        ///   Error "missing_field": a Contract 1 field is absent.
        ///   Error "wrong_type":    a field is present with the wrong JSON type. A "structures" entry
        ///                          that is not an object is reported this way and skipped.
        ///   Note  "unknown_field": a field Contract 1 does not list.
        /// Required at the top: schema_version (whole number), case_id, source, modality (strings),
        /// structures (array of objects). Required per structure: id, mesh, tissue, origin (strings),
        /// critical (true or false). An empty string and an empty array are read as they are; judging
        /// them is the validator's job.
        /// </summary>
        public static CaseManifest Parse(string json, ValidationReport report)
        {
            // A caller that passes no report still must not get an exception out of this method.
            if (report == null) report = new ValidationReport();

            if (json == null)
            {
                report.Error(CodeNotJson, "the manifest has no text");
                return null;
            }

            object root;
            try
            {
                root = CatalogJson.Parse(json);
            }
            catch (CatalogJsonException e)
            {
                report.Error(CodeNotJson, e.Message);
                return null;
            }
            catch (Exception e)
            {
                // CatalogJson only promises CatalogJsonException, but "never throws" is this method's promise.
                report.Error(CodeNotJson, "the manifest could not be read as JSON: " + e.Message);
                return null;
            }

            var top = root as Dictionary<string, object>;
            if (top == null)
            {
                report.Error(CodeNotJson, "the manifest is " + Describe(root) + " (expected a JSON object)");
                return null;
            }

            var manifest = new CaseManifest();
            try
            {
                manifest.Read(top, report);
            }
            catch (Exception e)
            {
                // Should be unreachable. Kept so a surprise in the parsed tree is reported, not thrown.
                report.Error(CodeWrongType, "structures could not be read: " + e.Message);
            }
            return manifest;
        }

        void Read(Dictionary<string, object> top, ValidationReport report)
        {
            int schemaVersion;
            if (ReadInt(top, "schema_version", "schema_version", report, out schemaVersion)) SchemaVersion = schemaVersion;

            CaseId = ReadString(top, "case_id", "case_id", report);
            Source = ReadString(top, "source", "source", report);
            Modality = ReadString(top, "modality", "modality", report);

            List<object> entries = null;
            object rawStructures;
            if (!top.TryGetValue("structures", out rawStructures))
            {
                Missing("structures", ExpectedArray, report);
            }
            else
            {
                entries = rawStructures as List<object>;
                if (entries == null) WrongType("structures", Describe(rawStructures), ExpectedArray, report);
            }

            NoteUnknownFields(top, TopLevelFields, null, report);

            if (entries == null) return;
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i] as Dictionary<string, object>;
                if (entry == null)
                {
                    // Skipped: there is nothing to read from it. Index on the other entries keeps their
                    // real position, so later messages still point at the right place in the file.
                    WrongType(StructurePath(i, null), Describe(entries[i]), ExpectedObject, report);
                    continue;
                }

                var s = new CaseStructure();
                s.Index = i;
                s.Id = ReadString(entry, "id", StructurePath(i, "id"), report);
                s.Mesh = ReadString(entry, "mesh", StructurePath(i, "mesh"), report);
                bool critical;
                if (ReadBool(entry, "critical", StructurePath(i, "critical"), report, out critical)) s.Critical = critical;
                s.Tissue = ReadString(entry, "tissue", StructurePath(i, "tissue"), report);
                s.Origin = ReadString(entry, "origin", StructurePath(i, "origin"), report);
                Structures.Add(s);

                NoteUnknownFields(entry, StructureFields, StructurePath(i, null), report);
            }
        }

        /// <summary>The string, or null (with an Error in the report) when it is missing or not a string.</summary>
        string ReadString(Dictionary<string, object> o, string key, string path, ValidationReport report)
        {
            object raw;
            if (!o.TryGetValue(key, out raw))
            {
                Missing(path, ExpectedString, report);
                return null;
            }
            string value;
            if (CatalogJson.TryGetString(o, key, out value) && value != null) return value;
            WrongType(path, Describe(raw), ExpectedString, report);
            return null;
        }

        bool ReadBool(Dictionary<string, object> o, string key, string path, ValidationReport report, out bool value)
        {
            value = false;
            object raw;
            if (!o.TryGetValue(key, out raw))
            {
                Missing(path, ExpectedBoolean, report);
                return false;
            }
            if (CatalogJson.TryGetBool(o, key, out value)) return true;
            value = false;
            // 0, 1, "true" and "false" are not accepted: a guess here is how a critical flag gets lost.
            WrongType(path, Describe(raw), ExpectedBoolean, report);
            return false;
        }

        bool ReadInt(Dictionary<string, object> o, string key, string path, ValidationReport report, out int value)
        {
            value = 0;
            object raw;
            if (!o.TryGetValue(key, out raw))
            {
                Missing(path, ExpectedWholeNumber, report);
                return false;
            }
            if (CatalogJson.TryGetInt(o, key, out value)) return true;
            value = 0;
            // "is a number (expected a whole number)" would be confusing, so a number is shown as written.
            string found = CatalogJson.TypeName(raw) == "number"
                ? Convert.ToString(raw, CultureInfo.InvariantCulture)
                : Describe(raw);
            WrongType(path, found, ExpectedWholeNumber, report);
            return false;
        }

        void Missing(string path, string expected, ValidationReport report)
        {
            Unread.Add(path);
            report.Error(CodeMissingField, path + " is missing (expected " + expected + ")");
        }

        void WrongType(string path, string found, string expected, ValidationReport report)
        {
            Unread.Add(path);
            report.Error(CodeWrongType, path + " is " + found + " (expected " + expected + ")");
        }

        /// <summary>
        /// One Note per field the contract does not list. Sorted by name so the same file always gives
        /// the same report, whatever order the dictionary happens to hand the keys back in.
        /// </summary>
        static void NoteUnknownFields(Dictionary<string, object> o, string[] known, string pathPrefix, ValidationReport report)
        {
            List<string> unknown = null;
            foreach (KeyValuePair<string, object> pair in o)
            {
                if (Array.IndexOf(known, pair.Key) >= 0) continue;
                if (unknown == null) unknown = new List<string>();
                unknown.Add(pair.Key);
            }
            if (unknown == null) return;

            unknown.Sort(StringComparer.Ordinal);
            for (int i = 0; i < unknown.Count; i++)
            {
                string path = pathPrefix == null ? unknown[i] : pathPrefix + "." + unknown[i];
                report.Note(CodeUnknownField, path + " is not a Contract 1 field (ignored)");
            }
        }

        /// <summary>The JSON type with its article, for the middle of a sentence: "a string", "an array", "null".</summary>
        static string Describe(object value)
        {
            switch (CatalogJson.TypeName(value))
            {
                case "object": return "an object";
                case "array": return "an array";
                case "string": return "a string";
                case "number": return "a number";
                case "boolean": return "a true or false value";
                case "null": return "null";
                default: return "an unknown kind of value";
            }
        }
    }
}
