using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Text;
using RegexerV2;
using FindInput = (string Pattern, bool IgnoreCasing, bool ExactWhitespace);
using Task = System.Threading.Tasks.Task;

namespace RegexerVsix
{
    /// <summary>
    /// Finds and highlights the matches in the current document, and does it again when the pattern, the document or the current tab
    /// changes. Only for use on the main thread. The searches themselves run in the background.
    /// </summary>
    internal sealed partial class LiveSearch : IVsSelectionEvents, IDisposable
    {
        private static readonly TimeSpan LiveTimeout = TimeSpan.FromSeconds(3), ButtonTimeout = TimeSpan.FromSeconds(10);
        private readonly Func<FindInput> getInput;
        private readonly Func<FileFilter> getFilter;
        private readonly Action<string> showStatus;
        private readonly Action<bool> showStopButton;
        private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(250) }; //Waits for a pause in the typing
        private Task lastSearch = Task.CompletedTask;
        private CancellationTokenSource cancellation = new();
        private IVsMonitorSelection? selectionMonitor;
        private uint selectionCookie;
        private OpenDocument? watched;
        private Result? result;
        private (FindInput Input, string Text)? selectedMatch; //The last one that was selected by one of the buttons
        private bool isSelectionOnly;
        private ITrackingSpan? range; //The part to search if isSelectionOnly. Null if nothing has been selected yet.

        private sealed class Result(OpenDocument document, FindInput input, RegexerMatchPair[] matches, string? error)
        {
            public OpenDocument Document => document;
            public FindInput Input => input;
            /// <summary>Empty if there are none, or if there was an error.</summary>
            public RegexerMatchPair[] Matches => matches;
            public string? Error => error;
        }

        /// <param name="getFilter">Gets the filter for scopes with several files.</param>
        /// <param name="showStopButton">Shows or hides the button for <see cref="StopFiles"/>.</param>
        public LiveSearch(Func<FindInput> getInput, Func<FileFilter> getFilter, Action<string> showStatus, Action<bool> showStopButton)
        {
            this.getInput = getInput;
            this.getFilter = getFilter;
            this.showStatus = showStatus;
            this.showStopButton = showStopButton;
            timer.Tick += (_, _) =>
            {
                if (filesCancellation == null) Search(); //Otherwise, its message would hide the progress. The timer tries again.
            };
        }

        public void Start()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (selectionMonitor != null) return;
            selectionMonitor = Package.GetGlobalService(typeof(SVsShellMonitorSelection)) as IVsMonitorSelection;
            selectionMonitor?.AdviseSelectionEvents(this, out selectionCookie);
            Search();
        }

        /// <summary>Removes the highlights and stops following the document.</summary>
        public void Stop()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (selectionMonitor == null) return;
            selectionMonitor.UnadviseSelectionEvents(selectionCookie);
            selectionMonitor = null;
            timer.Stop();
            cancellation.Cancel();
            StopFiles();
            Watch(null);
        }

        public void Dispose()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            Stop();
        }

        /// <summary>Searches again after a short pause.</summary>
        public void SearchSoon()
        {
            if (selectionMonitor == null) return;
            timer.Stop();
            timer.Start();
        }

        /// <summary>Searches the whole document.</summary>
        public void UseDocument()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            SetScope(false, null, null);
        }

        /// <summary>Searches several files, one at a time.</summary>
        public void UseFiles(FileScope scope)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            SetScope(false, null, scope);
        }

        /// <summary>Searches only the text that's selected now. It's remembered, because finding a match changes the selection.</summary>
        public void UseSelection()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var selected = OpenDocument.GetCurrent()?.GetSelectedRange();
            if (selected == null && range != null) showStatus(NothingSelected); //Keeps the previous range
            else SetScope(true, selected, null);
        }

        private void SetScope(bool isSelectionOnly, ITrackingSpan? range, FileScope? files)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            this.isSelectionOnly = isSelectionOnly;
            this.range = range;
            this.files = files;
            result = null;
            if (selectionMonitor == null) return;
            GetDocument()?.Highlight([]); //Shows the new range even if the search is slow
            Search();
        }

        private OpenDocument? GetDocument()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return OpenDocument.GetCurrent(range);
        }

        /// <summary>Selects the next or previous match.</summary>
        /// <returns>A message about the selected match, or about why there isn't one.</returns>
        public async Task<string> SelectAsync(bool forward)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (files != null) return (await SelectInFilesAsync(files, forward)).Message;
            return await PrepareAsync() ?? SelectInDocument(forward);
        }

        /// <summary>Selects the next or previous match in the current document, and goes around at its ends. There must be a match.</summary>
        private string SelectInDocument(bool forward)
        {
            var (document, matches) = (result!.Document, result.Matches);
            var index = document.FindNext(matches, forward) ?? (forward ? 0 : matches.Length - 1);
            return SelectMatch(index);
        }

        private string SelectMatch(int index)
        {
            var match = result!.Matches[index];
            result.Document.Select(match);
            selectedMatch = (result.Input, match.InputMatch.Text);
            return DescribeMatch(index);
        }

        /// <summary>
        /// Gets the text that the user selected in the current document, and the text before it on its first line. Null if there isn't any, or if it's a match that was found with
        /// the current pattern, because then the pattern should stay.
        /// </summary>
        public (string Before, string Text)? GetSelectedText()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var selected = OpenDocument.GetCurrent()?.GetSelectedText();
            return selected is { } s && selectedMatch == (getInput(), s.Text) ? null : selected;
        }

        /// <summary>
        /// Replaces the match that's selected or has the cursor in it, and selects the next one.
        /// If there isn't one, only selects the next one, so that the user can see what will be replaced.
        /// </summary>
        /// <returns>A message about it.</returns>
        public async Task<string> ReplaceAsync(string replace)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (await PrepareAsync() is { } problem) return files != null ? (await SelectInFilesAsync(files, true)).Message : problem;
            var document = result!.Document;
            if (document.IndexAtCursor(result.Matches) is not { } index)
                return files != null ? (await SelectInFilesAsync(files, true)).Message : SelectInDocument(true);

            //The live search doesn't know the replacements. This has to include all the matches, because they can depend on each other.
            var (matches, error) = await FindAsync(document.Text, document.LineEnding, result.Input, replace, ButtonTimeout, CancellationToken.None);
            if (error != null) return error;
            if (document.HasChanged || index >= matches.Length) return DocumentChanged;
            if (!document.Replace(matches[index])) return CantEdit;
            if (files != null)
            {
                var next = await SelectInFilesAsync(files, true);
                return (next.IsFound ? "Replaced. Next: " : "Replaced. ") + next.Message;
            }
            await SearchAsync(ButtonTimeout, false);
            if (!IsUpToDate() || result!.Error != null) return "Replaced";
            if (result.Matches.Length == 0) return "Replaced. There are no more matches.";
            return "Replaced. Next: " + SelectInDocument(true);
        }

        /// <summary>Makes sure that there's an up-to-date result with matches.</summary>
        /// <returns>A message, if there isn't one.</returns>
        private async Task<string?> PrepareAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            //A pattern that was too slow while typing gets more time here
            if (!IsUpToDate() || result!.Error == TooSlow) await SearchAsync(ButtonTimeout);
            if (GetProblem(getInput(), watched) is { } problem) return problem;
            if (!IsUpToDate()) return DocumentChanged;
            return result!.Matches.Length == 0 ? result.Error ?? NoMatches : null;
        }

        /// <summary>Replaces all the matches in the current document or selection, and returns a message about it.</summary>
        public async Task<string> ReplaceAllAsync(string replace)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            var input = getInput();
            var document = GetDocument();
            if (GetProblem(input, document) is { } problem) return problem;
            var (matches, error) = await FindAsync(document!.Text, document.LineEnding, input, replace, ButtonTimeout, CancellationToken.None);
            if (matches.Length == 0) return error ?? NoMatches;
            if (document.HasChanged) return DocumentChanged;
            if (!document.ReplaceAll(matches)) return CantEdit;
            await SearchAsync(LiveTimeout, false); //Now, so that a later one doesn't hide the message
            return matches.Length == 1 ? "Replaced 1 match" : $"Replaced {matches.Length} matches";
        }

        /// <summary>Gets a message about what's missing for a search, or null if nothing is.</summary>
        private string? GetProblem(FindInput input, OpenDocument? document) =>
            document == null ? "Open a text document first."
            : files != null && (document.Path == null || !files.Contains(document.Path, getFilter())) ? NotInScope
            : isSelectionOnly && !document.HasRange ? NothingSelected
            : input.Pattern.Length == 0 ? "Type something to find first."
            : null;

        private const string NothingSelected = "Select some text in this document, then click Use selection.";
        private const string NotInScope = "This document isn't one of the files to search. Find next goes to the first match after it.";
        private const string NoMatches = "No matches found";
        private const string TooSlow = "The search took too long, so it was stopped.";
        private const string CantEdit = "Nothing was replaced, because the document can't be edited.";
        private const string DocumentChanged = "The document changed during the search. Try again.";

        private bool IsUpToDate()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return result != null && result.Input == getInput() && !result.Document.HasChanged && result.Document.IsSameAs(OpenDocument.GetCurrent());
        }

        private void Search() => ThreadHelper.JoinableTaskFactory.RunAsync(() => SearchAsync(LiveTimeout)).FileAndForget("Regexer/Search");

        private async Task SearchAsync(TimeSpan timeout, bool updateStatus = true)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            timer.Stop();
            cancellation.Cancel(); //Only the latest search matters
            var token = (cancellation = new CancellationTokenSource()).Token;

            var input = getInput();
            var document = GetDocument();
            Watch(document);
            var problem = GetProblem(input, document);
            if (document == null || problem != null)
            {
                result = null;
                document?.Highlight([]);
                if (updateStatus) showStatus(problem is NothingSelected or NotInScope ? problem : "");
                return;
            }

            //Cancelling doesn't interrupt a regex that's already running, so wait for the previous search to end.
            //Otherwise, typing quickly could leave several slow searches running at once.
            var search = FindAfterAsync(lastSearch);
            lastSearch = search;
            if (updateStatus && await Task.WhenAny(search, Task.Delay(500)) != search && !token.IsCancellationRequested) showStatus("Searching...");
            var (matches, error) = await search;
            if (token.IsCancellationRequested || document.HasChanged) return; //Another search is on its way
            result = new Result(document, input, matches, error);
            document.Highlight(result.Matches);
            if (updateStatus) ShowCount();
            return;

            async Task<(RegexerMatchPair[] Matches, string? Error)> FindAfterAsync(Task previous)
            {
                await previous;
                return token.IsCancellationRequested ? ([], null) : await FindAsync(document.Text, document.LineEnding, input, "", timeout, token);
            }
        }

        /// <summary>Runs Regexer in the background, so that Visual Studio doesn't freeze.</summary>
        private static async Task<(RegexerMatchPair[] Matches, string? Error)> FindAsync(string text, string lineEnding, FindInput input, string replace, TimeSpan timeout, CancellationToken token)
        {
            var regexer = new Regexer();
            regexer.SetIgnoreCasing(input.IgnoreCasing);
            regexer.SetExactWhiteSpace(input.ExactWhitespace);
            regexer.SetRegexTimeout(timeout);
            regexer.SetFallbackLineEnding(lineEnding);
            try
            {
                return ((await regexer.AutoRegexAsync(text, input.Pattern, replace, token)).Matches ?? [], null);
            }
            catch (RegexMatchTimeoutException)
            {
                return ([], TooSlow);
            }
            catch (Exception e) //Patterns with mistakes in them can cause many kinds
            {
                return ([], e.Message);
            }
        }

        private void ShowCount()
        {
            if (result == null) return;
            if (result.Matches.Length == 0) showStatus(result.Error ?? NoMatches);
            else if (result.Document.IndexAtCursor(result.Matches) is { } index) showStatus(DescribeMatch(index));
            else showStatus((result.Matches.Length == 1 ? "1 match" : $"{result.Matches.Length} matches") + InFile);
        }

        private string DescribeMatch(int index) => $"Match {index + 1} of {result!.Matches.Length}{InFile}";

        //With several files, the count is only for the current one
        private string InFile => files != null && result?.Document.Path is { } path ? " in " + Path.GetFileName(path) : "";

        /// <summary>Follows the edits and cursor of this document instead of the previous one, which loses its highlights.</summary>
        private void Watch(OpenDocument? document)
        {
            if (watched != null)
            {
                watched.Edited -= OnEdited;
                watched.CursorMoved -= OnCursorMoved;
                watched.BackgroundChanged -= OnBackgroundChanged;
                watched.StopWatching();
                if (!watched.IsSameAs(document))
                {
                    watched.RemoveHighlights();
                    result = null;
                }
            }
            watched = document;
            if (document == null) return;
            document.Edited += OnEdited;
            document.CursorMoved += OnCursorMoved;
            document.BackgroundChanged += OnBackgroundChanged;
            document.StartWatching();
        }

        private void OnEdited(object sender, EventArgs e) => SearchSoon();

        //The highlights have a colour for light backgrounds and one for dark backgrounds
        private void OnBackgroundChanged(object sender, EventArgs e) => SearchSoon();

        private void OnCursorMoved(object sender, EventArgs e)
        {
            if (result != null && !result.Document.HasChanged && result.Input == getInput()) ShowCount();
        }

        int IVsSelectionEvents.OnElementValueChanged(uint elementId, object oldValue, object newValue)
        {
            if (elementId == (uint)VSConstants.VSSELELEMID.SEID_DocumentFrame) SearchSoon();
            return VSConstants.S_OK;
        }

        int IVsSelectionEvents.OnSelectionChanged(IVsHierarchy oldHierarchy, uint oldItem, IVsMultiItemSelect oldItems, ISelectionContainer oldContainer,
            IVsHierarchy newHierarchy, uint newItem, IVsMultiItemSelect newItems, ISelectionContainer newContainer) => VSConstants.S_OK;

        int IVsSelectionEvents.OnCmdUIContextChanged(uint cookie, int isActive) => VSConstants.S_OK;
    }
}
