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
    }
}
