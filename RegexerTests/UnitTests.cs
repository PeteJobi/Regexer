using Newtonsoft.Json;
using System.Diagnostics;
#if NET //The first version of Regexer is only for modern .NET
using RegexerMatchPairsV1 = Regexer.RegexerMatchPair[];
#endif
using RegexerMatchPairsV2 = RegexerV2.RegexerMatchPair[];

namespace RegexerTests
{
    public class UnitTests
    {
        private const string TEST_DATA_FOLDER = "TestData";
        private const string TEST_DATA_FOLDER_V2 = "TestDataV2";
        private readonly RegexerV2.Regexer regexerV2 = new();

#if NET
        private readonly Regexer.Regexer regexer = new();

        [Theory]
        [MemberData(nameof(TestData), false)]
        public async Task Test(string testFolder, string input, string find, string replace, string output, RegexerMatchPairsV1? matches)
        {
            regexer.EnableFasterML(true);
            var result = await regexer.AutoRegex(input, find, replace);
            Assert.Equal(output, result.Output);

            if (matches == null) return;
            for (var i = 0; i < matches.Length; i++)
            {
                Assert.NotNull(result.Matches);
                Assert.Equal(matches[i], result.Matches![i]);
            }
        }
#endif

        [Theory]
        [MemberData(nameof(TestData), true)]
        public void TestV2(string testFolder, string input, string find, string replace, string output, RegexerMatchPairsV2? matches)
        {
            var result = regexerV2.AutoRegex(input, find, replace);
            Assert.Equal(output, result.Output);

            if (matches == null) return;
            for (var i = 0; i < matches.Length; i++)
            {
                Assert.Equal(matches[i], result.Matches![i]);
            }
        }

        static IEnumerable<object[]> TestData(bool v2)
        {
            string? specificTest = null; //Set to the name of test folder to run specific test e.g "MLBugfix"
            var folder = v2 ? TEST_DATA_FOLDER_V2 : TEST_DATA_FOLDER;
            var testFolders = specificTest == null
                ? Directory.EnumerateDirectories(folder)
                : [$"{folder}/{specificTest}"];

            foreach (var testFolder in testFolders)
            {
                var input = File.ReadAllText($"{testFolder}/Input.txt");
                var find = File.ReadAllText($"{testFolder}/Find.txt");
                var replace = File.ReadAllText($"{testFolder}/Replace.txt");
                var output = File.ReadAllText($"{testFolder}/Output.txt");
                object? matches = null;
                var matchesPath = $"{testFolder}/Matches.txt";
                if (File.Exists(matchesPath))
                {
                    var matchesJson = File.ReadAllText(matchesPath);
#if NET
                    matches = JsonConvert.DeserializeObject(matchesJson, v2 ? typeof(RegexerMatchPairsV2) : typeof(RegexerMatchPairsV1));
#else
                    matches = JsonConvert.DeserializeObject(matchesJson, typeof(RegexerMatchPairsV2));
#endif
                }

                yield return [Path.GetFileName(testFolder), input, find, replace, output, matches];
            }
        }

        private const string DOCS_EXAMPLES_FOLDER = "DocsExamples"; //docs/examples, copied in by the project file

        [Theory]
        [MemberData(nameof(DocsExamples))]
        public void TestDocsExample(string example, string input, string find, string replace, string output, string[] options)
        {
            //A fresh instance, so an example's options don't carry over to other tests
            var regexer = new RegexerV2.Regexer();
            regexer.SetExactWhiteSpace(options.Contains("Exact whitespace"));
            regexer.SetIgnoreCasing(options.Contains("Ignore Casing"));
            var result = regexer.AutoRegex(input, find, replace);
            Assert.Equal(output, result.Output);
        }

        static IEnumerable<object[]> DocsExamples() =>
            Directory.EnumerateDirectories(DOCS_EXAMPLES_FOLDER).Select(folder => new object[]
            {
                Path.GetFileName(folder),
                File.ReadAllText($"{folder}/Input.txt"),
                File.ReadAllText($"{folder}/Find.txt"),
                File.ReadAllText($"{folder}/Replace.txt"),
                File.ReadAllText($"{folder}/Output.txt"),
                //Options.txt (optional): one app option per line, as the docs generator reads it
                File.Exists($"{folder}/Options.txt")
                    ? File.ReadAllLines($"{folder}/Options.txt").Select(l => l.Trim()).Where(l => l.Length > 0).ToArray()
                    : Array.Empty<string>()
            });

        [Fact]
        public void QuickTest()
        {
            //var xxx = RegexerV2.Regexer.Parser.ParsePatternWithSuggestions("[[i|ml|g|<li>[[t]]</li>]]", false);
            //var xxx = RegexerV2.Regexer.Parser.ParsePatternWithSuggestions("The [[num(fi[[a]]ve||six[[b|g]]||[[q|m|{, }]]xc)]] men", false).AlreadyTyped;
            //var xxx = new RegexerV2.Regexer.Parser().ParsePatternWithSuggestions("[[aa|m|:|[[##|o|s:2,+:1,e:15|happy[[b]]yeah]] The [[aa]] ball]]", true).AlreadyTyped;
            //var xx = regexerV2.AutoRegex("xx(Alice-85,Bob-92,Charlie-85,David-70)", "[[e]]([[line|m|{,}|<2>|[[w]]-[[d|d]]]])", "[[line|m|:|>:d,<:w|[[e]][[w|c|u]]=[[d]]]]").Output;
            //var xx = regexerV2.AutoRegex("xx(Alice-85,Bob-92,Charlie-85,David-70)", "([[line|m|{,}|go|[[w|w]]-[[d|dg]]]]", "[[line|m|:|>:d,<:w|[[e]][[w|c|u]]=[[d]]]]").Output;
            //var xx = regexerV2.AutoRegex("a1b2c3d4e5", "[[line|m|{}|g]]", "[[line|m|:]]").Output;
            //var xx = regexerV2.AutoRegex("a1b2c3d4e5", "[[line|m|{}|g|[[w|w]][[d|d]]]]", "[[line|m|:|[[w|c|u]]=[[d]]]]").Output;
            //var xx = regexerV2.AutoRegex("[\r\n  a1\r\n  b2\r\n  c3\r\n  d4\r\n  e5\r\n]", "[\r\n  [[line|ml|g|[[w|w]][[d|d]]]]\r\n]", "{\r\n  --[[line|ml]]--\r\n}").Output;
            //var xx = regexerV2.AutoRegex("", "[[aa|o|A [[b]] cup]]", "[[aa|oi|None]]").Output;
            //var xx = regexerV2.AutoRegex("aaa\r\nbbb\r\nccc", "[[a|ml|g|[[x|g]]]]", "[[a|ml|[[#|o|1|xx]]. [[##|o|s:2,+:1,e:3|Yoo]] [[x]]]]").Output;
            //var xx = regexerV2.AutoRegex("<li>A</li>\r\n<li>B</li>", "[[^]][[i|ml|<li>[[t]]</li>]]", "[[t|m|, ]]").Output;
            //var xx = regexerV2.AutoRegex("a=1, b, c=3", "[[l|m|{, }|g|[[k|wg]][[o|=[[v|dg]]]]]]", "[[l|m|, |[[k]]:[[v]]]]").Output;
            //var xx = regexerV2.AutoRegex("a: 1,2,3; b: 4; c: 5,6", "[[row|m|{; }|g|[[k|w]]: [[v|m|{,}|g|[[n|dg]]]]]]", "[[row|m|\r\n|[[k]] = [[v|m|+|<>]]]]").Output;
            //var xx = regexerV2.AutoRegex("a=3, b, c=1", "[[l|m|{, }|g|[[k|wg]][[o|=[[v|dg]]]]]]", "[[l|m|, ]]").Output;
            //var xx = regexerV2.AutoRegex("a: 1.0,2.3.5,3.2; b: 4; c: 5.9,6", "[[row|m|{; }|g|[[k|w]]: [[v|m|{,}|g|[[n|m|{\\.}|g|[[i|dg]]]]]]]]", "[[row|m|\r\n|[[k]] = [[v|m|+|[[n|m|*|[[i]]]]]]]]").Output;
            //var xx = regexerV2.AutoRegex("Team X: a, b, c", "Team [[t|w]]: [[l|m|{, }|g|[[p|wg]]]]", "[[l|m|, |[[t]]-[[p]]]]").Output;
            //var xx = regexerV2.AutoRegex("a, b=2, c=3", "[[l|m|{, }|g|[[k|wg]][[o|=[[v|dg]]]]]]", "[[l|m|, |[[k]]:[[v]]]]").Output;
            //var xx = regexerV2.AutoRegex("a: 3,1,2; b: 8,9", "[[row|m|{; }|g|[[k|w]]: [[v|m|{,}|g|[[n|dg]]]]]]", "[[row|m| / |[[k]]=[[v|m|+|>:n]]]]").Output;
            var xx = regexerV2.AutoRegex("1,2;3;", "[[row|m|{}|g|[[v|m|{,}|g|[[n|d]]]];]]", "[[row|m| / |[[v|m|+]]]]").Output;
        }
    }
}