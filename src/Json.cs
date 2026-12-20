// CleanC Json.cs -- small JSON reader/writer (no external deps).
// Objects -> Dictionary<string, object>, arrays -> List<object>, numbers -> double,
// strings -> string, booleans -> bool, null -> null.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace CleanC
{
    public static class Json
    {
        public static object Parse(string text)
        {
            if (text == null) return null;
            int i = 0;
            // skip BOM
            if (text.Length > 0 && text[0] == '\uFEFF') i = 1;
            SkipWs(text, ref i);
            if (i >= text.Length) return null;
            return ParseValue(text, ref i);
        }

        public static object ParseFile(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                string raw = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrEmpty(raw)) return null;
                return Parse(raw);
            }
            catch { return null; }
        }

        private static void SkipWs(string s, ref int i)
        {
            while (i < s.Length)
            {
                char c = s[i];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n') { i++; continue; }
                break;
            }
        }

        private static object ParseValue(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i >= s.Length) return null;
            char c = s[i];
            if (c == '{') return ParseObject(s, ref i);
            if (c == '[') return ParseArray(s, ref i);
            if (c == '"') return ParseString(s, ref i);
            if (c == 't') { Expect(s, ref i, "true"); return true; }
            if (c == 'f') { Expect(s, ref i, "false"); return false; }
            if (c == 'n') { Expect(s, ref i, "null"); return null; }
            return ParseNumber(s, ref i);
        }

        private static void Expect(string s, ref int i, string word)
        {
            if (i + word.Length <= s.Length && string.CompareOrdinal(s, i, word, 0, word.Length) == 0) { i += word.Length; return; }
            throw new FormatException("bad json literal at " + i);
        }

        private static Dictionary<string, object> ParseObject(string s, ref int i)
        {
            var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            i++; // {
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) throw new FormatException("unexpected end");
                if (s[i] == '}') { i++; return d; }
                if (s[i] == ',') { i++; continue; }
                if (s[i] != '"') throw new FormatException("expected key at " + i);
                string key = ParseString(s, ref i);
                SkipWs(s, ref i);
                if (i >= s.Length || s[i] != ':') throw new FormatException("expected : at " + i);
                i++;
                object v = ParseValue(s, ref i);
                d[key] = v;
            }
        }

        private static List<object> ParseArray(string s, ref int i)
        {
            var a = new List<object>();
            i++; // [
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) throw new FormatException("unexpected end");
                if (s[i] == ']') { i++; return a; }
                if (s[i] == ',') { i++; continue; }
                a.Add(ParseValue(s, ref i));
            }
        }

        private static string ParseString(string s, ref int i)
        {
            var sb = new StringBuilder();
            i++; // opening quote
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) break;
                char e = s[i++];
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
                        if (i + 4 <= s.Length)
                        {
                            sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16));
                            i += 4;
                        }
                        break;
                    default: sb.Append(e); break;
                }
            }
            throw new FormatException("unterminated string");
        }

        private static object ParseNumber(string s, ref int i)
        {
            int start = i;
            while (i < s.Length)
            {
                char c = s[i];
                if ((c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E') i++;
                else break;
            }
            string tok = s.Substring(start, i - start);
            double d;
            if (!double.TryParse(tok, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) throw new FormatException("bad number " + tok);
            return d;
        }

        // ---------------------------------------------------------------- helpers

        public static Dictionary<string, object> Obj(object o) { return o as Dictionary<string, object>; }

        public static string Str(object o, string key, string def)
        {
            var d = o as Dictionary<string, object>;
            if (d == null) return def;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return def;
            if (v is string) return (string)v;
            if (v is bool) return ((bool)v) ? "True" : "False";
            if (v is double) return ((double)v).ToString(CultureInfo.InvariantCulture);
            return def;
        }

        public static bool HasKey(object o, string key)
        {
            var d = o as Dictionary<string, object>;
            return d != null && d.ContainsKey(key);
        }

        /// <summary>PowerShell -eq $true semantics: only a real JSON boolean true (or string "true") passes.</summary>
        public static bool IsTrue(object o, string key)
        {
            var d = o as Dictionary<string, object>;
            if (d == null) return false;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return false;
            if (v is bool) return (bool)v;
            if (v is string) return string.Equals((string)v, "true", StringComparison.OrdinalIgnoreCase);
            return false;
        }

        public static bool IsFalse(object o, string key)
        {
            var d = o as Dictionary<string, object>;
            if (d == null) return false;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return false;
            if (v is bool) return !(bool)v;
            return false;
        }

        public static double Num(object o, string key, double def)
        {
            var d = o as Dictionary<string, object>;
            if (d == null) return def;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return def;
            if (v is double) return (double)v;
            if (v is string)
            {
                double r;
                if (double.TryParse((string)v, NumberStyles.Float, CultureInfo.InvariantCulture, out r)) return r;
            }
            if (v is bool) return ((bool)v) ? 1 : 0;
            return def;
        }

        public static bool IsTruthyValue(object v)
        {
            if (v == null) return false;
            if (v is bool) return (bool)v;
            if (v is string) return ((string)v).Length > 0;
            if (v is double) return (double)v != 0;
            return true;
        }

        public static List<object> Arr(object o, string key)
        {
            var d = o as Dictionary<string, object>;
            if (d == null) return new List<object>();
            object v;
            if (!d.TryGetValue(key, out v)) return new List<object>();
            var l = v as List<object>;
            if (l != null) return l;
            if (v == null) return new List<object>();
            var one = new List<object>();
            one.Add(v);
            return one;
        }

        /// <summary>Array-or-single value as list of strings.</summary>
        public static List<string> StrList(object o, string key)
        {
            var res = new List<string>();
            foreach (object x in Arr(o, key)) { if (x != null) res.Add(ToStr(x)); }
            return res;
        }

        public static string ToStr(object v)
        {
            if (v == null) return "";
            if (v is string) return (string)v;
            if (v is bool) return ((bool)v) ? "True" : "False";
            if (v is double) return ((double)v).ToString(CultureInfo.InvariantCulture);
            return v.ToString();
        }

        // ---------------------------------------------------------------- writer

        public static string Quote(string s) { return "\"" + Escape(s == null ? "" : s) + "\""; }

        public static string Escape(string s)
        {
            if (s == null) return "";
            var sb = new StringBuilder(s.Length + 8);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        public static void WriteValue(StringBuilder sb, object v)
        {
            if (v == null) { sb.Append("null"); return; }
            if (v is string) { sb.Append('"').Append(Escape((string)v)).Append('"'); return; }
            if (v is bool) { sb.Append(((bool)v) ? "true" : "false"); return; }
            if (v is int) { sb.Append(((int)v).ToString(CultureInfo.InvariantCulture)); return; }
            if (v is long) { sb.Append(((long)v).ToString(CultureInfo.InvariantCulture)); return; }
            if (v is double) { sb.Append(((double)v).ToString("R", CultureInfo.InvariantCulture)); return; }
            var d = v as Dictionary<string, object>;
            if (d != null)
            {
                sb.Append('{');
                bool first = true;
                foreach (var kv in d)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append('"').Append(Escape(kv.Key)).Append("\":");
                    WriteValue(sb, kv.Value);
                }
                sb.Append('}');
                return;
            }
            var e = v as System.Collections.IEnumerable;
            if (e != null)
            {
                sb.Append('[');
                bool first = true;
                foreach (object x in e)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    WriteValue(sb, x);
                }
                sb.Append(']');
                return;
            }
            sb.Append('"').Append(Escape(v.ToString())).Append('"');
        }

        public static string Dumps(object v)
        {
            var sb = new StringBuilder();
            WriteValue(sb, v);
            return sb.ToString();
        }
    }
}
