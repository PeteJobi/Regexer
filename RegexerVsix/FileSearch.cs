using System.IO;
using System.Text;
using System.Windows.Threading;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text;
using RegexerV2;
using FindInput = (string Pattern, bool IgnoreCasing, bool ExactWhitespace);

namespace RegexerVsix
{
    //The part for scopes with several files. Only the current document is searched while typing, and the buttons go through the other files.
    internal sealed partial class LiveSearch
    {
        private FileScope? files; //Null if only the current document is searched
        private CancellationTokenSource? filesCancellation; //Null if none of the buttons is going through the files

        /// <summary>Stops the button that's going through the files.</summary>
        public void StopFiles() => filesCancellation?.Cancel();

        /// <summary>Selects the next or previous match in the current document. If there are no more, opens the next or previous file that has any.</summary>
        /// <returns>A message about the match, or about why there isn't one.</returns>
        private async Task<(bool IsFound, string Message)> SelectInFilesAsync(FileScope scope, bool forward)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            var input = getInput();
            if (input.Pattern.Length == 0) return (false, "Type something to find first.");
            if (await PrepareAsync() == null && result!.Document.FindNext(result.Matches, forward) is { } next)
            {
                result.Document.Select(result.Matches[next]);
                return (true, DescribeMatch(next));
            }

            return await RunOnFilesAsync(async token =>
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                var paths = Rotate(await scope.GetPathsAsync(getFilter(), token), OpenDocument.GetCurrent()?.Path ?? "", forward);
                string? firstError = null;
                for (var i = 0; i < paths.Length; i++)
                {
                    var (index, error) = await FindFileAsync(paths, i, input, token);
                    firstError ??= error;
                    if (token.IsCancellationRequested) return (false, Stopped);
                    if (index < 0) break;
                    i = index;
                    if (!OpenFiles.Show(paths[i])) continue;
                    await SearchAsync(ButtonTimeout, false);
                    //It can be different from the file on the disk, or not be open as text
                    if (!IsUpToDate() || result!.Matches.Length == 0 || !paths[i].Equals(result.Document.Path, StringComparison.OrdinalIgnoreCase)) continue;
                    var match = forward ? 0 : result.Matches.Length - 1;
                    result.Document.Select(result.Matches[match]);
                    return (true, DescribeMatch(match));
                }
                return (false, firstError ?? $"No matches found in {Count(paths.Length, "file")}.");
            });
        }

        /// <summary>Puts the files in the order to visit them. The current one is last, for the matches on the other side of the cursor.</summary>
        private static string[] Rotate(string[] paths, string current, bool forward)
        {
            int Compare(string path) => StringComparer.OrdinalIgnoreCase.Compare(path, current);
            var before = paths.Where(p => Compare(p) < 0);
            var after = paths.Where(p => Compare(p) > 0);
            return [.. forward ? after.Concat(before) : before.Reverse().Concat(after.Reverse()), .. paths.Where(p => Compare(p) == 0)];
        }

        /// <summary>Finds the first file that has a match.</summary>
        /// <returns>Its index, or -1 if there isn't one. The error is about the first file that couldn't be searched.</returns>
        private async Task<(int Index, string? Error)> FindFileAsync(string[] paths, int start, FindInput input, CancellationToken token)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            var open = GetOpenTexts();
            string? firstError = null;
            var found = -1;
            await GoThroughAsync(paths, start, token, async path =>
            {
                if (GetText(path, open) is not { } text) return true;
                var (matches, error) = await FindAsync(text, Environment.NewLine, input, "", LiveTimeout, token);
                if (error != null) firstError ??= $"{Path.GetFileName(path)}: {error}";
                if (matches.Length == 0) return true;
                found = Array.IndexOf(paths, path, start);
                return false;
            });
            return (found, firstError);
        }

        /// <summary>Replaces all the matches in all the files, after asking the user, and returns a message about it.</summary>
        /// <param name="keepOpen">Whether to open the changed files and leave them unsaved, instead of saving those that aren't open.</param>
        public async Task<string> ReplaceAllInFilesAsync(string replace, bool keepOpen)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            var input = getInput();
            if (files is not { } scope) return await ReplaceAllAsync(replace);
            if (input.Pattern.Length == 0) return "Type something to find first.";
            return await RunOnFilesAsync(async token =>
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                var paths = await scope.GetPathsAsync(getFilter(), token);
                var open = GetOpenTexts();
                var changes = new List<(string Path, string Text, RegexerMatchPair[] Matches)>();
                string? problem = null;
                await GoThroughAsync(paths, 0, token, async path =>
                {
                    if (GetText(path, open) is not { } text) return true;
                    var (matches, error) = await FindAsync(text, Environment.NewLine, input, replace, ButtonTimeout, token);
                    if (error != null) problem = $"Nothing was replaced, because of an error in {Path.GetFileName(path)}: {error}";
                    if (matches.Length > 0) changes.Add((path, text, matches));
                    return problem == null;
                });
                if (token.IsCancellationRequested) return Stopped + " Nothing was replaced.";
                if (problem != null) return problem;
                if (changes.Count == 0) return $"No matches found in {Count(paths.Length, "file")}.";

                var question = $"Replace {Count(changes.Sum(c => c.Matches.Length), "match")} in {Count(changes.Count, "file")}?";
                var closed = changes.Count(c => !open.ContainsKey(c.Path));
                if (closed > 0) question += keepOpen
                    ? $"\n\n{Count(closed, "more file")} will open. The changes won't be saved until you save them."
                    : $"\n\n{Count(closed, "file")} will be saved without being opened, so you can't undo the changes there.";
                return Dialogs.Confirm(question) ? await ApplyAsync(changes, keepOpen, token) : "Nothing was replaced.";
            });
        }

        private async Task<string> ApplyAsync(List<(string Path, string Text, RegexerMatchPair[] Matches)> changes, bool keepOpen, CancellationToken token)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            int matchCount = 0, fileCount = 0;
            var failed = new List<string>();
            var currentTab = OpenDocument.GetCurrentFrame();
            foreach (var (path, text, matches) in changes)
            {
                if (token.IsCancellationRequested) break;
                showStatus($"Replacing... {fileCount + failed.Count} of {changes.Count} files");
                await Dispatcher.Yield(DispatcherPriority.Background); //Lets the window redraw and the Stop button work
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                if (Apply(path, text, matches, keepOpen))
                {
                    fileCount++;
                    matchCount += matches.Length;
                }
                else failed.Add(Path.GetFileName(path));
            }
            if (currentTab != OpenDocument.GetCurrentFrame()) currentTab?.Show(); //Opening files brings them to the front
            await SearchAsync(LiveTimeout, false); //Now, so that a later one doesn't hide the message
            var message = $"Replaced {Count(matchCount, "match")} in {Count(fileCount, "file")}.";
            if (fileCount + failed.Count < changes.Count) message = $"{Stopped} {message}";
            if (failed.Count > 0) message += $" Couldn't change {string.Join(", ", failed.Take(5))}{(failed.Count > 5 ? $" and {failed.Count - 5} more" : "")}.";
            return message;
        }

        /// <returns>Whether it worked. If not, the file has changed since the search or can't be edited, and it stays as it was.</returns>
        private static bool Apply(string path, string text, RegexerMatchPair[] matches, bool keepOpen)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (!OpenFiles.GetAll().TryGetValue(path, out var buffer))
            {
                if (!keepOpen) return TextFile.Replace(path, text, Replace(text, matches));
                if (!OpenFiles.OpenInOwnTab(path)) return false;
                OpenFiles.GetAll().TryGetValue(path, out buffer);
            }
            return buffer != null && buffer.CurrentSnapshot.GetText() == text && OpenDocument.ReplaceAll(buffer, matches);
        }

        private static string Replace(string text, RegexerMatchPair[] matches)
        {
            var result = new StringBuilder();
            var end = 0;
            foreach (var match in matches)
            {
                result.Append(text, end, match.InputMatch.Index - end).Append(match.OutputMatch.Text);
                end = match.InputMatch.Index + match.InputMatch.Length;
            }
            return result.Append(text, end, text.Length - end).ToString();
        }

        private const string Stopped = "Stopped.";

        private static string Count(int count, string noun) => $"{count} {noun}{(count == 1 ? "" : noun.EndsWith("ch") ? "es" : "s")}";

        /// <summary>Runs one of the buttons' actions with a new token for <see cref="StopFiles"/>.</summary>
        private async Task<T> RunOnFilesAsync<T>(Func<CancellationToken, Task<T>> action)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            filesCancellation = new CancellationTokenSource();
            try
            {
                return await action(filesCancellation.Token);
            }
            finally
            {
                filesCancellation = null;
                showStopButton(false);
            }
        }

        /// <summary>Does something with each file in the background, until it returns false. Shows the progress if it takes a while.</summary>
        private async Task GoThroughAsync(string[] paths, int start, CancellationToken token, Func<string, Task<bool>> action)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            var done = 0;
            var progress = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            progress.Tick += (_, _) =>
            {
                showStopButton(true);
                showStatus($"Searching... {start + done} of {paths.Length} files");
            };
            progress.Start();
            try
            {
                await Task.Run(async () =>
                {
                    for (var i = start; i < paths.Length && !token.IsCancellationRequested; i++, done++)
                        if (!await action(paths[i])) return;
                });
            }
            finally
            {
                progress.Stop();
            }
        }

        /// <summary>Gets the text of the open files, with their unsaved changes. Null for those that aren't open as text.</summary>
        private static Dictionary<string, ITextSnapshot?> GetOpenTexts()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return OpenFiles.GetAll().ToDictionary(f => f.Key, f => f.Value?.CurrentSnapshot, StringComparer.OrdinalIgnoreCase);
        }

        private static string? GetText(string path, Dictionary<string, ITextSnapshot?> open) =>
            open.TryGetValue(path, out var snapshot) ? snapshot?.GetText() : TextFile.Read(path);
    }
}
