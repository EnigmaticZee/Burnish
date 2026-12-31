using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Burnish.Core
{
    /// <summary>
    /// Reads the part of YAML that WinGet's package details use: maps, lists and text. Anything else is
    /// refused rather than guessed at, because these files say what to download and run.
    /// </summary>
    public sealed class Yaml
    {
        static readonly Regex Entry = new Regex(@"^(""(?:[^""\\]|\\.)*""|'(?:[^']|'')*'|[^\s""'#&*!|>%@`\[\]{},?-][^#]*?|-[^\s#][^#]*?):(?:\s+(.*))?$", RegexOptions.CultureInvariant);

        readonly string[] lines;
        int at, depth;

        Yaml(string text) => lines = text.TrimStart('\uFEFF').Split('\n').Select(l => l.TrimEnd('\r')).ToArray();

        /// <summary>A file whose outermost part is a map. Values are text, List&lt;object&gt; or Dictionary&lt;string, object&gt;.</summary>
        public static Dictionary<string, object> Read(string text)
        {
            var reader = new Yaml(text);
            reader.SkipEmpty();
            if (reader.at < reader.lines.Length && reader.lines[reader.at].TrimEnd() == "---") { reader.at++; reader.SkipEmpty(); }
            var map = reader.Block() as Dictionary<string, object>;
            reader.SkipEmpty();
            if (map == null || reader.at < reader.lines.Length) throw reader.Wrong();
            return map;
        }

        InvalidDataException Wrong() => new InvalidDataException($"The package details can't be read (line {Math.Min(at, lines.Length - 1) + 1})");

        void SkipEmpty()
        {
            while (at < lines.Length && (lines[at].Trim().Length == 0 || lines[at].TrimStart()[0] == '#')) at++;
        }

        int Indent()
        {
            string line = lines[at];
            int n = 0;
            while (n < line.Length && line[n] == ' ') n++;
            if (n < line.Length && line[n] == '\t') throw Wrong();
            return n;
        }

        static bool IsItem(string line, int indent) => line[indent] == '-' && (line.Length == indent + 1 || line[indent + 1] == ' ');

        object Block()
        {
            SkipEmpty();
            if (at >= lines.Length || ++depth > 40) throw Wrong();
            int indent = Indent();
            object found = IsItem(lines[at], indent) ? (object)Items(indent) : Map(indent);
            depth--;
            return found;
        }

        List<object> Items(int indent)
        {
            var list = new List<object>();
            for (SkipEmpty(); at < lines.Length && Indent() == indent && IsItem(lines[at], indent); SkipEmpty())
            {
                string rest = lines[at].Substring(indent + 1);
                if (rest.Trim().Length == 0)
                {
                    at++;
                    SkipEmpty();
                    list.Add(at < lines.Length && Indent() > indent ? Block() : "");
                    continue;
                }
                // The dash becomes a space, so what follows it is read like any other block.
                string blanked = new string(' ', indent + 1) + rest, content = rest.TrimStart();
                lines[at] = blanked;
                bool nested = content[0] == '-' && (content.Length == 1 || content[1] == ' ');
                list.Add(nested || Entry.IsMatch(content) ? Block() : Text(content, indent));
            }
            return list;
        }

        Dictionary<string, object> Map(int indent)
        {
            var map = new Dictionary<string, object>();
            for (SkipEmpty(); at < lines.Length && Indent() == indent && !IsItem(lines[at], indent); SkipEmpty())
            {
                var m = Entry.Match(lines[at].Substring(indent));
                if (!m.Success) throw Wrong();
                string key = m.Groups[1].Value, rest = m.Groups[2].Value.Trim();
                if (key[0] == '"') key = Unescape(key.Substring(1, key.Length - 2));
                else if (key[0] == '\'') key = key.Substring(1, key.Length - 2).Replace("''", "'");
                if (map.ContainsKey(key)) throw Wrong(); // two answers to one question
                if (rest.Length > 0 && rest[0] != '#') { map[key] = Text(rest, indent); continue; }
                at++;
                SkipEmpty();
                bool isNested = at < lines.Length && (Indent() > indent || (Indent() == indent && IsItem(lines[at], indent)));
                map[key] = isNested ? Block() : "";
            }
            if (at < lines.Length && Indent() > indent) throw Wrong();
            return map;
        }

        /// <summary>One piece of text that starts on this line and may go on over the next ones.</summary>
        object Text(string first, int parent)
        {
            switch (first[0])
            {
                case '"': case '\'': return Quoted(first);
                case '|': case '>': return Long(first, parent);
                case '[': if (first == "[]") { at++; return new List<object>(); } throw Wrong();
                case '{': if (first == "{}") { at++; return new Dictionary<string, object>(); } throw Wrong();
                case '&': case '*': case '!': case '%': case '@': case '`': throw Wrong();
            }
            var parts = new List<string> { WithoutComment(first) };
            for (at++; at < lines.Length; at++)
            {
                if (lines[at].Trim().Length == 0) { parts.Add(""); continue; }
                if (Indent() <= parent || lines[at].TrimStart()[0] == '#') break;
                parts.Add(WithoutComment(lines[at].Trim()));
            }
            while (parts[parts.Count - 1].Length == 0 && parts.Count > 1) parts.RemoveAt(parts.Count - 1);
            return Fold(parts, false);
        }

        static string WithoutComment(string line)
        {
            int hash = line.IndexOf(" #", StringComparison.Ordinal);
            return (hash < 0 ? line : line.Substring(0, hash)).TrimEnd();
        }

        string Quoted(string first)
        {
            char quote = first[0];
            var parts = new List<string>();
            for (string line = first.Substring(1); ;)
            {
                int end = End(line, quote);
                if (end >= 0)
                {
                    string after = line.Substring(end + 1).Trim();
                    if (after.Length > 0 && after[0] != '#') throw Wrong();
                    parts.Add(line.Substring(0, end));
                    at++;
                    string whole = Fold(parts, quote == '"');
                    return quote == '"' ? Unescape(whole) : whole.Replace("''", "'");
                }
                parts.Add(line.TrimEnd());
                if (++at >= lines.Length) throw Wrong();
                line = lines[at].TrimStart();
            }
        }

        /// <summary>Where the closing quote is, or -1.</summary>
        static int End(string line, char quote)
        {
            for (int i = 0; i < line.Length; i++)
            {
                if (quote == '"' && line[i] == '\\') i++;
                else if (line[i] == quote)
                {
                    if (quote == '\'' && i + 1 < line.Length && line[i + 1] == quote) i++;
                    else return i;
                }
            }
            return -1;
        }

        /// <summary>One line break is a space; each empty line is a real one.</summary>
        static string Fold(List<string> parts, bool escapes)
        {
            var text = new StringBuilder(parts[0]);
            int empty = 0;
            for (int i = 1; i < parts.Count; i++)
            {
                if (parts[i].Length == 0 && i < parts.Count - 1) { empty++; continue; }
                int slashes = 0;
                while (escapes && slashes < text.Length && text[text.Length - 1 - slashes] == '\\') slashes++;
                if (slashes % 2 == 1) text.Length--; // the line goes on as if it had never been broken
                else if (empty == 0) text.Append(' ');
                text.Append('\n', empty).Append(parts[i]);
                empty = 0;
            }
            return text.ToString();
        }

        /// <summary>Text after | keeps its lines; after &gt; they are joined.</summary>
        string Long(string first, int parent)
        {
            if (!Regex.IsMatch(first, @"^[|>][+-]?(\s+#.*)?$", RegexOptions.CultureInvariant)) throw Wrong();
            var parts = new List<string>();
            int own = -1;
            for (at++; at < lines.Length; at++)
            {
                if (lines[at].Trim().Length == 0) { parts.Add(""); continue; }
                int indent = Indent();
                if (indent <= parent || (own >= 0 && indent < own)) break;
                if (own < 0) own = indent;
                parts.Add(lines[at].Substring(own));
            }
            while (parts.Count > 0 && parts[parts.Count - 1].Length == 0) parts.RemoveAt(parts.Count - 1);
            return parts.Count == 0 ? "" : first[0] == '|' ? string.Join("\n", parts) : Fold(parts, false);
        }

        string Unescape(string s)
        {
            if (s.IndexOf('\\') < 0) return s;
            var text = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] != '\\') { text.Append(s[i]); continue; }
                if (++i >= s.Length) throw Wrong();
                int digits = s[i] == 'x' ? 2 : s[i] == 'u' ? 4 : s[i] == 'U' ? 8 : 0;
                if (digits > 0)
                {
                    if (i + digits >= s.Length || !uint.TryParse(s.Substring(i + 1, digits), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint code) || code > 0x10FFFF) throw Wrong();
                    if (code >= 0xD800 && code <= 0xDFFF) text.Append((char)code); // half of a pair; the other half follows
                    else text.Append(char.ConvertFromUtf32((int)code));
                    i += digits;
                    continue;
                }
                const string Letters = "0abtnvfre\"/\\ N_LP\t", Meanings = "\0\a\b\t\n\v\f\r\u001b\"/\\ \u0085\u00a0\u2028\u2029\t";
                int which = Letters.IndexOf(s[i]);
                if (which < 0) throw Wrong();
                text.Append(Meanings[which]);
            }
            return text.ToString();
        }
    }
}
