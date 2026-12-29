using Microsoft.VisualStudio;
using Microsoft.VisualStudio.ComponentModelHost;
using Microsoft.VisualStudio.Editor;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Operations;
using Microsoft.VisualStudio.Text.Outlining;
using RegexerV2;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace RegexerVsix
{
    /// <summary>The text document that the user is working on. Only for use on the main thread.</summary>
    internal sealed class OpenDocument
    {
        private readonly IWpfTextView view;
        //In files with several languages, such as Razor, the view shows a mix of buffers. This is the one with the file's own text.
        private readonly ITextBuffer buffer;
        private readonly ITextSnapshot snapshot;
        private readonly IComponentModel components;

        private OpenDocument(IWpfTextView view, IComponentModel components)
        {
            this.view = view;
            this.components = components;
            buffer = view.TextDataModel.DocumentBuffer;
            snapshot = buffer.CurrentSnapshot;
            LineEnding = view.Options.GetOptionValue(DefaultOptions.NewLineCharacterOptionId);
        }

        /// <summary>The text when this object was created.</summary>
        public string Text => snapshot.GetText();

        /// <summary>The line ending that Visual Studio uses for new lines in this document.</summary>
        public string LineEnding { get; }

        /// <summary>Whether the document was edited or closed after this object was created, which makes the matches' positions wrong.</summary>
        public bool HasChanged => view.IsClosed || buffer.CurrentSnapshot != snapshot;

        public event EventHandler? Edited;
        public event EventHandler? CursorMoved;
        public event EventHandler? BackgroundChanged;

        /// <summary>Whether both are for the same tab, even if the text is different.</summary>
        public bool IsSameAs(OpenDocument? other) => other != null && other.view == view;

        /// <summary>Starts raising the events.</summary>
        public void StartWatching()
        {
            buffer.Changed += OnEdited;
            view.Selection.SelectionChanged += OnCursorMoved;
            view.Caret.PositionChanged += OnCursorMoved;
            view.BackgroundBrushChanged += OnBackgroundChanged;
        }

        public void StopWatching()
        {
            buffer.Changed -= OnEdited;
            view.Selection.SelectionChanged -= OnCursorMoved;
            view.Caret.PositionChanged -= OnCursorMoved;
            view.BackgroundBrushChanged -= OnBackgroundChanged;
        }

        private void OnEdited(object sender, EventArgs e) => Edited?.Invoke(this, EventArgs.Empty);

        private void OnCursorMoved(object sender, EventArgs e) => CursorMoved?.Invoke(this, EventArgs.Empty);

        private void OnBackgroundChanged(object sender, EventArgs e) => BackgroundChanged?.Invoke(this, EventArgs.Empty);

        //The editor can have a different theme from the rest of Visual Studio, so this looks at the editor itself
        private bool IsDark => view.Background is SolidColorBrush { Color: var c } && 0.299 * c.R + 0.587 * c.G + 0.114 * c.B < 128;

        /// <summary>Gets the document in the current tab, even if a tool window has the focus. Null if it isn't a text document.</summary>
        public static OpenDocument? GetCurrent()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (Package.GetGlobalService(typeof(SVsShellMonitorSelection)) is not IVsMonitorSelection selection ||
                Package.GetGlobalService(typeof(SComponentModel)) is not IComponentModel components) return null;
            if (ErrorHandler.Failed(selection.GetCurrentElementValue((uint)VSConstants.VSSELELEMID.SEID_DocumentFrame, out var value)) ||
                value is not IVsWindowFrame frame) return null;
            if (VsShellUtilities.GetTextView(frame) is not { } textView) return null;
            var view = components.GetService<IVsEditorAdaptersFactoryService>().GetWpfTextView(textView);
            return view == null ? null : new OpenDocument(view, components);
        }

        /// <summary>Highlights these matches instead of the previous ones.</summary>
        public void Highlight(RegexerMatchPair[] matches) =>
            MatchTagger.For(buffer).SetMatches(matches.Select(m => new SnapshotSpan(snapshot, m.InputMatch.Index, m.InputMatch.Length)), IsDark);

        /// <summary>Selects the first match after the current selection, or the last one before it. Goes around at the ends of the document.</summary>
        /// <returns>The index of the match.</returns>
        public int Select(RegexerMatchPair[] matches, bool forward)
        {
            var selection = GetSelection();
            var index = forward
                ? Array.FindIndex(matches, m => m.InputMatch.Index >= selection.End && !IsSelected(m, selection))
                : Array.FindLastIndex(matches, m => m.InputMatch.Index + m.InputMatch.Length <= selection.Start && !IsSelected(m, selection));
            if (index < 0) index = forward ? 0 : matches.Length - 1;

            var match = new SnapshotSpan(snapshot, matches[index].InputMatch.Index, matches[index].InputMatch.Length);
            var inView = view.BufferGraph.MapUpToBuffer(match, SpanTrackingMode.EdgeInclusive, view.TextBuffer);
            if (inView.Count == 0) return index;
            var span = new SnapshotSpan(inView[0].Start, inView[inView.Count - 1].End);
            components.GetService<IOutliningManagerService>().GetOutliningManager(view)?.ExpandAll(span, _ => true);
            view.Selection.Select(span, false);
            view.Caret.MoveTo(span.End);
            view.ViewScroller.EnsureSpanVisible(span, EnsureSpanVisibleOptions.ShowStart);
            return index;
        }

        /// <summary>Gets the index of the match that's selected or has the cursor in it. Null if there isn't one.</summary>
        public int? IndexAtCursor(RegexerMatchPair[] matches)
        {
            var selection = GetSelection();
            var index = Array.FindIndex(matches, m => IsSelected(m, selection));
            if (index < 0) index = Array.FindIndex(matches, m => m.InputMatch.Index <= selection.Start && m.InputMatch.Index + m.InputMatch.Length >= selection.End);
            return index < 0 ? null : index;
        }

        private static bool IsSelected(RegexerMatchPair match, Span selection) =>
            match.InputMatch.Index == selection.Start && match.InputMatch.Length == selection.Length;

        private Span GetSelection()
        {
            var selected = view.BufferGraph.MapDownToBuffer(view.Selection.StreamSelectionSpan.SnapshotSpan, SpanTrackingMode.EdgeInclusive, buffer);
            return selected.Count == 0 ? new Span(0, 0) : selected[0].Span;
        }

        /// <summary>Replaces one match, and puts the cursor after it.</summary>
        /// <returns>Whether it worked. If not, it can't be edited.</returns>
        public bool Replace(RegexerMatchPair match)
        {
            if (!Replace([match], "Regexer replace")) return false;
            var end = new SnapshotPoint(buffer.CurrentSnapshot, match.InputMatch.Index + match.OutputMatch.Text.Length);
            if (view.BufferGraph.MapUpToBuffer(end, PointTrackingMode.Negative, PositionAffinity.Predecessor, view.TextBuffer) is { } inView)
            {
                view.Selection.Clear();
                view.Caret.MoveTo(inView);
            }
            return true;
        }

        /// <summary>Replaces the matches as one undo step.</summary>
        /// <returns>Whether it worked. If not, some of the document can't be edited, and nothing was replaced.</returns>
        public bool ReplaceAll(RegexerMatchPair[] matches) => Replace(matches, "Regexer replace all");

        private bool Replace(RegexerMatchPair[] matches, string undoName)
        {
            var history = components.GetService<ITextBufferUndoManagerProvider>().GetTextBufferUndoManager(buffer).TextBufferUndoHistory;
            using var transaction = history.CreateTransaction(undoName);
            //Makes undo put the cursor and selection back where they were. In files with several languages, the view has its own undo history.
            if (view.TextBuffer == buffer) components.GetService<IEditorOperationsFactoryService>().GetEditorOperations(view).AddBeforeTextBufferChangePrimitive();
            using var edit = buffer.CreateEdit();
            foreach (var match in matches)
                if (!edit.Replace(match.InputMatch.Index, match.InputMatch.Length, match.OutputMatch.Text)) return false;
            edit.Apply();
            if (edit.Canceled) return false;
            transaction.Complete();
            return true;
        }
    }
}
