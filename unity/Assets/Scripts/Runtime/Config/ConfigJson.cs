// Pure C#. No UnityEngine. Compiled by Unity and by the dotnet config tests.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SurgSim.Config
{
    /// <summary>A config file is wrong. The message names the file and what to fix.</summary>
    public sealed class ConfigException : Exception
    {
        public ConfigException(string message) : base(message) { }
    }

    /// <summary>JSON object that also remembers its keys in file order.</summary>
    public sealed class ConfigJsonObject : Dictionary<string, object>
    {
        readonly List<string> _order = new List<string>();

        /// <summary>Keys in the order they appear in the file.</summary>
        public IReadOnlyList<string> KeyOrder => _order;

        internal void AddInOrder(string key, object value)
        {
            Add(key, value);
            _order.Add(key);
        }
    }

    /// <summary>
    /// Small strict JSON reader for config files. JsonUtility cannot read objects with dynamic keys
    /// and cannot tell a missing number from 0, so config files use this instead.
    /// Objects come back as ConfigJsonObject (an IDictionary&lt;string, object&gt;), arrays as
    /// List&lt;object&gt;, numbers as double, plus string, bool and null.
    /// Rejects malformed JSON, trailing content and duplicate keys, with line and column.
    /// No comments, no trailing commas.
    /// </summary>
    public static class ConfigJson
    {
        const int MaxDepth = 64;

        public static object Parse(string json)
        {
            if (json == null) throw new ConfigException("JSON text is null");
            var p = new Parser(json);
            p.SkipWs();
            object value = p.ReadValue(0);
            p.SkipWs();
            if (!p.AtEnd) throw p.Error("unexpected content after the JSON value");
            return value;
        }

        sealed class Parser
        {
            readonly string _s;
            int _i;

            public Parser(string s)
            {
                _s = s;
                // Tolerate a UTF-8 byte order mark at the start.
                if (_s.Length > 0 && _s[0] == '﻿') _i = 1;
            }

            public bool AtEnd => _i >= _s.Length;

            public ConfigException Error(string what)
            {
                int line = 1, col = 1;
                for (int k = 0; k < _i && k < _s.Length; k++)
                {
                    if (_s[k] == '\n') { line++; col = 1; }
                    else col++;
                }
                return new ConfigException("malformed JSON at line " + line + " col " + col + ": " + what);
            }

            public void SkipWs()
            {
                while (_i < _s.Length)
                {
                    char c = _s[_i];
                    if (c == ' ' || c == '\t' || c == '\n' || c == '\r') _i++;
                    else break;
                }
            }

            public object ReadValue(int depth)
            {
                if (depth > MaxDepth) throw Error("nested deeper than " + MaxDepth + " levels");
                if (AtEnd) throw Error("unexpected end of text, expected a value");
                char c = _s[_i];
                switch (c)
                {
                    case '{': return ReadObject(depth);
                    case '[': return ReadArray(depth);
                    case '"': return ReadString();
                    case 't': ReadWord("true"); return true;
                    case 'f': ReadWord("false"); return false;
                    case 'n': ReadWord("null"); return null;
                }
                if (c == '-' || (c >= '0' && c <= '9')) return ReadNumber();
                throw Error("unexpected character '" + c + "'");
            }

            void ReadWord(string word)
            {
                if (string.CompareOrdinal(_s, _i, word, 0, word.Length) != 0) throw Error("expected '" + word + "'");
                _i += word.Length;
            }

            ConfigJsonObject ReadObject(int depth)
            {
                var obj = new ConfigJsonObject();
                _i++; // {
                SkipWs();
                if (!AtEnd && _s[_i] == '}') { _i++; return obj; }
                while (true)
                {
                    SkipWs();
                    if (AtEnd || _s[_i] != '"') throw Error("expected a key in double quotes");
                    int keyPos = _i;
                    string key = ReadString();
                    if (obj.ContainsKey(key)) { _i = keyPos; throw Error("duplicate key '" + key + "'"); }
                    SkipWs();
                    if (AtEnd || _s[_i] != ':') throw Error("expected ':' after key '" + key + "'");
                    _i++;
                    SkipWs();
                    obj.AddInOrder(key, ReadValue(depth + 1));
                    SkipWs();
                    if (AtEnd) throw Error("unexpected end of text inside an object");
                    char c = _s[_i];
                    if (c == ',') { _i++; continue; }
                    if (c == '}') { _i++; return obj; }
                    throw Error("expected ',' or '}' in an object");
                }
            }

            List<object> ReadArray(int depth)
            {
                var list = new List<object>();
                _i++; // [
                SkipWs();
                if (!AtEnd && _s[_i] == ']') { _i++; return list; }
                while (true)
                {
                    SkipWs();
                    list.Add(ReadValue(depth + 1));
                    SkipWs();
                    if (AtEnd) throw Error("unexpected end of text inside an array");
                    char c = _s[_i];
                    if (c == ',') { _i++; continue; }
                    if (c == ']') { _i++; return list; }
                    throw Error("expected ',' or ']' in an array");
                }
            }

            string ReadString()
            {
                _i++; // opening quote
                var sb = new StringBuilder();
                while (true)
                {
                    if (AtEnd) throw Error("unterminated string");
                    char c = _s[_i];
                    if (c == '"') { _i++; return sb.ToString(); }
                    if (c < 0x20) throw Error("control character inside a string");
                    if (c != '\\') { sb.Append(c); _i++; continue; }
                    _i++;
                    if (AtEnd) throw Error("unterminated escape in a string");
                    char e = _s[_i];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (_i + 4 >= _s.Length) throw Error("short \\u escape");
                            int code = 0;
                            for (int k = 1; k <= 4; k++)
                            {
                                int h = Hex(_s[_i + k]);
                                if (h < 0) { _i += k; throw Error("bad hex digit in \\u escape"); }
                                code = code * 16 + h;
                            }
                            sb.Append((char)code);
                            _i += 4;
                            break;
                        default:
                            throw Error("unknown escape '\\" + e + "'");
                    }
                    _i++;
                }
            }

            static int Hex(char c)
            {
                if (c >= '0' && c <= '9') return c - '0';
                if (c >= 'a' && c <= 'f') return c - 'a' + 10;
                if (c >= 'A' && c <= 'F') return c - 'A' + 10;
                return -1;
            }

            double ReadNumber()
            {
                int start = _i;
                if (_s[_i] == '-') _i++;
                if (AtEnd || !IsDigit(_s[_i])) throw Error("expected a digit");
                if (_s[_i] == '0') _i++;
                else while (!AtEnd && IsDigit(_s[_i])) _i++;
                if (!AtEnd && IsDigit(_s[_i])) throw Error("leading zero in a number");
                if (!AtEnd && _s[_i] == '.')
                {
                    _i++;
                    if (AtEnd || !IsDigit(_s[_i])) throw Error("expected a digit after '.'");
                    while (!AtEnd && IsDigit(_s[_i])) _i++;
                }
                if (!AtEnd && (_s[_i] == 'e' || _s[_i] == 'E'))
                {
                    _i++;
                    if (!AtEnd && (_s[_i] == '+' || _s[_i] == '-')) _i++;
                    if (AtEnd || !IsDigit(_s[_i])) throw Error("expected a digit in the exponent");
                    while (!AtEnd && IsDigit(_s[_i])) _i++;
                }
                string text = _s.Substring(start, _i - start);
                double d = double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
                if (double.IsInfinity(d) || double.IsNaN(d)) { _i = start; throw Error("number out of range: " + text); }
                return d;
            }

            static bool IsDigit(char c) { return c >= '0' && c <= '9'; }
        }
    }
}
