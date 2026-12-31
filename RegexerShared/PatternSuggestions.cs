using System.Resources;
using static RegexerV2.SyntaxStructure;

namespace RegexerShared
{
    /// <summary>Turns what the parser expects next into the suggestions that are shown while typing a pattern.</summary>
    public static class PatternSuggestions
    {
        private static readonly ResourceManager Texts = new("RegexerShared.SuggestionTexts", typeof(PatternSuggestions).Assembly);

        /// <summary>Gets the suggestions to show for what the parser expects next.</summary>
        /// <param name="suggestionTokens">From <see cref="RegexerV2.Regexer.Parser.ParsePatternWithSuggestions(string, bool)"/>.</param>
        /// <param name="getLabels">Gets the names that are used in Find. Only called for Replace patterns, where a name is expected.</param>
        public static List<SuggestionItem> Get(IEnumerable<SuggestionToken> suggestionTokens, bool isReplace, Func<IEnumerable<string>> getLabels)
        {
            var suggestions = new List<SuggestionItem>();
            var alreadyAdded = new HashSet<(TokenName, string)>();

            foreach (var suggestionToken in suggestionTokens)
            {
                switch (suggestionToken.Suggestion)
                {
                    case FreeText freeTextToken:
                        switch (freeTextToken.Type)
                        {
                            case FreeTextType.LABEL:
                                if (AlreadyAddedP(freeTextToken)) break;
                                suggestions.Add(new SuggestionItem(TypeTextHere("match label"), string.Empty));
                                if (!isReplace) break;
                                var labelSuggestions = GetLabelSuggestions(suggestionToken.LabelFreeTextEnteredSoFar, suggestionToken.PlacementIndex);
                                suggestions.AddRange(labelSuggestions);
                                break;
                            case FreeTextType.DIGITS:
                                if (AlreadyAdded(suggestionToken.Ancestors, freeTextToken)) break;
                                switch (suggestionToken.Ancestors[^1])
                                {
                                    case TokenName.ExactAmountQuantifier:
                                        suggestions.Add(new SuggestionItem(TypeTextHere("exact or minimum amount"), string.Empty));
                                        break;
                                    case TokenName.MaxAmountQuantifier:
                                        suggestions.Add(new SuggestionItem(TypeTextHere("maximum amount"), string.Empty));
                                        break;
                                    case TokenName.Indices:
                                        suggestions.Add(new SuggestionItem(TypeTextHere("match number"), string.Empty));
                                        break;
                                    case TokenName.StartIntervalEnd:
                                        suggestions.Add(new SuggestionItem(TypeTextHere("number"), string.Empty));
                                        break;
                                    default:
                                        throw new ArgumentOutOfRangeException();
                                }
                                break;
                            case FreeTextType.PLAIN_TEXT:
                                if (AlreadyAdded(suggestionToken.Ancestors, freeTextToken)) break;
                                switch (suggestionToken.Ancestors[^1])
                                {
                                    case TokenName.Pattern:
                                        suggestions.Add(new SuggestionItem(TypeTextHere("regex"), string.Empty));
                                        break;
                                    case TokenName.MatchMultiple:
                                    case TokenName.Duplicate:
                                    case TokenName.DuplicateSeparator:
                                        suggestions.Add(new SuggestionItem(TypeTextHere("separator"), string.Empty));
                                        break;
                                    default:
                                        throw new ArgumentOutOfRangeException();
                                }
                                break;
                            case FreeTextType.EXPRESSION_WITH_IC or FreeTextType.EXPRESSION_WITH_ICJD or FreeTextType.EXPRESSION_WITH_ICJDM:
                                if (AlreadyAdded(suggestionToken.Ancestors, freeTextToken)) break;
                                suggestions.Add(new SuggestionItem(TypeTextHere("new number/expression"), string.Empty));
                                if (freeTextToken.Type == FreeTextType.EXPRESSION_WITH_ICJDM) suggestions.Add(new SuggestionItem("m (Original match value)", "m", GetResource("MatchValueTitle"), GetResource("MatchValueText")));
                                suggestions.Add(new SuggestionItem("i (Index of match)", "i", GetResource("MatchIndexText"), string.Empty));
                                suggestions.Add(new SuggestionItem("c (Number of matches)", "c", GetResource("MatchCountText"), string.Empty));
                                if (freeTextToken.Type is FreeTextType.EXPRESSION_WITH_ICJD or FreeTextType.EXPRESSION_WITH_ICJDM)
                                {
                                    suggestions.Add(new SuggestionItem("j (Index of sub-match)", "j", GetResource("SubMatchIndexText"), string.Empty));
                                    suggestions.Add(new SuggestionItem("d (Number of sub-matches)", "d", GetResource("SubMatchCountText"), string.Empty));
                                }
                                suggestions.Add(new SuggestionItem("+", "+", GetResource("AdditionText"), string.Empty));
                                suggestions.Add(new SuggestionItem("-", "-", GetResource("SubtractionText"), string.Empty));
                                suggestions.Add(new SuggestionItem("*", "*", GetResource("MultiplicationText"), string.Empty));
                                suggestions.Add(new SuggestionItem("/", "/", GetResource("DivisionText"), string.Empty));
                                suggestions.Add(new SuggestionItem("%", "%", GetResource("ModuloText"), string.Empty));
                                break;
                            case FreeTextType.SINGLE_LINE_PRE_PATTERN_TEXT:
                                if (AlreadyAdded(suggestionToken.Ancestors, freeTextToken)) break;
                                switch (suggestionToken.Ancestors[^1])
                                {
                                    case TokenName.Unordered:
                                    case TokenName.MatchMultiple:
                                    case TokenName.MatchMultipleMatch:
                                    case TokenName.MultiLineMatch:
                                    case TokenName.Optional:
                                        suggestions.Add(new SuggestionItem(TypeTextHere(isReplace ? "replacement text" : "line/phrase to match"), string.Empty));
                                        break;
                                    case TokenName.MatchMultipleReplace:
                                    case TokenName.MultiLineReplace:
                                        suggestions.Add(new SuggestionItem(TypeTextHere("replacement text"), string.Empty));
                                        break;
                                    case TokenName.Addition:
                                        suggestions.Add(new SuggestionItem(TypeTextHere("additional text"), string.Empty));
                                        break;
                                    case TokenName.Composite:
                                        suggestions.Add(new SuggestionItem(TypeTextHere("text/patterns"), string.Empty));
                                        break;
                                    case TokenName.MultiLine:
                                        //This is 'replace' version of multiline (see MultiLineReplace). No need to suggest that single line text can appear before the multiline
                                        break;
                                    default:
                                        throw new ArgumentOutOfRangeException();
                                }
                                break;
                        }
                        break;
                    case Anchor anchor:
                        switch (anchor.Type)
                        {
                            case AnchorType.END_OF_LINE:
                                if (AlreadyAdded(suggestionToken.Ancestors, anchor)) break;
                                suggestions.Add(new SuggestionItem("(Enter new line)", Environment.NewLine, string.Empty, string.Empty));
                                break;
                            //default:
                            //    throw new ArgumentOutOfRangeException();
                        }
                        break;
                    case Symbol symbol:
                        switch (symbol.SuggestionName ?? symbol.Name)
                        {
                            case TokenName.Opener:
                                //Don't suggest opener
                                break;
                            case TokenName.Closer:
                                if(AlreadyAddedP(symbol)) break;
                                suggestions.Add(new SuggestionItem(symbol.Value, symbol.Value, GetResource("CloseTagTitle"), GetResource("CloseTagText")){ TextInsertionIndex = suggestionToken.PlacementIndex });
                                break;
                            case TokenName.DemarcateAfterLabel:
                                if(AlreadyAddedP(symbol)) break;
                                if (suggestionToken.Ancestors.Count > 1 && suggestionToken.Ancestors[^2] == TokenName.KeyPattern)
                                    suggestions.Add(new SuggestionItem("| <Match number modifiers>", symbol.Value, GetResource("MatchNumModifierTitle"), GetResource("MatchNumModifierText")));
                                else suggestions.Add(isReplace
                                    ? new SuggestionItem("| <Replace modifiers>", symbol.Value, GetResource("ReplaceModifierTitle"), GetResource("ReplaceModifierText"))
                                    : new SuggestionItem("| <Modifiers>", symbol.Value, GetResource("ModifierTitle"), GetResource("ModifierText")));
                                break;
                            case TokenName.Demarcate:
                                if (AlreadyAdded(suggestionToken.Ancestors, symbol)) break;
                                switch (suggestionToken.Ancestors[^1])
                                {
                                    case TokenName.Unordered:
                                        suggestions.Add(isReplace
                                            ? new SuggestionItem("| <Replace text>", symbol.Value, GetResource("ReplaceTitle"), GetResource("ReplaceText"))
                                            : new SuggestionItem("| <Match>", symbol.Value, GetResource("UnorderedMatchTitle"), GetResource("UnorderedMatchText")));
                                        break;
                                    case TokenName.MatchMultiple:
                                        suggestions.Add(isReplace
                                            ? new SuggestionItem("| <Separator>", symbol.Value, GetResource("ReplaceMultiSeparatorTitle"), GetResource("ReplaceMultiSeparatorText"))
                                            : new SuggestionItem("|{ <Separator> }", "|{", GetResource("MultipleMatchSeparatorTitle"), GetResource("MultipleMatchSeparatorText")));
                                        break;
                                    case TokenName.Optional:
                                        suggestions.Add(isReplace
                                            ? new SuggestionItem("| <Replace text>", symbol.Value, GetResource("ReplaceTitle"), GetResource("ReplaceText"))
                                            : new SuggestionItem("| <Optional match>", symbol.Value, GetResource("OptionalMatchTitle"), GetResource("OptionalMatchText")));
                                        break;
                                    case TokenName.Duplicate:
                                        suggestions.Add(new SuggestionItem("| <Duplication amount> | <Separator>", "|", GetResource("DuplicationSeparatorTitle"), GetResource("DuplicationSeparatorText")));
                                        break;
                                    case TokenName.DuplicateSeparator:
                                        suggestions.Add(new SuggestionItem("| <Separator>", symbol.Value, GetResource("DuplicationSeparatorTitle"), GetResource("DuplicationSeparatorText")));
                                        break;
                                    case TokenName.Capitalize:
                                        suggestions.Add(new SuggestionItem("| <Capitalization type>", symbol.Value, GetResource("CapitalizationTitle"), GetResource("CapitalizationText")));
                                        break;
                                    case TokenName.Evaluate:
                                        suggestions.Add(suggestionToken.Ancestors[0] == TokenName.KeyPattern
                                            ? new SuggestionItem("| <Expression>", symbol.Value, GetResource("ReplaceMatchNumberTitle"), GetResource("ReplaceMatchNumberText"))
                                            : new SuggestionItem("| <Expression>", symbol.Value, GetResource("ReplaceNumberTitle"), GetResource("ReplaceNumberText")));
                                        break;
                                    case TokenName.MatchMultipleMatch:
                                        suggestions.Add(new SuggestionItem("| <Match>", symbol.Value, GetResource("MultipleMatchMatchTitle"), GetResource("MultipleMatchMatchText")));
                                        break;
                                    case TokenName.MultiLineMatch:
                                        suggestions.Add(new SuggestionItem("| <Match>", symbol.Value, GetResource("MultiLineMatchTitle"), GetResource("MultiLineMatchText")));
                                        break;
                                    case TokenName.MultiLine:
                                        suggestions.Add(new SuggestionItem("| <Quantifier>", symbol.Value, GetResource("QuantifierTitle"), GetResource("QuantifierText")));
                                        break;
                                    case TokenName.Addition:
                                        suggestions.Add(new SuggestionItem("| <Match number selection>", "|", GetResource("MatchNumSelTitle"), GetResource("MatchNumSelText")));
                                        break;
                                    default:
                                        throw new ArgumentOutOfRangeException();
                                }
                                break;
                            case TokenName.Demarcate2:
                                if (AlreadyAdded(suggestionToken.Ancestors, symbol)) break;
                                switch (suggestionToken.Ancestors[^1])
                                {
                                    case TokenName.MatchMultiple:
                                        suggestions.Add(new SuggestionItem("| <Quantifier>", symbol.Value, GetResource("QuantifierTitle"), GetResource("QuantifierText")));
                                        break;
                                    case TokenName.ExactAmountQuantifier:
                                        suggestions.Add(new SuggestionItem("| <Exact amount>", symbol.Value, GetResource("ExactAmountQuantifierTitle"), GetResource("ExactAmountQuantifierText")));
                                        break;
                                    case TokenName.MatchMultipleReorder:
                                        suggestions.Add(new SuggestionItem("| <Reorder>", symbol.Value, GetResource("MatchMultipleReorderTitle"), GetResource("MatchMultipleReorderText")));
                                        break;
                                    case TokenName.MultiLineReplace:
                                        suggestions.Add(new SuggestionItem("| <Replace text>", symbol.Value, GetResource("ReplaceMultiLineTitle"), GetResource("ReplaceMultiLineText")));
                                        break;
                                    case TokenName.Addition:
                                        suggestions.Add(new SuggestionItem("| <Addition text>", symbol.Value, GetResource("MatchNumAdditionTitle"), GetResource("MatchNumAdditionText")));
                                        break;
                                    case TokenName.MatchMultipleMatch:
                                        suggestions.Add(new SuggestionItem("| <Match>", symbol.Value, GetResource("MultipleMatchMatchTitle"), GetResource("MultipleMatchMatchText")));
                                        break;
                                    case TokenName.MultiLineMatch:
                                        suggestions.Add(new SuggestionItem("| <Match>", symbol.Value, GetResource("MultiLineMatchTitle"), GetResource("MultiLineMatchText")));
                                        break;
                                    default:
                                        throw new ArgumentOutOfRangeException();
                                }
                                break;
                            case TokenName.Demarcate3:
                                if (AlreadyAdded(suggestionToken.Ancestors, symbol)) break;
                                switch (suggestionToken.Ancestors[^1])
                                {
                                    case TokenName.MatchMultipleReplace:
                                        suggestions.Add(new SuggestionItem("| <Replace text>", symbol.Value, GetResource("ReplaceMultiTitle"), GetResource("ReplaceMultiText")));
                                        break;
                                    case TokenName.MultiLineReplace:
                                        suggestions.Add(new SuggestionItem("| <Replace text>", symbol.Value, GetResource("ReplaceMultiLineTitle"), GetResource("ReplaceMultiLineText")));
                                        break;
                                    case TokenName.MatchMultipleMatch:
                                        suggestions.Add(new SuggestionItem("| <Match>", symbol.Value, GetResource("MultipleMatchMatchTitle"), GetResource("MultipleMatchMatchText")));
                                        break;
                                    case TokenName.MultiLineMatch:
                                        suggestions.Add(new SuggestionItem("| <Match>", symbol.Value, GetResource("MultiLineMatchTitle"), GetResource("MultiLineMatchText")));
                                        break;
                                    default:
                                        throw new ArgumentOutOfRangeException();
                                }
                                break;
                            default:
                                if (AlreadyAdded(suggestionToken.Ancestors, symbol)) break;
                                switch (symbol.Value)
                                {
                                    case "\r\n" or "\n":
                                        //Expected in an empty pattern, because a multi-line can start with a line break. Not worth suggesting
                                        break;
                                    case "<":
                                        switch (suggestionToken.Ancestors[^1])
                                        {
                                            case TokenName.ExactAmountQuantifier:
                                                suggestions.Add(new SuggestionItem("<..> (Exact amount match)", symbol.Value, GetResource("ExactAmountQuantTitle"), GetResource("ExactAmountQuantText")));
                                                break;
                                            case TokenName.MatchMultipleSortByCapture:
                                                suggestions.Add(new SuggestionItem("< (Sort in descending order)", symbol.Value, GetResource("MatchMultipleSortDescTitle"), GetResource("MatchMultipleSortDescText")));
                                                break;
                                        }
                                        break;
                                    case "-":
                                        suggestions.Add(new SuggestionItem("- (Range separator)", symbol.Value, GetResource("ExactAmountDashTitle"), GetResource("ExactAmountDashText")));
                                        break;
                                    case ">":
                                        switch (suggestionToken.Ancestors[^1])
                                        {
                                            case TokenName.ExactAmountQuantifier:
                                                suggestions.Add(new SuggestionItem("> (Close range)", symbol.Value, GetResource("ExactAmountCloseTitle"), GetResource("ExactAmountCloseText")));
                                                break;
                                            case TokenName.MatchMultipleSortByCapture:
                                                suggestions.Add(new SuggestionItem("> (Sort in ascending order)", symbol.Value, GetResource("MatchMultipleSortAscTitle"), GetResource("MatchMultipleSortAscText")));
                                                break;
                                        }
                                        break;
                                    case "{":
                                        switch (suggestionToken.Ancestors[^1])
                                        {
                                            case TokenName.Pattern:
                                                suggestions.Add(new SuggestionItem("{ <Regex>", symbol.Value, GetResource("CustomRegexTitle"), GetResource("CustomRegexText")));
                                                break;
                                            case TokenName.MatchMultiple:
                                                suggestions.Add(new SuggestionItem("{ <Separator>", symbol.Value, GetResource("MultipleMatchSeparatorTitle"), GetResource("MultipleMatchSeparatorText")));
                                                break;
                                            default:
                                                throw new ArgumentOutOfRangeException();
                                        }
                                        break;
                                    case "}":
                                        switch (suggestionToken.Ancestors[^1])
                                        {
                                            case TokenName.Pattern:
                                                suggestions.Add(new SuggestionItem("} (Close regex)", symbol.Value, GetResource("CustomRegexTitle"), GetResource("CustomRegexText")));
                                                break;
                                            case TokenName.MatchMultiple:
                                                suggestions.Add(new SuggestionItem("} (Close separator)", symbol.Value, GetResource("MultipleMatchSeparatorTitle"), GetResource("MultipleMatchSeparatorText")));
                                                break;
                                            default:
                                                throw new ArgumentOutOfRangeException();
                                        }
                                        break;
                                    case "<>":
                                        suggestions.Add(new SuggestionItem("<> (Reverse order)", symbol.Value, GetResource("MatchMultipleReverseTitle"), GetResource("MatchMultipleReverseText")) { TextInsertionIndex = suggestionToken.PlacementIndex });
                                        break;
                                    case ":":
                                        suggestions.Add(suggestionToken.Ancestors[^1] switch
                                        {
                                            TokenName.MatchMultipleSortByCapture => new SuggestionItem(": <Sub-match label>", symbol.Value, GetResource("MatchMultipleSortByCaptureTitle"), GetResource("MatchMultipleSortByCaptureText")),
                                            TokenName.StartIntervalEnd => new SuggestionItem(": <Number>", symbol.Value),
                                            _ => throw new ArgumentOutOfRangeException()
                                        });
                                        break;
                                    case ",":
                                        suggestions.Add(suggestionToken.Ancestors[^1] switch
                                        {
                                            TokenName.MatchMultipleReorder => new SuggestionItem(", (Sort again)", symbol.Value, GetResource("MatchMultipleSortAgainTitle"), GetResource("MatchMultipleSortAgainText")),
                                            TokenName.Indices => new SuggestionItem(", (More match numbers)", symbol.Value),
                                            TokenName.StartIntervalEnd => new SuggestionItem(", (Interval and/or end match number)", symbol.Value, GetResource("MatchIntervalEndText"), string.Empty),
                                            _ => throw new ArgumentOutOfRangeException()
                                        });
                                        break;
                                    case "^":
                                        suggestions.Add(new SuggestionItem("^ (Start of line)", "^]]", GetResource("StartOfLineTitle"), GetResource("StartOfLineText")));
                                        break;
                                    case "$":
                                        suggestions.Add(new SuggestionItem("$ (End of line)", "$]]", GetResource("EndOfLineTitle"), GetResource("EndOfLineText")));
                                        break;
                                    case "#":
                                        suggestions.Add(new SuggestionItem("# (Match number)", symbol.Value, GetResource("MatchNumberTitle"), GetResource("MatchNumberText")));
                                        break;
                                    case "##":
                                        suggestions.Add(new SuggestionItem("## (Sub-match number)", symbol.Value, GetResource("SubMatchNumberTitle"), GetResource("SubMatchNumberText")) { TextInsertionIndex = suggestionToken.PlacementIndex });
                                        break;
                                    case "(":
                                        suggestions.Add(new SuggestionItem("( <Match>", symbol.Value, GetResource("CompositeTitle"), GetResource("CompositeText")));
                                        break;
                                    case "||":
                                        suggestions.Add(new SuggestionItem("|| (Or)", symbol.Value, GetResource("CompositeOrText"), string.Empty) { TextInsertionIndex = suggestionToken.PlacementIndex });
                                        break;
                                    case ")":
                                        suggestions.Add(new SuggestionItem(") (Close match)", ")]]", GetResource("CompositeTitle"), GetResource("CompositeText")));
                                        break;
                                    case "~":
                                        suggestions.Add(new SuggestionItem("~ (Unindented)", "~]]", GetResource("UnindentedTitle"), GetResource(isReplace ? "ReplaceUnindentedText" : "UnindentedText")));
                                        break;
                                    default:
                                        throw new ArgumentOutOfRangeException();
                                }
                                break;
                        }
                        break;
                    case Modifier modifier:
                        if (AlreadyAdded(suggestionToken.Ancestors, modifier)) break;
                        switch (modifier.Value)
                        {
                            case "ml":
                                suggestions.Add(isReplace
                                    ? new SuggestionItem("ml <Reorder> | <Replace text>", modifier.Value, GetResource("MultiLineRepTitle"), GetResource("MultiLineRepText")) { TextInsertionIndex = suggestionToken.PlacementIndex }
                                    : new SuggestionItem("ml <Quantifier> | <Multiple match>", modifier.Value, GetResource("MultiLineTitle"), GetResource("MultiLineText")){ TextInsertionIndex = suggestionToken.PlacementIndex });
                                break;
                            case "u":
                                if (isReplace)
                                {
                                    switch (suggestionToken.Ancestors[^1])
                                    {
                                        case TokenName.Unordered:
                                            suggestions.Add(new SuggestionItem("u <Replace text>", "u|", GetResource("ReplaceTitle"), GetResource("ReplaceText")));
                                            suggestions.Add(new SuggestionItem("u (No replacement)", "u]]", GetResource("NoUReplaceTitle"), GetResource("NoUReplaceText")));
                                            break;
                                        case TokenName.Capitalize:
                                            suggestions.Add(new SuggestionItem("u (Uppercase)", "u]]", GetResource("UppercaseText"), ""));
                                            break;
                                        default:
                                            throw new ArgumentOutOfRangeException();
                                    }
                                }
                                else suggestions.Add(new SuggestionItem("u <Unordered text to match>", "u|", GetResource("UnorderedMatchTitle"), GetResource("UnorderedMatchText")));
                                break;
                            case "ui":
                                suggestions.Add(new SuggestionItem("ui <Inverse replace text>", "ui|", GetResource("ReplaceInverseTitle"), GetResource("ReplaceInverseText")){ TextInsertionIndex = suggestionToken.PlacementIndex });
                                break;
                            case "m":
                                if (isReplace)
                                {
                                    switch (suggestionToken.Ancestors[^1])
                                    {
                                        case TokenName.MatchMultiple:
                                            suggestions.Add(new SuggestionItem("m <Separator> | <Reorder> | <Replace text>", "m|", GetResource("ReplaceMultiTitle"), GetResource("ReplaceMultiText")));
                                            break;
                                        default:
                                            throw new ArgumentOutOfRangeException();
                                    }
                                }
                                else suggestions.Add(new SuggestionItem("m <Separator> | <Quantifier> | <Multiple match>", "m|{", GetResource("MultipleMatchTitle"), GetResource("MultipleMatchText")));
                                break;
                            case "w":
                                suggestions.Add(new SuggestionItem("w (Word)", "w", GetResource("WordTitle"), GetResource("WordText")));
                                break;
                            case "d":
                                suggestions.Add(isReplace
                                    ? new SuggestionItem("d <Duplication amount> | <Separator>", "d|", GetResource("DuplicationTitle"), GetResource("DuplicationText"))
                                    : new SuggestionItem("d (Digit)", "d", GetResource("DigitTitle"), GetResource("DigitText")));
                                break;
                            case "s":
                                suggestions.Add(suggestionToken.Ancestors[^1] switch {
                                    TokenName.Capitalize => new SuggestionItem("s (Sentence case)", "s]]", GetResource("SentenceText"), ""),
                                    TokenName.RestrictionQuantifierNewLine => new SuggestionItem("s (Whitespace)", "s", GetResource("SpaceTitle"), GetResource("SpaceText")),
                                    TokenName.StartIntervalEnd => new SuggestionItem("s < Start number>", "s:", GetResource("MatchStartNumText"), string.Empty),
                                    _ => throw new ArgumentOutOfRangeException()
                                });
                                break;
                            case "g":
                                suggestions.Add(new SuggestionItem("g (Greedy)", "g", GetResource("GreedyTitle"), GetResource("GreedyText")));
                                break;
                            case "l":
                                suggestions.Add(isReplace
                                    ? new SuggestionItem("l (Lowercase)", "l]]", GetResource("LowercaseText"), "")
                                    : new SuggestionItem("l (Include line breaks)", "l", GetResource("LBTitle"), GetResource("LBText")));
                                break;
                            case "a":
                                suggestions.Add(new SuggestionItem("a <Match number selection> | <Addition text>", "a|", GetResource("MatchNumAdditionTitle"), GetResource("MatchNumAdditionText")));
                                break;  
                            case "o":
                                if(suggestionToken.Ancestors[^1] == TokenName.Optional)
                                    suggestions.Add(new SuggestionItem("o <Optional match>", "o|", GetResource("OptionalMatchTitle"), GetResource("OptionalMatchText")));
                                else
                                    suggestions.Add(isReplace
                                        ? new SuggestionItem("o <Replace text>", "o|", GetResource("ReplaceTitle"), GetResource("ReplaceText"))
                                        : new SuggestionItem("o (Optional)", "o", GetResource("OptionalTitle"), GetResource("OptionalText")));
                                break;
                            case "oi":
                                suggestions.Add(new SuggestionItem("oi <Inverse replace text>", "oi|", GetResource("ReplaceInverseTitle"), GetResource("ReplaceInverseText")) { TextInsertionIndex = suggestionToken.PlacementIndex });
                                break;
                            case "e":
                                if(suggestionToken.Ancestors[^1] == TokenName.StartIntervalEnd)
                                    suggestions.Add(new SuggestionItem("e <End number>", "e:", GetResource("MatchEndNumText"), string.Empty));
                                else suggestions.Add(suggestionToken.Ancestors[^2] switch
                                    {
                                        TokenName.Pattern => new SuggestionItem("e <New number>", "e|", GetResource("ReplaceNumberTitle"), GetResource("ReplaceNumberText")),
                                        TokenName.KeyPattern => new SuggestionItem("e <New match number>", "e|", GetResource("ReplaceMatchNumberTitle"), GetResource("ReplaceMatchNumberText")),
                                        _ => throw new ArgumentOutOfRangeException()
                                    });
                                break;
                            case "c":
                                suggestions.Add(new SuggestionItem("c <Capitalization>", "c|", GetResource("CapitalizationTitle"), GetResource("CapitalizationText")));
                                break;
                            case "fu":
                                suggestions.Add(new SuggestionItem("fu (First letter uppercase)", "fu]]", GetResource("FirstUppercaseText"), "") { TextInsertionIndex = suggestionToken.PlacementIndex });
                                break;
                            case "fl":
                                suggestions.Add(new SuggestionItem("fl (First letter lowercase)", "fl]]", GetResource("FirstLowercaseText"), "") { TextInsertionIndex = suggestionToken.PlacementIndex });
                                break;
                            case "x":
                                suggestions.Add(suggestionToken.Ancestors[^1] switch
                                    {
                                        TokenName.StartMiddleEnd => new SuggestionItem("x (Select first match)", modifier.Value, GetResource("MatchSelectFirstText"), string.Empty),
                                        TokenName.MultiLineQuantifier => new SuggestionItem("x (Empty lines)", modifier.Value, GetResource("MultilineEmptyLinesTitle"), GetResource("MultilineEmptyLinesText")),
                                        _ => throw new ArgumentOutOfRangeException()
                                    });
                                break;
                            case "y":
                                suggestions.Add(new SuggestionItem("y (Select between first and last match)", modifier.Value, GetResource("MatchSelectFirstToLastText"), string.Empty));
                                break;
                            case "z":
                                suggestions.Add(new SuggestionItem("z (Select last match)", modifier.Value, GetResource("MatchSelectLastText"), string.Empty));
                                break;
                            case "+":
                                suggestions.Add(new SuggestionItem("+ <Interval>", "+:", GetResource("MatchIntervalNumText"), string.Empty));
                                break;
                        }
                        break;
                }
            }

            return suggestions;

            bool AlreadyAdded(List<TokenName> ancestors, Structure structure) => AlreadyAddedT(ancestors[^1], structure);

            bool AlreadyAddedP(Structure structure) => AlreadyAddedT(TokenName.Pattern, structure);

            bool AlreadyAddedT(TokenName tokenName, Structure structure) => !alreadyAdded.Add((tokenName, structure.ToString()!));

            IEnumerable<SuggestionItem> GetLabelSuggestions(string typedLabel, int insertionIndex) =>
                getLabels().Where(l => l != typedLabel && l.StartsWith(typedLabel, StringComparison.OrdinalIgnoreCase))
                    .Select(l => new SuggestionItem(l, l) { TextInsertionIndex = insertionIndex });

            static string TypeTextHere(string text) => $"(Type {text} here)";

            static string GetResource(string name) => Texts.GetString(name)!;
        }
    }

    public class SuggestionItem(string suggestion, string textToInsert, string tipTitle, string tipText)
    {
        public SuggestionItem(string suggestion, string textToInsert) : this(suggestion, textToInsert, string.Empty, string.Empty)
        {
        }

        public string Suggestion { get; set; } = suggestion;
        public string TextToInsert { get; set; } = textToInsert;
        public int? TextInsertionIndex { get; set; }
        public string TipTitle { get; set; } = tipTitle;
        public string TipText { get; set; } = tipText;

        public override string ToString()
        {
            return Suggestion;
        }
    }
}
