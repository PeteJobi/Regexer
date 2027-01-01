using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using RegexerDocs;
using RegexerShared;
using RegexerV2;

// Builds the documentation site.
//
//   docs/examples/<name>/   Input.txt, Find.txt, Replace.txt, Output.txt (same format as RegexerTests/TestDataV2)
//                           Options.txt (optional): one app option per line, "Exact whitespace" or "Ignore Casing"
//   docs/pages/             hand-written pages and assets, with these tags:
//                             <rx-include src="_file.html"></rx-include>          the contents of another file
//                                                                                 (files starting with _ aren't copied to the site).
//                                                                                 Included files can include others.
//                             <rx-example name="..." title="..."></rx-example>   a full example card
//                             <rx-output name="..."></rx-output>                 only an example's output
//                             <rx-find>[[a]]</rx-find>, <rx-replace>[[a]]</rx-replace>   inline highlighted pattern
//                               «word=g» in one is highlighted as g but shown as an italic "word" (for templates)
//                               in="[[a|m||…]]" highlights it in place of the … and shows only it (for fragments)
//   docs/site/              the generated site (replaced on every run)
//
// Usage: RegexerDocs [docsFolder] [--update-outputs]
//   Every example is run through the engine. If the result differs from Output.txt the build fails,
//   unless --update-outputs is given, in which case Output.txt is rewritten.

var updateOutputs = args.Contains("--update-outputs");
var docsDir = args.FirstOrDefault(a => !a.StartsWith("--")) ?? FindDocsFolder();
var examplesDir = Path.Combine(docsDir, "examples");
var pagesDir = Path.Combine(docsDir, "pages");
var siteDir = Path.Combine(docsDir, "site");

var examples = new Dictionary<string, Example>();
var failures = new List<string>();
foreach (var dir in Directory.GetDirectories(examplesDir).Order())
{
    var example = Example.Load(dir);
    examples[example.Name] = example;
    if (example.ActualOutput == example.ExpectedOutput) continue;
    if (updateOutputs)
    {
        File.WriteAllText(Path.Combine(dir, "Output.txt"), example.ActualOutput);
        Console.WriteLine($"Updated {example.Name}/Output.txt");
        example.ExpectedOutput = example.ActualOutput;
    }
    else failures.Add($"{example.Name}: engine output differs from Output.txt\n--- expected\n{example.ExpectedOutput}\n--- actual\n{example.ActualOutput}");
}
if (failures.Count > 0)
{
    foreach (var f in failures) Console.Error.WriteLine(f.Replace("\r\n", "\n") + "\n");
    Console.Error.WriteLine($"{failures.Count} example(s) failed. Fix them, or run with --update-outputs if the new output is right.");
    return 1;
}

if (Directory.Exists(siteDir)) Directory.Delete(siteDir, true);
Directory.CreateDirectory(siteDir);
var unknown = new List<string>();
var used = new HashSet<string>();
foreach (var file in Directory.GetFiles(pagesDir, "*", SearchOption.AllDirectories))
{
    var relative = Path.GetRelativePath(pagesDir, file);
    if (Path.GetFileName(file).StartsWith('_')) continue; //Partials, only used through <rx-include>
    var target = Path.Combine(siteDir, relative);
    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
    if (Path.GetExtension(file) != ".html") { File.Copy(file, target); continue; }
    File.WriteAllText(target, RenderPage(File.ReadAllText(file), relative), new UTF8Encoding(false));
}
Directory.CreateDirectory(Path.Combine(siteDir, "assets"));
File.WriteAllText(Path.Combine(siteDir, "assets", "highlight.css"), HighlightCss.Generate(), new UTF8Encoding(false));

if (unknown.Count > 0)
{
    foreach (var u in unknown) Console.Error.WriteLine(u);
    return 1;
}
foreach (var name in examples.Keys.Where(n => !used.Contains(n)))
    Console.WriteLine($"Note: example '{name}' is not used on any page.");
Console.WriteLine($"Built {siteDir} ({examples.Count} examples).");
return 0;

string RenderPage(string html, string pageName)
{
    html = Include(html, []);
    var exampleNumber = 0;
    html = Regex.Replace(html, """<rx-example\s+name="(?<name>[^"]+)"(?:\s+title="(?<title>[^"]*)")?\s*>\s*</rx-example>""", m =>
    {
        if (!TryGet(m.Groups["name"].Value, out var ex)) return m.Value;
        exampleNumber++;
        return ex.RenderCard(exampleNumber, WebUtility.HtmlDecode(m.Groups["title"].Value));
    });
    html = Regex.Replace(html, """<rx-output\s+name="(?<name>[^"]+)"\s*>\s*</rx-output>""", m =>
        TryGet(m.Groups["name"].Value, out var ex) ? ex.RenderOutputOnly() : m.Value);
    html = Regex.Replace(html, """<rx-(?<kind>find|replace)(?:\s+in="(?<in>[^"]*)")?>(?<text>.*?)</rx-\k<kind>>""", m =>
    {
        var text = WebUtility.HtmlDecode(m.Groups["text"].Value);
        var context = m.Groups["in"].Success ? WebUtility.HtmlDecode(m.Groups["in"].Value) : null;
        var rendered = HighlightRenderer.RenderInline(text, m.Groups["kind"].Value == "replace", context);
        if (rendered != null) return $"<code class=\"rx\">{rendered}</code>";
        unknown.Add($"{pageName}: {m.Value} isn't a valid pattern, so it can't be highlighted");
        return m.Value;
    }, RegexOptions.Singleline);
    return html;

    // Included files can include others. "parents" are the files that the text is in, to stop one from including itself.
    string Include(string text, string[] parents) => Regex.Replace(text, """<rx-include\s+src="(?<src>[^"]+)"\s*>\s*</rx-include>""", m =>
    {
        var src = m.Groups["src"].Value;
        var path = Path.Combine(pagesDir, src);
        if (File.Exists(path) && !parents.Contains(src)) return Include(File.ReadAllText(path).TrimEnd(), [.. parents, src]);
        unknown.Add($"{pageName}: " + (parents.Contains(src) ? $"'{src}' includes itself" : $"no file '{src}' to include"));
        return m.Value;
    });

    bool TryGet(string name, out Example ex)
    {
        used.Add(name);
        if (examples.TryGetValue(name, out ex!)) return true;
        unknown.Add($"{pageName}: no example named '{name}' in {examplesDir}");
        return false;
    }
}

static string FindDocsFolder()
{
    for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir != null; dir = dir.Parent)
        if (Directory.Exists(Path.Combine(dir.FullName, "docs", "examples"))) return Path.Combine(dir.FullName, "docs");
    throw new DirectoryNotFoundException("Couldn't find a docs/examples folder. Pass the docs folder as the first argument.");
}

namespace RegexerDocs
{
    internal sealed class Example
    {
        public required string Name { get; init; }
        public required string Input { get; init; }
        public required string Find { get; init; }
        public required string Replace { get; init; }
        public required string ExpectedOutput { get; set; }
        public required string ActualOutput { get; init; }
        public required RegexerMatchPair[] Matches { get; init; }
        public required ISet<string> LabelsWithCaptures { get; init; }
        public required string[] Options { get; init; }

        private static readonly string[] KnownOptions = ["Exact whitespace", "Ignore Casing"];

        /// <summary>The engine works with CRLF, so files are normalised to it whatever git checked them out as.</summary>
        private static string Read(string path) => File.ReadAllText(path).Replace("\r\n", "\n").Replace("\n", "\r\n");

        public static Example Load(string dir)
        {
            var input = Read(Path.Combine(dir, "Input.txt"));
            var find = Read(Path.Combine(dir, "Find.txt"));
            var replace = Read(Path.Combine(dir, "Replace.txt"));
            var outputPath = Path.Combine(dir, "Output.txt");
            var optionsPath = Path.Combine(dir, "Options.txt");
            var options = File.Exists(optionsPath)
                ? File.ReadAllLines(optionsPath).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray()
                : [];
            foreach (var option in options)
                if (!KnownOptions.Contains(option))
                    throw new InvalidDataException($"{Path.GetFileName(dir)}/Options.txt: unknown option '{option}'. Use one of: {string.Join(", ", KnownOptions)}");
            var regexer = new Regexer();
            regexer.SetFallbackLineEnding("\r\n"); // For inputs with one line. The default depends on the system, and the site is built on Linux.
            regexer.SetExactWhiteSpace(options.Contains("Exact whitespace"));
            regexer.SetIgnoreCasing(options.Contains("Ignore Casing"));
            var result = regexer.AutoRegex(input, find, replace);
            return new Example
            {
                Name = Path.GetFileName(dir),
                Input = input,
                Find = find,
                Replace = replace,
                ExpectedOutput = File.Exists(outputPath) ? Read(outputPath) : "",
                ActualOutput = result.Output,
                Matches = result.Matches ?? [],
                LabelsWithCaptures = PatternHighlighter.Highlight(find, false).LabelsWithCaptures,
                Options = options
            };
        }

        public string RenderCard(int number, string title)
        {
            var (inputSpans, outputSpans) = MatchHighlighter.GetSpans(Matches, LabelsWithCaptures);
            var html = new StringBuilder();
            html.AppendLine($"<figure class=\"example\" id=\"example-{Name}\">");
            html.AppendLine($"  <figcaption class=\"example-head\"><span class=\"tag\">Example {number}</span><span class=\"title\">{WebUtility.HtmlEncode(title)}</span>{string.Concat(Options.Select(o => $"<span class=\"option\">{WebUtility.HtmlEncode(o)}: on</span>"))}</figcaption>");
            html.AppendLine("  <div class=\"panes\">");
            Pane(html, "Find", "pattern", HighlightRenderer.RenderPattern(Find, false));
            Pane(html, "Replace", "pattern", HighlightRenderer.RenderPattern(Replace, true));
            Pane(html, "Input", "text", HighlightRenderer.RenderMatches(Input, inputSpans));
            Pane(html, "Output", "text", HighlightRenderer.RenderMatches(ActualOutput, outputSpans));
            html.AppendLine("  </div>");
            html.Append("</figure>");
            return html.ToString();
        }

        public string RenderOutputOnly()
        {
            var (_, outputSpans) = MatchHighlighter.GetSpans(Matches, LabelsWithCaptures);
            return $"<pre class=\"rx-block\">{HighlightRenderer.RenderMatches(ActualOutput, outputSpans)}</pre>";
        }

        private static void Pane(StringBuilder html, string label, string kind, string content)
        {
            html.AppendLine($"    <div class=\"pane {kind}\">");
            html.AppendLine($"      <div class=\"pane-label\">{label}</div>");
            // No line break between <pre> and the content: it would show as an empty first line.
            html.AppendLine($"      <pre>{content}</pre>");
            html.AppendLine("    </div>");
        }
    }
}
