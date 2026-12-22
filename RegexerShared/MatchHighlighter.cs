using RegexerV2;

namespace RegexerShared
{
    /// <summary>What a span of Input or Output text is highlighted as.</summary>
    /// <param name="CaptureColorIndex">Index into <see cref="HighlightPalette.CaptureColors"/>, or null for the whole match.</param>
    public readonly record struct MatchSpan(int Index, int Length, int? CaptureColorIndex);

    /// <summary>Which colour each label gets, and the order captures are painted in.
    /// Painting is last-wins, so captures are painted after the whole match, and labels with captures of their own
    /// (multi-match, unordered, multi-line) are painted before the captures inside them.</summary>
    public sealed class MatchPaintPlan
    {
        /// <summary>Label → index into <see cref="HighlightPalette.CaptureColors"/>.</summary>
        public Dictionary<string, int> LabelColorIndices { get; } = [];

        /// <summary>Indices into each input match's IndividualMatches, in painting order.</summary>
        public List<int> FindOrder { get; } = [];

        /// <summary>Indices into each output match's IndividualMatches, in painting order.</summary>
        public List<int> ReplaceOrder { get; } = [];
    }

    public static class MatchHighlighter
    {
        /// <summary>Works out the paint plan from the first match pair, as the app does.</summary>
        /// <param name="labelsWithCaptures">From <see cref="PatternHighlightResult.LabelsWithCaptures"/> of the Find pattern.</param>
        public static MatchPaintPlan CreatePlan(RegexerMatchPair firstMatchPair, IReadOnlySet<string> labelsWithCaptures)
        {
            var plan = new MatchPaintPlan();
            var findMatches = firstMatchPair.InputMatch.IndividualMatches;
            var replaceMatches = firstMatchPair.OutputMatch.IndividualMatches;
            for (var i = 0; i < findMatches.Count; i++)
            {
                if (i == HighlightPalette.CaptureColors.Count) i = 0;
                var findMatch = findMatches[i];
                plan.LabelColorIndices.Add(findMatch.Label, i);
                if (labelsWithCaptures.Contains(findMatch.Label))
                {
                    plan.FindOrder.Insert(0, i);
                    if (replaceMatches.Count > plan.ReplaceOrder.Count && replaceMatches[plan.ReplaceOrder.Count].Label == findMatch.Label)
                        plan.ReplaceOrder.Insert(0, plan.ReplaceOrder.Count);
                }
                else
                {
                    plan.FindOrder.Add(i);
                    if (replaceMatches.Count > plan.ReplaceOrder.Count && replaceMatches[plan.ReplaceOrder.Count].Label == findMatch.Label)
                        plan.ReplaceOrder.Add(plan.ReplaceOrder.Count);
                }
            }
            return plan;
        }

        /// <summary>All spans for Input and Output, in painting order, for when every match is styled at once
        /// (the app styles in batches instead, using <see cref="CreatePlan"/> directly).</summary>
        public static (List<MatchSpan> Input, List<MatchSpan> Output) GetSpans(RegexerMatchPair[] matchPairs, IReadOnlySet<string> labelsWithCaptures)
        {
            var input = new List<MatchSpan>();
            var output = new List<MatchSpan>();
            if (matchPairs.Length == 0) return (input, output);
            var plan = CreatePlan(matchPairs[0], labelsWithCaptures);
            foreach (var matchPair in matchPairs)
            {
                input.Add(new MatchSpan(matchPair.InputMatch.Index, matchPair.InputMatch.Length, null));
                output.Add(new MatchSpan(matchPair.OutputMatch.Index, matchPair.OutputMatch.Length, null));
                if (matchPair.InputMatch.IndividualMatches.Count == 0) continue;
                AddCaptures(input, matchPair.InputMatch.IndividualMatches, plan.FindOrder);
                AddCaptures(output, matchPair.OutputMatch.IndividualMatches, plan.ReplaceOrder);
            }
            return (input, output);

            void AddCaptures(List<MatchSpan> spans, List<IndividualMatch> individualMatches, List<int> order)
            {
                foreach (var index in order)
                {
                    var individualMatch = individualMatches[index];
                    var colorIndex = plan.LabelColorIndices[individualMatch.Label];
                    foreach (var capture in individualMatch.Captures)
                        spans.Add(new MatchSpan(capture.Index, capture.Length, colorIndex));
                }
            }
        }
    }
}
