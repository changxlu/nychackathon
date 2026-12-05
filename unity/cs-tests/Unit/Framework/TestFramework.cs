// Tiny test framework for the editor-free unit suite (owner B). Depends on mscorlib, System and System.Core only,
// so it also compiles in --core-only mode where no Unity stand-in is present.
//
// Writing a test:
//   namespace SurgSim.UnitTests {
//     public static class IdsTests {
//       [Test, Rule("AGENTS.md 2.3", "Tool IDs are the closed list in AGENTS.md 2.3 (grasper_L ... hook, liver_retractor, retrieval_bag, suction_irrigator, scope)")]
//       public static void Tool_ids_are_the_closed_list() { Check.True(Ids.IsTool("hook"), "hook is a tool"); }
//     }
//   }
// Discovery is by reflection: every public static void method with [Test] in a public static class. No list to edit.
// Optional per class: public static void SetUp() / TearDown(), run around each of that class's tests.
// Any public static void method marked [BeforeEachTest] / [AfterEachTest], anywhere, runs around every test
// (the Unity stand-in uses this to reset its world).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;

namespace SurgSim.UnitTests
{
    /// <summary>Marks a test. TimeoutMs: the test fails if it runs longer (default 20 s).</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class TestAttribute : Attribute
    {
        public int TimeoutMs = 20000;
    }

    /// <summary>The rule this test guards and where that rule is written down (a contract, an AGENTS.md section,
    /// a logged decision). Shown in the traceability table written by --rules.</summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class RuleAttribute : Attribute
    {
        public readonly string Source;
        public readonly string Text;
        public RuleAttribute(string source, string text) { Source = source; Text = text; }
    }

    /// <summary>The test states an agreed rule that the code under test does not meet yet. A failure is reported
    /// as GAP and does not fail the run; a pass is reported as GAP-CLOSED so the attribute gets removed.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class KnownGapAttribute : Attribute
    {
        public readonly string Reason;
        public KnownGapAttribute(string reason) { Reason = reason; }
    }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class BeforeEachTestAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class AfterEachTestAttribute : Attribute { }

    public sealed class CheckFailedException : Exception
    {
        public CheckFailedException(string message) : base(message) { }
    }

    /// <summary>Assertions. Every failure message says what was expected and what was found.</summary>
    public static class Check
    {
        public static void Fail(string message) { throw new CheckFailedException(message); }

        public static void True(bool condition, string what)
        {
            if (!condition) Fail(what + "\n  expected: true\n  actual:   false");
        }

        public static void False(bool condition, string what)
        {
            if (condition) Fail(what + "\n  expected: false\n  actual:   true");
        }

        public static void Null(object value, string what)
        {
            if (!ReferenceEquals(value, null)) Fail(what + "\n  expected: null\n  actual:   " + Show(value));
        }

        public static void NotNull(object value, string what)
        {
            if (ReferenceEquals(value, null)) Fail(what + "\n  expected: not null\n  actual:   null");
        }

        public static void Equal<T>(T expected, T actual, string what)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                Fail(what + "\n  expected: " + Show(expected) + "\n  actual:   " + Show(actual));
        }

        public static void NotEqual<T>(T notExpected, T actual, string what)
        {
            if (EqualityComparer<T>.Default.Equals(notExpected, actual))
                Fail(what + "\n  expected: anything but " + Show(notExpected) + "\n  actual:   " + Show(actual));
        }

        /// <summary>|expected - actual| must be at most tolerance. NaN never passes.</summary>
        public static void Near(double expected, double actual, double tolerance, string what)
        {
            if (double.IsNaN(actual) || double.IsNaN(expected) || Math.Abs(expected - actual) > tolerance)
                Fail(what + "\n  expected: " + Show(expected) + " (within " + Show(tolerance) + ")\n  actual:   " + Show(actual));
        }

        public static void SameSequence<T>(IEnumerable<T> expected, IEnumerable<T> actual, string what)
        {
            var e = expected == null ? null : expected.ToList();
            var a = actual == null ? null : actual.ToList();
            bool same = e != null && a != null && e.Count == a.Count;
            if (same)
                for (int i = 0; i < e.Count; i++)
                    if (!EqualityComparer<T>.Default.Equals(e[i], a[i])) { same = false; break; }
            if (!same) Fail(what + "\n  expected: " + ShowList(e) + "\n  actual:   " + ShowList(a));
        }

        public static void Contains(string haystack, string needle, string what)
        {
            if (haystack == null || haystack.IndexOf(needle, StringComparison.Ordinal) < 0)
                Fail(what + "\n  expected: text containing " + Show(needle) + "\n  actual:   " + Show(haystack));
        }

        public static void NotContains(string haystack, string needle, string what)
        {
            if (haystack != null && haystack.IndexOf(needle, StringComparison.Ordinal) >= 0)
                Fail(what + "\n  expected: text without " + Show(needle) + "\n  actual:   " + Show(haystack));
        }

        /// <summary>The action must throw T (or a subclass). Returns the exception for further checks.</summary>
        public static T Throws<T>(Action action, string what) where T : Exception
        {
            try { action(); }
            catch (T ex) { return ex; }
            catch (Exception ex)
            {
                Fail(what + "\n  expected: " + typeof(T).Name + " thrown\n  actual:   " + ex.GetType().Name + ": " + ex.Message);
            }
            Fail(what + "\n  expected: " + typeof(T).Name + " thrown\n  actual:   nothing thrown");
            return null;
        }

        public static string Show(object value)
        {
            if (ReferenceEquals(value, null)) return "null";
            if (value is string) return "\"" + ((string)value).Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\"", "\\\"") + "\"";
            if (value is double) return ((double)value).ToString("R", CultureInfo.InvariantCulture);
            if (value is float) return ((float)value).ToString("R", CultureInfo.InvariantCulture);
            if (value is IFormattable) return ((IFormattable)value).ToString(null, CultureInfo.InvariantCulture);
            return value.ToString();
        }

        static string ShowList<T>(List<T> items)
        {
            if (items == null) return "null";
            return "[" + string.Join(", ", items.Select(i => Show(i)).ToArray()) + "] (" + items.Count.ToString(CultureInfo.InvariantCulture) + " items)";
        }
    }

    public static class Runner
    {
        sealed class Case
        {
            public MethodInfo Method;
            public string Name;                 // Class.Method
            public TestAttribute Test;
            public KnownGapAttribute Gap;
            public RuleAttribute[] Rules;
            public string Status;               // PASS, FAIL, GAP, GAP-CLOSED
            public string Detail;
        }

        public static int Main(string[] args)
        {
            string filter = null, rulesPath = null;
            bool list = false, quiet = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--filter" && i + 1 < args.Length) filter = args[++i];
                else if (args[i] == "--rules" && i + 1 < args.Length) rulesPath = args[++i];
                else if (args[i] == "--list") list = true;
                else if (args[i] == "--quiet") quiet = true;
                else { Console.WriteLine("unknown argument: " + args[i]); return 2; }
            }

            Assembly asm = typeof(Runner).Assembly;
            var all = new List<Case>();
            var before = new List<MethodInfo>();
            var after = new List<MethodInfo>();
            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t != null).ToArray(); }
            foreach (Type type in types.OrderBy(t => t.FullName, StringComparer.Ordinal))
            {
                foreach (MethodInfo m in type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
                                             .OrderBy(x => x.Name, StringComparer.Ordinal))
                {
                    if (m.GetParameters().Length != 0 || m.ReturnType != typeof(void)) continue;
                    if (m.GetCustomAttributes(typeof(BeforeEachTestAttribute), false).Length > 0) before.Add(m);
                    if (m.GetCustomAttributes(typeof(AfterEachTestAttribute), false).Length > 0) after.Add(m);
                    object[] t = m.GetCustomAttributes(typeof(TestAttribute), false);
                    if (t.Length == 0) continue;
                    object[] gap = m.GetCustomAttributes(typeof(KnownGapAttribute), false);
                    all.Add(new Case
                    {
                        Method = m,
                        Name = type.Name + "." + m.Name,
                        Test = (TestAttribute)t[0],
                        Gap = gap.Length > 0 ? (KnownGapAttribute)gap[0] : null,
                        Rules = m.GetCustomAttributes(typeof(RuleAttribute), false).Cast<RuleAttribute>().ToArray(),
                    });
                }
            }

            List<Case> selected = all.Where(c => filter == null || c.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (list)
            {
                foreach (Case c in selected) Console.WriteLine(c.Name);
                Console.WriteLine("tests=" + selected.Count.ToString(CultureInfo.InvariantCulture));
                return 0;
            }
            if (selected.Count == 0)
            {
                Console.WriteLine("NO TESTS FOUND" + (filter != null ? " for filter " + filter : ""));
                Console.WriteLine("passed=0 failed=0 known_gaps=0 gaps_closed=0");
                return 2;
            }

            int passed = 0, failed = 0, gaps = 0, closed = 0;
            foreach (Case c in selected)
            {
                string error = RunOne(c, before, after);
                if (error == null && c.Gap == null) { c.Status = "PASS"; passed++; }
                else if (error == null) { c.Status = "GAP-CLOSED"; c.Detail = "now passes; remove [KnownGap]: " + c.Gap.Reason; closed++; }
                else if (c.Gap != null) { c.Status = "GAP"; c.Detail = "known gap: " + c.Gap.Reason + "\n" + error; gaps++; }
                else { c.Status = "FAIL"; c.Detail = error; failed++; }

                if (c.Status == "PASS") { if (!quiet) Console.WriteLine("PASS  " + c.Name); }
                else
                {
                    Console.WriteLine(c.Status + "  " + c.Name);
                    foreach (string line in c.Detail.Split('\n')) Console.WriteLine("      " + line);
                }
            }

            if (rulesPath != null) WriteRules(rulesPath, selected);
            Console.WriteLine("passed=" + passed + " failed=" + failed + " known_gaps=" + gaps + " gaps_closed=" + closed);
            return failed == 0 ? 0 : 1;
        }

        static string RunOne(Case c, List<MethodInfo> before, List<MethodInfo> after)
        {
            string error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    foreach (MethodInfo m in before) m.Invoke(null, null);
                    MethodInfo setUp = c.Method.DeclaringType.GetMethod("SetUp", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
                    if (setUp != null) setUp.Invoke(null, null);
                    try { c.Method.Invoke(null, null); }
                    finally
                    {
                        MethodInfo tearDown = c.Method.DeclaringType.GetMethod("TearDown", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
                        if (tearDown != null) tearDown.Invoke(null, null);
                        foreach (MethodInfo m in after) m.Invoke(null, null);
                    }
                }
                catch (Exception ex)
                {
                    Exception inner = ex;
                    while (inner is TargetInvocationException && inner.InnerException != null) inner = inner.InnerException;
                    error = inner is CheckFailedException ? inner.Message : inner.GetType().Name + ": " + inner.Message + "\n" + TrimStack(inner.StackTrace);
                }
            });
            thread.IsBackground = true;
            thread.Start();
            if (!thread.Join(c.Test.TimeoutMs))
                return "timed out after " + c.Test.TimeoutMs.ToString(CultureInfo.InvariantCulture) + " ms (still running in the background; later results may be affected)";
            return error;
        }

        static string TrimStack(string stack)
        {
            if (string.IsNullOrEmpty(stack)) return "";
            var keep = stack.Split('\n').Select(l => l.TrimEnd())
                            .Where(l => l.IndexOf("System.Reflection", StringComparison.Ordinal) < 0 && l.IndexOf("SurgSim.UnitTests.Runner", StringComparison.Ordinal) < 0)
                            .Take(6);
            return string.Join("\n", keep.ToArray());
        }

        static void WriteRules(string path, List<Case> cases)
        {
            var sb = new StringBuilder();
            sb.Append("# Rules guarded by the unit suite\n\n");
            sb.Append("Generated by `unit-tests.sh --rules`. One row per rule a test names with `[Rule(source, text)]`.\n");
            sb.Append("GAP means the rule is agreed but the code does not meet it yet.\n\n");
            sb.Append("| Source | Rule | Test | Result |\n|---|---|---|---|\n");
            var rows = new List<string[]>();
            foreach (Case c in cases)
                foreach (RuleAttribute r in c.Rules)
                    rows.Add(new[] { r.Source, r.Text, c.Name, c.Status });
            foreach (string[] row in rows.OrderBy(r => r[0], StringComparer.Ordinal).ThenBy(r => r[1], StringComparer.Ordinal).ThenBy(r => r[2], StringComparer.Ordinal))
                sb.Append("| " + Cell(row[0]) + " | " + Cell(row[1]) + " | `" + row[2] + "` | " + row[3] + " |\n");
            int without = cases.Count(c => c.Rules.Length == 0);
            sb.Append("\nTests that name no rule: " + without.ToString(CultureInfo.InvariantCulture) + " of " + cases.Count.ToString(CultureInfo.InvariantCulture) + ".\n");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        static string Cell(string text) { return (text ?? "").Replace("|", "\\|").Replace("\n", " "); }
    }
}
