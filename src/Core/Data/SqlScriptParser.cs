using System;
using System.Collections.Generic;
using System.Text;

namespace FaxTracker.Core.Data
{
    /// <summary>
    /// Splits a MariaDB/MySQL script into executable statements, supporting
    /// DELIMITER directives, line comments (-- and #), block comments (/* */),
    /// and single/double-quoted string literals with backslash escapes.
    /// </summary>
    public static class SqlScriptParser
    {
        public static IReadOnlyList<string> SplitStatements(string script)
        {
            if (script == null)
                throw new ArgumentNullException(nameof(script));

            var statements = new List<string>();
            var current = new StringBuilder();
            var delimiter = ";";
            var inSingleQuote = false;
            var inDoubleQuote = false;
            var inBacktick = false;
            var inBlockComment = false;
            var atLineStart = true;

            for (var i = 0; i < script.Length; i++)
            {
                var ch = script[i];
                var next = i + 1 < script.Length ? script[i + 1] : '\0';

                if (inBlockComment)
                {
                    if (ch == '*' && next == '/')
                    {
                        inBlockComment = false;
                        i++;
                    }
                    continue;
                }

                if (inSingleQuote)
                {
                    current.Append(ch);
                    if (ch == '\\' && i + 1 < script.Length)
                    {
                        current.Append(next);
                        i++;
                    }
                    else if (ch == '\'')
                    {
                        if (next == '\'')
                        {
                            current.Append(next);
                            i++;
                        }
                        else
                        {
                            inSingleQuote = false;
                        }
                    }
                    atLineStart = false;
                    continue;
                }

                if (inDoubleQuote)
                {
                    current.Append(ch);
                    if (ch == '\\' && i + 1 < script.Length)
                    {
                        current.Append(next);
                        i++;
                    }
                    else if (ch == '"')
                    {
                        if (next == '"')
                        {
                            current.Append(next);
                            i++;
                        }
                        else
                        {
                            inDoubleQuote = false;
                        }
                    }
                    atLineStart = false;
                    continue;
                }

                if (inBacktick)
                {
                    current.Append(ch);
                    if (ch == '`')
                    {
                        if (next == '`')
                        {
                            current.Append(next);
                            i++;
                        }
                        else
                        {
                            inBacktick = false;
                        }
                    }
                    atLineStart = false;
                    continue;
                }

                // Handle DELIMITER directive at the start of a line (outside quotes/comments).
                if (atLineStart && TryConsumeDelimiterDirective(script, ref i, out var newDelimiter))
                {
                    Flush(current, statements);
                    delimiter = newDelimiter;
                    atLineStart = true;
                    continue;
                }

                // Line comments: "-- " / "--\t" / "--\r" / "--\n" / "--EOF" or "#"
                if (ch == '#' || (ch == '-' && next == '-' && (i + 2 >= script.Length || char.IsWhiteSpace(script[i + 2]))))
                {
                    while (i < script.Length && script[i] != '\n')
                        i++;
                    atLineStart = true;
                    continue;
                }

                // Block comment: /* ... */ (skip optimizer hints? /*! ... */ should be preserved)
                if (ch == '/' && next == '*' && !(i + 2 < script.Length && script[i + 2] == '!'))
                {
                    inBlockComment = true;
                    i++;
                    continue;
                }

                // Check for delimiter match before appending.
                if (StartsWithAt(script, i, delimiter))
                {
                    Flush(current, statements);
                    i += delimiter.Length - 1;
                    atLineStart = false;
                    continue;
                }

                if (ch == '\'')
                    inSingleQuote = true;
                else if (ch == '"')
                    inDoubleQuote = true;
                else if (ch == '`')
                    inBacktick = true;

                current.Append(ch);
                atLineStart = ch == '\n' || (atLineStart && (ch == ' ' || ch == '\t' || ch == '\r'));
            }

            Flush(current, statements);
            return statements;
        }

        private static bool TryConsumeDelimiterDirective(string script, ref int index, out string newDelimiter)
        {
            newDelimiter = ";";
            const string keyword = "DELIMITER";
            var pos = index;
            while (pos < script.Length && (script[pos] == ' ' || script[pos] == '\t'))
                pos++;

            if (pos + keyword.Length > script.Length)
                return false;

            if (!string.Equals(script.Substring(pos, keyword.Length), keyword, StringComparison.OrdinalIgnoreCase))
                return false;

            var afterKeyword = pos + keyword.Length;
            if (afterKeyword >= script.Length || (script[afterKeyword] != ' ' && script[afterKeyword] != '\t'))
                return false;

            var lineEnd = script.IndexOf('\n', afterKeyword);
            var rawLine = lineEnd < 0
                ? script.Substring(afterKeyword)
                : script.Substring(afterKeyword, lineEnd - afterKeyword);

            var trimmed = rawLine.Trim();
            if (trimmed.Length == 0)
                return false;

            newDelimiter = trimmed;
            index = lineEnd < 0 ? script.Length - 1 : lineEnd;
            return true;
        }

        private static bool StartsWithAt(string text, int index, string value)
        {
            if (value.Length == 0 || index + value.Length > text.Length)
                return false;

            for (var j = 0; j < value.Length; j++)
            {
                if (text[index + j] != value[j])
                    return false;
            }

            return true;
        }

        private static void Flush(StringBuilder current, List<string> statements)
        {
            var sql = current.ToString().Trim();
            current.Clear();
            if (sql.Length > 0)
                statements.Add(sql);
        }
    }
}
