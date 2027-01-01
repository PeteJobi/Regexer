using RegexerShared;

namespace RegexerTests
{
    /// <summary>
    /// Tests for <c>[[~]]</c> and the multi-line modifier <c>x</c> that the folders in TestDataV2 can't have, because nothing matches,
    /// they need an option, or they aren't about the output. Those folders are the ones starting with NoIndent and MultiLineEmptyLines.
    /// </summary>
    public class EmptyLineTests
    {
        /// <summary>Without them, every line needs the match's indentation, so an empty line that doesn't have it stops the match.</summary>
        [Theory]
        [InlineData("  a\n\n  b", "a\n\nb", false)]
        [InlineData("  a\n\n  b", "a\n[[~]]\nb", true)]
        [InlineData("  {\n    a\n\n    b\n  }", "{\n  [[x|ml]]\n}", false)]
        [InlineData("  {\n    a\n\n    b\n  }", "{\n  [[x|ml|x]]\n}", true)]
        //Lines that aren't empty still need it
        [InlineData("  {\n    a\n  b\n    c\n  }", "{\n  [[x|ml|x]]\n}", false)]
        //The line pattern doesn't have to match an empty line, but it has to match the others
        [InlineData("{\n  1\n\n  2\n}", "{\n  [[x|ml|x|[[n|d]]]]\n}", true)]
        [InlineData("{\n  1\n\n  b\n}", "{\n  [[x|ml|x|[[n|d]]]]\n}", false)]
        public void EmptyLinesNeedThem(string input, string find, bool isMatch) => AssertIsMatch(isMatch, input, find);

        [Theory]
        [InlineData("  a\nb", "a\n[[~]]b", true)]
        [InlineData("  a\n  b", "a\n[[~]]b", false)]
        [InlineData("  a\n b", "a\n[[~]] b", true)]
        [InlineData("  a\n    b", "a\n[[~]] b", true)] //Any run of spaces matches any other
        [InlineData("  a\n    b", "a\n[[~]] b", false, true)]
        [InlineData("  a\n b", "a\n[[~]] b", true, true)]
        [InlineData("  a\n \n  b", "a\n[[~]]\nb", false)]
        public void NoIndentStartsAtLeftEdge(string input, string find, bool isMatch, bool exactWhitespace = false) =>
            AssertIsMatch(isMatch, input, find, exactWhitespace);

        /// <summary>It's only a pattern at the start of a line, and there has to be a line before it.</summary>
        [Theory]
        [InlineData("[[~]]a")]
        [InlineData("a [[~]]")]
        [InlineData("a\n [[~]]b")]
        public void NoIndentElsewhereIsPlainText(string pattern)
        {
            Assert.Equal("X", Run(pattern, pattern, "X"));
            Assert.Equal(pattern.Replace("\n", "\r\n"), Run("z", "z", pattern));
        }

        /// <summary>At the left edge there's no indentation to miss, so empty lines are ordinary lines and x changes nothing.</summary>
        [Theory]
        [InlineData("{\n[[x|ml]]\n}")]
        [InlineData("{\n[[x|ml|x]]\n}")]
        [InlineData("{\n[[~]][[x|ml]]\n}")]
        [InlineData("{\n[[~]][[x|ml|x]]\n}")]
        public void EmptyLinesAtLeftEdgeAreOrdinary(string find) =>
            Assert.Equal("[\r\n-a\r\n-\r\n-b\r\n]", Run("{\na\n\nb\n}", find, "[\n-[[x|ml]]\n]"));

        /// <summary>x works in any order with the quantifiers, but only once, and only in ml.</summary>
        [Theory]
        [InlineData("{\n  [[x|ml|gx]]\n}", true)]
        [InlineData("{\n  [[x|ml|xog]]\n}", true)]
        [InlineData("{\n  [[x|ml|x<3>]]\n}", true)]
        [InlineData("{\n  [[x|ml|<3>x]]\n}", true)]
        [InlineData("{\n  [[ml|x]]\n}", true)]
        [InlineData("{\n  [[x|ml|x<2>]]\n}", false)]
        [InlineData("{\n  [[x|ml|xx]]\n}", false)]
        [InlineData("{\n[[x|xlg]]\n}", false)]
        public void ModifierCombinations(string find, bool isMatch) => AssertIsMatch(isMatch, "{\n  a\n\n  b\n}", find);

        [Theory]
        [InlineData("a\r\n[[~]]b", false)]
        [InlineData("a\n[[~]]b", false)]
        [InlineData("a\r\n[[~]]b", true)]
        [InlineData("a\n[[~]]b", true)]
        public void NoIndentIsHighlighted(string pattern, bool isReplacePattern)
        {
            var colouredText = PatternHighlighter.Highlight(pattern, isReplacePattern).Spans.Select(s => pattern.Substring(s.Index, s.Length).Trim());
            Assert.Contains("[[~]]", colouredText);
        }

        private static void AssertIsMatch(bool isMatch, string input, string find, bool exactWhitespace = false) =>
            Assert.Equal(isMatch ? 1 : 0, Match(input, find, "", exactWhitespace).Matches?.Length ?? 0);

        private static string Run(string input, string find, string replace) => Match(input, find, replace).Output;

        private static RegexerV2.RegexerResult Match(string input, string find, string replace, bool exactWhitespace = false)
        {
            var regexer = new RegexerV2.Regexer();
            regexer.SetExactWhiteSpace(exactWhitespace);
            return regexer.AutoRegex(ToCrlf(input), ToCrlf(find), ToCrlf(replace));
        }

        private static string ToCrlf(string text) => text.Replace("\r\n", "\n").Replace("\n", "\r\n");
    }
}
