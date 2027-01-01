using RegexerV2;

namespace RegexerShared
{
    /// <summary>The kinds of highlighting applied to Find and Replace patterns.</summary>
    public enum HighlightStyle
    {
        /// <summary>A whole pattern, e.g. everything from [[ to ]].</summary>
        Base,
        /// <summary>The single-line structure inside a pattern (lighter than <see cref="Base"/>).</summary>
        BaseLight,
        /// <summary>An escape character (\).</summary>
        Escape,
        /// <summary>[[, ]], | and other symbols.</summary>
        Separator,
        /// <summary>Modifier letters such as g, ml, u.</summary>
        KeyLetter,
        /// <summary>Modifier parameters such as &lt;1-3&gt;, sort criteria and match indices.</summary>
        Param,
        /// <summary>Custom regex or plain text inside { }.</summary>
        Regex
    }

    /// <summary>A highlighted range of a pattern. Spans can overlap; later spans are applied on top of earlier ones.</summary>
    public readonly record struct HighlightSpan(int Index, int Length, HighlightStyle Style);

    public sealed class PatternHighlightResult
    {
        /// <summary>Spans in the order they should be applied.</summary>
        public List<HighlightSpan> Spans { get; } = [];

        /// <summary>Labels declared in a Find pattern. Always empty for Replace patterns.</summary>
        public HashSet<string> Labels { get; } = [];

        /// <summary>Find labels whose pattern contains captures of its own (multi-match, unordered, multi-line).</summary>
        public HashSet<string> LabelsWithCaptures { get; } = [];
    }

    public static class PatternHighlighter
    {
        /// <summary>Parses <paramref name="pattern"/> and works out its highlighting.</summary>
        public static PatternHighlightResult Highlight(string pattern, bool isReplacePattern) =>
            Highlight(pattern, Regexer.Parser.ParsePattern(pattern, isReplacePattern), isReplacePattern);

        /// <summary>Works out the highlighting of <paramref name="pattern"/> from tokens already parsed from it.</summary>
        public static PatternHighlightResult Highlight(string pattern, IEnumerable<SyntaxStructure.Token> tokens, bool isReplacePattern)
        {
            var result = new PatternHighlightResult();
            Visit(tokens);
            return result;

            void Add(int start, int end, HighlightStyle style) => result.Spans.Add(new HighlightSpan(start, end - start, style));

            void Visit(IEnumerable<SyntaxStructure.Token> tokens)
            {
                var tokensArray = tokens.ToArray();
                foreach (var token in tokensArray)
                {
                    switch (token)
                    {
                        case SyntaxStructure.FreeTextToken freeTextToken:
                            if (freeTextToken.Name == SyntaxStructure.TokenName.PlainText)
                                Add(freeTextToken.Index, freeTextToken.Index + freeTextToken.Length, HighlightStyle.Regex);
                            else if (freeTextToken.Name == SyntaxStructure.TokenName.Label && !isReplacePattern)
                            {
                                var label = pattern.Substring(freeTextToken.Index, freeTextToken.Length);
                                result.Labels.Add(label);
                                if ((tokensArray.Length > 3 && tokensArray[3].Name == SyntaxStructure.TokenName.MatchMultiple)
                                    || (tokensArray.Length > 4 && pattern.AsSpan(tokensArray[4].Index, tokensArray[4].Length) is "u" or "ml")
                                    || (tokensArray.Length > 5 && pattern.AsSpan(tokensArray[5].Index, tokensArray[5].Length) is "ml"))
                                    result.LabelsWithCaptures.Add(label);
                            }
                            foreach (var escapeIndex in freeTextToken.EscapeIndices)
                                Add(escapeIndex, escapeIndex + 1, HighlightStyle.Escape);
                            break;
                        case SyntaxStructure.ComplexToken complexToken:
                            switch (complexToken.Name)
                            {
                                case SyntaxStructure.TokenName.SingleLineStructure:
                                    Add(complexToken.Index, complexToken.Index + complexToken.Length, HighlightStyle.BaseLight);
                                    break;
                                case SyntaxStructure.TokenName.Pattern:
                                case SyntaxStructure.TokenName.KeyPattern:
                                case SyntaxStructure.TokenName.MatchMultiple:
                                    Add(complexToken.Index, complexToken.Index + complexToken.Length, HighlightStyle.Base);
                                    break;
                                case SyntaxStructure.TokenName.ExactAmountQuantifier:
                                case SyntaxStructure.TokenName.MatchMultipleSortByCapture:
                                case SyntaxStructure.TokenName.Indices:
                                case SyntaxStructure.TokenName.StartIntervalEnd:
                                    Add(complexToken.Index, complexToken.Index + complexToken.Length, HighlightStyle.Param);
                                    break;
                                case SyntaxStructure.TokenName.Unordered:
                                    //complexToken.Children[0] is whitespace, which should have no style.
                                    Add(complexToken.Children[1].Index, complexToken.Children[1].Index + complexToken.Length - complexToken.Children[0].Length, HighlightStyle.Base);
                                    break;
                                case SyntaxStructure.TokenName.MultiLine:
                                    //Some of the first and last children are whitespace, which should have no style.
                                    var patternOffsetFromEnd = isReplacePattern ? 2 : 1;
                                    var patternOffsetFromStart = patternOffsetFromEnd + (complexToken.Children[0].Name is SyntaxStructure.TokenName.NewLine or SyntaxStructure.TokenName.KeyPattern ? 1 : 0);
                                    var patternEnd = complexToken.Children[patternOffsetFromStart].Index + complexToken.Children.Skip(patternOffsetFromStart).SkipLast(patternOffsetFromEnd).Sum(c => c.Length);
                                    Add(complexToken.Children[patternOffsetFromStart].Index, patternEnd, HighlightStyle.Base);
                                    break;
                            }
                            Visit(complexToken.Children);
                            break;
                        case not null:
                            switch (token.Name)
                            {
                                case SyntaxStructure.TokenName.Demarcate:
                                case SyntaxStructure.TokenName.Symbol:
                                    Add(token.Index, token.Index + token.Length, HighlightStyle.Separator);
                                    break;
                                case SyntaxStructure.TokenName.Modifier:
                                    Add(token.Index, token.Index + token.Length, HighlightStyle.KeyLetter);
                                    break;
                            }
                            break;
                    }
                }
            }
        }
    }
}
