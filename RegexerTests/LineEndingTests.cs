using RegexerShared;
using RegexerV2;

namespace RegexerTests
{
    /// <summary>
    /// Checks that CRLF and LF work the same way, in any combination of input and patterns. The line endings in the test
    /// files don't matter here, since each test converts them to what it needs.
    /// </summary>
    public class LineEndingTests
    {
        private const string CRLF = "\r\n";
        private const string LF = "\n";
        private static readonly string[] ExampleFolders = ["TestDataV2", "DocsExamples"];

        /// <summary>
        /// Runs an example with everything in CRLF, then again with other line endings, and expects the same result.
        /// UnitTests checks that the CRLF result itself is right.
        /// </summary>
        [Theory]
        [MemberData(nameof(Examples))]
        public void GivesSameResultAsCrlf(string exampleFolder, string inputLineEnding, string patternLineEnding)
        {
            var expected = RunExample(exampleFolder, CRLF, CRLF);
            var actual = RunExample(exampleFolder, inputLineEnding, patternLineEnding);

            Assert.Equal(ConvertLineEndings(expected.Result.Output, inputLineEnding), actual.Result.Output);
            Assert.NotNull(expected.Result.Matches);
            Assert.NotNull(actual.Result.Matches);
            Assert.Equal(expected.Result.Matches!.Length, actual.Result.Matches!.Length);
            for (var i = 0; i < expected.Result.Matches.Length; i++)
            {
                AssertSameMatch(expected.Result.Matches[i].InputMatch, expected.Input, actual.Result.Matches[i].InputMatch, inputLineEnding);
                AssertSameMatch(expected.Result.Matches[i].OutputMatch, expected.Result.Output, actual.Result.Matches[i].OutputMatch, inputLineEnding);
            }
        }

        public static IEnumerable<object[]> Examples() =>
            from folder in ExampleFolders.SelectMany(Directory.EnumerateDirectories)
            from lineEndings in new[] { (Input: LF, Pattern: CRLF), (Input: LF, Pattern: LF), (Input: CRLF, Pattern: LF) }
            select new object[] { folder.Replace('\\', '/'), lineEndings.Input, lineEndings.Pattern };

        [Theory]
        [InlineData(CRLF, CRLF)]
        [InlineData(CRLF, LF)]
        [InlineData(LF, CRLF)]
        [InlineData(LF, LF)]
        public void LineBreakInSeparatorMatchesBoth(string inputLineEnding, string patternLineEnding)
        {
            var output = Run("a\nb\nc", "[[x|m|{\n}|g|[[y|w]]]]", "[[x|m|, ]]", inputLineEnding, patternLineEnding).Output;
            Assert.Equal("a, b, c", output);
        }

        [Theory]
        [InlineData(CRLF, CRLF)]
        [InlineData(CRLF, LF)]
        [InlineData(LF, CRLF)]
        [InlineData(LF, LF)]
        public void LineBreakInCustomRegexMatchesBoth(string inputLineEnding, string patternLineEnding)
        {
            var output = Run("a\nb", "[[x{a\nb}]]", "<[[x]]>", inputLineEnding, patternLineEnding).Output;
            Assert.Equal($"<a{inputLineEnding}b>", output);
        }

        /// <summary>A multi-line pattern whose name isn't in Find is written as it is, apart from its line break.</summary>
        [Theory]
        [InlineData(CRLF, CRLF)]
        [InlineData(CRLF, LF)]
        [InlineData(LF, CRLF)]
        [InlineData(LF, LF)]
        public void UnknownMultiLineNameUsesInputLineEnding(string inputLineEnding, string patternLineEnding)
        {
            var result = Run("ab\nab", "ab", "q\n[[zz|ml]]", inputLineEnding, patternLineEnding);

            var replacement = $"q{inputLineEnding}[[zz|ml]]";
            Assert.Equal(replacement + inputLineEnding + replacement, result.Output);
            Assert.All(result.Matches!, match => Assert.Equal(replacement, match.OutputMatch.Text));
            Assert.Equal(replacement.Length + inputLineEnding.Length, result.Matches![1].OutputMatch.Index);
        }

        [Theory]
        [InlineData(CRLF)]
        [InlineData(LF)]
        public void InputWithoutLineBreaksUsesFallback(string fallback)
        {
            var regexer = new RegexerV2.Regexer();
            regexer.SetFallbackLineEnding(fallback);
            Assert.Equal($"b{fallback}a", regexer.AutoRegex("a-b", "[[x|w]]-[[y|w]]", "[[y]]\n[[x]]").Output);
        }

        [Theory]
        [InlineData(CRLF, LF)]
        [InlineData(LF, CRLF)]
        public void FallbackIsIgnoredWhenInputHasLineBreaks(string inputLineEnding, string fallback)
        {
            var regexer = new RegexerV2.Regexer();
            regexer.SetFallbackLineEnding(fallback);
            Assert.Equal($"x{inputLineEnding}y{inputLineEnding}b", regexer.AutoRegex($"a{inputLineEnding}b", "a", "x\ny").Output);
        }

        /// <summary>Text outside the matches keeps its line endings. New line breaks use the first line ending in the input.</summary>
        [Theory]
        [InlineData("a\r\nb\n-\na\nb\r\n", "x\r\ny\n-\nx\r\ny\r\n")]
        [InlineData("a\nb\r\n-\r\na\r\nb\n", "x\ny\r\n-\r\nx\ny\n")]
        public void MixedInputUsesFirstLineEnding(string input, string output) =>
            Assert.Equal(output, new RegexerV2.Regexer().AutoRegex(input, "a\nb", "x\ny").Output);

        /// <summary>The base colour of a multi-line pattern covers only the pattern, not the text or indentation before it.</summary>
        [Theory]
        [InlineData("[[x|ml]]", false)]
        [InlineData("    [[x|ml]]", false)]
        [InlineData("a\r\n    [[x|ml]]\r\nb", false)]
        [InlineData("a\n    [[x|ml]]\nb", false)]
        [InlineData("a\r\n    - [[x|ml]]\r\nb", true)]
        [InlineData("a\n    - [[x|ml]]\nb", true)]
        public void MultiLineHighlightCoversOnlyPattern(string pattern, bool isReplacePattern)
        {
            var span = Assert.Single(PatternHighlighter.Highlight(pattern, isReplacePattern).Spans, s => s.Style == HighlightStyle.Base);
            Assert.Equal("[[x|ml]]", pattern.Substring(span.Index, span.Length));
        }

        private static (string Input, RegexerResult Result) RunExample(string folder, string inputLineEnding, string patternLineEnding)
        {
            var optionsPath = $"{folder}/Options.txt";
            var options = File.Exists(optionsPath) ? File.ReadAllLines(optionsPath).Select(l => l.Trim()).ToArray() : [];
            var input = ConvertLineEndings(File.ReadAllText($"{folder}/Input.txt"), inputLineEnding);
            var regexer = new RegexerV2.Regexer();
            regexer.SetExactWhiteSpace(options.Contains("Exact whitespace"));
            regexer.SetIgnoreCasing(options.Contains("Ignore Casing"));
            regexer.SetFallbackLineEnding(inputLineEnding);
            return (input, regexer.AutoRegex(input,
                ConvertLineEndings(File.ReadAllText($"{folder}/Find.txt"), patternLineEnding),
                ConvertLineEndings(File.ReadAllText($"{folder}/Replace.txt"), patternLineEnding)));
        }

        private static RegexerResult Run(string input, string find, string replace, string inputLineEnding, string patternLineEnding) =>
            new RegexerV2.Regexer().AutoRegex(ConvertLineEndings(input, inputLineEnding),
                ConvertLineEndings(find, patternLineEnding), ConvertLineEndings(replace, patternLineEnding));

        private static string ConvertLineEndings(string text, string lineEnding) => text.Replace(CRLF, LF).Replace(LF, lineEnding);

        private static void AssertSameMatch(RegexerMatch expected, string expectedFullText, RegexerMatch actual, string lineEnding)
        {
            AssertSameData(expected, actual);
            Assert.Equal(expected.IndividualMatches.Select(m => m.Label), actual.IndividualMatches.Select(m => m.Label));
            foreach (var (expectedMatch, actualMatch) in expected.IndividualMatches.Zip(actual.IndividualMatches, (e, a) => (e, a)))
            {
                Assert.Equal(expectedMatch.Captures.Count, actualMatch.Captures.Count);
                foreach (var (expectedCapture, actualCapture) in expectedMatch.Captures.Zip(actualMatch.Captures, (e, a) => (e, a)))
                    AssertSameData(expectedCapture, actualCapture);
            }

            void AssertSameData(MatchData expectedData, MatchData actualData)
            {
                var expectedText = ConvertLineEndings(expectedData.Text, lineEnding);
                Assert.Equal(expectedText, actualData.Text);
                Assert.Equal(expectedText.Length, actualData.Length);
                //Line breaks before the match can be shorter than in the CRLF text, so it can start earlier
                Assert.Equal(ConvertLineEndings(expectedFullText[..expectedData.Index], lineEnding).Length, actualData.Index);
            }
        }
    }
}
