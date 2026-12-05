// Pure C#. No UnityEngine references, so this file compiles in Unity and in the plain dotnet
// test runner under unity/cs-tests/catalog.
using System.Collections.Generic;
using System.Globalization;

namespace SurgSim.Catalog
{
    /// <summary>
    /// How bad a finding is.
    /// Error: the case must not be loaded. Warning: the case loads, but someone should look.
    /// Note: information only, for example a manifest field the contract does not list yet.
    /// </summary>
    public enum CatalogSeverity { Error, Warning, Note }

    /// <summary>
    /// One finding about a case or its manifest.
    ///
    /// Code is a short stable name such as "unknown_structure_id". Tests and callers match on Code,
    /// never on Message, so the wording of a message can be improved without breaking anything.
    /// </summary>
    public sealed class CatalogIssue
    {
        public CatalogSeverity Severity;
        public string Code;
        public string Message;

        /// <summary>"[error] unknown_structure_id: message". The severity is lower case.</summary>
        public override string ToString()
        {
            return "[" + SeverityName(Severity) + "] " + Code + ": " + Message;
        }

        // A switch, not ToString().ToLower(): lower-casing follows the machine's culture (a Turkish
        // locale turns "I" into a dotless i), and these strings are compared in tests and logs.
        static string SeverityName(CatalogSeverity severity)
        {
            switch (severity)
            {
                case CatalogSeverity.Error: return "error";
                case CatalogSeverity.Warning: return "warning";
                case CatalogSeverity.Note: return "note";
                default: return "unknown";
            }
        }
    }

    /// <summary>
    /// Everything the catalog found wrong (or worth saying) about one case.
    ///
    /// Why a list instead of the first failure: an institution adding a case should see every mistake
    /// in its manifest in one pass, not fix one, rerun, and meet the next. The parser and the validator
    /// both add to the same report, in the order they find things.
    ///
    /// A case is loadable only when Ok is true. Warnings and notes never block a load.
    /// Counts are worked out from Issues each time, so they stay right even if a caller adds to the
    /// list directly.
    /// </summary>
    public sealed class ValidationReport
    {
        public readonly List<CatalogIssue> Issues = new List<CatalogIssue>();

        /// <summary>True when there is no Error. Warnings and notes do not change it.</summary>
        public bool Ok { get { return ErrorCount == 0; } }

        public int ErrorCount { get { return Count(CatalogSeverity.Error); } }

        public int WarningCount { get { return Count(CatalogSeverity.Warning); } }

        public void Add(CatalogSeverity severity, string code, string message)
        {
            // Null becomes empty so ToString, Has and Summary never have to guard against it.
            Issues.Add(new CatalogIssue
            {
                Severity = severity,
                Code = code ?? string.Empty,
                Message = message ?? string.Empty
            });
        }

        public void Error(string code, string message) { Add(CatalogSeverity.Error, code, message); }

        public void Warning(string code, string message) { Add(CatalogSeverity.Warning, code, message); }

        public void Note(string code, string message) { Add(CatalogSeverity.Note, code, message); }

        /// <summary>True when any issue, of any severity, carries this code. Codes match exactly.</summary>
        public bool Has(string code)
        {
            if (code == null) return false;
            for (int i = 0; i < Issues.Count; i++)
            {
                CatalogIssue issue = Issues[i];
                if (issue != null && string.Equals(issue.Code, code, System.StringComparison.Ordinal)) return true;
            }
            return false;
        }

        /// <summary>
        /// Message of the first Error in the order it was added, or null when there is no Error.
        /// Never null when there is an Error, so "FirstError() == null" is a safe test for "no error".
        /// </summary>
        public string FirstError()
        {
            for (int i = 0; i < Issues.Count; i++)
            {
                CatalogIssue issue = Issues[i];
                if (issue != null && issue.Severity == CatalogSeverity.Error) return issue.Message ?? string.Empty;
            }
            return null;
        }

        /// <summary>
        /// One line for a log or a menu row:
        /// "ok", "ok, 1 warning", "1 error: &lt;first error message&gt;" or
        /// "2 errors, 1 warning: &lt;first error message&gt;". Notes are not counted here.
        /// </summary>
        public string Summary()
        {
            int errors = ErrorCount;
            int warnings = WarningCount;

            if (errors == 0)
                return warnings == 0 ? "ok" : "ok, " + Plural(warnings, "warning");

            string head = Plural(errors, "error");
            if (warnings > 0) head += ", " + Plural(warnings, "warning");
            return head + ": " + FirstError();
        }

        int Count(CatalogSeverity severity)
        {
            int n = 0;
            for (int i = 0; i < Issues.Count; i++)
            {
                CatalogIssue issue = Issues[i];
                if (issue != null && issue.Severity == severity) n++;
            }
            return n;
        }

        static string Plural(int n, string word)
        {
            return n.ToString(CultureInfo.InvariantCulture) + " " + word + (n == 1 ? string.Empty : "s");
        }
    }
}
