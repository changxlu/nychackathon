using System;
using System.Collections.Generic;
using System.IO;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim.Visual
{
    /// <summary>
    /// Display colour of each case structure, read from unity/config/structure_colours.json: the structure's ID first,
    /// then its tissue (manifest "tissue"), then the file's default. CaseLoader uses it for every anatomy material;
    /// TissueLook keeps that colour. Display only: not clinical colour coding and not a tissue appearance.
    ///
    /// The file is read once, on first use. "-structureColours &lt;path&gt;" on the command line points at another
    /// file. A missing or unreadable file falls back to the built-in table below, which matches the shipped file
    /// (unity/tools/tests/test_structure_colours.py checks that, the IDs against contracts/ids.json, and the
    /// contrast). Entries in the file override the built-in table one by one, so a file may list only some IDs.
    /// </summary>
    public static class StructureColours
    {
        public const string FileName = "structure_colours.json";
        public const int SchemaVersion = 1;
        public const string ArgFlag = "-structureColours";

        // Same values as unity/config/structure_colours.json.
        static readonly string[,] BuiltInStructures =
        {
            { "liver", "#7A2E25" },
            { "gallbladder", "#447A36" },
            { "cystic_duct", "#E8C531" },
            { "cystic_artery", "#D93636" },
            { "common_bile_duct", "#3CC0C0" },
            { "common_hepatic_duct", "#2F7FD0" },
            { "right_hepatic_artery", "#9E4868" },
            { "stomach", "#C98C98" },
            { "colon", "#8E7A9E" },
            { "duodenum", "#E39A5C" },
            { "pancreas", "#EFE6D0" },
            { "portal_vein_and_splenic_vein", "#283890" },
        };

        static readonly string[,] BuiltInTissues =
        {
            { "duct", "#9FD08C" },
            { "vessel", "#D93636" },
            { "bone", "#E6E0CC" },
            { "rigid", "#9A9EA8" },
            { "soft", "#C78C84" },
        };

        const string BuiltInDefault = "#C78C84";

        [Serializable] public sealed class IdEntry { public string id; public string colour; }
        [Serializable] public sealed class TissueEntry { public string tissue; public string colour; }

        [Serializable]
        public sealed class FileData
        {
            public int schema_version;
            public IdEntry[] structures;
            public TissueEntry[] tissue;
            public string @default;
        }

        /// <summary>One resolved colour table.</summary>
        public sealed class Table
        {
            public readonly Dictionary<string, Color> ById = new Dictionary<string, Color>(StringComparer.Ordinal);
            public readonly Dictionary<string, Color> ByTissue = new Dictionary<string, Color>(StringComparer.Ordinal);
            public Color Default;

            public Color For(string id, string tissue)
            {
                Color c;
                if (!string.IsNullOrEmpty(id) && ById.TryGetValue(id, out c)) return c;
                if (!string.IsNullOrEmpty(tissue) && ByTissue.TryGetValue(tissue, out c)) return c;
                return Default;
            }
        }

        static Table _table;
        static string _source;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { _table = null; _source = null; }

        /// <summary>Colour for a structure: by ID, else by tissue, else the default.</summary>
        public static Color For(string id, string tissue)
        {
            return Current.For(id, tissue);
        }

        /// <summary>The table in use, loaded on first use.</summary>
        public static Table Current
        {
            get
            {
                if (_table == null) Reload();
                return _table;
            }
        }

        /// <summary>The file the table came from, or "built-in".</summary>
        public static string Source
        {
            get
            {
                if (_table == null) Reload();
                return _source;
            }
        }

        /// <summary>"-structureColours &lt;path&gt;" if given, else unity/config/structure_colours.json (next to Assets).</summary>
        public static string FilePath
        {
            get
            {
                string arg = RepoPaths.Arg(ArgFlag);
                if (!string.IsNullOrEmpty(arg)) return Path.GetFullPath(arg);
                return Path.Combine(Path.GetDirectoryName(Application.dataPath), "config", FileName);
            }
        }

        /// <summary>The built-in table alone.</summary>
        public static Table BuiltIn()
        {
            var t = new Table();
            for (int i = 0; i < BuiltInStructures.GetLength(0); i++) t.ById[BuiltInStructures[i, 0]] = Parse(BuiltInStructures[i, 1]);
            for (int i = 0; i < BuiltInTissues.GetLength(0); i++) t.ByTissue[BuiltInTissues[i, 0]] = Parse(BuiltInTissues[i, 1]);
            t.Default = Parse(BuiltInDefault);
            return t;
        }

        /// <summary>Reads the file again. Called on first use; tests and tools may call it after changing the file.</summary>
        public static void Reload()
        {
            string path = null;
            try { path = FilePath; } catch (Exception) { path = null; }

            if (path == null || !File.Exists(path))
            {
                _table = BuiltIn();
                _source = "built-in";
                Debug.Log("[StructureColours] " + (path ?? FileName) + " not found; using the built-in colours.");
                return;
            }

            string json;
            try { json = File.ReadAllText(path); }
            catch (Exception e)
            {
                _table = BuiltIn();
                _source = "built-in";
                Debug.LogWarning("[StructureColours] could not read " + path + " (" + e.Message + "); using the built-in colours.");
                return;
            }

            var warnings = new List<string>();
            string error;
            Table t;
            if (!TryParse(json, out t, warnings, out error))
            {
                _table = BuiltIn();
                _source = "built-in";
                Debug.LogError("[StructureColours] " + path + ": " + error + " Using the built-in colours.");
                return;
            }
            for (int i = 0; i < warnings.Count; i++) Debug.LogWarning("[StructureColours] " + path + ": " + warnings[i]);
            _table = t;
            _source = path;
        }

        /// <summary>
        /// Parses a colours file on top of the built-in table. False (with a reason) only when the text is not a
        /// colours file of this schema version; a bad single entry is skipped with a warning. An ID that is not in
        /// contracts/ids.json is applied but warned about, since IDs must match exactly everywhere (AGENTS 4.9).
        /// </summary>
        public static bool TryParse(string json, out Table table, List<string> warnings, out string error)
        {
            table = null;
            error = null;
            if (string.IsNullOrEmpty(json)) { error = "empty file."; return false; }

            FileData data;
            try { data = JsonUtility.FromJson<FileData>(json); }
            catch (Exception e) { error = "not valid JSON (" + e.Message + ")."; return false; }
            if (data == null) { error = "not valid JSON."; return false; }
            if (data.schema_version != SchemaVersion)
            {
                error = "schema_version " + data.schema_version + ", expected " + SchemaVersion + ".";
                return false;
            }

            Table t = BuiltIn();
            Color c;
            if (data.structures != null)
                for (int i = 0; i < data.structures.Length; i++)
                {
                    IdEntry e = data.structures[i];
                    if (e == null || string.IsNullOrEmpty(e.id)) { Warn(warnings, "structures[" + i + "] has no id; skipped."); continue; }
                    if (!TryParse(e.colour, out c)) { Warn(warnings, "'" + e.id + "' colour '" + e.colour + "' is not #RRGGBB; skipped."); continue; }
                    if (!Ids.IsValidStructure(e.id)) Warn(warnings, "'" + e.id + "' is not in contracts/ids.json (applied anyway).");
                    t.ById[e.id] = c;
                }
            if (data.tissue != null)
                for (int i = 0; i < data.tissue.Length; i++)
                {
                    TissueEntry e = data.tissue[i];
                    if (e == null || string.IsNullOrEmpty(e.tissue)) { Warn(warnings, "tissue[" + i + "] has no tissue; skipped."); continue; }
                    if (!TryParse(e.colour, out c)) { Warn(warnings, "tissue '" + e.tissue + "' colour '" + e.colour + "' is not #RRGGBB; skipped."); continue; }
                    t.ByTissue[e.tissue] = c;
                }
            if (!string.IsNullOrEmpty(data.@default))
            {
                if (TryParse(data.@default, out c)) t.Default = c;
                else Warn(warnings, "default colour '" + data.@default + "' is not #RRGGBB; built-in default kept.");
            }
            table = t;
            return true;
        }

        /// <summary>"#RRGGBB" only (no alpha, no names), so the file stays plain.</summary>
        public static bool TryParse(string hex, out Color colour)
        {
            colour = Color.magenta;
            if (string.IsNullOrEmpty(hex) || hex.Length != 7 || hex[0] != '#') return false;
            for (int i = 1; i < 7; i++)
                if (Uri.IsHexDigit(hex[i]) == false) return false;
            return ColorUtility.TryParseHtmlString(hex, out colour);
        }

        static Color Parse(string hex)
        {
            Color c;
            return TryParse(hex, out c) ? c : Color.magenta;
        }

        static void Warn(List<string> warnings, string message)
        {
            if (warnings != null) warnings.Add(message);
        }
    }
}
