using System.ComponentModel.Composition;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Text.Tagging;
using Microsoft.VisualStudio.Utilities;
using Color = System.Windows.Media.Color;

namespace RegexerVsix
{
    //The editor finds the classes with [Export] by itself, because the manifest lists this project as a MefComponent.

    /// <summary>Gives the editor the <see cref="MatchTagger"/> of each document.</summary>
    [Export(typeof(ITaggerProvider))]
    [ContentType("text")]
    [TagType(typeof(TextMarkerTag))]
    internal sealed class MatchTaggerProvider : ITaggerProvider
    {
        public ITagger<T>? CreateTagger<T>(ITextBuffer buffer) where T : ITag => MatchTagger.For(buffer) as ITagger<T>;
    }

    /// <summary>Tells the editor which parts of a document to highlight. The language's own colours stay as they are.</summary>
    internal sealed class MatchTagger : ITagger<TextMarkerTag>
    {
        private static readonly TextMarkerTag LightTag = new(LightMatchFormat.Name), DarkTag = new(DarkMatchFormat.Name);
        private readonly ITextBuffer buffer;
        private SnapshotSpan[] matches = []; //In order, and they don't overlap
        private TextMarkerTag tag = LightTag;

        public event EventHandler<SnapshotSpanEventArgs>? TagsChanged;

        private MatchTagger(ITextBuffer buffer) => this.buffer = buffer;

        public static MatchTagger For(ITextBuffer buffer) => buffer.Properties.GetOrCreateSingletonProperty(() => new MatchTagger(buffer));

        /// <summary>Replaces the highlights in the document.</summary>
        /// <param name="isDark">Whether the editor has a dark background.</param>
        public void SetMatches(IEnumerable<SnapshotSpan> newMatches, bool isDark)
        {
            var hadMatches = matches.Length > 0;
            matches = newMatches.Where(m => !m.IsEmpty).ToArray();
            if (!hadMatches && matches.Length == 0) return;
            tag = isDark ? DarkTag : LightTag;
            var snapshot = buffer.CurrentSnapshot;
            TagsChanged?.Invoke(this, new SnapshotSpanEventArgs(new SnapshotSpan(snapshot, 0, snapshot.Length)));
        }

        public IEnumerable<ITagSpan<TextMarkerTag>> GetTags(NormalizedSnapshotSpanCollection spans)
        {
            if (matches.Length == 0 || spans.Count == 0) yield break;
            //After an edit, the highlights move with the text until the next search is done
            var snapshot = spans[0].Snapshot;
            if (matches[0].Snapshot != snapshot) matches = Array.ConvertAll(matches, m => m.TranslateTo(snapshot, SpanTrackingMode.EdgeExclusive));
            var current = matches;
            foreach (var span in spans)
                for (var i = FirstEndingAfter(current, span.Start); i < current.Length && current[i].Start < span.End; i++)
                    yield return new TagSpan<TextMarkerTag>(current[i], tag);
        }

        //Binary search, because the editor asks about each line on the screen
        private static int FirstEndingAfter(SnapshotSpan[] matches, int position)
        {
            int low = 0, high = matches.Length;
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (matches[middle].End.Position > position) high = middle;
                else low = middle + 1;
            }
            return low;
        }
    }

    //These can be changed in Visual Studio's options, under Fonts and Colors

    [Export(typeof(EditorFormatDefinition))]
    [Name(Name)]
    [UserVisible(true)]
    internal sealed class LightMatchFormat : MarkerFormatDefinition
    {
        public const string Name = "Regexer match (light theme)";

        public LightMatchFormat()
        {
            DisplayName = Name;
            BackgroundColor = Color.FromRgb(0xF0, 0xE6, 0xFC);
            ForegroundColor = Color.FromRgb(0xB7, 0x94, 0xE0); //The border
            ZOrder = 5;
        }
    }

    [Export(typeof(EditorFormatDefinition))]
    [Name(Name)]
    [UserVisible(true)]
    internal sealed class DarkMatchFormat : MarkerFormatDefinition
    {
        public const string Name = "Regexer match (dark theme)";

        public DarkMatchFormat()
        {
            DisplayName = Name;
            BackgroundColor = Color.FromRgb(0x4A, 0x35, 0x66);
            ForegroundColor = Color.FromRgb(0x8A, 0x63, 0xB8); //The border
            ZOrder = 5;
        }
    }
}
