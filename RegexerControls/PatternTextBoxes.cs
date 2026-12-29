using System.Drawing;
using FastColoredTextBoxNS;
using RegexerShared;
using RegexerV2;
using Range = FastColoredTextBoxNS.Range;

namespace RegexerControls
{
    /// <summary>Adds colours and suggestions to a pair of text boxes for Find and Replace patterns.</summary>
    public class PatternTextBoxes
    {
        private const StyleIndex BaseStyleIndex = StyleIndex.Style0;
        private readonly TextStyle BaseStyle = ToTextStyle(HighlightStyle.Base);
        private readonly Dictionary<Style, StyleIndex> _allStyles = new();
        private readonly HashSet<string> _patternLabels = new();
        private readonly HashSet<string> _labelsWithCaptures = new();
        private readonly Dictionary<FastColoredTextBox, AutocompleteMenu> _suggestionMenus = new();
        private List<SyntaxStructure.SuggestionToken> _suggestionTokens = [];

        /// <summary>The names in the Find pattern that have captures of their own.</summary>
        public ISet<string> LabelsWithCaptures => _labelsWithCaptures;

        /// <summary>Whether suggestions only show on Ctrl+Space, instead of while typing.</summary>
        public bool ShowSuggestionsOnCommand { get; set; }

        public PatternTextBoxes(FastColoredTextBox findTextBox, FastColoredTextBox replaceTextBox)
        {
            InitializeStyles(findTextBox, true);
            InitializeStyles(replaceTextBox, false);
            InitializePopup(findTextBox, false);
            InitializePopup(replaceTextBox, true);
            return;

            void InitializeStyles(FastColoredTextBox textBox, bool first)
            {
                textBox.AddStyle(BaseStyle);
                foreach (Style style in Enum.GetValues(typeof(Style)))
                {
                    var textStyle = style switch
                    {
                        Style.Label => BaseStyle,
                        Style.Escape => ToTextStyle(HighlightStyle.Escape),
                        Style.Separator => ToTextStyle(HighlightStyle.Separator),
                        Style.KeyLetter => ToTextStyle(HighlightStyle.KeyLetter),
                        Style.Param => ToTextStyle(HighlightStyle.Param),
                        Style.Regex => ToTextStyle(HighlightStyle.Regex),
                        Style.BaseLight => ToTextStyle(HighlightStyle.BaseLight),
                        _ => throw new ArgumentOutOfRangeException()
                    };
                    var styleIndex = Range.ToStyleIndex(textBox.AddStyle(textStyle));
                    if(first) _allStyles.Add(style, styleIndex);
                }
            }

            void InitializePopup(FastColoredTextBox textBox, bool isReplacePattern)
            {
                var autocomplete = new AutocompleteMenu(textBox);
                _suggestionMenus.Add(textBox, autocomplete);
                autocomplete.SearchPattern = @"[^\r\n]";
                autocomplete.AlwaysShowTooltip = true;
                autocomplete.SelectedColor = Color.LightBlue;
                //const int autoCompleteWidth = 250;
                //autocomplete.Items.MaximumSize = autocomplete.Items.MaximumSize with { Width = autoCompleteWidth };
                //autocomplete.Items.Width = autoCompleteWidth;
                //autocomplete.MinFragmentLength = 0;
                autocomplete.ToolTipDuration = 0;
                autocomplete.Items.NoSpacingForIcons = true;
                autocomplete.Items.AutoWidth = true;
                autocomplete.Items.UseSolidBrushForSelected = true;
                autocomplete.Items.ReShowMenuAfterSelected = true;
                autocomplete.MaxTooltipSize = new Size(300, 0);
                autocomplete.Items.SetAutocompleteItems(new Intellisense(textBox, autocomplete, isReplacePattern, 
                    () => _patternLabels.OrderBy(l => l),
                    () => _suggestionTokens,
                    () => ShowSuggestionsOnCommand));
            }
        }

        /// <summary>Whether the text box's suggestions are showing.</summary>
        public bool IsSuggesting(FastColoredTextBox textBox) => _suggestionMenus[textBox].Visible;

        /// <summary>Updates the colours and suggestions. Call it when the text changes.</summary>
        public void HighlightAndSuggest(FastColoredTextBox textBox, bool isReplacePattern)
        {
            IEnumerable<SyntaxStructure.Token>? tokens;
            if (textBox.Range.End == textBox.Selection.End)
            {
                (tokens, _suggestionTokens) = Regexer.Parser.ParsePatternWithSuggestions(textBox.Text, isReplacePattern);
            }
            else
            {
                tokens = Regexer.Parser.ParsePattern(textBox.Text, isReplacePattern);
                var fragmentBeforeCursor = textBox.Range.GetIntersectionWith(new Range(textBox, textBox.Range.Start, textBox.Selection.End));
                _suggestionTokens = fragmentBeforeCursor.Length == 0 ? []
                    : Regexer.Parser.ParsePatternWithSuggestions(textBox.Text, 0, fragmentBeforeCursor.Length, isReplacePattern).Suggestions;
            }
            HighlightPatternSyntax(textBox, tokens!, isReplacePattern);
        }

        private void HighlightPatternSyntax(FastColoredTextBox textBox, IEnumerable<SyntaxStructure.Token> tokens, bool isReplacePattern)
        {
            foreach (var styleIndex in _allStyles.Values)
            {
                textBox.Range.ClearStyle(styleIndex);
            }
            if (!isReplacePattern)
            {
                _patternLabels.Clear();
                _labelsWithCaptures.Clear();
            }
            var highlight = PatternHighlighter.Highlight(textBox.Text, tokens, isReplacePattern);
            if (!isReplacePattern)
            {
                _patternLabels.UnionWith(highlight.Labels);
                _labelsWithCaptures.UnionWith(highlight.LabelsWithCaptures);
            }
            foreach (var span in highlight.Spans)
            {
                var styleIndex = span.Style == HighlightStyle.Base ? BaseStyleIndex : _allStyles[span.Style switch
                {
                    HighlightStyle.BaseLight => Style.BaseLight,
                    HighlightStyle.Escape => Style.Escape,
                    HighlightStyle.Separator => Style.Separator,
                    HighlightStyle.KeyLetter => Style.KeyLetter,
                    HighlightStyle.Param => Style.Param,
                    HighlightStyle.Regex => Style.Regex,
                    _ => throw new ArgumentOutOfRangeException()
                }];
                textBox.GetRange(span.Index, span.Index + span.Length).SetStyle(styleIndex);
            }
        }

        private static TextStyle ToTextStyle(HighlightStyle style)
        {
            var info = HighlightPalette.GetPatternStyle(style);
            return new TextStyle(ToBrush(info.Foreground), ToBrush(info.Background), info.Bold ? FontStyle.Bold : FontStyle.Regular);
        }

        private static Brush? ToBrush(ArgbColor? c) => c is { } color ? new SolidBrush(Color.FromArgb(color.A, color.R, color.G, color.B)) : null;

        private enum Style { Escape, Label, Separator, KeyLetter, Param, Regex, BaseLight }
    }
}
