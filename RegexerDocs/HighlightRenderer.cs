using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using RegexerShared;

namespace RegexerDocs
{
    /// <summary>Turns highlight spans into HTML, painting them the way FastColoredTextBox does in the app:
    /// spans are applied in order and the last one to cover a character decides its whole look.</summary>
    internal static class HighlightRenderer
    {
        public static string PatternClass(HighlightStyle style) => style switch
        {
            HighlightStyle.Base => "rx-base",
            HighlightStyle.BaseLight => "rx-base-light",
            HighlightStyle.Escape => "rx-escape",
            HighlightStyle.Separator => "rx-separator",
            HighlightStyle.KeyLetter => "rx-key",
            HighlightStyle.Param => "rx-param",
            HighlightStyle.Regex => "rx-regex",
            _ => throw new ArgumentOutOfRangeException(nameof(style))
        };

        public static string MatchClass(int? captureColorIndex) =>
            captureColorIndex is { } i ? $"rx-cap-{i}" : "rx-match";

        public static string RenderPattern(string text, bool isReplace)
        {
            var spans = PatternHighlighter.Highlight(text, isReplace).Spans
                .Select(s => (s.Index, s.Length, PatternClass(s.Style)));
            return Render(text, spans);
        }

        /// <summary>
        /// Renders an inline pattern from a page. Two additions to plain patterns let templates and fragments be highlighted too:
        /// <list type="bullet">
        /// <item><c>«display=stand-in»</c> is highlighted as <c>stand-in</c> (which must make the pattern valid) and shown as an
        /// italic <c>display</c>, e.g. <c>[[name|m|{«separator=,»}|«quantifier=g»]]</c>.</item>
        /// <item><paramref name="context"/>, a pattern with one <c>…</c> in it, is highlighted with the text in place of the <c>…</c>,
        /// and only the text is shown. For fragments that are only valid inside something else, such as <c>[[##]]</c>.</item>
        /// </list>
        /// Returns null if some <c>[[</c> in the result isn't part of a pattern the highlighter recognised.
        /// </summary>
        public static string? RenderInline(string text, bool isReplace, string? context)
        {
            var placeholders = new List<(int Index, int Length, string Display)>();
            var parsed = new StringBuilder();
            foreach (Match m in Regex.Matches(text, "«(?<display>[^=»]*)=(?<standin>[^»]*)»|(?<plain>[^«]+|«)"))
            {
                if (m.Groups["plain"].Success) { parsed.Append(m.Value); continue; }
                placeholders.Add((parsed.Length, m.Groups["standin"].Length, m.Groups["display"].Value));
                parsed.Append(m.Groups["standin"].Value);
            }
            var shown = parsed.ToString();
            var offset = 0;
            var full = shown;
            if (context != null)
            {
                offset = context.IndexOf('…');
                if (offset < 0) throw new ArgumentException($"The context \"{context}\" has no … in it.");
                full = context[..offset] + shown + context[(offset + 1)..];
            }

            var result = PatternHighlighter.Highlight(full, isReplace);
            var classes = new string?[full.Length];
            var isPattern = new bool[full.Length];
            foreach (var s in result.Spans)
                for (var i = Math.Max(0, s.Index); i < Math.Min(full.Length, s.Index + s.Length); i++)
                {
                    classes[i] = PatternClass(s.Style);
                    if (s.Style is HighlightStyle.Base or HighlightStyle.BaseLight) isPattern[i] = true;
                }
            for (var i = 0; i + 1 < shown.Length; i++)
                if (shown[i] == '[' && shown[i + 1] == '[' && (i == 0 || shown[i - 1] != '\\') && !isPattern[offset + i]) return null;

            var html = new StringBuilder();
            string? open = null;
            var p = 0;
            for (var i = 0; i < shown.Length; i++)
            {
                var cls = classes[offset + i];
                if (cls != open)
                {
                    if (open != null) html.Append("</span>");
                    if (cls != null) html.Append("<span class=\"").Append(cls).Append("\">");
                    open = cls;
                }
                if (p < placeholders.Count && placeholders[p].Index == i)
                {
                    html.Append("<i class=\"rx-ph\">").Append(WebUtility.HtmlEncode(placeholders[p].Display)).Append("</i>");
                    i += Math.Max(placeholders[p].Length, 1) - 1;
                    p++;
                    continue;
                }
                html.Append(WebUtility.HtmlEncode(shown[i].ToString()));
            }
            if (open != null) html.Append("</span>");
            return html.ToString();
        }

        public static string RenderMatches(string text, IEnumerable<MatchSpan> spans) =>
            Render(text, spans.Select(s => (s.Index, s.Length, MatchClass(s.CaptureColorIndex))));

        /// <summary>Renders <paramref name="text"/> (CRLF line endings, as the engine sees it) with LF line endings.</summary>
        public static string Render(string text, IEnumerable<(int Index, int Length, string Class)> spans)
        {
            var classes = new string?[text.Length];
            foreach (var (index, length, cls) in spans)
                for (var i = Math.Max(0, index); i < Math.Min(text.Length, index + length); i++)
                    classes[i] = cls;

            var html = new StringBuilder();
            string? open = null;
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] == '\r') continue;
                // A line break closes the run, so a highlight never paints the empty space after the end of a line.
                var cls = text[i] == '\n' ? null : classes[i];
                if (cls != open)
                {
                    if (open != null) html.Append("</span>");
                    if (cls != null) html.Append("<span class=\"").Append(cls).Append("\">");
                    open = cls;
                }
                html.Append(WebUtility.HtmlEncode(text[i].ToString()));
            }
            if (open != null) html.Append("</span>");
            return html.ToString();
        }
    }
}
