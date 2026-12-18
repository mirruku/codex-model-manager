using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace CodexModelManager.Backend
{
    /// <summary>
    /// Small, comment-preserving TOML editor for the keys this app owns.
    /// Everything outside those keys is left as it was.
    /// </summary>
    internal static class TomlPatch
    {
        private sealed class TomlDoc
        {
            public List<string> Lines { get; set; }
            public string Eol { get; set; }
            public bool TrailingNewline { get; set; }
        }

        private sealed class Statement
        {
            public int Start { get; set; }
            public int End { get; set; }
            public string Key { get; set; }
        }

        private sealed class TableHeader
        {
            public int Line { get; set; }
            public List<string> Path { get; set; }
            public bool Array { get; set; }
        }

        private sealed class Edit
        {
            public int Start { get; set; }
            public int End { get; set; }
            public List<string> Lines { get; set; }
        }

        private static TomlDoc ParseDoc(string text)
        {
            var eol = text.Contains("\r\n") ? "\r\n" : "\n";
            var normalized = text.Replace("\r\n", "\n").Replace("\r", "\n");
            if (normalized.Length == 0)
            {
                return new TomlDoc { Lines = new List<string>(), Eol = eol, TrailingNewline = false };
            }
            var trailing = normalized.EndsWith("\n");
            var lines = normalized.Split('\n').ToList();
            if (trailing && lines.Count > 0) lines.RemoveAt(lines.Count - 1);
            return new TomlDoc { Lines = lines, Eol = eol, TrailingNewline = trailing };
        }

        private static string WriteDoc(TomlDoc doc)
        {
            var body = string.Join(doc.Eol, doc.Lines);
            return doc.TrailingNewline ? body + doc.Eol : body;
        }

        public static string SerializeValue(object value)
        {
            if (value is string text) return JsonConvert.SerializeObject(text);
            if (value is bool flag) return flag ? "true" : "false";
            if (value is long longValue) return longValue.ToString(CultureInfo.InvariantCulture);
            if (value is int intValue) return intValue.ToString(CultureInfo.InvariantCulture);
            throw new ManagerException("不支持的 TOML 值类型");
        }

        private static char At(string text, int index)
        {
            return index >= 0 && index < text.Length ? text[index] : '\0';
        }

        private static string StripComment(string line)
        {
            char? quote = null;
            for (var i = 0; i < line.Length; i++)
            {
                var character = line[i];
                if (quote == '"')
                {
                    if (character == '\\') i++;
                    else if (character == '"') quote = null;
                }
                else if (quote == '\'')
                {
                    if (character == '\'') quote = null;
                }
                else if (character == '"' || character == '\'')
                {
                    quote = character;
                }
                else if (character == '#')
                {
                    return line.Substring(0, i);
                }
            }
            return line;
        }

        private static int FindEquals(string line)
        {
            char? quote = null;
            for (var i = 0; i < line.Length; i++)
            {
                var character = line[i];
                if (quote == '"')
                {
                    if (character == '\\') i++;
                    else if (character == '"') quote = null;
                }
                else if (quote == '\'')
                {
                    if (character == '\'') quote = null;
                }
                else if (character == '"' || character == '\'')
                {
                    quote = character;
                }
                else if (character == '=')
                {
                    return i;
                }
            }
            return -1;
        }

        private static int ValueEnd(List<string> lines, int startLine, int startColumn)
        {
            var depth = 0;
            var mode = "normal";
            for (var lineIndex = startLine; lineIndex < lines.Count; lineIndex++)
            {
                var line = lines[lineIndex] ?? "";
                var from = lineIndex == startLine ? startColumn : 0;
                for (var i = from; i < line.Length; i++)
                {
                    var character = line[i];
                    if (mode == "multibasic")
                    {
                        if (character == '\\')
                        {
                            i++;
                        }
                        else if (character == '"' && At(line, i + 1) == '"' && At(line, i + 2) == '"')
                        {
                            mode = "normal";
                            i += 2;
                        }
                        continue;
                    }
                    if (mode == "multiliteral")
                    {
                        if (character == '\'' && At(line, i + 1) == '\'' && At(line, i + 2) == '\'')
                        {
                            mode = "normal";
                            i += 2;
                        }
                        continue;
                    }
                    if (mode == "basic")
                    {
                        if (character == '\\') i++;
                        else if (character == '"') mode = "normal";
                        continue;
                    }
                    if (mode == "literal")
                    {
                        if (character == '\'') mode = "normal";
                        continue;
                    }
                    if (character == '#') break;
                    if (character == '"')
                    {
                        if (At(line, i + 1) == '"' && At(line, i + 2) == '"')
                        {
                            mode = "multibasic";
                            i += 2;
                        }
                        else
                        {
                            mode = "basic";
                        }
                    }
                    else if (character == '\'')
                    {
                        if (At(line, i + 1) == '\'' && At(line, i + 2) == '\'')
                        {
                            mode = "multiliteral";
                            i += 2;
                        }
                        else
                        {
                            mode = "literal";
                        }
                    }
                    else if (character == '[' || character == '{')
                    {
                        depth++;
                    }
                    else if (character == ']' || character == '}')
                    {
                        depth--;
                    }
                }
                if (mode == "normal" && depth <= 0) return lineIndex;
                if (lineIndex > startLine && (mode == "basic" || mode == "literal")) return lineIndex;
            }
            return lines.Count - 1;
        }

        private static List<string> ParseDottedKey(string raw)
        {
            var parts = new List<string>();
            var i = 0;
            while (i < raw.Length)
            {
                while (i < raw.Length && (raw[i] == ' ' || raw[i] == '\t')) i++;
                if (i >= raw.Length) break;
                var first = raw[i];
                if (first == '"' || first == '\'')
                {
                    var value = new System.Text.StringBuilder();
                    i++;
                    while (i < raw.Length)
                    {
                        var character = raw[i];
                        if (first == '"' && character == '\\')
                        {
                            i++;
                            var next = At(raw, i);
                            if (next == 'n') value.Append('\n');
                            else if (next == 't') value.Append('\t');
                            else if (next == 'r') value.Append('\r');
                            else if (next != '\0') value.Append(next);
                        }
                        else if (character == first)
                        {
                            i++;
                            break;
                        }
                        else
                        {
                            value.Append(character);
                        }
                        i++;
                    }
                    parts.Add(value.ToString());
                }
                else
                {
                    var value = new System.Text.StringBuilder();
                    while (i < raw.Length && raw[i] != '.' && !char.IsWhiteSpace(raw[i]))
                    {
                        value.Append(raw[i]);
                        i++;
                    }
                    if (value.Length == 0) return null;
                    parts.Add(value.ToString());
                }
                while (i < raw.Length && (raw[i] == ' ' || raw[i] == '\t')) i++;
                if (i < raw.Length && raw[i] == '.')
                {
                    i++;
                    continue;
                }
                if (i < raw.Length) return null;
            }
            return parts;
        }

        private static TableHeader ParseHeader(string line)
        {
            var trimmed = line.Trim();
            if (!trimmed.StartsWith("[")) return null;
            var isArray = trimmed.StartsWith("[[");
            var openLength = isArray ? 2 : 1;
            char? quote = null;
            var closeAt = -1;
            for (var i = openLength; i < trimmed.Length; i++)
            {
                var character = trimmed[i];
                if (quote == '"')
                {
                    if (character == '\\') i++;
                    else if (character == '"') quote = null;
                }
                else if (quote == '\'')
                {
                    if (character == '\'') quote = null;
                }
                else if (character == '"' || character == '\'')
                {
                    quote = character;
                }
                else if (isArray ? character == ']' && At(trimmed, i + 1) == ']' : character == ']')
                {
                    closeAt = i;
                    break;
                }
            }
            if (closeAt < 0) return null;
            var rawPath = trimmed.Substring(openLength, closeAt - openLength);
            var path = ParseDottedKey(rawPath);
            return path == null ? null : new TableHeader { Path = path, Array = isArray };
        }

        private static List<TableHeader> CollectHeaders(List<string> lines)
        {
            var headers = new List<TableHeader>();
            var i = 0;
            while (i < lines.Count)
            {
                var line = lines[i] ?? "";
                var trimmed = line.Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith("#"))
                {
                    i++;
                    continue;
                }
                if (trimmed.StartsWith("["))
                {
                    var header = ParseHeader(line);
                    if (header != null)
                    {
                        header.Line = i;
                        headers.Add(header);
                        i++;
                        continue;
                    }
                }
                var equals = FindEquals(line);
                if (equals < 0)
                {
                    i++;
                    continue;
                }
                i = ValueEnd(lines, i, equals + 1) + 1;
            }
            return headers;
        }

        private static List<Statement> CollectStatements(List<string> lines, int start, int end)
        {
            var statements = new List<Statement>();
            var i = start;
            while (i < end)
            {
                var line = lines[i] ?? "";
                var trimmed = line.Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith("#"))
                {
                    i++;
                    continue;
                }
                var equals = FindEquals(line);
                if (equals < 0)
                {
                    i++;
                    continue;
                }
                var keyPath = ParseDottedKey(StripComment(line.Substring(0, equals)).Trim());
                var statementEnd = ValueEnd(lines, i, equals + 1);
                if (keyPath != null && keyPath.Count == 1)
                {
                    statements.Add(new Statement { Start = i, End = statementEnd, Key = keyPath[0] });
                }
                i = statementEnd + 1;
            }
            return statements;
        }

        private static void UpdateScope(
            TomlDoc doc,
            int scopeStart,
            int scopeEnd,
            Dictionary<string, object> updates,
            IEnumerable<string> removals,
            int? insertionHint)
        {
            var statements = CollectStatements(doc.Lines, scopeStart, scopeEnd);
            var removalsSet = new HashSet<string>(removals);
            var replaceKeys = new HashSet<string>();
            var edits = new List<Edit>();

            foreach (var statement in statements)
            {
                if (updates.ContainsKey(statement.Key))
                {
                    replaceKeys.Add(statement.Key);
                    edits.Add(new Edit
                    {
                        Start = statement.Start,
                        End = statement.End,
                        Lines = new List<string>
                        {
                            statement.Key + " = " + SerializeValue(updates[statement.Key]),
                        },
                    });
                }
                else if (removalsSet.Contains(statement.Key))
                {
                    edits.Add(new Edit
                    {
                        Start = statement.Start,
                        End = statement.End,
                        Lines = new List<string>(),
                    });
                }
            }

            var shift = 0;
            if (insertionHint.HasValue)
            {
                foreach (var edit in edits)
                {
                    if (edit.Start < insertionHint.Value)
                    {
                        shift += edit.Lines.Count - (edit.End - edit.Start + 1);
                    }
                }
            }

            foreach (var edit in edits.OrderByDescending(item => item.Start))
            {
                doc.Lines.RemoveRange(edit.Start, edit.End - edit.Start + 1);
                doc.Lines.InsertRange(edit.Start, edit.Lines);
            }

            var missing = updates.Where(entry => !replaceKeys.Contains(entry.Key)).ToList();
            if (missing.Count == 0) return;
            var newLines = missing.Select(entry => entry.Key + " = " + SerializeValue(entry.Value)).ToList();
            var at = insertionHint.HasValue ? insertionHint.Value + shift : scopeEnd;
            doc.Lines.InsertRange(at, newLines);
        }

        public static string PatchTopLevel(
            string text,
            IDictionary<string, object> updates,
            IEnumerable<string> removals = null)
        {
            removals = removals ?? Enumerable.Empty<string>();
            if (updates.Count == 0 && !removals.Any()) return text;
            var doc = ParseDoc(text);
            var headers = CollectHeaders(doc.Lines);
            var firstHeader = headers.Count > 0 ? headers[0].Line : doc.Lines.Count;
            var statements = CollectStatements(doc.Lines, 0, firstHeader);
            var insertionHint = statements.Count > 0
                ? statements[statements.Count - 1].End + 1
                : firstHeader;

            var knownKeys = new HashSet<string>(statements.Select(statement => statement.Key));
            var existingUpdates = new Dictionary<string, object>();
            var missingEntries = new List<KeyValuePair<string, object>>();
            foreach (var entry in updates)
            {
                if (knownKeys.Contains(entry.Key)) existingUpdates[entry.Key] = entry.Value;
                else missingEntries.Add(entry);
            }
            var existingRemovals = removals.Where(key => knownKeys.Contains(key)).ToList();
            var linesBefore = doc.Lines.Count;
            UpdateScope(doc, 0, firstHeader, existingUpdates, existingRemovals, null);
            var lineDelta = doc.Lines.Count - linesBefore;
            var at = insertionHint + lineDelta;
            if (missingEntries.Count > 0)
            {
                var block = missingEntries
                    .Select(entry => entry.Key + " = " + SerializeValue(entry.Value))
                    .ToList();
                if (at < doc.Lines.Count && doc.Lines[at].Trim().StartsWith("[")) block.Add("");
                doc.Lines.InsertRange(at, block);
            }
            return WriteDoc(doc);
        }

        private static bool HeaderMatches(TableHeader header, IList<string> path)
        {
            if (header.Array || header.Path.Count != path.Count) return false;
            for (var i = 0; i < path.Count; i++)
            {
                if (!string.Equals(header.Path[i], path[i], StringComparison.Ordinal)) return false;
            }
            return true;
        }

        private static string FormatKey(string key)
        {
            return Regex.IsMatch(key, "^[A-Za-z0-9_-]+$") ? key : JsonConvert.SerializeObject(key);
        }

        public static string PatchTable(
            string text,
            IList<string> tablePath,
            Dictionary<string, object> updates,
            IEnumerable<string> removals = null)
        {
            removals = removals ?? Enumerable.Empty<string>();
            if (updates.Count == 0 && !removals.Any()) return text;
            var doc = ParseDoc(text);
            var headers = CollectHeaders(doc.Lines);
            var index = headers.FindIndex(header => HeaderMatches(header, tablePath));
            if (index < 0)
            {
                if (updates.Count == 0) return text;
                if (doc.Lines.Count > 0 && doc.Lines[doc.Lines.Count - 1].Trim().Length != 0)
                {
                    doc.Lines.Add("");
                }
                doc.Lines.Add("[" + string.Join(".", tablePath.Select(FormatKey)) + "]");
                foreach (var entry in updates)
                {
                    doc.Lines.Add(entry.Key + " = " + SerializeValue(entry.Value));
                }
                return WriteDoc(doc);
            }

            var header = headers[index];
            var nextHeader = index + 1 < headers.Count ? headers[index + 1] : null;
            var scopeStart = header.Line + 1;
            var scopeEnd = nextHeader != null ? nextHeader.Line : doc.Lines.Count;
            var statements = CollectStatements(doc.Lines, scopeStart, scopeEnd);
            var insertionHint = scopeEnd;
            for (var i = scopeEnd - 1; i >= scopeStart; i--)
            {
                if ((doc.Lines[i] ?? "").Trim().Length != 0)
                {
                    insertionHint = i + 1;
                    break;
                }
            }
            UpdateScope(doc, scopeStart, scopeEnd, updates, removals, insertionHint);
            return WriteDoc(doc);
        }
    }
}
