// Minimal strict JSON reader for the contact-feedback config and telemetry lines.
// Pure C#: no UnityEngine. Never throws.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SurgSim.Feedback
{
    public static class MiniJson
    {
        public const int MaxLength = 1048576;
        public const int MaxDepth = 32;

        // objects -> Dictionary<string,object> (ordinal keys, last duplicate wins); arrays -> List<object>;
        // strings -> string; numbers -> double (finite only); true/false -> bool; null -> null.
        // Whole input must be one JSON value (leading/trailing whitespace allowed). Never throws.
        public static bool TryParse(string json, out object value, out string error)
        {
            value = null;
            error = null;
            if (json == null)
            {
                error = "input is null" + At(0);
                return false;
            }
            if (json.Length > MaxLength)
            {
                error = "input is longer than " + MaxLength.ToString(CultureInfo.InvariantCulture) + " characters" + At(MaxLength);
                return false;
            }
            try
            {
                var parser = new Parser(json);
                object result;
                if (!parser.ParseDocument(out result))
                {
                    error = parser.Error ?? ("invalid JSON" + At(0));
                    return false;
                }
                value = result;
                return true;
            }
            catch (Exception e)
            {
                value = null;
                error = "internal parser error (" + e.GetType().Name + ")" + At(0);
                return false;
            }
        }

        // null if v is not an object
        public static Dictionary<string, object> AsObject(object v)
        {
            return v as Dictionary<string, object>;
        }

        // null if v is not an array
        public static List<object> AsArray(object v)
        {
            return v as List<object>;
        }

        // null if o null, key absent or not a string
        public static string GetString(Dictionary<string, object> o, string key)
        {
            if (o == null || key == null) return null;
            object raw;
            if (!o.TryGetValue(key, out raw)) return null;
            return raw as string;
        }

        public static bool TryGetNumber(Dictionary<string, object> o, string key, out double n)
        {
            n = 0;
            if (o == null || key == null) return false;
            object raw;
            if (!o.TryGetValue(key, out raw) || raw == null) return false;
            if (raw is double) { n = (double)raw; return true; }
            if (raw is float) { n = (float)raw; return true; }
            if (raw is int) { n = (int)raw; return true; }
            if (raw is long) { n = (long)raw; return true; }
            return false;
        }

        public static bool TryGetBool(Dictionary<string, object> o, string key, out bool b)
        {
            b = false;
            if (o == null || key == null) return false;
            object raw;
            if (!o.TryGetValue(key, out raw) || !(raw is bool)) return false;
            b = (bool)raw;
            return true;
        }

        private static string At(int offset)
        {
            return " at offset " + offset.ToString(CultureInfo.InvariantCulture);
        }

        private sealed class Parser
        {
            private readonly string _s;
            private readonly StringBuilder _sb = new StringBuilder();
            private int _pos;

            public string Error;

            public Parser(string text)
            {
                _s = text;
            }

            public bool ParseDocument(out object value)
            {
                value = null;
                // RFC 8259 8.1: a parser may ignore a leading byte order mark.
                if (_s.Length > 0 && _s[0] == (char)0xFEFF) _pos = 1;
                SkipWhitespace();
                if (_pos >= _s.Length) return Fail("empty input");
                object v;
                if (!ParseValue(0, out v)) return false;
                SkipWhitespace();
                if (_pos < _s.Length) return Fail("unexpected character after the JSON value");
                value = v;
                return true;
            }

            private bool Fail(string message)
            {
                if (Error == null) Error = message + At(_pos);
                return false;
            }

            private void SkipWhitespace()
            {
                while (_pos < _s.Length)
                {
                    char c = _s[_pos];
                    if (c == ' ' || c == '\t' || c == '\n' || c == '\r') _pos++;
                    else break;
                }
            }

            // depth = nesting depth of the container that holds this value (0 at the top level).
            private bool ParseValue(int depth, out object value)
            {
                value = null;
                SkipWhitespace();
                if (_pos >= _s.Length) return Fail("unexpected end of input");
                char c = _s[_pos];
                switch (c)
                {
                    case '{':
                    {
                        Dictionary<string, object> obj;
                        if (!ParseObject(depth + 1, out obj)) return false;
                        value = obj;
                        return true;
                    }
                    case '[':
                    {
                        List<object> arr;
                        if (!ParseArray(depth + 1, out arr)) return false;
                        value = arr;
                        return true;
                    }
                    case '"':
                    {
                        string str;
                        if (!ParseString(out str)) return false;
                        value = str;
                        return true;
                    }
                    case 't':
                        return ParseLiteral("true", true, out value);
                    case 'f':
                        return ParseLiteral("false", false, out value);
                    case 'n':
                        return ParseLiteral("null", null, out value);
                    case '/':
                        return Fail("comments are not allowed");
                    case 'N':
                    case 'I':
                        return Fail("NaN and Infinity are not allowed");
                    default:
                        if (c == '-' || (c >= '0' && c <= '9')) return ParseNumber(out value);
                        return Fail("unexpected character");
                }
            }

            private bool ParseLiteral(string word, object literal, out object value)
            {
                value = null;
                if (_s.Length - _pos < word.Length || string.CompareOrdinal(_s, _pos, word, 0, word.Length) != 0)
                    return Fail("invalid literal");
                _pos += word.Length;
                value = literal;
                return true;
            }

            private bool ParseObject(int depth, out Dictionary<string, object> obj)
            {
                obj = null;
                if (depth > MaxDepth) return Fail("nesting is deeper than " + MaxDepth.ToString(CultureInfo.InvariantCulture));
                _pos++; // '{'
                var result = new Dictionary<string, object>(StringComparer.Ordinal);
                SkipWhitespace();
                if (_pos < _s.Length && _s[_pos] == '}')
                {
                    _pos++;
                    obj = result;
                    return true;
                }
                while (true)
                {
                    SkipWhitespace();
                    if (_pos >= _s.Length) return Fail("unterminated object");
                    char c = _s[_pos];
                    if (c != '"')
                    {
                        if (c == '}') return Fail("trailing comma in object");
                        if (c == '/') return Fail("comments are not allowed");
                        return Fail("expected a string key");
                    }
                    string key;
                    if (!ParseString(out key)) return false;
                    SkipWhitespace();
                    if (_pos >= _s.Length) return Fail("unterminated object");
                    if (_s[_pos] != ':') return Fail("expected ':' after key");
                    _pos++;
                    object v;
                    if (!ParseValue(depth, out v)) return false;
                    result[key] = v; // last duplicate wins
                    SkipWhitespace();
                    if (_pos >= _s.Length) return Fail("unterminated object");
                    c = _s[_pos];
                    if (c == ',')
                    {
                        _pos++;
                        continue;
                    }
                    if (c == '}')
                    {
                        _pos++;
                        obj = result;
                        return true;
                    }
                    if (c == '/') return Fail("comments are not allowed");
                    return Fail("expected ',' or '}'");
                }
            }

            private bool ParseArray(int depth, out List<object> arr)
            {
                arr = null;
                if (depth > MaxDepth) return Fail("nesting is deeper than " + MaxDepth.ToString(CultureInfo.InvariantCulture));
                _pos++; // '['
                var result = new List<object>();
                SkipWhitespace();
                if (_pos < _s.Length && _s[_pos] == ']')
                {
                    _pos++;
                    arr = result;
                    return true;
                }
                while (true)
                {
                    SkipWhitespace();
                    if (_pos >= _s.Length) return Fail("unterminated array");
                    if (_s[_pos] == ']') return Fail("trailing comma in array");
                    object v;
                    if (!ParseValue(depth, out v)) return false;
                    result.Add(v);
                    SkipWhitespace();
                    if (_pos >= _s.Length) return Fail("unterminated array");
                    char c = _s[_pos];
                    if (c == ',')
                    {
                        _pos++;
                        continue;
                    }
                    if (c == ']')
                    {
                        _pos++;
                        arr = result;
                        return true;
                    }
                    if (c == '/') return Fail("comments are not allowed");
                    return Fail("expected ',' or ']'");
                }
            }

            private bool ParseString(out string str)
            {
                str = null;
                int start = _pos;
                _pos++; // opening quote
                _sb.Length = 0;
                while (true)
                {
                    if (_pos >= _s.Length)
                    {
                        _pos = start;
                        return Fail("unterminated string");
                    }
                    char c = _s[_pos];
                    if (c == '"')
                    {
                        _pos++;
                        str = _sb.ToString();
                        return true;
                    }
                    if (c == '\\')
                    {
                        if (_pos + 1 >= _s.Length)
                        {
                            _pos = start;
                            return Fail("unterminated string");
                        }
                        char e = _s[_pos + 1];
                        switch (e)
                        {
                            case '"': _sb.Append('"'); break;
                            case '\\': _sb.Append('\\'); break;
                            case '/': _sb.Append('/'); break;
                            case 'b': _sb.Append('\b'); break;
                            case 'f': _sb.Append('\f'); break;
                            case 'n': _sb.Append('\n'); break;
                            case 'r': _sb.Append('\r'); break;
                            case 't': _sb.Append('\t'); break;
                            case 'u':
                            {
                                if (_s.Length - (_pos + 2) < 4) return Fail("incomplete \\u escape");
                                int code = 0;
                                for (int i = 0; i < 4; i++)
                                {
                                    int h = HexValue(_s[_pos + 2 + i]);
                                    if (h < 0) return Fail("invalid \\u escape");
                                    code = (code << 4) | h;
                                }
                                // Each UTF-16 code unit is kept as is, so an escaped surrogate pair stays a pair.
                                _sb.Append((char)code);
                                _pos += 4;
                                break;
                            }
                            default:
                                return Fail("invalid escape sequence");
                        }
                        _pos += 2;
                        continue;
                    }
                    if (c < ' ') return Fail("unescaped control character in string");
                    _sb.Append(c);
                    _pos++;
                }
            }

            private static int HexValue(char c)
            {
                if (c >= '0' && c <= '9') return c - '0';
                if (c >= 'a' && c <= 'f') return c - 'a' + 10;
                if (c >= 'A' && c <= 'F') return c - 'A' + 10;
                return -1;
            }

            private static bool IsDigit(char c)
            {
                return c >= '0' && c <= '9';
            }

            private bool ParseNumber(out object value)
            {
                value = null;
                int start = _pos;
                if (_s[_pos] == '-') _pos++;
                if (_pos >= _s.Length) return Fail("incomplete number");
                char c = _s[_pos];
                if (c == '0')
                {
                    _pos++;
                    if (_pos < _s.Length && IsDigit(_s[_pos])) return Fail("leading zeros are not allowed");
                }
                else if (c >= '1' && c <= '9')
                {
                    while (_pos < _s.Length && IsDigit(_s[_pos])) _pos++;
                }
                else if (c == 'I' || c == 'N')
                {
                    return Fail("NaN and Infinity are not allowed");
                }
                else
                {
                    return Fail("invalid number");
                }
                if (_pos < _s.Length && _s[_pos] == '.')
                {
                    _pos++;
                    if (_pos >= _s.Length || !IsDigit(_s[_pos])) return Fail("expected a digit after the decimal point");
                    while (_pos < _s.Length && IsDigit(_s[_pos])) _pos++;
                }
                if (_pos < _s.Length && (_s[_pos] == 'e' || _s[_pos] == 'E'))
                {
                    _pos++;
                    if (_pos < _s.Length && (_s[_pos] == '+' || _s[_pos] == '-')) _pos++;
                    if (_pos >= _s.Length || !IsDigit(_s[_pos])) return Fail("expected a digit in the exponent");
                    while (_pos < _s.Length && IsDigit(_s[_pos])) _pos++;
                }
                double d;
                const NumberStyles styles = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;
                if (!double.TryParse(_s.Substring(start, _pos - start), styles, CultureInfo.InvariantCulture, out d)
                    || double.IsNaN(d) || double.IsInfinity(d))
                {
                    _pos = start;
                    return Fail("number is out of range");
                }
                value = d;
                return true;
            }
        }
    }
}
