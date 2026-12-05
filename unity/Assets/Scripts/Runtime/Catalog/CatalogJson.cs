// Pure C#. No UnityEngine references, so the catalog tests run with plain dotnet.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SurgSim.Catalog
{
    /// <summary>
    /// A JSON text that <see cref="CatalogJson.Parse"/> refused. Carries where the problem is, because
    /// the person fixing a case manifest needs the line to look at, not only "bad JSON".
    /// </summary>
    public sealed class CatalogJsonException : Exception
    {
        /// <summary>1-based line of the problem.</summary>
        public int Line;

        /// <summary>1-based column of the problem, counted in UTF-16 characters. A leading byte order mark is not counted.</summary>
        public int Column;

        /// <summary>Message gets " (line L, column C)" added at the end, so a log line is enough to find the place.</summary>
        public CatalogJsonException(string message, int line, int column)
            : base((message ?? "invalid JSON")
                   + " (line " + line.ToString(CultureInfo.InvariantCulture)
                   + ", column " + column.ToString(CultureInfo.InvariantCulture) + ")")
        {
            Line = line;
            Column = column;
        }
    }

    /// <summary>
    /// Strict JSON reader (RFC 8259) for case manifests, contracts/ids.json and the task requirements file.
    ///
    /// Why not JsonUtility: it fills a missing field with a default and says nothing. A manifest that
    /// lost its "critical" flag would load as "not critical" and the critical_contact event would never
    /// fire. This reader keeps "missing", "null" and "wrong type" apart so the validator can fail loudly.
    ///
    /// Why so strict: a case folder is written by hand at an institution. A duplicate key, a trailing
    /// comma or a number that overflows are all signs of a file that does not say what its author thinks
    /// it says, and different readers (Unity here, Python in the pipeline and the scorer) resolve them
    /// differently. Refusing them keeps every reader on the same data.
    /// </summary>
    public static class CatalogJson
    {
        /// <summary>
        /// Deepest allowed nesting of objects and arrays. Our files need 3. The limit keeps a hostile or
        /// broken file from overflowing the stack of this recursive reader.
        /// </summary>
        public const int MaxDepth = 64;

        /// <summary>
        /// Parses one JSON text. Returns Dictionary&lt;string, object&gt; (Ordinal keys), List&lt;object&gt;,
        /// string, double, bool or null.
        /// Throws <see cref="CatalogJsonException"/> on: syntax error, trailing content, duplicate key inside
        /// one object, nesting deeper than <see cref="MaxDepth"/>, unescaped control character in a string,
        /// bad escape (including half of a \u surrogate pair), number that is not finite.
        /// A single leading U+FEFF is skipped (Windows editors write one). Numbers parse with the invariant
        /// culture, so a comma-decimal system locale cannot change a value. A null text reads as empty.
        /// </summary>
        public static object Parse(string text)
        {
            return new Reader(text ?? string.Empty).ReadDocument();
        }

        /// <summary>True when the key is present AND its value is a string. A JSON null is not a string.</summary>
        public static bool TryGetString(Dictionary<string, object> o, string key, out string value)
        {
            object raw;
            if (TryGetRaw(o, key, out raw) && raw is string)
            {
                value = (string)raw;
                return true;
            }
            value = null;
            return false;
        }

        /// <summary>True when the key is present AND its value is true or false. 0, 1 and "true" do not count.</summary>
        public static bool TryGetBool(Dictionary<string, object> o, string key, out bool value)
        {
            object raw;
            if (TryGetRaw(o, key, out raw) && raw is bool)
            {
                value = (bool)raw;
                return true;
            }
            value = false;
            return false;
        }

        /// <summary>
        /// True when the key is present, its value is a number, the number is whole and it fits an int.
        /// 1, 1.0 and 1e0 are all the whole number 1; 1.5 and 3000000000 are refused.
        /// </summary>
        public static bool TryGetInt(Dictionary<string, object> o, string key, out int value)
        {
            object raw;
            if (TryGetRaw(o, key, out raw) && raw is double)
            {
                double d = (double)raw;
                if (d >= int.MinValue && d <= int.MaxValue && Math.Floor(d) == d)
                {
                    value = (int)d;
                    return true;
                }
            }
            value = 0;
            return false;
        }

        /// <summary>True when the key is present AND its value is an array.</summary>
        public static bool TryGetArray(Dictionary<string, object> o, string key, out List<object> value)
        {
            object raw;
            if (TryGetRaw(o, key, out raw) && raw is List<object>)
            {
                value = (List<object>)raw;
                return true;
            }
            value = null;
            return false;
        }

        /// <summary>True when the key is present AND its value is an object.</summary>
        public static bool TryGetObject(Dictionary<string, object> o, string key, out Dictionary<string, object> value)
        {
            object raw;
            if (TryGetRaw(o, key, out raw) && raw is Dictionary<string, object>)
            {
                value = (Dictionary<string, object>)raw;
                return true;
            }
            value = null;
            return false;
        }

        /// <summary>
        /// JSON type name of a parsed value, for messages such as "schema_version is a string":
        /// "object", "array", "string", "number", "boolean" or "null".
        /// </summary>
        public static string TypeName(object value)
        {
            if (value == null) return "null";
            if (value is Dictionary<string, object>) return "object";
            if (value is List<object>) return "array";
            if (value is string) return "string";
            if (value is bool) return "boolean";
            if (value is double || value is float || value is decimal
                || value is int || value is long || value is short || value is byte
                || value is uint || value is ulong || value is ushort || value is sbyte)
            {
                return "number";
            }
            // Parse never returns anything else; this only shows up when a caller passes its own object.
            return "unknown";
        }

        private static bool TryGetRaw(Dictionary<string, object> o, string key, out object raw)
        {
            raw = null;
            return o != null && key != null && o.TryGetValue(key, out raw);
        }

        /// <summary>
        /// One pass over one text. Recursive descent is safe because depth is capped at MaxDepth.
        /// Line and column are worked out only when something fails, so the common path stays simple.
        /// </summary>
        private sealed class Reader
        {
            private readonly string _s;
            private readonly int _origin;   // index of the first character after an optional byte order mark
            private int _i;
            private int _depth;

            public Reader(string text)
            {
                _s = text;
                _origin = (_s.Length > 0 && _s[0] == '﻿') ? 1 : 0;
                _i = _origin;
            }

            public object ReadDocument()
            {
                SkipWhitespace();
                if (_i >= _s.Length) throw Fail("the text is empty (expected a JSON value)");
                object value = ReadValue();
                SkipWhitespace();
                if (_i < _s.Length) throw Fail("unexpected " + Describe(_s[_i]) + " after the end of the JSON value");
                return value;
            }

            private object ReadValue()
            {
                if (_i >= _s.Length) throw Fail("the text ends where a value should be");
                char c = _s[_i];
                switch (c)
                {
                    case '{': return ReadObject();
                    case '[': return ReadArray();
                    case '"': return ReadString();
                    case 't': ReadWord("true"); return true;
                    case 'f': ReadWord("false"); return false;
                    case 'n': ReadWord("null"); return null;
                }
                if (c == '-' || IsDigit(c)) return ReadNumber();
                throw Fail("unexpected " + Describe(c) + " where a value should be");
            }

            private Dictionary<string, object> ReadObject()
            {
                Enter();
                _i++;   // {
                var o = new Dictionary<string, object>(StringComparer.Ordinal);
                SkipWhitespace();
                if (_i < _s.Length && _s[_i] == '}')
                {
                    _i++;
                    _depth--;
                    return o;
                }

                bool afterComma = false;
                while (true)
                {
                    SkipWhitespace();
                    if (_i >= _s.Length) throw Fail("the text ends inside an object (expected a key in double quotes)");
                    if (_s[_i] != '"')
                    {
                        if (afterComma && _s[_i] == '}') throw Fail("extra comma before '}' (JSON does not allow a trailing comma)");
                        throw Fail("expected a key in double quotes, found " + Describe(_s[_i]));
                    }

                    int keyAt = _i;
                    string key = ReadString();
                    // Two values for one key: readers disagree on which wins, so the file is refused.
                    if (o.ContainsKey(key)) throw FailAt(keyAt, "the key " + Quote(key) + " appears twice in one object");

                    SkipWhitespace();
                    if (_i >= _s.Length) throw Fail("the text ends after the key " + Quote(key) + " (expected ':')");
                    if (_s[_i] != ':') throw Fail("expected ':' after the key " + Quote(key) + ", found " + Describe(_s[_i]));
                    _i++;

                    SkipWhitespace();
                    o.Add(key, ReadValue());

                    SkipWhitespace();
                    if (_i >= _s.Length) throw Fail("the text ends inside an object (expected ',' or '}')");
                    char c = _s[_i];
                    if (c == ',')
                    {
                        _i++;
                        afterComma = true;
                        continue;
                    }
                    if (c == '}')
                    {
                        _i++;
                        break;
                    }
                    throw Fail("expected ',' or '}' after a value in an object, found " + Describe(c));
                }
                _depth--;
                return o;
            }

            private List<object> ReadArray()
            {
                Enter();
                _i++;   // [
                var list = new List<object>();
                SkipWhitespace();
                if (_i < _s.Length && _s[_i] == ']')
                {
                    _i++;
                    _depth--;
                    return list;
                }

                bool afterComma = false;
                while (true)
                {
                    SkipWhitespace();
                    if (_i >= _s.Length) throw Fail("the text ends inside an array (expected a value)");
                    if (afterComma && _s[_i] == ']') throw Fail("extra comma before ']' (JSON does not allow a trailing comma)");
                    list.Add(ReadValue());

                    SkipWhitespace();
                    if (_i >= _s.Length) throw Fail("the text ends inside an array (expected ',' or ']')");
                    char c = _s[_i];
                    if (c == ',')
                    {
                        _i++;
                        afterComma = true;
                        continue;
                    }
                    if (c == ']')
                    {
                        _i++;
                        break;
                    }
                    throw Fail("expected ',' or ']' after a value in an array, found " + Describe(c));
                }
                _depth--;
                return list;
            }

            private void Enter()
            {
                if (_depth >= MaxDepth)
                {
                    throw Fail("nesting is deeper than " + MaxDepth.ToString(CultureInfo.InvariantCulture) + " levels");
                }
                _depth++;
            }

            private string ReadString()
            {
                int openAt = _i;
                _i++;   // opening quote
                StringBuilder sb = null;
                int runStart = _i;
                while (true)
                {
                    if (_i >= _s.Length) throw FailAt(openAt, "this string is never closed (the closing double quote is missing)");
                    char c = _s[_i];
                    if (c == '"')
                    {
                        string result = sb == null
                            ? _s.Substring(runStart, _i - runStart)
                            : sb.Append(_s, runStart, _i - runStart).ToString();
                        _i++;
                        return result;
                    }
                    if (c < ' ')
                    {
                        if (c == '\n' || c == '\r')
                        {
                            throw Fail("line break inside a string (a closing double quote may be missing; write \\n for a line break)");
                        }
                        if (c == '\t') throw Fail("tab inside a string (write \\t instead)");
                        throw Fail("control character U+" + Hex4(c) + " inside a string (write it as \\u" + Hex4(c) + ")");
                    }
                    if (c == '\\')
                    {
                        if (sb == null) sb = new StringBuilder();
                        sb.Append(_s, runStart, _i - runStart);
                        ReadEscape(sb);
                        runStart = _i;
                        continue;
                    }
                    _i++;
                }
            }

            private void ReadEscape(StringBuilder sb)
            {
                int slashAt = _i;
                _i++;   // backslash
                if (_i >= _s.Length) throw FailAt(slashAt, "the text ends inside an escape");
                char e = _s[_i];
                switch (e)
                {
                    case '"': sb.Append('"'); _i++; return;
                    case '\\': sb.Append('\\'); _i++; return;
                    case '/': sb.Append('/'); _i++; return;
                    case 'b': sb.Append('\b'); _i++; return;
                    case 'f': sb.Append('\f'); _i++; return;
                    case 'n': sb.Append('\n'); _i++; return;
                    case 'r': sb.Append('\r'); _i++; return;
                    case 't': sb.Append('\t'); _i++; return;
                    case 'u': break;
                    default:
                        throw FailAt(slashAt, "bad escape: \\ followed by " + Describe(e)
                                              + " (allowed: \\\" \\\\ \\/ \\b \\f \\n \\r \\t \\uXXXX)");
                }

                _i++;   // u
                char unit = ReadHex4(slashAt);
                if (char.IsHighSurrogate(unit))
                {
                    // A character outside the basic plane is written as two \u escapes. Half a pair is not text:
                    // it cannot be drawn or written back to a UTF-8 file, so it is refused here.
                    if (_i + 1 < _s.Length && _s[_i] == '\\' && _s[_i + 1] == 'u')
                    {
                        int secondAt = _i;
                        _i += 2;
                        char low = ReadHex4(secondAt);
                        if (!char.IsLowSurrogate(low))
                        {
                            throw FailAt(slashAt, "bad escape: \\u" + Hex4(unit) + " is the first half of a surrogate pair and \\u"
                                                  + Hex4(low) + " is not a second half");
                        }
                        sb.Append(unit).Append(low);
                        return;
                    }
                    throw FailAt(slashAt, "bad escape: \\u" + Hex4(unit) + " is the first half of a surrogate pair and the second half is missing");
                }
                if (char.IsLowSurrogate(unit))
                {
                    throw FailAt(slashAt, "bad escape: \\u" + Hex4(unit) + " is the second half of a surrogate pair and the first half is missing");
                }
                sb.Append(unit);
            }

            /// <summary>Reads exactly four hex digits by hand: int.Parse would also accept spaces and signs.</summary>
            private char ReadHex4(int escapeAt)
            {
                int value = 0;
                for (int k = 0; k < 4; k++)
                {
                    int digit = _i < _s.Length ? HexValue(_s[_i]) : -1;
                    if (digit < 0) throw FailAt(escapeAt, "bad escape: \\u must be followed by four hex digits");
                    value = (value << 4) | digit;
                    _i++;
                }
                return (char)value;
            }

            private object ReadNumber()
            {
                int start = _i;
                if (_s[_i] == '-') _i++;
                if (_i >= _s.Length || !IsDigit(_s[_i])) throw FailAt(start, "'-' must be followed by a digit");

                if (_s[_i] == '0')
                {
                    _i++;
                    if (_i < _s.Length && IsDigit(_s[_i])) throw FailAt(start, "a number cannot start with a zero followed by more digits");
                }
                else
                {
                    while (_i < _s.Length && IsDigit(_s[_i])) _i++;
                }

                if (_i < _s.Length && _s[_i] == '.')
                {
                    _i++;
                    if (_i >= _s.Length || !IsDigit(_s[_i])) throw FailAt(start, "a digit must follow the decimal point in a number");
                    while (_i < _s.Length && IsDigit(_s[_i])) _i++;
                }

                if (_i < _s.Length && (_s[_i] == 'e' || _s[_i] == 'E'))
                {
                    _i++;
                    if (_i < _s.Length && (_s[_i] == '+' || _s[_i] == '-')) _i++;
                    if (_i >= _s.Length || !IsDigit(_s[_i])) throw FailAt(start, "the exponent of a number needs at least one digit");
                    while (_i < _s.Length && IsDigit(_s[_i])) _i++;
                }

                string token = _s.Substring(start, _i - start);
                double d;
                // The token already matches the JSON grammar, so a false here can only be an overflow
                // (older runtimes return false, newer ones return infinity). Both are refused: a value
                // that cannot be stored is not the value the author wrote.
                if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out d)
                    || double.IsNaN(d) || double.IsInfinity(d))
                {
                    throw FailAt(start, "the number " + Shorten(token) + " is too large to store");
                }
                return d;
            }

            /// <summary>true, false and null are the only bare words JSON has.</summary>
            private void ReadWord(string word)
            {
                if (string.CompareOrdinal(_s, _i, word, 0, word.Length) != 0)
                {
                    throw Fail("unexpected text where a value should be (only true, false and null may be written without quotes)");
                }
                _i += word.Length;
                // "truex" or "null1" is one wrong word, not a value followed by something else.
                if (_i < _s.Length && IsWordChar(_s[_i]))
                {
                    throw FailAt(_i - word.Length, "unexpected text where a value should be (only true, false and null may be written without quotes)");
                }
            }

            /// <summary>JSON white space is exactly these four. A no-break space or a second byte order mark is an error.</summary>
            private void SkipWhitespace()
            {
                while (_i < _s.Length)
                {
                    char c = _s[_i];
                    if (c == ' ' || c == '\t' || c == '\n' || c == '\r') _i++;
                    else break;
                }
            }

            private CatalogJsonException Fail(string message)
            {
                return FailAt(_i, message);
            }

            private CatalogJsonException FailAt(int index, string message)
            {
                if (index > _s.Length) index = _s.Length;
                if (index < _origin) index = _origin;
                int line = 1;
                int lineStart = _origin;
                for (int k = _origin; k < index; k++)
                {
                    char c = _s[k];
                    if (c == '\n')
                    {
                        line++;
                        lineStart = k + 1;
                    }
                    else if (c == '\r')
                    {
                        // "\r\n" is one line break: the '\n' counts it. A lone '\r' is a line break by itself.
                        if (k + 1 < _s.Length && _s[k + 1] == '\n') continue;
                        line++;
                        lineStart = k + 1;
                    }
                }
                return new CatalogJsonException(message, line, index - lineStart + 1);
            }

            private static bool IsDigit(char c)
            {
                return c >= '0' && c <= '9';
            }

            private static bool IsWordChar(char c)
            {
                return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || IsDigit(c) || c == '_';
            }

            private static int HexValue(char c)
            {
                if (c >= '0' && c <= '9') return c - '0';
                if (c >= 'a' && c <= 'f') return c - 'a' + 10;
                if (c >= 'A' && c <= 'F') return c - 'A' + 10;
                return -1;
            }

            private static string Hex4(char c)
            {
                return ((int)c).ToString("X4", CultureInfo.InvariantCulture);
            }

            /// <summary>Names a character for a message without putting anything unprintable into a log line.</summary>
            private static string Describe(char c)
            {
                if (c == '\n' || c == '\r') return "a line break";
                if (c == '\t') return "a tab";
                if (c == '\'') return "a single quote (')";
                if (c > ' ' && c < '\u007F') return "'" + c + "'";
                if (c == ' ') return "a space";
                if (c < ' ' || c == '\u007F') return "control character U+" + Hex4(c);
                return "character U+" + Hex4(c);
            }

            /// <summary>A key for a message: quoted, cut to a readable length, nothing unprintable.</summary>
            private static string Quote(string key)
            {
                var sb = new StringBuilder(key.Length + 2);
                sb.Append('"');
                int shown = key.Length > 40 ? 40 : key.Length;
                if (shown < key.Length && char.IsHighSurrogate(key[shown - 1])) shown--;   // do not cut a pair in half
                for (int k = 0; k < shown; k++)
                {
                    char c = key[k];
                    if (char.IsHighSurrogate(c) && k + 1 < shown && char.IsLowSurrogate(key[k + 1]))
                    {
                        sb.Append(c).Append(key[k + 1]);
                        k++;
                    }
                    else if (c < ' ' || c == '\u007F' || c == '﻿' || char.IsSurrogate(c))
                    {
                        sb.Append("\\u").Append(Hex4(c));
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                if (shown < key.Length) sb.Append("...");
                sb.Append('"');
                return sb.ToString();
            }

            private static string Shorten(string token)
            {
                return token.Length > 32 ? token.Substring(0, 32) + "..." : token;
            }
        }
    }
}
