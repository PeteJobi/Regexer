using Microsoft.VisualStudio;
using Microsoft.VisualStudio.ComponentModelHost;
using Microsoft.VisualStudio.Editor;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Operations;
using RegexerV2;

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
            Text = snapshot.GetText();
            LineEnding = view.Options.GetOptionValue(DefaultOptions.NewLineCharacterOptionId);
        }

        /// <summary>The text when this object was created.</summary>
        public string Text { get; }

        /// <summary>The line ending that Visual Studio uses for new lines in this document.</summary>
        public string LineEnding { get; }

        /// <summary>Whether the document was edited or closed after this object was created, which makes the matches' positions wrong.</summary>
        public bool HasChanged => view.IsClosed || buffer.CurrentSnapshot != snapshot;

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

        /// <summary>Selects the first match after the current selection, starting again from the top if there isn't one.</summary>
        /// <returns>The index of the match.</returns>
        public int SelectNext(RegexerMatchPair[] matches)
        {
            var selected = view.BufferGraph.MapDownToBuffer(view.Selection.StreamSelectionSpan.SnapshotSpan, SpanTrackingMode.EdgeInclusive, buffer);
            var current = selected.Count == 0 ? new Span(0, 0) : selected[0].Span;
            var index = Array.FindIndex(matches, m => IsAfter(m.InputMatch, current));
            if (index < 0) index = 0;

            var match = new SnapshotSpan(snapshot, matches[index].InputMatch.Index, matches[index].InputMatch.Length);
            var inView = view.BufferGraph.MapUpToBuffer(match, SpanTrackingMode.EdgeInclusive, view.TextBuffer);
            if (inView.Count == 0) return index;
            var span = new SnapshotSpan(inView[0].Start, inView[inView.Count - 1].End);
            components.GetService<Microsoft.VisualStudio.Text.Outlining.IOutliningManagerService>().GetOutliningManager(view)?.ExpandAll(span, _ => true);
            view.Selection.Select(span, false);
            view.Caret.MoveTo(span.End);
            view.ViewScroller.EnsureSpanVisible(span, EnsureSpanVisibleOptions.ShowStart);
            return index;
        }

        //With nothing selected, a match at the cursor counts as the next one, unless it's empty: the last search could have put the cursor there
        private static bool IsAfter(RegexerMatch match, Span selection) =>
            match.Index >= selection.End && !(match.Index == selection.Start && match.Length == selection.Length);

        /// <summary>Replaces the matches as one undo step.</summary>
        /// <returns>Whether it worked. If not, some of the document can't be edited, and nothing was replaced.</returns>
        public bool ReplaceAll(RegexerMatchPair[] matches)
        {
            var history = components.GetService<ITextBufferUndoManagerProvider>().GetTextBufferUndoManager(buffer).TextBufferUndoHistory;
            using var transaction = history.CreateTransaction("Regexer replace all");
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
