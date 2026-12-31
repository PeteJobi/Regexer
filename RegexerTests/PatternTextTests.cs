using RegexerShared;

namespace RegexerTests
{
    public class PatternTextTests
    {
        [Theory]
        [InlineData("int x = 1;", "int x = 1;")]
        [InlineData("[[name|w]]", @"\[[name|w]]")]
        [InlineData("a[[1, 2], [3]]", @"a\[[1, 2], [3]]")]
        [InlineData("[[[", @"\[[[")]
        [InlineData(@"\[[", @"\\\[[")]
        [InlineData(@"[\[", @"[\\[")]
        [InlineData(@"C:\folder\[1]", @"C:\folder\[1]")]
        [InlineData("#define X \\\r\n1", "#define X \\\\\r\n1")]
        [InlineData("#define X \\\n1", "#define X \\\\\n1")]
        public async Task EscapedTextMatchesItself(string text, string pattern)
        {
            Assert.Equal(pattern, PatternText.Escape(text));
            var regexer = new RegexerV2.Regexer();
            regexer.SetExactWhiteSpace(true);
            var matches = (await regexer.AutoRegexAsync(text, pattern, "", CancellationToken.None)).Matches;
            Assert.Equal(text, Assert.Single(matches!).InputMatch.Text);
        }

        /// <summary>The selection is between the « and the ».</summary>
        [Theory]
        [InlineData("{\n«    a;\n    b;»\n}", "a;\nb;")]
        [InlineData("{\n    «a;\n    b;»\n}", "a;\nb;")] //The first line's indentation isn't selected
        [InlineData("{\n  «  a;\n    b;»\n}", "a;\nb;")]
        [InlineData("{\r\n    «a;\r\n    b;»\r\n}", "a;\r\nb;")]
        [InlineData("{\n\t«a;\n\tb;»\n}", "a;\nb;")]
        [InlineData("{\n    «if (x)\n        [[y]];\n    z;»\n}", "if (x)\n    \\[[y]];\nz;")]
        [InlineData("{\n«    a;\n    \n    b;»\n}", "a;\n\nb;")]
        [InlineData("{\r\n«    a;\r\n    b;\r\n»}", "a;\r\nb;")] //Whole lines
        [InlineData("{\n«    a;\n    b;\n  »  c;\n}", "a;\nb;")]
        [InlineData("{\n«    a;\n»}", "a;")]
        //Blank lines without the indentation
        [InlineData("{\n    «a;\n\n    b;»\n}", "a;\n[[~]]\nb;")]
        [InlineData("{\r\n«    a;\r\n\r\n\r\n    b;\r\n»}", "a;\r\n[[~]]\r\n[[~]]\r\nb;")]
        [InlineData("{\n    «a;\n  \n    \n      \n    b;»\n}", "a;\n[[~]]  \n\n  \nb;")]
        [InlineData("{\n    «[[a]] \\\n\n    b;»\n}", "\\[[a]] \\\\\n[[~]]\nb;")]
        [InlineData("{\n«    a;\n\n»}", "a;\n[[~]]")]
        //These wouldn't match without the indentation
        [InlineData("{\n    «a;\n\n}»", "a;\n\n}")]
        [InlineData("{\n    «a;\n}»", "a;\n}")]
        [InlineData("{\n\t«a;\n    b;»\n}", "a;\n    b;")]
        [InlineData("    x = «a +\n    b;»", "a +\n    b;")]
        //Nothing to remove
        [InlineData("«a;\n    b;\n»c;", "a;\n    b;\n")]
        [InlineData("«    a;»\n    b;", "    a;")]
        public async Task SelectionLosesFirstLinesIndentation(string document, string pattern)
        {
            var (start, end) = (document.IndexOf('«'), document.IndexOf('»') - 1);
            document = document.Replace("«", "").Replace("»", "");
            var before = document.Substring(0, start).Split('\n').Last();
            Assert.Equal(pattern, PatternText.FromSelection(before, document.Substring(start, end - start)));

            foreach (var exactWhitespace in new[] { false, true })
            {
                var regexer = new RegexerV2.Regexer();
                regexer.SetExactWhiteSpace(exactWhitespace);
                var match = Assert.Single((await regexer.AutoRegexAsync(document, pattern, "", CancellationToken.None)).Matches!).InputMatch;
                //The match can start before the selection, or after its indentation, and doesn't have the line break after it
                var textStart = end - document.Substring(start, end - start).TrimStart().Length;
                Assert.True(match.Index <= textStart && match.Index + match.Length >= document.Substring(0, end).TrimEnd().Length);
            }
        }
    }
}
