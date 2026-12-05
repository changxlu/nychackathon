// MiniJson: a small strict JSON reader for the HUD lane (owner B, namespace SurgSim.Hud).
//
// Why it exists: the score output carries a free-form "metrics" dictionary, which JsonUtility cannot read. No
// external package, no reflection, never throws.
//
// Value mapping:  object -> MiniJsonObject (a Dictionary<string,object> that also remembers key order, see
//                 MiniJson.OrderedKeys), array -> List<object>, string -> string, number -> double (boxed),
//                 true / false -> bool (boxed), null -> null.
//
// Strictness (RFC 8259, with these deliberate extras):
//   * a leading UTF-8 byte order mark (U+FEFF) is skipped;
//   * only space, tab, LF and CR count as whitespace;
//   * numbers follow the JSON grammar exactly (no leading zeros, no "+", no ".5", no "1.", no NaN or Infinity),
//     and a number that overflows a double is an error;
//   * strings may not hold raw control characters; \uXXXX escapes must form valid surrogate pairs;
//   * a duplicate key inside one object is an error (a score file must not be ambiguous);
//   * nesting deeper than MaxDepth (64) and input larger than MaxBytes (1 MB of UTF-8) are errors;
//   * anything after the first complete value, other than whitespace, is an error.
//
// Errors read "JSON error at line L, column C (offset N): what was wrong". Line and column start at 1; offset starts
// at 0 and is counted in UTF-16 chars from the first char after a BOM.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SurgSim.Hud
{
    /// <summary>A parsed JSON object. A normal Dictionary plus the keys in the order they appeared in the text.</summary>
    public sealed class MiniJsonObject : Dictionary<string, object>
    {
        /// <summary>Keys in document order. Read only for consumers.</summary>
        public readonly List<string> KeyOrder = new List<string>();

        internal void Put(string key, object value)
        {
            Add(key, value);
            KeyOrder.Add(key);
        }
    }

    public static class MiniJson
    {
        public const int MaxDepth = 64;
        public const int MaxBytes = 1024 * 1024;

        static readonly object BoxTrue = true;
        static readonly object BoxFalse = false;

        // ---------------------------------------------------------------- public API

        /// <summary>Parse one JSON document. Never throws. On failure value is null and error says where and why.</summary>
        public static bool TryParse(string json, out object value, out string error)
        {
            value = null;
            error = null;
            try
            {
                if (json == null)
                {
                    error = "JSON error: input is null";
                    return false;
                }
                // Size limit in UTF-8 bytes. A char is at most 3 bytes in UTF-8 (surrogate halves count 3 each, a safe
                // over-estimate), so only count exactly when the cheap bound cannot decide.
                if (json.Length > MaxBytes)
                {
                    error = "JSON error: input is larger than the " + MaxBytes + " byte limit (" + json.Length + " chars)";
                    return false;
                }
                if (json.Length > MaxBytes / 3)
                {
                    int bytes = Encoding.UTF8.GetByteCount(json);
                    if (bytes > MaxBytes)
                    {
                        error = "JSON error: input is larger than the " + MaxBytes + " byte limit (" + bytes + " bytes)";
                        return false;
                    }
                }

                int start = (json.Length > 0 && json[0] == '\uFEFF') ? 1 : 0;
                var reader = new Reader(json, start);
                object v;
                if (!reader.ParseDocument(out v))
                {
                    error = reader.Error ?? "JSON error: unknown parse failure";
                    return false;
                }
                value = v;
                return true;
            }
            catch (Exception ex)
            {
                value = null;
                error = "JSON error: internal failure (" + ex.GetType().Name + ": " + ex.Message + ")";
                return false;
            }
        }

        /// <summary>The object, or null when o is not a JSON object.</summary>
        public static Dictionary<string, object> AsObject(object o)
        {
            return o as Dictionary<string, object>;
        }

        /// <summary>The array, or null when o is not a JSON array.</summary>
        public static List<object> AsArray(object o)
        {
            return o as List<object>;
        }

        /// <summary>True only for a JSON number (never for a numeric string, bool or null). Always finite.</summary>
        public static bool TryNumber(object o, out double d)
        {
            d = 0.0;
            if (o is double)
            {
                d = (double)o;
            }
            else if (o is int)
            {
                d = (int)o;
            }
            else if (o is long)
            {
                d = (long)o;
            }
            else if (o is float)
            {
                d = (float)o;
            }
            else
            {
                return false;
            }
            if (double.IsNaN(d) || double.IsInfinity(d))
            {
                d = 0.0;
                return false;
            }
            return true;
        }

        /// <summary>The string, or null when o is not a JSON string (numbers are not converted).</summary>
        public static string AsString(object o)
        {
            return o as string;
        }

        /// <summary>True only for a JSON true or false.</summary>
        public static bool TryBool(object o, out bool b)
        {
            if (o is bool)
            {
                b = (bool)o;
                return true;
            }
            b = false;
            return false;
        }

        /// <summary>True for a JSON number that is a whole number inside the int range.</summary>
        public static bool TryInt(object o, out int i)
        {
            i = 0;
            double d;
            if (!TryNumber(o, out d)) return false;
            if (d != Math.Floor(d) || d < int.MinValue || d > int.MaxValue) return false;
            i = (int)d;
            return true;
        }

        /// <summary>Keys of a parsed object in document order. A plain dictionary falls back to its own enumeration order.</summary>
        public static List<string> OrderedKeys(Dictionary<string, object> o)
        {
            var result = new List<string>();
            if (o == null) return result;
            var mo = o as MiniJsonObject;
            if (mo != null)
            {
                result.AddRange(mo.KeyOrder);
            }
            else
            {
                foreach (var k in o.Keys) result.Add(k);
            }
            return result;
        }

        // ---------------------------------------------------------------- reader

        sealed class Reader
        {
            readonly string _s;
            readonly int _len;
            readonly int _base;
            int _p;
            string _err;

            public string Error { get { return _err; } }

            public Reader(string s, int start)
            {
                _s = s;
                _len = s.Length;
                _base = start;
                _p = start;
            }

            public bool ParseDocument(out object v)
            {
                v = null;
                SkipWs();
                if (!ParseValue(0, out v)) return false;
                SkipWs();
                if (_p < _len)
                {
                    v = null;
                    return Fail(_p, "unexpected " + Describe(_p) + " after the end of the JSON value");
                }
                return true;
            }

            // ------------------------------------------------ errors

            bool Fail(int pos, string message)
            {
                if (_err == null) _err = Format(pos, message);
                return false;
            }

            string Format(int pos, string message)
            {
                if (pos > _len) pos = _len;
                int line = 1;
                int col = 1;
                for (int i = _base; i < pos; i++)
                {
                    char c = _s[i];
                    if (c == '\n')
                    {
                        line++;
                        col = 1;
                    }
                    else if (c == '\r')
                    {
                        if (i + 1 < _len && _s[i + 1] == '\n')
                        {
                            col++; // the LF that follows ends the line
                        }
                        else
                        {
                            line++;
                            col = 1;
                        }
                    }
                    else
                    {
                        col++;
                    }
                }
                return "JSON error at line " + line + ", column " + col + " (offset " + (pos - _base) + "): " + message;
            }

            string Describe(int pos)
            {
                if (pos >= _len) return "end of input";
                char c = _s[pos];
                if (c >= 0x20 && c < 0x7F) return "'" + c + "'";
                return "character U+" + ((int)c).ToString("X4", CultureInfo.InvariantCulture);
            }

            // ------------------------------------------------ helpers

            void SkipWs()
            {
                while (_p < _len)
                {
                    char c = _s[_p];
                    if (c == ' ' || c == '\t' || c == '\n' || c == '\r') _p++;
                    else break;
                }
            }

            static bool IsDigit(char c)
            {
                return c >= '0' && c <= '9';
            }

            static int HexVal(char c)
            {
                if (c >= '0' && c <= '9') return c - '0';
                if (c >= 'a' && c <= 'f') return c - 'a' + 10;
                if (c >= 'A' && c <= 'F') return c - 'A' + 10;
                return -1;
            }

            bool Hex4(int at, out int value)
            {
                value = 0;
                if (at < 0 || at + 4 > _len) return false;
                int v = 0;
                for (int i = 0; i < 4; i++)
                {
                    int h = HexVal(_s[at + i]);
                    if (h < 0) return false;
                    v = (v << 4) | h;
                }
                value = v;
                return true;
            }

            // ------------------------------------------------ grammar

            bool ParseValue(int depth, out object v)
            {
                v = null;
                if (_p >= _len) return Fail(_p, "unexpected end of input, expected a value");
                char c = _s[_p];
                switch (c)
                {
                    case '{':
                        return ParseObject(depth + 1, out v);
                    case '[':
                        return ParseArray(depth + 1, out v);
                    case '"':
                    {
                        string str;
                        if (!ParseString(out str)) return false;
                        v = str;
                        return true;
                    }
                    case 't':
                        return Literal("true", BoxTrue, out v);
                    case 'f':
                        return Literal("false", BoxFalse, out v);
                    case 'n':
                        return Literal("null", null, out v);
                    default:
                        if (c == '-' || IsDigit(c)) return ParseNumber(out v);
                        return Fail(_p, "unexpected " + Describe(_p) + ", expected a value");
                }
            }

            bool Literal(string word, object result, out object v)
            {
                v = null;
                if (_p + word.Length <= _len && string.CompareOrdinal(_s, _p, word, 0, word.Length) == 0)
                {
                    _p += word.Length;
                    v = result;
                    return true;
                }
                return Fail(_p, "invalid literal, expected '" + word + "'");
            }

            bool ParseObject(int depth, out object v)
            {
                v = null;
                int open = _p;
                if (depth > MaxDepth) return Fail(open, "nesting is deeper than " + MaxDepth + " levels");
                _p++; // {
                var obj = new MiniJsonObject();
                SkipWs();
                if (_p < _len && _s[_p] == '}')
                {
                    _p++;
                    v = obj;
                    return true;
                }
                while (true)
                {
                    SkipWs();
                    if (_p >= _len) return Fail(_p, "unexpected end of input inside the object opened at offset " + (open - _base));
                    if (_s[_p] != '"') return Fail(_p, "expected a quoted key but found " + Describe(_p));
                    int keyPos = _p;
                    string key;
                    if (!ParseString(out key)) return false;
                    SkipWs();
                    if (_p >= _len) return Fail(_p, "unexpected end of input, expected ':' after the key");
                    if (_s[_p] != ':') return Fail(_p, "expected ':' after the key but found " + Describe(_p));
                    _p++;
                    SkipWs();
                    object val;
                    if (!ParseValue(depth, out val)) return false;
                    if (obj.ContainsKey(key)) return Fail(keyPos, "duplicate key \"" + Shorten(key) + "\"");
                    obj.Put(key, val);
                    SkipWs();
                    if (_p >= _len) return Fail(_p, "unexpected end of input inside the object opened at offset " + (open - _base));
                    char c = _s[_p];
                    if (c == ',')
                    {
                        _p++;
                        continue;
                    }
                    if (c == '}')
                    {
                        _p++;
                        v = obj;
                        return true;
                    }
                    return Fail(_p, "expected ',' or '}' but found " + Describe(_p));
                }
            }

            bool ParseArray(int depth, out object v)
            {
                v = null;
                int open = _p;
                if (depth > MaxDepth) return Fail(open, "nesting is deeper than " + MaxDepth + " levels");
                _p++; // [
                var list = new List<object>();
                SkipWs();
                if (_p < _len && _s[_p] == ']')
                {
                    _p++;
                    v = list;
                    return true;
                }
                while (true)
                {
                    SkipWs();
                    object item;
                    if (!ParseValue(depth, out item)) return false;
                    list.Add(item);
                    SkipWs();
                    if (_p >= _len) return Fail(_p, "unexpected end of input inside the array opened at offset " + (open - _base));
                    char c = _s[_p];
                    if (c == ',')
                    {
                        _p++;
                        continue;
                    }
                    if (c == ']')
                    {
                        _p++;
                        v = list;
                        return true;
                    }
                    return Fail(_p, "expected ',' or ']' but found " + Describe(_p));
                }
            }

            bool ParseString(out string str)
            {
                str = null;
                int open = _p;
                _p++; // opening quote
                int seg = _p;
                StringBuilder sb = null;
                while (true)
                {
                    if (_p >= _len) return Fail(open, "unterminated string (no closing quote before the end of input)");
                    char c = _s[_p];
                    if (c == '"')
                    {
                        if (sb == null)
                        {
                            str = _s.Substring(seg, _p - seg);
                        }
                        else
                        {
                            sb.Append(_s, seg, _p - seg);
                            str = sb.ToString();
                        }
                        _p++;
                        return true;
                    }
                    if (c < 0x20)
                    {
                        return Fail(_p, "raw control character U+" + ((int)c).ToString("X4", CultureInfo.InvariantCulture) +
                                        " inside a string (escape it)");
                    }
                    if (c != '\\')
                    {
                        _p++;
                        continue;
                    }

                    // Escape sequence.
                    if (sb == null) sb = new StringBuilder(_p - seg + 16);
                    sb.Append(_s, seg, _p - seg);
                    int esc = _p;
                    _p++;
                    if (_p >= _len) return Fail(open, "unterminated string (input ends inside an escape)");
                    char e = _s[_p];
                    switch (e)
                    {
                        case '"': sb.Append('"'); _p++; break;
                        case '\\': sb.Append('\\'); _p++; break;
                        case '/': sb.Append('/'); _p++; break;
                        case 'b': sb.Append('\b'); _p++; break;
                        case 'f': sb.Append('\f'); _p++; break;
                        case 'n': sb.Append('\n'); _p++; break;
                        case 'r': sb.Append('\r'); _p++; break;
                        case 't': sb.Append('\t'); _p++; break;
                        case 'u':
                        {
                            int cp;
                            if (!Hex4(_p + 1, out cp)) return Fail(esc, "invalid \\u escape, four hex digits are required");
                            _p += 5;
                            if (cp >= 0xD800 && cp <= 0xDBFF)
                            {
                                int lo;
                                if (_p + 1 < _len && _s[_p] == '\\' && _s[_p + 1] == 'u' && Hex4(_p + 2, out lo) &&
                                    lo >= 0xDC00 && lo <= 0xDFFF)
                                {
                                    sb.Append((char)cp);
                                    sb.Append((char)lo);
                                    _p += 6;
                                }
                                else
                                {
                                    return Fail(esc, "\\u" + cp.ToString("X4", CultureInfo.InvariantCulture) +
                                                     " is a high surrogate that is not followed by a low surrogate escape");
                                }
                            }
                            else if (cp >= 0xDC00 && cp <= 0xDFFF)
                            {
                                return Fail(esc, "\\u" + cp.ToString("X4", CultureInfo.InvariantCulture) +
                                                 " is a low surrogate without a preceding high surrogate");
                            }
                            else
                            {
                                sb.Append((char)cp);
                            }
                            break;
                        }
                        default:
                            return Fail(esc, "invalid escape sequence '\\" + (e >= 0x20 && e < 0x7F ? e.ToString() : "?") + "'");
                    }
                    seg = _p;
                }
            }

            bool ParseNumber(out object v)
            {
                v = null;
                int start = _p;
                int p = _p;
                if (_s[p] == '-')
                {
                    p++;
                    if (p >= _len) return Fail(p, "unexpected end of input, a digit must follow '-'");
                }
                if (_s[p] == '0')
                {
                    p++;
                    if (p < _len && IsDigit(_s[p])) return Fail(p, "leading zeros are not allowed in a number");
                }
                else if (IsDigit(_s[p]))
                {
                    while (p < _len && IsDigit(_s[p])) p++;
                }
                else
                {
                    return Fail(p, "expected a digit but found " + Describe(p));
                }
                if (p < _len && _s[p] == '.')
                {
                    p++;
                    if (p >= _len || !IsDigit(_s[p])) return Fail(p, "expected a digit after the decimal point but found " + Describe(p));
                    while (p < _len && IsDigit(_s[p])) p++;
                }
                if (p < _len && (_s[p] == 'e' || _s[p] == 'E'))
                {
                    p++;
                    if (p < _len && (_s[p] == '+' || _s[p] == '-')) p++;
                    if (p >= _len || !IsDigit(_s[p])) return Fail(p, "expected a digit in the exponent but found " + Describe(p));
                    while (p < _len && IsDigit(_s[p])) p++;
                }
                double d;
                if (!double.TryParse(_s.Substring(start, p - start), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ||
                    double.IsNaN(d) || double.IsInfinity(d))
                {
                    return Fail(start, "number is out of the range of a double");
                }
                _p = p;
                v = d;
                return true;
            }

            static string Shorten(string s)
            {
                const int max = 40;
                return s.Length <= max ? s : s.Substring(0, max) + "...";
            }
        }

        // ---------------------------------------------------------------- self check

        /// <summary>
        /// Runs a fixed set of cases (valid documents, escapes, numbers, ordering, and many bad inputs with the
        /// error position they must report). Returns true when all pass. The report lists every failure and a
        /// count line. Safe to call from a debug key or a test; never throws.
        /// </summary>
        public static bool SelfCheck(out string report)
        {
            var c = new Checker();
            try
            {
                RunSelfCheck(c);
            }
            catch (Exception ex)
            {
                c.Fail("self check itself threw " + ex.GetType().Name + ": " + ex.Message);
            }
            report = c.Report();
            return c.Failures == 0;
        }

        sealed class Checker
        {
            public int Total;
            public int Failures;
            readonly StringBuilder _lines = new StringBuilder();

            public void Fail(string what)
            {
                Total++;
                Failures++;
                _lines.Append("FAIL: ").Append(what).Append('\n');
            }

            public void Expect(bool cond, string what)
            {
                if (cond) Total++;
                else Fail(what);
            }

            public string Report()
            {
                return _lines.ToString() + "MiniJson.SelfCheck: " + (Total - Failures) + "/" + Total + " passed" +
                       (Failures == 0 ? "" : ", " + Failures + " FAILED");
            }
        }

        static string Esc(string s)
        {
            if (s == null) return "<null>";
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length && i < 40; i++)
            {
                char ch = s[i];
                if (ch == '\n') sb.Append("\\n");
                else if (ch == '\r') sb.Append("\\r");
                else if (ch == '\t') sb.Append("\\t");
                else if (ch < 0x20 || ch > 0x7E) sb.Append("\\u").Append(((int)ch).ToString("X4"));
                else sb.Append(ch);
            }
            if (s.Length > 40) sb.Append("...");
            return sb.ToString();
        }

        static void Ok(Checker c, string json, string name, out object v)
        {
            string err;
            bool ok = TryParse(json, out v, out err);
            c.Expect(ok && err == null, name + ": expected success for [" + Esc(json) + "] but got: " + err);
            if (!ok) v = null;
        }

        static void Bad(Checker c, string json, string mustContain)
        {
            object v;
            string err;
            bool ok = TryParse(json, out v, out err);
            c.Expect(!ok && v == null && err != null && err.IndexOf(mustContain, StringComparison.Ordinal) >= 0,
                "bad input [" + Esc(json) + "] must fail with text '" + mustContain + "' but ok=" + ok + " error=" + err);
        }

        static void Num(Checker c, string json, double expected)
        {
            object v;
            Ok(c, json, "number", out v);
            double d;
            c.Expect(TryNumber(v, out d) && d == expected, "number [" + json + "] must be " + expected.ToString("R", CultureInfo.InvariantCulture));
        }

        static void RunSelfCheck(Checker c)
        {
            object v;
            double d;

            // 1. Nesting and types.
            Ok(c, "{\"a\":[1,{\"b\":[true,false,null]}],\"s\":\"x\"}", "nesting", out v);
            var o = AsObject(v);
            c.Expect(o != null && o.Count == 2, "nesting: top level is an object with 2 keys");
            if (o != null)
            {
                var a = AsArray(o.ContainsKey("a") ? o["a"] : null);
                c.Expect(a != null && a.Count == 2, "nesting: a is an array of 2");
                if (a != null && a.Count == 2)
                {
                    c.Expect(TryNumber(a[0], out d) && d == 1.0, "nesting: a[0] is 1");
                    var inner = AsObject(a[1]);
                    var b = AsArray(inner != null && inner.ContainsKey("b") ? inner["b"] : null);
                    bool t, f;
                    c.Expect(b != null && b.Count == 3 && TryBool(b[0], out t) && t && TryBool(b[1], out f) && !f && b[2] == null,
                        "nesting: b is [true,false,null]");
                }
                c.Expect(AsString(o.ContainsKey("s") ? o["s"] : null) == "x", "nesting: s is \"x\"");
            }

            // 2. Escapes.
            Ok(c, "\"\\\"\\\\\\/\\b\\f\\n\\r\\t\"", "escapes", out v);
            c.Expect(AsString(v) == "\"\\/\b\f\n\r\t", "escapes: all eight short escapes decode");
            Ok(c, "\"\\u0041\\u00e9\\u00E9\"", "unicode", out v);
            c.Expect(AsString(v) == "A\u00e9\u00e9", "escapes: \\uXXXX decodes, hex digits in either case");
            Ok(c, "\"\\uD83D\\uDE00\"", "surrogate pair", out v);
            c.Expect(AsString(v) == "\uD83D\uDE00", "escapes: surrogate pair joins");
            Ok(c, "\"plain \u00e9 text\"", "raw non-ascii", out v);
            c.Expect(AsString(v) == "plain \u00e9 text", "strings: raw non-ASCII passes through");
            Ok(c, "\"\"", "empty string", out v);
            c.Expect(AsString(v) == "", "strings: empty string");
            Ok(c, "\"a\\u0000b\"", "escaped nul", out v);
            c.Expect(AsString(v) == "a\0b", "escapes: \\u0000 is allowed");

            // 3. Numbers.
            Num(c, "-1.5e3", -1500.0);
            Num(c, "0", 0.0);
            Num(c, "-0", 0.0);
            Num(c, "1E2", 100.0);
            Num(c, "0.5", 0.5);
            Num(c, "1e-2", 0.01);
            Num(c, "1e+2", 100.0);
            Num(c, "0e0", 0.0);
            Num(c, "123456789012", 123456789012.0);
            Num(c, "  \t\r\n 7 \n", 7.0);
            Ok(c, "52.1", "locale", out v);
            c.Expect(TryNumber(v, out d) && d == 52.1, "numbers: parse is culture independent");

            // 4. Empty containers and whitespace.
            Ok(c, "{}", "empty object", out v);
            c.Expect(AsObject(v) != null && AsObject(v).Count == 0, "empty object");
            Ok(c, "[]", "empty array", out v);
            c.Expect(AsArray(v) != null && AsArray(v).Count == 0, "empty array");
            Ok(c, " \n[ \t] \r\n", "empty array ws", out v);
            c.Expect(AsArray(v) != null && AsArray(v).Count == 0, "empty array with whitespace");
            Ok(c, "{ \n}", "empty object ws", out v);
            c.Expect(AsObject(v) != null, "empty object with whitespace");
            Ok(c, "{\"\":1}", "empty key", out v);
            c.Expect(AsObject(v) != null && AsObject(v).ContainsKey(""), "empty key is allowed");
            Ok(c, "[[],{},\"\",0]", "mixed empties", out v);
            c.Expect(AsArray(v) != null && AsArray(v).Count == 4, "array of empties");

            // 5. Key order is preserved.
            Ok(c, "{\"z\":1,\"a\":2,\"m\":3,\"b\":{\"y\":0,\"x\":0}}", "order", out v);
            var keys = OrderedKeys(AsObject(v));
            c.Expect(keys.Count == 4 && keys[0] == "z" && keys[1] == "a" && keys[2] == "m" && keys[3] == "b", "key order: z,a,m,b");
            var nested = AsObject(v) != null && AsObject(v).ContainsKey("b") ? AsObject(AsObject(v)["b"]) : null;
            var nkeys = OrderedKeys(nested);
            c.Expect(nkeys.Count == 2 && nkeys[0] == "y" && nkeys[1] == "x", "key order: nested y,x");
            c.Expect(OrderedKeys(null).Count == 0, "OrderedKeys(null) is empty");

            // 6. BOM.
            Ok(c, "\uFEFF{\"a\":1}", "BOM", out v);
            c.Expect(AsObject(v) != null, "BOM is skipped");
            Bad(c, "\uFEFF", "unexpected end of input");
            Bad(c, "\uFEFF\uFEFF{}", "U+FEFF");

            // 7. Helpers on the wrong type.
            c.Expect(AsObject(null) == null && AsArray(null) == null && AsString(null) == null, "helpers: null in, null out");
            c.Expect(AsObject(new List<object>()) == null, "helpers: AsObject on an array is null");
            c.Expect(AsArray(new MiniJsonObject()) == null, "helpers: AsArray on an object is null");
            c.Expect(!TryNumber("1", out d) && !TryNumber(true, out d) && !TryNumber(null, out d), "helpers: TryNumber rejects string, bool, null");
            c.Expect(!TryNumber(double.NaN, out d) && !TryNumber(double.PositiveInfinity, out d), "helpers: TryNumber rejects NaN and Infinity");
            c.Expect(AsString(1.0) == null, "helpers: AsString on a number is null");
            int iv;
            c.Expect(TryInt(3.0, out iv) && iv == 3 && !TryInt(3.5, out iv) && !TryInt(3e10, out iv) && !TryInt("3", out iv), "helpers: TryInt");

            // 8. Bad inputs, with the position they must report.
            Bad(c, "", "line 1, column 1");
            Bad(c, "   \n ", "unexpected end of input");
            Bad(c, "{", "unexpected end of input");
            Bad(c, "[", "unexpected end of input");
            Bad(c, "[1", "unexpected end of input");
            Bad(c, "{\"a\"", "expected ':'");
            Bad(c, "{\"a\":", "unexpected end of input");
            Bad(c, "[1,]", "line 1, column 4");
            Bad(c, "[,1]", "line 1, column 2");
            Bad(c, "{\"a\":1,}", "line 1, column 8");
            Bad(c, "[1 2]", "line 1, column 4");
            Bad(c, "{a:1}", "line 1, column 2");
            Bad(c, "{\"a\" 1}", "line 1, column 6");
            Bad(c, "{\"a\":1 \"b\":2}", "expected ',' or '}'");
            Bad(c, "{1:2}", "quoted key");
            Bad(c, "{\"a\":}", "line 1, column 6");
            Bad(c, "[]]", "line 1, column 3");
            Bad(c, "{} x", "line 1, column 4");
            Bad(c, "1 2", "line 1, column 3");
            Bad(c, "]", "line 1, column 1");
            Bad(c, "}", "line 1, column 1");
            Bad(c, ",", "line 1, column 1");
            Bad(c, ":", "line 1, column 1");
            Bad(c, "{\n  \"a\": x}", "line 2, column 8");
            Bad(c, "[\r\n1,\r\n?]", "line 3, column 1");
            Bad(c, "[\r1,\r?]", "line 3, column 1");
            Bad(c, "{\"a\":1}}", "after the end");
            Bad(c, "nul", "invalid literal");
            Bad(c, "tru", "invalid literal");
            Bad(c, "falsex", "after the end");
            Bad(c, "falsy", "invalid literal");
            Bad(c, "True", "line 1, column 1");
            Bad(c, "NaN", "line 1, column 1");
            Bad(c, "Infinity", "line 1, column 1");
            Bad(c, "-Infinity", "line 1, column 2");
            Bad(c, "'a'", "line 1, column 1");
            Bad(c, "\u00a0 1", "U+00A0");
            Bad(c, "// c\n1", "line 1, column 1");

            // Numbers.
            Bad(c, "01", "line 1, column 2");
            Bad(c, "-01", "leading zeros");
            Bad(c, "00", "leading zeros");
            Bad(c, "1.", "line 1, column 3");
            Bad(c, ".5", "line 1, column 1");
            Bad(c, "+1", "line 1, column 1");
            Bad(c, "-", "line 1, column 2");
            Bad(c, "- 1", "line 1, column 2");
            Bad(c, "1e", "line 1, column 3");
            Bad(c, "1e+", "line 1, column 4");
            Bad(c, "1.e3", "line 1, column 3");
            Bad(c, "0x10", "after the end");
            Bad(c, "1e999", "out of the range");
            Bad(c, "-1e999", "out of the range");
            Bad(c, "[1e999]", "line 1, column 2");

            // Strings.
            Bad(c, "\"abc", "line 1, column 1");
            Bad(c, "\"abc\\", "unterminated");
            Bad(c, "\"a\nb\"", "line 1, column 3");
            Bad(c, "\"a\tb\"", "control character");
            Bad(c, "\"\\x\"", "line 1, column 2");
            Bad(c, "\"\\'\"", "invalid escape");
            Bad(c, "\"\\u12G4\"", "\\u escape");
            Bad(c, "\"\\u12\"", "\\u escape");
            Bad(c, "\"\\uD800\"", "high surrogate");
            Bad(c, "\"\\uD800x\"", "high surrogate");
            Bad(c, "\"\\uD800\\u0041\"", "high surrogate");
            Bad(c, "\"\\uDC00\"", "low surrogate");
            Bad(c, "{\"a\":1,\"a\":2}", "duplicate key");
            Bad(c, "{\"a\":1,\"a\":2}", "line 1, column 8");
            Bad(c, "{\"k\":{\"x\":1,\"y\":2,\"x\":3}}", "duplicate key \"x\"");

            // 9. Depth limit: 64 nested containers are fine, 65 are not.
            Ok(c, new string('[', MaxDepth) + new string(']', MaxDepth), "depth 64", out v);
            c.Expect(AsArray(v) != null, "depth 64 arrays accepted");
            Bad(c, new string('[', MaxDepth + 1) + new string(']', MaxDepth + 1), "deeper than 64");
            Bad(c, new string('[', MaxDepth + 1) + new string(']', MaxDepth + 1), "column 65");
            Bad(c, new string('[', 5000), "deeper than 64");
            var sbObj = new StringBuilder();
            for (int i = 0; i < MaxDepth; i++) sbObj.Append("{\"k\":");
            sbObj.Append('1');
            for (int i = 0; i < MaxDepth; i++) sbObj.Append('}');
            Ok(c, sbObj.ToString(), "depth 64 objects", out v);
            c.Expect(AsObject(v) != null, "depth 64 objects accepted");
            Bad(c, "{\"k\":" + sbObj.ToString() + "}", "deeper than 64");

            // 10. Size limit.
            Ok(c, "\"" + new string('a', 1000000) + "\"", "big but legal", out v);
            c.Expect(AsString(v) != null && AsString(v).Length == 1000000, "a 1,000,002 byte document is accepted");
            Bad(c, new string(' ', MaxBytes + 1), "larger than");
            Bad(c, "\"" + new string('\u00e9', 600000) + "\"", "larger than"); // 1.2 MB in UTF-8, only 600 k chars
            var many = new StringBuilder("[");
            for (int i = 0; i < 20000; i++)
            {
                if (i > 0) many.Append(',');
                many.Append(i);
            }
            many.Append(']');
            Ok(c, many.ToString(), "wide array", out v);
            c.Expect(AsArray(v) != null && AsArray(v).Count == 20000, "an array of 20000 numbers parses");

            // 11. Null input.
            string nerr;
            object nv;
            c.Expect(!TryParse(null, out nv, out nerr) && nv == null && nerr != null && nerr.IndexOf("null", StringComparison.Ordinal) >= 0, "null input fails cleanly");

            // 12. A realistic score document.
            Ok(c, "{\"schema_version\":1,\"session_id\":\"s_0001\",\"metrics\":{\"time_s\":52.1,\"drops\":0,\"path_m\":1.84},\"flags\":[],\"feedback\":[\"ok\"]}", "score sample", out v);
            var so = AsObject(v);
            var sm = so != null && so.ContainsKey("metrics") ? AsObject(so["metrics"]) : null;
            var sk = OrderedKeys(sm);
            c.Expect(sk.Count == 3 && sk[0] == "time_s" && sk[1] == "drops" && sk[2] == "path_m", "score sample keeps metric order");
            c.Expect(sm != null && TryNumber(sm["time_s"], out d) && d == 52.1, "score sample time_s is 52.1");
        }
    }
}
