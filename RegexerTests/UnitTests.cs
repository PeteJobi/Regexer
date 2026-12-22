using Newtonsoft.Json;
using System.Diagnostics;
using RegexerMatchPairsV1 = Regexer.RegexerMatchPair[];
using RegexerMatchPairsV2 = RegexerV2.RegexerMatchPair[];

namespace RegexerTests
{
    public class UnitTests
    {
        private const string TEST_DATA_FOLDER = "TestData";
        private const string TEST_DATA_FOLDER_V2 = "TestDataV2";
        private readonly Regexer.Regexer regexer = new();
        private readonly RegexerV2.Regexer regexerV2 = new();

        [Theory]
        [MemberData(nameof(TestData), false)]
        public async Task Test(string testFolder, string input, string find, string replace, string output, RegexerMatchPairsV1? matches)
        {
            regexer.EnableFasterML(true);
            var result = await regexer.AutoRegex(input, find, replace);
            Assert.NotNull(result);
            Assert.Equal(output, result.Output);

            if (matches == null) return;
            for (var i = 0; i < matches.Length; i++)
            {
                Assert.NotNull(result.Matches);
                Assert.Equal(matches[i], result.Matches![i]);
            }
        }

        [Theory]
        [MemberData(nameof(TestData), true)]
        public void TestV2(string testFolder, string input, string find, string replace, string output, RegexerMatchPairsV2? matches)
        {
            var result = regexerV2.AutoRegex(input, find, replace);
            Assert.NotNull(result);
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
                var find = File.ReadAllText($"{testFolder}/Pattern.txt");
                var replace = File.ReadAllText($"{testFolder}/Replace.txt");
                var output = File.ReadAllText($"{testFolder}/Output.txt");
                object? matches = null;
                var matchesPath = $"{testFolder}/Matches.txt";
                if (File.Exists(matchesPath))
                {
                    var matchesJson = File.ReadAllText(matchesPath);
                    matches = JsonConvert.DeserializeObject(matchesJson, v2 ? typeof(RegexerMatchPairsV2) : typeof(RegexerMatchPairsV1));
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
                File.ReadAllText($"{folder}/Pattern.txt"),
                File.ReadAllText($"{folder}/Replace.txt"),
                File.ReadAllText($"{folder}/Output.txt"),
                //Options.txt (optional): one app option per line, as the docs generator reads it
                File.Exists($"{folder}/Options.txt")
                    ? File.ReadAllLines($"{folder}/Options.txt").Select(l => l.Trim()).Where(l => l.Length > 0).ToArray()
                    : Array.Empty<string>()
            });
    }
}