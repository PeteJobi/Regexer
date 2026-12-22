using FastColoredTextBoxNS;
using RegexerShared;
using RegexerV2;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Range = FastColoredTextBoxNS.Range;

namespace RegexerUIV2
{
    public class FctbManager
    {
        public static readonly Brush BaseBrush = new SolidBrush(ToColor(HighlightPalette.Base));
        public static readonly Brush BaseBrushLight = new SolidBrush(ToColor(HighlightPalette.BaseLight));
        public static readonly Brush TransparentBrush = new SolidBrush(Color.Transparent);
        public static readonly SolidBrush MatchPositionBrush = new SolidBrush(Color.DarkGray);
        public const StyleIndex BaseStyleIndex = StyleIndex.Style0;
        public const StyleIndex ErrorStyleIndex = StyleIndex.Style3;
        private readonly TextStyle BaseStyle = new(null, BaseBrush, FontStyle.Bold);
        private static readonly TextStyle[] IndividualMatchStyles = HighlightPalette.CaptureColors
            .Select(c => new TextStyle(new SolidBrush(ToColor(c)), BaseBrush, FontStyle.Bold)).ToArray();

        private static Color ToColor(ArgbColor c) => Color.FromArgb(c.A, c.R, c.G, c.B);
        private static Brush? ToBrush(ArgbColor? c) => c is { } color ? new SolidBrush(ToColor(color)) : null;

        private readonly Dictionary<Style, StyleIndex> _allStyles = new();
        private readonly HashSet<string> _patternLabels = new();
        private readonly HashSet<string> _patternWithCapturesLabels = new();
        private readonly Dictionary<string, StyleIndex> _labelStyleIndices = new();
        private readonly Dictionary<string, SolidBrush> _labelStyleBrushes = new();
        private readonly List<int> _findStylingOrder = new();
        private readonly List<int> _replaceStylingOrder = new();
        private List<SyntaxStructure.SuggestionToken> _suggestionTokens = [];
        private bool _showSuggestionsOnCommand;
        private bool _monoColouredHighlight;
        private bool _indieMatchesTabCanBeStyled;
        private bool _mainTabCanBeStyled;

        public void SetupTextBoxStyles(FastColoredTextBox inputTextBox, FastColoredTextBox outputTextBox)
        {
            inputTextBox.AddStyle(BaseStyle);
            outputTextBox.AddStyle(BaseStyle);
            foreach (var individualMatchStyle in IndividualMatchStyles)
            {
                inputTextBox.AddStyle(individualMatchStyle);
                outputTextBox.AddStyle(individualMatchStyle);
            }
        }

        public void SetupPatternTextBoxes(FastColoredTextBox findTextBox, FastColoredTextBox replaceTextBox)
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

            static TextStyle ToTextStyle(HighlightStyle style)
            {
                var info = HighlightPalette.GetPatternStyle(style);
                return new TextStyle(ToBrush(info.Foreground), ToBrush(info.Background), info.Bold ? FontStyle.Bold : FontStyle.Regular);
            }

            void InitializePopup(FastColoredTextBox textBox, bool isReplacePattern)
            {
                var autocomplete = new AutocompleteMenu(textBox);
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
                    () => _showSuggestionsOnCommand));
            }
        }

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

        public void HighlightPatternSyntax(FastColoredTextBox textBox, IEnumerable<SyntaxStructure.Token> tokens, bool isReplacePattern)
        {
            foreach (var styleIndex in _allStyles.Values)
            {
                textBox.Range.ClearStyle(styleIndex);
            }
            if (!isReplacePattern)
            {
                _patternLabels.Clear();
                _patternWithCapturesLabels.Clear();
            }
            var highlight = PatternHighlighter.Highlight(textBox.Text, tokens, isReplacePattern);
            if (!isReplacePattern)
            {
                _patternLabels.UnionWith(highlight.Labels);
                _patternWithCapturesLabels.UnionWith(highlight.LabelsWithCaptures);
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

        public void SetMainTabCanBeStyled(bool canBeStyled) => _mainTabCanBeStyled = canBeStyled;
        public async Task StyleMatches(FastColoredTextBox inputTextbox, FastColoredTextBox outputTextbox, RegexerMatchPair[] matchPairs, List<(Range inpRange, Range outRange)> matchRanges, CancellationToken cancellationToken)
        {
            if (!_mainTabCanBeStyled) return;
            _mainTabCanBeStyled = false;

            _labelStyleIndices.Clear();
            _findStylingOrder.Clear();
            _replaceStylingOrder.Clear();

            cancellationToken.ThrowIfCancellationRequested();
            var plan = MatchHighlighter.CreatePlan(matchPairs[0], _patternWithCapturesLabels);
            foreach (var (label, colorIndex) in plan.LabelColorIndices)
                _labelStyleIndices.Add(label, Range.ToStyleIndex(colorIndex + 1)); //+1 because BaseStyle is the first
            _findStylingOrder.AddRange(plan.FindOrder);
            _replaceStylingOrder.AddRange(plan.ReplaceOrder);

            const int batchSize = 500;
            var batches = matchPairs.Chunk(batchSize);

            await Task.Run(async () =>
            {
                foreach (var batch in batches)
                {
                    foreach (var matchPair in batch)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var matchRange = inputTextbox.GetRange(matchPair.InputMatch.Index, matchPair.InputMatch.Index + matchPair.InputMatch.Length);
                        (Range inpRange, Range outRange) pairRanges = (matchRange, null!);
                        matchRange.SetStyle(BaseStyleIndex);

                        matchRange = outputTextbox.GetRange(matchPair.OutputMatch.Index, matchPair.OutputMatch.Index + matchPair.OutputMatch.Length);
                        matchRange.SetStyle(BaseStyleIndex);
                        pairRanges.outRange = matchRange;

                        matchRanges.Add(pairRanges);

                        if (_monoColouredHighlight) continue;

                        StyleIndex styleIndex;
                        if (matchPair.InputMatch.IndividualMatches.Count == 0) continue;
                        foreach (var index in _findStylingOrder)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            var individualMatch = matchPair.InputMatch.IndividualMatches[index];
                            styleIndex = _labelStyleIndices[individualMatch.Label];
                            foreach (var capture in individualMatch.Captures)
                            {
                                matchRange = inputTextbox.GetRange(capture.Index, capture.Index + capture.Length);
                                matchRange.SetStyle(styleIndex);
                            }
                        }

                        foreach (var index in _replaceStylingOrder)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            var individualMatch = matchPair.OutputMatch.IndividualMatches[index];
                            styleIndex = _labelStyleIndices[individualMatch.Label];
                            foreach (var capture in individualMatch.Captures)
                            {
                                matchRange = outputTextbox.GetRange(capture.Index, capture.Index + capture.Length);
                                matchRange.SetStyle(styleIndex);
                            }
                        }
                    }
                    if (matchPairs.Length > batchSize) await Task.Delay(1000, cancellationToken);
                }
            }, cancellationToken);
        }

        public void SetIndieMatchesTabCanBeStyled(bool canBeStyled) => _indieMatchesTabCanBeStyled = canBeStyled;
        public async Task PopulateSubMatches(DataGridView inputGrid, DataGridView outputGrid, RegexerMatchPair[] matchPairs, CancellationToken cancellationToken)
        {
            if (!_indieMatchesTabCanBeStyled) return;
            _indieMatchesTabCanBeStyled = false;
            _labelStyleBrushes.Clear();

            for (var i = 0; i < matchPairs[0].InputMatch.IndividualMatches.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (i == IndividualMatchStyles.Length) i = 0;
                var match = matchPairs[0].InputMatch.IndividualMatches[i];
                inputGrid.Columns.Add(match.Label, match.Label);
                outputGrid.Columns.Add(match.Label, match.Label);
                var brush = _monoColouredHighlight ? (SolidBrush)Brushes.Black : (SolidBrush)IndividualMatchStyles[i].ForeBrush;
                inputGrid.Columns[i].HeaderCell.Style.ForeColor = brush.Color;
                outputGrid.Columns[i].HeaderCell.Style.ForeColor = brush.Color;
                _labelStyleBrushes.Add(match.Label, brush);
            }

            const int batchSize = 500;
            var batches = matchPairs.Chunk(batchSize);

            //inputGrid.RowHeadersVisible = false; //Disabling and re-enabling this after the population saves performance, if RowHeadersWidthSizeMode is set to AutoSizeToAllHeaders. It's currently set to AutoSizeToDisplayedHeaders.
            //outputGrid.RowHeadersVisible = false;
            await Task.Run(async () =>
            {
                foreach (var batch in batches)
                {
                    foreach (var matchPair in batch)
                    {
                        SolidBrush brush;
                        if (matchPair.InputMatch.IndividualMatches.Count == 0) continue;
                        inputGrid.BeginInvoke(() =>
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            var dataGridRow = inputGrid.Rows[inputGrid.Rows.Add()];
                            dataGridRow.HeaderCell.Value = (dataGridRow.Index + 1).ToString();
                            foreach (var individualMatch in matchPair.InputMatch.IndividualMatches)
                            {
                                brush = _labelStyleBrushes[individualMatch.Label];
                                dataGridRow.Cells[individualMatch.Label].Value = new CellMatchData(individualMatch.Captures, brush);
                            }

                            dataGridRow = outputGrid.Rows[outputGrid.Rows.Add()];
                            dataGridRow.HeaderCell.Value = (dataGridRow.Index + 1).ToString();
                            foreach (var individualMatch in matchPair.OutputMatch.IndividualMatches)
                            {
                                brush = _labelStyleBrushes[individualMatch.Label];
                                dataGridRow.Cells[individualMatch.Label].Value = new CellMatchData(individualMatch.Captures, brush);
                            }
                        });
                    }
                    if (matchPairs.Length > batchSize) await Task.Delay(1000, cancellationToken);
                }
            }, cancellationToken);
            //inputGrid.RowHeadersVisible = true;
            //outputGrid.RowHeadersVisible = true;
        }

        public void ClearMatchStyles(FastColoredTextBox inputTextbox, FastColoredTextBox outputTextbox)
        {
            inputTextbox.Range.ClearStyle(BaseStyleIndex);
            outputTextbox.Range.ClearStyle(BaseStyleIndex);
            for (var i = 0; i < IndividualMatchStyles.Length; i++)
            {
                inputTextbox.Range.ClearStyle(Range.ToStyleIndex(i + 1)); //+1 because BaseStyle is the first
                outputTextbox.Range.ClearStyle(Range.ToStyleIndex(i + 1));
            }
        }

        public void SetSuggestionMode(bool showSuggestionsOnCommand) => _showSuggestionsOnCommand = showSuggestionsOnCommand;

        public void SetHighlightMode(bool partialHighlighting) => _monoColouredHighlight = partialHighlighting;

        private enum Style{ Escape, Label, Separator, KeyLetter, Param, Regex, BaseLight }

        public class CellMatchData
        {
            public List<MatchData> MatchDataCaptures { get; set; }
            public Brush TextBrush { get; set; }

            public CellMatchData(List<MatchData> matchDataCaptures, Brush textBrush)
            {
                MatchDataCaptures = matchDataCaptures;
                TextBrush = textBrush;
            }

            public static string PositionString(MatchData matchData) =>
                matchData.Length == 0 ? string.Empty : $" ({matchData.Index} - {matchData.Index + matchData.Length})";

            private string? _cachedToString;
            public override string ToString()
            {
                return _cachedToString ??=
                    string.Join('\n', MatchDataCaptures.Select(m => $"{m.Text}{PositionString(m)}"));
            }
        }
    }
}
