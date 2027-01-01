using NCalc;
using NCalc.Exceptions;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using static RegexerV2.SyntaxStructure;

namespace RegexerV2
{
    public class Regexer
    {
        private bool _exactWhiteSpace;
        private bool _ignoreCasing;
        private TimeSpan regexTimeout = Regex.InfiniteMatchTimeout;
        private bool hasNewLine, hasMl, hasSol;
        private const string PrefixSpaceLabel = "__space__";
        private const string EmptyLineLabel = "__emptyLine__";
        private const string NewLine = "\r?\n";
        private const string NewLineWithPrefixSpace = $"{NewLine}\\k<{PrefixSpaceLabel}>";
        private string _fallbackLineEnding = Environment.NewLine;
        private string outputLineEnding = Environment.NewLine;
        private readonly StringBuilder patternBuilder = new();
        private readonly Dictionary<string, PatternData> patternMap = new();
        public static readonly RegexerResult CancelledResult = new("Cancelled");
        public static readonly RegexerResult NoMatchesResult = new("No matches found");

        public void SetExactWhiteSpace(bool exactWhiteSpace) => _exactWhiteSpace = exactWhiteSpace;

        public void SetIgnoreCasing(bool ignoreCasing) => _ignoreCasing = ignoreCasing;

        public void SetRegexTimeout(TimeSpan timeout) => regexTimeout = timeout;

        public void SetFallbackLineEnding(string lineEnding) => _fallbackLineEnding = lineEnding;

        public async Task<RegexerResult> AutoRegexAsync(string input, string find, string replace, CancellationToken cancellationToken)
        {
            try
            {
                return await Task.Run(() => AutoRegexInner(input, find, replace, cancellationToken), cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return CancelledResult;
            }
        }

        private RegexerResult AutoRegexInner(string input, string find, string replace, CancellationToken cancellationToken)
        {
            var patternStructure = Parser.ParsePattern(find, false).ToArray();
            cancellationToken.ThrowIfCancellationRequested();

            patternBuilder.Clear();
            patternMap.Clear();
            matchIndicesMap.Clear();
            hasNewLine = hasMl = hasSol = false;
            var inputLineEndingMatch = Regex.Match(input, @"\r\n|\n");
            outputLineEnding = inputLineEndingMatch.Success ? inputLineEndingMatch.Value : _fallbackLineEnding;

            ProcessFindFullStructure(find, patternStructure);
            if (hasNewLine || hasMl) patternBuilder.Insert(0, $@"(?<{PrefixSpaceLabel}>[^\S\r\n]*)".AsSpan());
            if(hasSol) patternBuilder.Insert(0, @"(?<=(?:^|\n))".AsSpan());
            find = patternBuilder.ToString();
            var matches = Regex.Matches(input, find, _ignoreCasing ? RegexOptions.IgnoreCase : RegexOptions.None, regexTimeout);
            try
            {
                if (matches.Count == 0) return NoMatchesResult;
            }catch(RegexMatchTimeoutException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                throw;
            }
            cancellationToken.ThrowIfCancellationRequested();

            patternStructure = [.. Parser.ParsePattern(replace, true)];
            cancellationToken.ThrowIfCancellationRequested();

            patternBuilder.Clear();

            var lastInputMatchEnd = 0;
            var outputOffset = 0;
            var results = new RegexerMatchPair[matches.Count];
            for (var i = 0; i < matches.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var prefixSpaceLength = 0;
                patternBuilder.Append(input.AsSpan(lastInputMatchEnd, matches[i].Index - lastInputMatchEnd));
                if (hasNewLine || hasMl)
                {
                    patternBuilder.Append(matches[i].Groups[PrefixSpaceLabel]);
                    prefixSpaceLength = matches[i].Groups[PrefixSpaceLabel].Length;
                }
                outputOffset += matches[i].Index - lastInputMatchEnd;
                var outputIndieMatches = new List<IndividualMatch>();
                var length = prefixSpaceLength + ProcessReplaceFullStructure(replace, patternStructure, new MatchCaptureData(matches[i], i, matches.Count), outputIndieMatches, outputOffset + prefixSpaceLength);
                cancellationToken.ThrowIfCancellationRequested();
                results[i] = new RegexerMatchPair
                {
                    InputMatch = new RegexerMatch(matches[i].Index, matches[i].Length, matches[i].Value)
                    {
                        IndividualMatches = GetInputIndividualMatches(matches[i], cancellationToken)
                    },
                    OutputMatch = new RegexerMatch(outputOffset, length, patternBuilder.ToString(outputOffset, length))
                    {
                        IndividualMatches = outputIndieMatches
                    }
                };
                lastInputMatchEnd = matches[i].Index + matches[i].Length;
                outputOffset += length;
            }
            patternBuilder.Append(input.AsSpan(lastInputMatchEnd));
            return new RegexerResult(patternBuilder.ToString()) { Matches = results };
            //var result = new RegexerResult { Output = patternBuilder.ToString(), Matches = results };
            //Debug.WriteLine($"Output: {result.Output}");
            //foreach (var pair in result.Matches)
            //{
            //    Debug.WriteLine($"Input: {input.Substring(pair.InputMatch.Index, pair.InputMatch.Length)}, Output: {result.Output.Substring(pair.OutputMatch.Index, pair.OutputMatch.Length)}");
            //    foreach (var match in pair.InputMatch.IndividualMatches)
            //    {
            //        Debug.WriteLine($"  Input Match: {match.Label} -> {string.Join('|', match.Captures.Select(m => input.Substring(m.Index, m.Length)))}");
            //    }
            //    foreach (var match in pair.OutputMatch.IndividualMatches)
            //    {
            //        Debug.WriteLine($"  Output Match: {match.Label} -> {string.Join('|', match.Captures.Select(m => result.Output.Substring(m.Index, m.Length)))}");
            //    }
            //}
            //return result;
        }

        public RegexerResult AutoRegex(string input, string find, string replace) => AutoRegexInner(input, find, replace, CancellationToken.None);

        private void ProcessFindFullStructure(string pattern, IEnumerable<Token> structure)
        {
            foreach (var token in structure)
            {
                switch (token)
                {
                    case FreeTextToken freeTextToken:
                        ProcessFindFreeText(pattern, freeTextToken);
                        break;
                    case ComplexToken complexToken:
                        switch (complexToken.Name)
                        {
                            case TokenName.KeyPattern:
                                ProcessFindKeyPattern(pattern, complexToken);
                                break;
                            case TokenName.Pattern:
                                ProcessFindPatternToken(pattern, complexToken);
                                break;
                            case TokenName.MultiLine:
                                ProcessFindMultiLineToken(pattern, complexToken);
                                break;
                            case TokenName.UnorderedGroup:
                                ProcessFindUnorderedGroupToken(pattern, complexToken);
                                break;
                            default:
                                throw new NotImplementedException($"Unsupported complex token: {complexToken.Name}");
                        }
                        break;
                }
            }
        }

        private int ProcessReplaceFullStructure(string pattern, IEnumerable<Token> structure, MatchCaptureData matchCaptureData, List<IndividualMatch> outputIndieMatches, int outputOffset)
        {
            var totalLength = 0;
            foreach (var token in structure)
            {
                int length;
                switch (token)
                {
                    case FreeTextToken freeTextToken:
                        length = ProcessReplaceFreeText(pattern, freeTextToken, matchCaptureData.Match);
                        break;
                    case ComplexToken complexToken:
                        switch (complexToken.Name)
                        {
                            case TokenName.KeyPattern:
                                length = ProcessReplaceKeyPattern(pattern, complexToken, matchCaptureData, outputIndieMatches, outputOffset);
                                break;
                            case TokenName.Pattern:
                                length = ProcessReplacePatternToken(pattern, complexToken, matchCaptureData, outputIndieMatches, outputOffset);
                                break;
                            case TokenName.MatchMultiple:
                                length = ProcessReplaceMatchMultipleToken(pattern, complexToken, matchCaptureData, outputIndieMatches, outputOffset);
                                break;
                            case TokenName.MultiLine:
                                length = ProcessReplaceMultiLineToken(pattern, complexToken, matchCaptureData, outputIndieMatches, outputOffset);
                                break;
                            case TokenName.UnorderedGroup:
                                length = ProcessReplaceUnorderedGroupToken(pattern, complexToken, matchCaptureData, outputIndieMatches, outputOffset);
                                break;
                            default:
                                throw new NotImplementedException($"Unsupported complex token: {complexToken.Name}");
                        }
                        break;
                    default:
                        throw new NotImplementedException($"Unsupported token: {token.Name}");
                }
                outputOffset += length - token.Length;
                totalLength += length;
            }

            return totalLength;
        }

        private readonly StringBuilder spaceBuilder = new();
        private void ProcessFindFreeText(string pattern, FreeTextToken freeTextToken)
        {
            var escapeCount = 0;
            spaceBuilder.Clear();
            for (var i = freeTextToken.Index; i < freeTextToken.Index + freeTextToken.Length; i++)
            {
                if (freeTextToken.EscapeIndices.Count > escapeCount && i == freeTextToken.EscapeIndices[escapeCount])
                {
                    if (escapeCount < freeTextToken.EscapeIndices.Count) escapeCount++;
                    continue;
                }

                var c = pattern[i];
                if(c == '\n' || (c == '\r' && i < pattern.Length - 1 && pattern[i + 1] == '\n'))
                {
                    hasNewLine = true;
                    AppendWhiteSpaceIfAny();
                    patternBuilder.Append(NewLineWithPrefixSpace);
                    if (c == '\r') i++; //skip \n
                } 
                else if(char.IsWhiteSpace(c))
                {
                    spaceBuilder.Append(c);
                }
                else
                {
                    AppendWhiteSpaceIfAny();
                    var regexEscaped = RegexEscapedChar(c);
                    if (regexEscaped == null) patternBuilder.Append(c);
                    else patternBuilder.Append(regexEscaped);
                }
            }

            AppendWhiteSpaceIfAny();

            static string? RegexEscapedChar(char c)
            {
                return c switch
                {
                    '.' => @"\.",
                    '*' => @"\*",
                    '+' => @"\+",
                    '?' => @"\?",
                    '(' => @"\(",
                    ')' => @"\)",
                    '[' => @"\[",
                    ']' => @"\]",
                    '{' => @"\{",
                    '}' => @"\}",
                    '\\' => @"\\",
                    '^' => @"\^",
                    '$' => @"\$",
                    '|' => @"\|",
                    _ => null
                };
            }

            void AppendWhiteSpaceIfAny()
            {
                if (spaceBuilder.Length == 0) return;
                if (_exactWhiteSpace) patternBuilder.Append(spaceBuilder);
                else patternBuilder.Append(@"[^\S\r\n]+");
                spaceBuilder.Clear();
            }
        }

        private int ProcessReplaceFreeText(string pattern, Token token, Match match)
        {
            var escapeCount = 0;
            var length = 0;
            var freeTextToken = token as FreeTextToken;
            for (var i = token.Index; i < token.Index + token.Length; i++)
            {
                if (freeTextToken != null && freeTextToken.EscapeIndices.Count > escapeCount && i == freeTextToken.EscapeIndices[escapeCount])
                {
                    if (escapeCount < freeTextToken.EscapeIndices.Count) escapeCount++;
                    continue;
                }

                var c = pattern[i];
                if(c == '\n' || (c == '\r' && i < pattern.Length - 1 && pattern[i + 1] == '\n'))
                {
                    patternBuilder.Append(outputLineEnding);
                    length += outputLineEnding.Length;
                    if(hasNewLine || hasMl)
                    {
                        patternBuilder.Append(match.Groups[PrefixSpaceLabel].ValueSpan);
                        length += match.Groups[PrefixSpaceLabel].Length;
                    }
                    if(c == '\r') i++; //skip \n
                } 
                else
                {
                    patternBuilder.Append(c);
                    length++;
                }
            }

            return length;
        }

        private void ProcessPlainText(string pattern, FreeTextToken freeTextToken)
        {
            if (freeTextToken.Name != TokenName.PlainText) throw new InvalidOperationException();
            var escapeCount = 0;
            for (var i = freeTextToken.Index; i < freeTextToken.Index + freeTextToken.Length; i++)
            {
                if (freeTextToken.EscapeIndices.Count > escapeCount && i == freeTextToken.EscapeIndices[escapeCount])
                {
                    if (escapeCount < freeTextToken.EscapeIndices.Count) escapeCount++;
                    continue;
                }

                var c = pattern[i];
                if (c == '\n' || (c == '\r' && i < pattern.Length - 1 && pattern[i + 1] == '\n'))
                {
                    patternBuilder.Append(NewLine);
                    if (c == '\r') i++; //skip \n
                    continue;
                }

                patternBuilder.Append(c);
            }
        }

        private void ProcessFindKeyPattern(string pattern, ComplexToken keyPatternToken)
        {
            var typeIndex = keyPatternToken.Children.FindIndex(t => t.Name == TokenName.Opener) + 1;
            var content = pattern.AsSpan(keyPatternToken.Children[typeIndex].Index, keyPatternToken.Children[typeIndex].Length);
            switch (content)
            {
                case "^":
                    hasSol = true;
                    return;
                case "$":
                    patternBuilder.Append($"(?=($|{NewLine}))");
                    return;
                case "~":
                    patternBuilder.Append(NewLine);
                    hasNewLine = true;
                    return;
            }
        }

        private readonly IDictionary<int, HashSet<int>> matchIndicesMap = new Dictionary<int, HashSet<int>>();
        private int ProcessReplaceKeyPattern(string pattern, ComplexToken keyPatternToken, MatchCaptureData matchCaptureData, List<IndividualMatch> outputIndieMatches, int outputOffset)
        {
            var typeIndex = keyPatternToken.Children.FindIndex(t => t.Name == TokenName.Opener) + 1;
            var content = pattern.AsSpan(keyPatternToken.Children[typeIndex].Index, keyPatternToken.Children[typeIndex].Length);
            switch (content)
            {
                case "#" or "##":
                    return ProcessMatchIndex(pattern, keyPatternToken, content, matchCaptureData, outputIndieMatches, outputOffset);
                case "~":
                    patternBuilder.Append(outputLineEnding);
                    return outputLineEnding.Length;
                default:
                    throw new NotImplementedException($"Unsupported key pattern: {content.ToString()}");
            }
        }

        private int ProcessMatchIndex(string pattern, ComplexToken keyPatternToken, ReadOnlySpan<char> content, MatchCaptureData matchCaptureData, List<IndividualMatch> outputIndieMatches, int outputOffset)
        {
            var children = keyPatternToken.Children;
            var index = (content is "##" ? matchCaptureData.CaptureIndex : matchCaptureData.MatchIndex) + 1;
            var count = content is "##" ? matchCaptureData.CaptureCount : matchCaptureData.MatchCount;

            if (children.Count == 3) //Simple key pattern with no modifiers
            {
                patternBuilder.Append(index);
                return index.ToString().Length;
            }

            switch (children[2].Name)
            {
                case TokenName.Evaluate:
                    var replacement = Evaluate(pattern, ((ComplexToken)children[2]).Children[^1], index - 1, 0, count, 0, ReadOnlySpan<char>.Empty);
                    patternBuilder.Append(replacement);
                    return replacement.ToString().Length;
                case TokenName.Addition:
                    var optionalToken = (ComplexToken)children[2];
                    if (!matchIndicesMap.TryGetValue(keyPatternToken.Index, out var matchIndices))
                    {
                        matchIndices = [];
                        matchIndicesMap.Add(keyPatternToken.Index, matchIndices);
                        var paramsToken = (ComplexToken)optionalToken.Children[3];
                        switch (paramsToken.Name)
                        {
                            case TokenName.StartMiddleEnd:
                                foreach (var modifierToken in paramsToken.Children)
                                {
                                    var modifier = pattern.AsSpan(modifierToken.Index, modifierToken.Length);
                                    switch (modifier)
                                    {
                                        case "x":
                                            matchIndices.Add(1);
                                            break;
                                        case "y":
                                            for (var i = 2; i < count; i++)
                                            {
                                                matchIndices.Add(i);
                                            }
                                            break;
                                        case "z":
                                            matchIndices.Add(count);
                                            break;
                                    }
                                }
                                break;
                            case TokenName.Indices:
                                for (var i = 0; i < paramsToken.Children.Count; i += 2)
                                {
                                    var indexToken = paramsToken.Children[i];
                                    var indexSpan = pattern.AsSpan(indexToken.Index, indexToken.Length);
                                    matchIndices.Add(int.Parse(indexSpan));
                                }
                                break;
                            case TokenName.StartIntervalEnd:
                                var startToken = paramsToken.Children[2];
                                var startSpan = pattern.AsSpan(startToken.Index, startToken.Length);
                                var start = int.Parse(startSpan);
                                var interval = 1;
                                var end = count;
                                for (var i = 3; i < paramsToken.Children.Count - 1; i += 4)
                                {
                                    var modSpan = pattern.AsSpan(paramsToken.Children[i + 1].Index, paramsToken.Children[i + 1].Length);
                                    var valueSpan = pattern.AsSpan(paramsToken.Children[i + 3].Index, paramsToken.Children[i + 3].Length);
                                    var value = int.Parse(valueSpan);
                                    if (modSpan is "+") interval = value;
                                    else if (modSpan is "e") end = value;
                                }
                                if(interval == 0) interval = 1;
                                if(end > count) end = count;
                                for (var i = start; i <= end; i += interval)
                                {
                                    matchIndices.Add(i);
                                }
                                break;
                            default:
                                throw new ArgumentOutOfRangeException();
                        }
                    }

                    if (!matchIndices.Contains(index))
                    {
                        for (var i = 5; i < children.Count; i++)
                        {
                            var singleLineToken = (ComplexToken)children[i];
                            foreach (var child in singleLineToken.Children)
                            {
                                if (child.Name != TokenName.Pattern) continue;
                                var labelToken = ((ComplexToken)child).Children[1];
                                var label = pattern.Substring(labelToken.Index, labelToken.Length);
                                var n = GetAlphabeticalOrderIndex(outputIndieMatches, l => l.Label, label);
                                if (n.DidNotExist) outputIndieMatches.Insert(n.Index, new IndividualMatch(label, []));
                            }
                        }
                        return 0;
                    }

                    var outputStart = keyPatternToken.Index + outputOffset;
                    var offset = 0;
                    var singleLineStart = optionalToken.Children.Count > 5 ? optionalToken.Children[5].Index : 0;
                    var outputLength = 0;
                    for (var i = 5; i < optionalToken.Children.Count; i++)
                    {
                        var singleLineToken = (ComplexToken)optionalToken.Children[i];
                        var length = ProcessReplaceFullStructure(pattern, singleLineToken.Children, matchCaptureData, outputIndieMatches, outputStart - singleLineStart - offset);
                        offset += singleLineToken.Length - length;
                        outputLength += length;
                    }
                    return outputLength;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        private void ProcessFindPatternToken(string pattern, ComplexToken patternToken)
        {
            string? label = null;
            var labelIndex = 1;
            var elements = patternToken.Children;
            var restriction = @"[^\r\n]".AsSpan();
            var quantifier = "+?".AsSpan();
            PatternData? patternData = null;
            if (elements[1].Name == TokenName.Label)
            {
                label = pattern.Substring(elements[1].Index, elements[1].Length);
                if (patternMap.ContainsKey(label))
                {
                    patternBuilder.Append($"\\k<{label}>");
                    return;
                }
                patternData = new PatternData(label);
                patternMap.Add(label, patternData);
            }
            else //Multi-match or regex pattern with no label
            {
                labelIndex = -1; //1 - label - Demarcate/StartPlainTextSymbol
            }

            if (elements.Count > labelIndex + 2)
            {
                if (elements[labelIndex + 2].Name == TokenName.RestrictionQuantifierNewLine)
                {
                    ProcessRestrictionQuantifierNewLine((ComplexToken)elements[3], ref restriction, ref quantifier);
                    patternBuilder.Append($"(?<{label}>{restriction}{quantifier})");
                }
                else if (elements[labelIndex + 2].Name == TokenName.MatchMultiple)
                {
                    ProcessMatchMultiple((ComplexToken)elements[labelIndex + 2], restriction, quantifier);
                    patternData?.IsMultiMatch = true;
                }
                else if (elements[labelIndex + 2].Name == TokenName.Optional)
                {
                    ProcessOptionalMatch((ComplexToken)elements[labelIndex + 2]);
                }
                else if (elements[labelIndex + 2].Name == TokenName.PlainText)
                {
                    ProcessRegex((FreeTextToken)elements[labelIndex + 2]);
                }
                else if (elements[labelIndex + 2].Name == TokenName.Composite)
                {
                    ProcessComposite((ComplexToken)elements[labelIndex + 2]);
                }
                else if (elements[labelIndex + 2].Name == TokenName.Closer)
                {
                    patternBuilder.Append($"(?<{label}>{restriction}{quantifier})");
                }
                else if (elements[labelIndex + 3].Name == TokenName.PlainText)
                {
                    ProcessRegex((FreeTextToken)elements[labelIndex + 3]);
                }
                else if (elements[labelIndex + 3].Name == TokenName.Composite)
                {
                    ProcessComposite((ComplexToken)elements[labelIndex + 3]);
                }
                else
                {
                    throw new NotImplementedException();
                }
            }
            else
            {
                patternBuilder.Append($"(?<{label}>{restriction}{quantifier})");
            }
            return;

            void ProcessRestrictionQuantifierNewLine(ComplexToken restrictionQuantifierToken, ref ReadOnlySpan<char> restriction, ref ReadOnlySpan<char> quantifier)
            {
                var modifiers = restrictionQuantifierToken.Children;
                var restrictionChar = '\0';
                var hasL = false;
                foreach (var modifier in modifiers)
                {
                    if (modifier.Name is TokenName.Quantifier or TokenName.ExactAmountQuantifier)
                    {
                        ProcessQuantifier(pattern, (ComplexToken)modifier, ref quantifier);
                    }
                    else
                    {
                        var modifierSpan = pattern.AsSpan(modifier.Index, modifier.Length);
                        switch (modifierSpan)
                        {
                            case "l":
                                hasL = true;
                                continue;
                            case "w":
                                restrictionChar = 'w';
                                continue;
                            case "d":
                                restrictionChar = 'd';
                                patternData!.IsDigit = true;
                                continue;
                            case "s":
                                restrictionChar = 's';
                                continue;
                            default: throw new NotSupportedException($"Unsupported restriction modifier: {modifierSpan.ToString()}");
                        }
                    }
                }

                restriction = restrictionChar switch
                {
                    'w' => (hasL ? @"[\w\r\n]" : "\\w").AsSpan(),
                    'd' => (hasL ? @"[\d\r\n]" : "\\d").AsSpan(),
                    's' => (hasL ? "\\s" : @"[^\S\r\n]").AsSpan(),
                    _ => hasL ? @"[\S\s]" : restriction
                };
            }

            void ProcessMatchMultiple(ComplexToken matchMultipleToken, ReadOnlySpan<char> restriction, ReadOnlySpan<char> quantifier)
            {
                //Basically: $"(?:{singleLineStructure}(?:{separator}{singleLineStructure})quantifierInner)quantifierOuter";
                //Or without separator: $"(?:{singleLineStructure})quantifierOuter";
                var matchMultipleElements = matchMultipleToken.Children;
                patternBuilder.Append("(?:");
                var singleLineStructureStartIndex = patternBuilder.Length;
                if (label != null) patternBuilder.Append($"(?<{label}>");
                var hasSeparator = matchMultipleElements[3].Length > 0;
                var quantifierInner = "*?".AsSpan();
                var quantifierOuter = ReadOnlySpan<char>.Empty;
                var extrasIndex = 6;
                if (matchMultipleElements.Count > extrasIndex)
                {
                    if (matchMultipleElements[extrasIndex].Name is TokenName.Quantifier or TokenName.ExactAmountQuantifier)
                    {
                        if (hasSeparator) ProcessQuantifierWithSeparator(pattern, (ComplexToken)matchMultipleElements[extrasIndex], ref quantifierInner, ref quantifierOuter);
                        else ProcessQuantifier(pattern, (ComplexToken)matchMultipleElements[extrasIndex], ref quantifierOuter);
                        extrasIndex += 2;
                    }
                    if (matchMultipleElements.Count > extrasIndex)
                    {
                        for (var i = extrasIndex; i < matchMultipleElements.Count; i++)
                        {
                            ProcessFindFullStructure(pattern, ((ComplexToken)matchMultipleElements[i]).Children);
                        }
                    }
                    else patternBuilder.Append($"{restriction}{quantifier}");
                }
                else patternBuilder.Append($"{restriction}{quantifier}");
                if (label != null) patternBuilder.Append(')');
                var singleLineStructureLength = patternBuilder.Length - singleLineStructureStartIndex;
                if (hasSeparator)
                {
                    patternBuilder.Append("(?:");
                    ProcessPlainText(pattern, (FreeTextToken)matchMultipleElements[3]);
                    patternBuilder.Append(patternBuilder, singleLineStructureStartIndex, singleLineStructureLength);
                    patternBuilder.Append($"){quantifierInner}");
                }
                patternBuilder.Append($"){quantifierOuter}");
            }

            void ProcessOptionalMatch(ComplexToken optionalToken)
            {
                var matchMultipleElements = optionalToken.Children;
                if (label != null) patternBuilder.Append($"(?<{label}>");
                else patternBuilder.Append("(?:");
                for (var i = 2; i < matchMultipleElements.Count; i++)
                {
                    ProcessFindFullStructure(pattern, ((ComplexToken)matchMultipleElements[i]).Children);
                }
                patternBuilder.Append(")?");
            }

            void ProcessRegex(FreeTextToken regexToken)
            {
                if (label != null) patternBuilder.Append($"(?<{label}>");
                else patternBuilder.Append("(?:");
                ProcessPlainText(pattern, regexToken);
                if (pattern[regexToken.Index + regexToken.Length - 1] == '\\') patternBuilder.Append("\\)");
                else patternBuilder.Append(')');
            }

            void ProcessComposite(ComplexToken compositeToken)
            {
                if (label != null) patternBuilder.Append($"(?<{label}>");
                else patternBuilder.Append("(?:");
                foreach (var child in compositeToken.Children)
                {
                    if (child.Name == TokenName.Symbol)
                    {
                        patternBuilder.Append("|");
                        continue;
                    }
                    ProcessFindFullStructure(pattern, ((ComplexToken)child).Children);
                }
                patternBuilder.Append(')');
            }
        }

        private static void ProcessQuantifier(string pattern, ComplexToken quantifierToken, ref ReadOnlySpan<char> quantifier)
        {
            switch (quantifierToken.Name)
            {
                case TokenName.Quantifier:
                {
                    var (hasOptional, hasGreedy) = GetQuantifierFlags(pattern, quantifierToken);
                    quantifier = (hasOptional, hasGreedy) switch
                    {
                        (true, false) => "*?".AsSpan(),
                        (false, true) => "+".AsSpan(),
                        (true, true) => "*".AsSpan(),
                        _ => throw new ArgumentOutOfRangeException()
                    };
                    break;
                }
                case TokenName.ExactAmountQuantifier:
                {
                    var hasBoth = GetQuantifierBounds(pattern, quantifierToken, out var lower, out var upper);
                    quantifier = hasBoth ? $"{{{lower},{upper}}}".AsSpan() : $"{{{lower}}}".AsSpan();
                    break;
                }
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        private static void ProcessQuantifierWithSeparator(string pattern, ComplexToken quantifierToken, ref ReadOnlySpan<char> quantifierInner, ref ReadOnlySpan<char> quantifierOuter)
        {
            switch (quantifierToken.Name)
            {
                case TokenName.Quantifier:
                {
                    var (hasOptional, hasGreedy) = GetQuantifierFlags(pattern, quantifierToken);
                    switch (hasOptional, hasGreedy)
                    {
                        case (true, false):
                                quantifierInner = "*?".AsSpan();
                                quantifierOuter = "?".AsSpan();
                                break;
                        case (false, true):
                                quantifierInner = "*".AsSpan();
                                quantifierOuter = ReadOnlySpan<char>.Empty;
                                break;
                        case (true, true):
                                quantifierInner = "*".AsSpan();
                                quantifierOuter = "?".AsSpan();
                                break;
                    }
                    break;
                }
                case TokenName.ExactAmountQuantifier:
                {
                    var hasBoth = GetQuantifierBounds(pattern, quantifierToken, out var lower, out var upper);
                    var lowerInt = int.Parse(lower);
                    if(lowerInt == 0) quantifierOuter = "?".AsSpan();
                    else
                    {
                        lower = (lowerInt - 1).ToString().AsSpan();
                        quantifierOuter = ReadOnlySpan<char>.Empty;
                    }
                    if (hasBoth)
                    {
                        if(!upper.IsEmpty) upper = int.Max(0, int.Parse(upper) - 1).ToString().AsSpan();
                        quantifierInner = $"{{{lower},{upper}}}".AsSpan();
                    }
                    else
                    {
                        if (lowerInt == 0) quantifierOuter = $"{{{lower}}}".AsSpan();
                        quantifierInner = $"{{{lower}}}".AsSpan();
                    }
                    break;
                }
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        private static (bool Optional, bool Greedy) GetQuantifierFlags(string pattern, ComplexToken quantifierToken)
        {
            var hasGreedy = false;
            var hasOptional = false;

            foreach (var mod in quantifierToken.Children)
            {
                var modText = pattern.AsSpan(mod.Index, mod.Length);
                switch (modText)
                {
                    case "g":
                        hasGreedy = true;
                        continue;
                    case "o":
                        hasOptional = true;
                        continue;
                }
            }

            return (hasOptional, hasGreedy);
        }

        private static bool GetQuantifierBounds(string pattern, ComplexToken quantifierToken, out ReadOnlySpan<char> lower, out ReadOnlySpan<char> upper)
        {
            var hasBoth = quantifierToken.Children.Count > 3;
            lower = pattern.AsSpan(quantifierToken.Children[1].Index, quantifierToken.Children[1].Length);
            upper = quantifierToken.Children.Count > 4
                ? pattern.AsSpan(quantifierToken.Children[3].Index, quantifierToken.Children[3].Length)
                : ReadOnlySpan<char>.Empty;
            return hasBoth;
        }

        private readonly StringBuilder _evalBuilder = new();
        private int Evaluate(string pattern, Token token, int i, int j, int c, int d, ReadOnlySpan<char> m)
        {
            _evalBuilder.Clear();
            for (var n = token.Index; n < token.Index + token.Length; n++)
            {
                var symbol = pattern[n];
                _ = symbol switch
                {
                    'i' => _evalBuilder.Append(i + 1),
                    'j' => _evalBuilder.Append(j + 1),
                    'c' => _evalBuilder.Append(c),
                    'd' => _evalBuilder.Append(d),
                    'm' => _evalBuilder.Append(int.Parse(m)),
                    _ => _evalBuilder.Append(symbol)
                };
            }

            return EvaluateString(_evalBuilder.ToString());

            static int EvaluateString(string expression)
            {
                var exceptionMessage = $"Expression \"{expression}\" could not be evaluated.";
                try
                {
                    var expr = new Expression(expression);
                    return expr.Evaluate<int>();
                }
                catch (NCalcParserException e)
                {
                    throw new ArithmeticException(exceptionMessage, e);
                }
                catch (NCalcEvaluationException e)
                {
                    throw new ArithmeticException(exceptionMessage, e);
                }
            }
        }

        private int ProcessReplacePatternToken(string pattern, ComplexToken patternToken, MatchCaptureData matchCaptureData, List<IndividualMatch> outputIndieMatches, int outputOffset)
        {
            var elements = patternToken.Children;
            var label = pattern.Substring(elements[1].Index, elements[1].Length);
            if (!patternMap.TryGetValue(label, out var patternData))
            {
                patternBuilder.Append(pattern.AsSpan(patternToken.Index, patternToken.Length)); //Use the pattern text as is
                return patternToken.Length;
            }

            var outputCaptures = new List<MatchData>();
            var n = GetAlphabeticalOrderIndex(outputIndieMatches, l => l.Label, label);
            if (n.DidNotExist) outputIndieMatches.Insert(n.Index, new IndividualMatch(label, outputCaptures));
            else outputCaptures = outputIndieMatches[n.Index].Captures;

            if (elements.Count <= 3) //Simple pattern with no transform
            {
                if (!TryGetCapture(out var capture)) return 0;
                patternBuilder.Append(capture.ValueSpan);
                if(capture.Length > 0) outputCaptures.Add(new MatchData(patternToken.Index + outputOffset, capture.Length, capture.Value));
                return capture.Length;
            }

            var children = ((ComplexToken)elements[3]).Children;
            int length;
            switch (elements[3].Name)
            {
                case TokenName.Optional:
                    var modifier = pattern.AsSpan(children[0].Index, children[0].Length);

                    var hasCapture = TryGetCapture(out var capture);
                    if ((modifier is not "o" || !hasCapture || capture.ValueSpan.IsEmpty) && (modifier is not "oi" || (hasCapture && !capture.ValueSpan.IsEmpty)))
                    {
                        for (var i = 2; i < children.Count - 1; i++)
                        {
                            var singleLineToken = (ComplexToken)children[i];
                            foreach (var child in singleLineToken.Children)
                            {
                                if (child.Name != TokenName.Pattern) continue;
                                var labelToken = ((ComplexToken)child).Children[1];
                                label = pattern.Substring(labelToken.Index, labelToken.Length);
                                n = GetAlphabeticalOrderIndex(outputIndieMatches, l => l.Label, label);
                                if (n.DidNotExist) outputIndieMatches.Insert(n.Index, new IndividualMatch(label, []));
                            }
                        }
                        return 0;
                    }

                    var outputMatchData = new MatchData(0, 0, string.Empty);
                    outputCaptures.Add(outputMatchData);
                    outputMatchData.Index = patternToken.Index + outputOffset;
                    var offset = 0;
                    var singleLineStart = children.Count > 2 ? children[2].Index : 0;
                    for (var i = 2; i < children.Count; i++)
                    {
                        var singleLineToken = (ComplexToken)children[i];
                        length = ProcessReplaceFullStructure(pattern, singleLineToken.Children, matchCaptureData, outputIndieMatches, outputMatchData.Index - singleLineStart - offset);
                        offset += singleLineToken.Length - length;
                        outputMatchData.Length += length;
                    }
                    outputMatchData.Text = patternBuilder.ToString(outputMatchData.Index, outputMatchData.Length);
                    return outputMatchData.Length;

                case TokenName.Duplicate:
                    var duplicationAmount = Evaluate(pattern, children[2], matchCaptureData.MatchIndex, matchCaptureData.CaptureIndex,
                        matchCaptureData.MatchCount, matchCaptureData.CaptureCount, ReadOnlySpan<char>.Empty);
                    if (duplicationAmount == 0 || !TryGetCapture(out capture)) return 0;
                    patternBuilder.Append(capture.ValueSpan);
                    length = capture.Length;
                    if (duplicationAmount == 1)
                    {
                        outputCaptures.Add(new MatchData(patternToken.Index + outputOffset, length, capture.Value));
                        return length;
                    }

                    var separatorStart = patternToken.Index + outputOffset + capture.Length;
                    var separatorLength = 0;
                    if (children.Count > 4)
                    {
                        separatorLength = ProcessReplaceFreeText(pattern, (FreeTextToken)children[4], matchCaptureData.Match);
                        length += separatorLength;
                    }
                    patternBuilder.Append(capture.ValueSpan);
                    length += capture.Length;

                    for (var i = 0; i < duplicationAmount - 2; i++)
                    {
                        patternBuilder.Append(patternBuilder, separatorStart, separatorLength);
                        length += separatorLength;
                        patternBuilder.Append(capture.ValueSpan);
                        length += capture.Length;
                    }

                    outputCaptures.Add(new MatchData(patternToken.Index + outputOffset, length, patternBuilder.ToString(patternToken.Index + outputOffset, length)));
                    return length;

                case TokenName.Capitalize:
                    var capitalizeModifier = pattern.AsSpan(children[2].Index, children[2].Length);
                    if (!TryGetCapture(out capture) || capture.Length == 0) return 0;
                    patternBuilder.Append(capitalizeModifier switch
                    {
                        "u" => capture.Value.ToUpper(), //u: Upper case
                        "l" => capture.Value.ToLower(), //l: Lower case
                        "fu" => capture.Value[..1].ToUpper() + capture.Value[1..], //fu: First letter upper case
                        "fl" => capture.Value[..1].ToLower() + capture.Value[1..], //fl: First letter lower case
                        "s" => capture.Value[..1].ToUpper() + capture.Value[1..].ToLower(), //s: Sentence case
                        _ => throw new ArgumentOutOfRangeException()
                    });
                    outputCaptures.Add(new MatchData(patternToken.Index + outputOffset, capture.Length,
                        patternBuilder.ToString(patternToken.Index + outputOffset, capture.Length)));
                    return capture.Length;

                case TokenName.Evaluate:
                    if (!TryGetCapture(out capture)) return 0;
                    var replacement = Evaluate(pattern, children[2], matchCaptureData.MatchIndex, matchCaptureData.CaptureIndex, matchCaptureData.MatchCount,
                        matchCaptureData.CaptureCount, capture.ValueSpan);
                    patternBuilder.Append(replacement);
                    length = replacement.ToString().Length;
                    outputCaptures.Add(new MatchData(patternToken.Index + outputOffset, length,
                        patternBuilder.ToString(patternToken.Index + outputOffset, length)));
                    return length;
            }

            return 0;

            bool TryGetCapture(out Capture capture)
            {
                var captures = FindCaptures(matchCaptureData.Scope, matchCaptureData.Match.Groups[label].Captures);
                capture = captures.Count > 0 ? captures[0] : null!;
                return captures.Count > 0;
            }
        }

        private int ProcessReplaceMatchMultipleToken(string pattern, ComplexToken patternToken, MatchCaptureData matchCaptureData, List<IndividualMatch> outputIndieMatches, int outputOffset)
        {
            var elements = patternToken.Children;
            var label = pattern.Substring(elements[1].Index, elements[1].Length);
            if (!patternMap.TryGetValue(label, out var patternData))
            {
                patternBuilder.Append(pattern.AsSpan(patternToken.Index, patternToken.Length)); //Use the pattern text as is
                return patternToken.Length;
            }

            var outputCaptures = new List<MatchData>();
            var n = GetAlphabeticalOrderIndex(outputIndieMatches, l => l.Label, label);
            if (n.DidNotExist) outputIndieMatches.Insert(n.Index, new IndividualMatch(label, outputCaptures));
            else outputCaptures = outputIndieMatches[n.Index].Captures;

            var inputCaptures = FindCaptures(matchCaptureData.Scope, matchCaptureData.Match.Groups[label].Captures);
            const int sortIndex = 6;
            var singleLineIndex = 7;
            int[] order = [.. Enumerable.Range(0, inputCaptures.Count)];
            var children = patternToken.Children;
            if (children.Count > sortIndex && children[sortIndex].Name == TokenName.MatchMultipleReorder)
            {
                singleLineIndex = 8;
                GetMatchMultipleOrderIndices(pattern, (ComplexToken)children[sortIndex], matchCaptureData, label, inputCaptures, ref order);
            }

            var totalLength = 0;
            var outputStart = patternToken.Index + outputOffset;
            foreach (var s in order)
            {
                var outputMatchData = new MatchData(outputStart + totalLength, 0, string.Empty);
                outputCaptures.Add(outputMatchData);
                if (children.Count > singleLineIndex)
                {
                    var offset = 0;
                    for (var i = singleLineIndex; i < children.Count - 1; i++)
                    {
                        var singleLineToken = (ComplexToken)children[i];
                        var length = ProcessReplaceFullStructure(pattern, singleLineToken.Children, matchCaptureData with { Scope = new Scope(inputCaptures[s], inputCaptures, matchCaptureData.Scope), CaptureIndex = s, CaptureCount = inputCaptures.Count },
                            outputIndieMatches, outputMatchData.Index - children[singleLineIndex].Index - offset);
                        offset += singleLineToken.Length - length;
                        outputMatchData.Length += length;
                    }
                }
                else
                {
                    patternBuilder.Append(inputCaptures[s]);
                    outputMatchData.Length += inputCaptures[s].Length;
                }

                outputMatchData.Text = patternBuilder.ToString(outputMatchData.Index, outputMatchData.Length);
                totalLength += outputMatchData.Length;

                if (s == order[^1]) break;
                totalLength += ProcessReplaceFreeText(pattern, (FreeTextToken)children[5], matchCaptureData.Match);
            }

            return totalLength;
        }

#if NETFRAMEWORK
        private static IList<Capture> FindCaptures(Scope scope, CaptureCollection all) => FindCaptures(scope, new CaptureList(all));
        private static IList<Capture> CapturesWithin(Capture parent, CaptureCollection all) => CapturesWithin(parent, new CaptureList(all));
#endif

        private static IList<Capture> FindCaptures(Scope scope, IList<Capture> all)
        {
            Scope? inner = null;
            for (var current = scope; current != null; inner = current, current = current.Parent)
            {
                var found = CapturesWithin(current.Item, all);
                if (found.Count == 0) continue;
                //Found further out, but inside another item of the list: this item simply doesn't have it
                if (inner != null && IsInsideAny(inner.Items, found[0])) return [];
                return found;
            }
            return [];
        }

        private static IList<Capture> CapturesWithin(Capture parent, IList<Capture> all)
        {
            var start = CountWhile(all, c => c.Index < parent.Index);
            var end = CountWhile(all, c => c.Index + c.Length <= parent.Index + parent.Length);
            if (start == 0 && end == all.Count) return all;
            var captures = new List<Capture>();
            for (var i = start; i < end; i++) captures.Add(all[i]);
            return captures;
        }

        private static bool IsInsideAny(IList<Capture> items, Capture capture)
        {
            var i = CountWhile(items, item => item.Index <= capture.Index) - 1;
            return i >= 0 && capture.Index + capture.Length <= items[i].Index + items[i].Length;
        }

        //Binary search. The captures of a group are in order, so the condition is true up to some point and false after it
        private static int CountWhile(IList<Capture> captures, Func<Capture, bool> condition)
        {
            int low = 0, high = captures.Count;
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (condition(captures[middle])) low = middle + 1;
                else high = middle;
            }
            return low;
        }

        private void GetMatchMultipleOrderIndices(string pattern, ComplexToken reorderToken, MatchCaptureData matchCaptureData, string patternLabel, IList<Capture> captures, ref int[] order)
        {
            var sortParamsTokens = reorderToken.Children;
            var paramCaptures = new List<IList<string>>();
            var sortParams = new List<(int ArrayIndex, bool Ascending, bool IsDigit)>();
            for (var i = 1; i < sortParamsTokens.Count; i += 2)
            {
                if (sortParamsTokens[i].Name == TokenName.MatchMultipleSortByCapture && sortParamsTokens[i] is ComplexToken complexToken)
                {
                    var paramTokens = complexToken.Children;
                    string captureLabel;
                    if (paramTokens.Count > 2)
                    {
                        var label = pattern.Substring(paramTokens[2].Index, paramTokens[2].Length);
                        if (!matchCaptureData.Match.Groups.ContainsKey(label)) continue;
                        captureLabel = label;
                        paramCaptures.Add(GetParamCaptures(captureLabel, patternMap[captureLabel].IsDigit));
                    }
                    else
                    {
                        captureLabel = patternLabel;
                        paramCaptures.Add([.. captures.Select(c => c.Value)]);
                    }
                    sortParams.Add((sortParams.Count, pattern.AsSpan(paramTokens[0].Index, paramTokens[0].Length) is ">", patternMap[captureLabel].IsDigit));
                }
                else
                {
                    Array.Reverse(order);
                    break;
                }
            }

            if (paramCaptures.Count > 0)
            {
                order = SortMultiCriteria(paramCaptures, sortParams, captures.Count);
            }
            return;

            IList<string> GetParamCaptures(string captureLabel, bool isDigit)
            {
                var labelCaptures = FindCaptures(matchCaptureData.Scope, matchCaptureData.Match.Groups[captureLabel].Captures);
                var values = new List<string>();
                foreach (var item in captures)
                {
                    var found = CapturesWithin(item, labelCaptures);
                    values.Add(found.Count > 0 ? found[0].Value : isDigit ? "0" : string.Empty);
                }
                return values;
            }
        }

        private void ProcessFindMultiLineToken(string pattern, ComplexToken multiLineToken)
        {
            //Basically: $"(?:{precedingSpace}{singleLineStructure}(?:{NewLineWithPrefixSpace()}{precedingSpace}{singleLineStructure})quantifierInner)quantifierOuter";
            //Or with preceding new line: $"(?:{NewLineWithPrefixSpace()}{precedingSpace}{singleLineStructure})quantifierOuter";
            //If allowEmptyLines is true, we have (?:{NewLineWithPrefixSpace()}{precedingSpace}{singleLineStructure}|{NewLine}[^\S\r\n]*)
            var elements = multiLineToken.Children;
            var noIndentation = elements[0].Name == TokenName.KeyPattern; //KeyPattern here is NoIndent
            var hasPrecedingNewLine = elements[0].Name == TokenName.NewLine || noIndentation; //NoIndent is a key pattern with a preceding new line
            var indexOffset = hasPrecedingNewLine ? 1 : 0;
            var precedingSpace = pattern.AsSpan(elements[indexOffset].Index, elements[indexOffset].Length);
            string? label = null;
            if (elements[indexOffset + 2].Name == TokenName.Label)
            {
                label = pattern.Substring(elements[indexOffset + 2].Index, elements[indexOffset + 2].Length);
                indexOffset += 2;
                if (patternMap.ContainsKey(label))
                {
                    patternBuilder.Append($"\\k<{label}>");
                    return;
                }
                patternMap.Add(label, new PatternData(label));
            }

            patternBuilder.Append("(?:");
            if (!hasPrecedingNewLine) patternBuilder.Append($"(?<=(?:^|{NewLine})\\k<{PrefixSpaceLabel}>)"); //See MultiLineGreedy Test
            var singleLineStructureStartIndex = patternBuilder.Length;
            if (hasPrecedingNewLine) patternBuilder.Append(noIndentation ? NewLine : NewLineWithPrefixSpace); //At start of pattern, no need to match a new line before the first line
            patternBuilder.Append(precedingSpace);
            if (label != null) patternBuilder.Append($"(?<{label}>");
            var restriction = @"[^\r\n]".AsSpan();
            var quantifier = "*".AsSpan();
            var quantifierInner = "*?".AsSpan();
            var quantifierOuter = hasPrecedingNewLine ? "+?" : ReadOnlySpan<char>.Empty;
            var extrasIndex = indexOffset + 4;
            var allowEmptyLines = false;
            if (elements.Count - 2 > extrasIndex)
            {
                if (elements[extrasIndex].Name == TokenName.MultiLineQuantifier)
                {
                    var quant = (ComplexToken)elements[extrasIndex];
                    foreach (var child in quant.Children)
                    {
                        if (child is ComplexToken quantifierToken)
                        {
                            if (hasPrecedingNewLine) ProcessQuantifier(pattern, quantifierToken, ref quantifierOuter);
                            else ProcessQuantifierWithSeparator(pattern, quantifierToken, ref quantifierInner, ref quantifierOuter);
                        }
                        else if (child.TextSpan is "x") allowEmptyLines = true;
                    }
                    extrasIndex += 2;
                }
                if (elements.Count - 2 > extrasIndex)
                {
                    for (var i = extrasIndex; i < elements.Count - 2; i++)
                    {
                        ProcessFindFullStructure(pattern, ((ComplexToken)elements[i]).Children);
                    }
                }
                else patternBuilder.Append($"{restriction}{quantifier}");
            }
            else patternBuilder.Append($"{restriction}{quantifier}");
            if (label != null) patternBuilder.Append(')');
            patternBuilder.Append($"(?=$|{NewLine})"); //Every line must reach the end of its line, even if the line pattern ends with a lazy capture
            var singleLineStructureLength = patternBuilder.Length - singleLineStructureStartIndex;
            if (hasPrecedingNewLine)
            {
                if (allowEmptyLines) AppendEmptyLine(singleLineStructureStartIndex);
            }
            else
            {
                patternBuilder.Append("(?:");
                var nextLineStartIndex = patternBuilder.Length;
                patternBuilder.Append(noIndentation ? NewLine : NewLineWithPrefixSpace); //For now, noIndentation is always false here, but it may be used in the future
                patternBuilder.Append(patternBuilder, singleLineStructureStartIndex, singleLineStructureLength);
                if (allowEmptyLines) AppendEmptyLine(nextLineStartIndex);
                patternBuilder.Append($"){quantifierInner}");
            }
            patternBuilder.Append($"){quantifierOuter}");

            hasMl = true;

            void AppendEmptyLine(int ordinaryLineStartIndex)
            {
                //Only if the ordinary line can't match. Otherwise a blank line could match in two ways, and a failed search would try every combination
                var ordinaryLineLength = patternBuilder.Length - ordinaryLineStartIndex;
                patternBuilder.Append("|(?!").Append(patternBuilder, ordinaryLineStartIndex, ordinaryLineLength).Append($"){NewLine}");
                if (label != null) patternBuilder.Append($"(?<{label}>");
                patternBuilder.Append($@"(?<{EmptyLineLabel}>[^\S\r\n]*)(?=$|{NewLine})");
                if (label != null) patternBuilder.Append(')');
            }
        }

        private int ProcessReplaceMultiLineToken(string pattern, ComplexToken multiLineToken, MatchCaptureData matchCaptureData, List<IndividualMatch> outputIndieMatches, int outputOffset)
        {
            var children = multiLineToken.Children;
            var noIndentation = children[0].Name == TokenName.KeyPattern; //KeyPattern here is NoIndent
            var hasPrecedingNewLine = children[0].Name == TokenName.NewLine || noIndentation; //NoIndent is a key pattern with a preceding new line
            var indexOffset = hasPrecedingNewLine ? 1 : 0;
            var precedingSpace = pattern.AsSpan(children[indexOffset].Index, children[indexOffset].Length);
            var label = pattern.Substring(children[indexOffset + 3].Index, children[indexOffset + 3].Length);
            if (!patternMap.TryGetValue(label, out var patternData))
            {
                if (hasPrecedingNewLine)
                {
                    patternBuilder.Append(outputLineEnding);
                    patternBuilder.Append(pattern.AsSpan(children[1].Index, multiLineToken.Length - children[0].Length)); //Use the pattern text as is
                    return multiLineToken.Length - children[0].Length + outputLineEnding.Length;
                }
                patternBuilder.Append(pattern.AsSpan(multiLineToken.Index, multiLineToken.Length)); //Use the pattern text as is
                return multiLineToken.Length;
            }

            var lineCaptures = FindCaptures(matchCaptureData.Scope, matchCaptureData.Match.Groups[label].Captures);

            var outputCaptures = new List<MatchData>();
            var n = GetAlphabeticalOrderIndex(outputIndieMatches, l => l.Label, label);
            if (n.DidNotExist) outputIndieMatches.Insert(n.Index, new IndividualMatch(label, outputCaptures));
            else outputCaptures = outputIndieMatches[n.Index].Captures;

            var sortIndex = indexOffset + 6;
            var singleLineIndex = indexOffset + 7;
            int[] order = [.. Enumerable.Range(0, lineCaptures.Count)];
            if (children.Count > sortIndex && children[sortIndex].Name == TokenName.MatchMultipleReorder)
            {
                singleLineIndex = indexOffset + 8;
                GetMatchMultipleOrderIndices(pattern, (ComplexToken)children[sortIndex], matchCaptureData, label, lineCaptures, ref order);
            }

            var totalLength = 0;
            foreach (var s in order)
            {
                var emptyLineCapture = CapturesWithin(lineCaptures[s], matchCaptureData.Match.Groups[EmptyLineLabel].Captures);
                if (emptyLineCapture.Count > 0)
                {
                    if (s != order[0] || hasPrecedingNewLine)
                    {
                        patternBuilder.Append(outputLineEnding);
                        totalLength += outputLineEnding.Length;
                    }
                    patternBuilder.Append(emptyLineCapture[0].ValueSpan);
                    totalLength += emptyLineCapture[0].Length;
                    continue;
                }
                var whiteSpaceLength = 0;
                if (s != order[0] || hasPrecedingNewLine)
                {
                    var prefixSpace = noIndentation ? ReadOnlySpan<char>.Empty : matchCaptureData.Match.Groups[PrefixSpaceLabel].ValueSpan;
                    patternBuilder.Append(outputLineEnding).Append(prefixSpace);
                    whiteSpaceLength += outputLineEnding.Length + prefixSpace.Length;
                }
                patternBuilder.Append(precedingSpace);
                whiteSpaceLength += precedingSpace.Length;
                var outputMatchData = new MatchData(totalLength + multiLineToken.Index + whiteSpaceLength + outputOffset, 0, string.Empty);
                outputCaptures.Add(outputMatchData);
                outputMatchData.Length += ProcessReplaceFreeText(pattern, (FreeTextToken)children[indexOffset + 1], matchCaptureData.Match);

                if (children.Count - 3 > singleLineIndex)
                {
                    var offset = -outputMatchData.Length;
                    for (var i = singleLineIndex; i < children.Count - 3; i++)
                    {
                        var singleLineToken = (ComplexToken)children[i];
                        var length = ProcessReplaceFullStructure(pattern, singleLineToken.Children, matchCaptureData with { Scope = new Scope(lineCaptures[s], lineCaptures, matchCaptureData.Scope), CaptureIndex = s, CaptureCount = lineCaptures.Count },
                            outputIndieMatches, outputMatchData.Index - children[singleLineIndex].Index - offset);
                        offset += singleLineToken.Length - length;
                        outputMatchData.Length += length;
                    }
                }
                else
                {
                    patternBuilder.Append(lineCaptures[s]);
                    outputMatchData.Length += lineCaptures[s].Length;
                }

                outputMatchData.Length += ProcessReplaceFreeText(pattern, (FreeTextToken)children[^2], matchCaptureData.Match);
                outputMatchData.Text = patternBuilder.ToString(outputMatchData.Index, outputMatchData.Length);
                patternBuilder.Append(pattern.AsSpan(children[^1].Index, children[^1].Length));
                whiteSpaceLength += children[^1].Length;
                totalLength += outputMatchData.Length + whiteSpaceLength;
            }

            return totalLength;
        }

        private readonly StringBuilder tempPatternBuilder = new();
        private void ProcessFindUnorderedGroupToken(string pattern, ComplexToken unorderedGroupToken)
        {
            var inAnyOrder = new StringBuilder();
            var noDuplicates = new StringBuilder("(?!.*(");
            var nothingElseBesidesThem = new StringBuilder("(");

            for (var i = 0; i < unorderedGroupToken.Children.Count; i++)
            {
                var unorderedElements = ((ComplexToken)unorderedGroupToken.Children[i]).Children;
                var label = unorderedElements[2].Name == TokenName.Label
                    ? pattern.Substring(unorderedElements[2].Index, unorderedElements[2].Length)
                    : null;

                int singleLineTokenIndex;
                if (label != null)
                {
                    if (patternMap.ContainsKey(label))
                    {
                        patternBuilder.Append($"\\k<{label}>?");
                        continue;
                    }

                    patternMap.Add(label, new PatternData(label) { IsUnordered = true });
                    singleLineTokenIndex = 6;
                }
                else singleLineTokenIndex = 4;
                var singleLinePatternIndex = patternBuilder.Length;
                for (var j = singleLineTokenIndex; j < unorderedElements.Count - 1; j++)
                {
                    ProcessFindFullStructure(pattern, ((ComplexToken)unorderedElements[j]).Children);
                }
                tempPatternBuilder.Clear();
                tempPatternBuilder.Append(patternBuilder, singleLinePatternIndex, patternBuilder.Length - singleLinePatternIndex);
                patternBuilder.Remove(singleLinePatternIndex, patternBuilder.Length - singleLinePatternIndex);
                inAnyOrder.Append("(?=.*(").Append(tempPatternBuilder).Append(")?)");
                noDuplicates.Append("\\s*").Append(tempPatternBuilder);
                nothingElseBesidesThem.Append("\\s*");
                if (label == null) nothingElseBesidesThem.Append(tempPatternBuilder);
                else nothingElseBesidesThem.Append($"(?<{label}>").Append(tempPatternBuilder).Append(')');
                if (i < unorderedGroupToken.Children.Count - 1)
                {
                    noDuplicates.Append('|');
                    nothingElseBesidesThem.Append('|');
                }
            }
            noDuplicates.Append(")+.*\\1)");
            nothingElseBesidesThem.Append(")*");

            patternBuilder.Append(inAnyOrder).Append(noDuplicates).Append(nothingElseBesidesThem)/*.Append(@"(?:\r\n)?")*/;
        }

        private int ProcessReplaceUnorderedGroupToken(string pattern, ComplexToken unorderedGroupToken, MatchCaptureData matchCaptureData, List<IndividualMatch> outputIndieMatches, int outputOffset)
        {
            var totalLength = 0;
            var outputStart = unorderedGroupToken.Index + outputOffset;
            Token? firstEntryWhitespace = null;
            for (var i = 0; i < unorderedGroupToken.Children.Count; i++)
            {
                var unorderedElements = ((ComplexToken)unorderedGroupToken.Children[i]).Children;
                var label = pattern.Substring(unorderedElements[2].Index, unorderedElements[2].Length);
                if (!patternMap.TryGetValue(label, out var patternData) || !patternData.IsUnordered)
                {
                    patternBuilder.Append(pattern.AsSpan(unorderedGroupToken.Children[i].Index, unorderedGroupToken.Children[i].Length)); //Use the pattern text as is
                    totalLength += unorderedGroupToken.Children[i].Length;
                    continue;
                }

                var inputMatch = matchCaptureData.Match.Groups[label];
                var outputMatchData = new MatchData(0, 0, string.Empty);
                var n = GetAlphabeticalOrderIndex(outputIndieMatches, l => l.Label, label);
                if (n.DidNotExist) outputIndieMatches.Insert(n.Index, new IndividualMatch(label, [outputMatchData]));
                else outputIndieMatches[n.Index].Captures.Add(outputMatchData);

                var modifier = pattern.AsSpan(unorderedElements[4].Index, unorderedElements[4].Length);
                if ((modifier is not "u" || !inputMatch.Success) && (modifier is not "ui" || inputMatch.Success))
                {
                    if(i == 0) firstEntryWhitespace = unorderedElements[0];
                    outputOffset -= unorderedGroupToken.Children[i].Length;
                    for (var j = 6; j < unorderedElements.Count - 1; j++)
                    {
                        var singleLineToken = (ComplexToken)unorderedElements[j];
                        foreach (var child in singleLineToken.Children)
                        {
                            if(child.Name != TokenName.Pattern) continue;
                            var labelToken = ((ComplexToken)child).Children[1];
                            label = pattern.Substring(labelToken.Index, labelToken.Length);
                            n = GetAlphabeticalOrderIndex(outputIndieMatches, l => l.Label, label);
                            if (n.DidNotExist) outputIndieMatches.Insert(n.Index, new IndividualMatch(label, []));
                        }
                    }
                    continue;
                }
                var whitespaceLength = ProcessReplaceFreeText(pattern, firstEntryWhitespace ?? unorderedElements[0], matchCaptureData.Match);
                firstEntryWhitespace = null;
                outputMatchData.Index = outputStart + totalLength + whitespaceLength;
                if (unorderedElements.Count > 6)
                {
                    var offset = 0;
                    var singleLineStart = unorderedElements[6].Index;
                    for (var j = 6; j < unorderedElements.Count - 1; j++)
                    {
                        var singleLineToken = (ComplexToken)unorderedElements[j];
                        var length = ProcessReplaceFullStructure(pattern, singleLineToken.Children, matchCaptureData, outputIndieMatches, outputMatchData.Index - singleLineStart - offset);
                        offset += singleLineToken.Length - length;
                        outputMatchData.Length += length;
                    }
                }
                else
                {
                    patternBuilder.Append(inputMatch.ValueSpan);
                    outputMatchData.Length += inputMatch.Length;
                }
                outputMatchData.Text = patternBuilder.ToString(outputMatchData.Index, outputMatchData.Length);
                totalLength += outputMatchData.Length + whitespaceLength;
                outputOffset -= unorderedGroupToken.Children[i].Length - outputMatchData.Length - whitespaceLength;
            }

            return totalLength;
        }

        private List<IndividualMatch> GetInputIndividualMatches(Match match, CancellationToken cancellationToken)
        {
            var individualMatches = new List<IndividualMatch>();
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var label in patternMap.Keys)
            {
                var n = GetAlphabeticalOrderIndex(individualMatches, l => l.Label, label);
                var captures = new List<MatchData>();
                var matchCaptures = match.Groups[label].Captures;
                for (var i = 0; i < matchCaptures.Count; i++)
                {
                    if(matchCaptures[i].Length > 0) captures.Add(new MatchData(matchCaptures[i].Index, matchCaptures[i].Length, matchCaptures[i].Value));
                }
                individualMatches.Insert(n.Index, new IndividualMatch(label, captures));
                cancellationToken.ThrowIfCancellationRequested();
            }

            return individualMatches;
        }

        private static (int Index, bool DidNotExist) GetAlphabeticalOrderIndex<T>(List<T> list, Func<T, string> path, string value)
        {
            if (list.Count == 0)
                return (0, true);

            int left = 0, right = list.Count - 1;
            var lastMatchIndex = -1;

            // Binary search to find the value or its insertion point
            while (left <= right)
            {
                var mid = left + (right - left) / 2;
                var comparison = string.Compare(path(list[mid]), value, StringComparison.Ordinal);

                switch (comparison)
                {
                    case 0:
                        lastMatchIndex = mid;
                        left = mid + 1; // Continue searching to the right for the last occurrence
                        break;
                    case < 0:
                        left = mid + 1;
                        break;
                    default:
                        right = mid - 1;
                        break;
                }
            }

            // If found, return the index of the last match
            if (lastMatchIndex != -1) return (lastMatchIndex, false);

            // If not found, return the insertion point (left position)
            return (left, true);
        }

        private static int[] SortMultiCriteria(List<IList<string>> captureValues, List<(int ArrayIndex, bool Ascending, bool IsDigit)> criteria, int length) //Initial code by Gemini Auto
        {
            // Allocate the index array once
            var indices = new int[length];
            for (var i = 0; i < length; i++)
            {
                indices[i] = i;
            }

            // Sort the indices using Array.Sort with an inline comparison delegate
            Array.Sort(indices, (i1, i2) =>
            {
                foreach (var (arrIdx, ascending, isDigit) in criteria)
                {
                    var targetArray = captureValues[arrIdx];
                    var val1 = targetArray[i1];
                    var val2 = targetArray[i2];

                    var comparison = isDigit 
                        ? int.Parse(val1).CompareTo(int.Parse(val2))
                        : string.Compare(val1, val2, StringComparison.Ordinal);

                    if (comparison != 0) return ascending ? comparison : -comparison;
                }

                return i1.CompareTo(i2); // All criteria matched; preserve original relative order
            });

            return indices;
        }

        private class PatternData(string label)
        {
            public string Label { get; set; } = label;
            public bool IsUnordered { get; set; }
            public bool IsDigit { get; set; }
            public bool IsMultiLine { get; set; }
            public bool IsMultiMatch { get; set; }
        }

        public static class Parser
        {
            private static readonly Structure[] FindStructureArray = [FindStructure];
            private static readonly Structure[] ReplaceStructureArray = [ReplaceStructure];

            public static IEnumerable<Token> ParsePattern(string pattern, bool isReplace)
            {
                return SyntaxParser.ParsePatternWithSuggestions(pattern, 0, pattern.Length, 0, isReplace ? ReplaceStructureArray : FindStructureArray, 0, false).AlreadyTyped!;
            }

            public static IEnumerable<Token> ParsePattern(string pattern, int patternStart, int patternEnd, bool isReplace)
            {
                return SyntaxParser.ParsePatternWithSuggestions(pattern, patternStart, patternEnd, patternStart, isReplace ? ReplaceStructureArray : FindStructureArray, 0, false).AlreadyTyped!;
            }

            public static (IEnumerable<Token>? AlreadyTyped, List<SuggestionToken> Suggestions) ParsePatternWithSuggestions(string pattern, bool isReplace)
            {
                return SyntaxParser.ParsePatternWithSuggestions(pattern, 0, pattern.Length, 0, isReplace ? ReplaceStructureArray : FindStructureArray, 0, true);
            }

            public static (IEnumerable<Token>? AlreadyTyped, List<SuggestionToken> Suggestions) ParsePatternWithSuggestions(string pattern, int patternStart, int patternEnd, bool isReplace)
            {
                return SyntaxParser.ParsePatternWithSuggestions(pattern, patternStart, patternEnd, patternStart, isReplace ? ReplaceStructureArray : FindStructureArray, 0, true);
            }
        }
    }
    public class RegexerResult(string output)
    {
        public string Output { get; set; } = output;
        public RegexerMatchPair[]? Matches { get; set; }
    }

    public class RegexerMatchPair
    {
        public required RegexerMatch InputMatch { get; set; }
        public required RegexerMatch OutputMatch { get; set; }

        public override bool Equals(object? obj)
        {
            if (obj is not RegexerMatchPair pair) return false;
            if (InputMatch.Index != pair.InputMatch.Index) return false;
            if (InputMatch.Length != pair.InputMatch.Length) return false;
            if (InputMatch.Text != pair.InputMatch.Text) return false;
            if (OutputMatch.Index != pair.OutputMatch.Index) return false;
            if (OutputMatch.Length != pair.OutputMatch.Length) return false;
            if (OutputMatch.Text != pair.OutputMatch.Text) return false;
            if (InputMatch.IndividualMatches.Count != pair.InputMatch.IndividualMatches.Count) return false;
            if (OutputMatch.IndividualMatches.Count != pair.OutputMatch.IndividualMatches.Count) return false;
            for (var i = 0; i < InputMatch.IndividualMatches.Count; i++)
            {
                if (InputMatch.IndividualMatches[i].Label != pair.InputMatch.IndividualMatches[i].Label) return false;
                if (InputMatch.IndividualMatches[i].Captures.Count != pair.InputMatch.IndividualMatches[i].Captures.Count) return false;
                for (var j = 0; j < InputMatch.IndividualMatches[i].Captures.Count; j++)
                {
                    if (InputMatch.IndividualMatches[i].Captures[j].Index != pair.InputMatch.IndividualMatches[i].Captures[j].Index) return false;
                    if (InputMatch.IndividualMatches[i].Captures[j].Length != pair.InputMatch.IndividualMatches[i].Captures[j].Length) return false;
                    if (InputMatch.IndividualMatches[i].Captures[j].Text != pair.InputMatch.IndividualMatches[i].Captures[j].Text) return false;
                }
            }
            for (var i = 0; i < OutputMatch.IndividualMatches.Count; i++)
            {
                if (OutputMatch.IndividualMatches[i].Label != pair.OutputMatch.IndividualMatches[i].Label) return false;
                if (OutputMatch.IndividualMatches[i].Captures.Count != pair.OutputMatch.IndividualMatches[i].Captures.Count) return false;
                for (var j = 0; j < OutputMatch.IndividualMatches[i].Captures.Count; j++)
                {
                    if (OutputMatch.IndividualMatches[i].Captures[j].Index != pair.OutputMatch.IndividualMatches[i].Captures[j].Index) return false;
                    if (OutputMatch.IndividualMatches[i].Captures[j].Length != pair.OutputMatch.IndividualMatches[i].Captures[j].Length) return false;
                    if (OutputMatch.IndividualMatches[i].Captures[j].Text != pair.OutputMatch.IndividualMatches[i].Captures[j].Text) return false;
                }
            }
            return true;
        }
    }

    public class MatchData(int index, int length, string text)
    {
        public int Index { get; set; } = index;
        public int Length { get; set; } = length;
        public string Text { get; set; } = text;

        public override string ToString()
        {
            return $"{Index}, {Length}, {Text}";
        }
    }

    public class RegexerMatch(int index, int length, string text) : MatchData(index, length, text)
    {
        public required List<IndividualMatch> IndividualMatches { get; set; }

        public override string ToString()
        {
            return $"{Index}, {Length}, {string.Join(", ", IndividualMatches.Select(i => $"<{i}>"))}";
        }
    }

    public class IndividualMatch(string label, List<MatchData> captures)
    {
        public string Label { get; set; } = label;
        public List<MatchData> Captures { get; set; } = captures;

        public override string ToString()
        {
            return $"{Label} -> {string.Join(", ", Captures.Select(c => $"[{c}]"))}";
        }
    }

    internal record Scope(Capture Item, IList<Capture> Items, Scope? Parent);

    internal struct MatchCaptureData(Match match, int matchIndex, Scope scope, int captureIndex, int matchCount, int captureCount)
    {
        internal MatchCaptureData(Match match, int matchIndex, int matchCount): this(match, matchIndex, new Scope(match, [match], null), 0, matchCount, 1){}

        public Match Match { get; set; } = match;
        public int MatchIndex { get; set; } = matchIndex;
        public Scope Scope { get; set; } = scope;
        public int CaptureIndex { get; set; } = captureIndex;
        public int MatchCount { get; set; } = matchCount;
        public int CaptureCount { get; set; } = captureCount;
    }
}