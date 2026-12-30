using System.Text.RegularExpressions;

namespace RegexerShared
{
    public static class PatternText
    {
        //A backslash only has a meaning before or between the two brackets that start a pattern, and at the end of a line
        private static readonly Regex Special = new(@"(\\*)\[(\\*)\[|\\+(?=\r?\n)");

        /// <summary>Makes a Find pattern from text that was selected in a document.</summary>
        /// <param name="before">The text between the start of the line and the selection.</param>
        public static string FromSelection(string before, string text) => Escape(RemoveIndentation(before, text));

        /// <summary>
        /// Removes the first line's indentation from all the lines, because patterns are relative to the match's indentation.
        /// The text stays as it is if it wouldn't match without the indentation.
        /// </summary>
        private static string RemoveIndentation(string before, string text)
        {
            if (!text.Contains("\n") || !string.IsNullOrWhiteSpace(before)) return text;
            var lines = text.Split('\n').ToList();
            var firstLine = before + lines[0];
            var indentation = firstLine.Substring(0, firstLine.Length - firstLine.TrimStart().Length);
            if (indentation.Length == 0 || indentation.Length == firstLine.Length) return text;
            lines[0] = firstLine;
            //The pattern would need the line after the selection to have the same indentation if it ended with a line break
            if (string.IsNullOrWhiteSpace(lines[^1]))
            {
                lines.RemoveAt(lines.Count - 1);
                lines[^1] = lines[^1].TrimEnd('\r');
            }
            //Each line of a match must have the first line's indentation, even if it's blank
            if (!lines.All(l => l.StartsWith(indentation, StringComparison.Ordinal))) return text;
            return string.Join("\n", lines.Select(l => l.Substring(indentation.Length)));
        }

        /// <summary>Makes a Find pattern that matches this text exactly, even if it has [[ in it.</summary>
        public static string Escape(string text) => Special.Replace(text, m =>
        {
            if (!m.Groups[1].Success) return m.Value + m.Value;
            var (before, between) = (m.Groups[1].Value, m.Groups[2].Value);
            return $"{before}{before}{(between.Length == 0 ? @"\" : "")}[{between}{between}[";
        });
    }
}
