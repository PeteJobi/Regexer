using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using System.Windows.Threading;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using RegexerShared;

namespace RegexerVsix
{
    /// <summary>The dockable Regexer window.</summary>
    [Guid("90d945d9-66e3-44cd-b022-46f8a87b8a86")]
    public sealed class RegexerToolWindow : ToolWindowPane
    {
        private readonly RegexerControl control = new();
        private readonly WindowsFormsHost host;
        private readonly LiveSearch search;
        private SearchScope lastScope;

        public RegexerToolWindow() : base(null)
        {
            Caption = "Regexer";
            //Visual Studio's windows are WPF, so the Windows Forms controls need a host
            host = new WindowsFormsHost { Child = control };
            Content = host;
            ApplyTheme();
            VSColorTheme.ThemeChanged += OnThemeChanged;
            ThreadHelper.ThrowIfNotOnUIThread();
            control.IgnoreCasing = Settings.Get(nameof(control.IgnoreCasing), false);
            control.ExactWhitespace = Settings.Get(nameof(control.ExactWhitespace), false);
            control.FileTypes = Settings.Get(nameof(control.FileTypes), "");
            control.IncludeSubfolders = Settings.Get(nameof(control.IncludeSubfolders), true);
            control.KeepFilesOpen = Settings.Get(nameof(control.KeepFilesOpen), true);
            search = new LiveSearch(() => (control.FindPattern, control.IgnoreCasing, control.ExactWhitespace),
                () => new FileFilter(control.FileTypes, control.IncludeSubfolders), control.SetStatus, control.ShowStopButton);
            control.OptionsChanged += (_, _) =>
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                Settings.Set(nameof(control.IgnoreCasing), control.IgnoreCasing);
                Settings.Set(nameof(control.ExactWhitespace), control.ExactWhitespace);
                Settings.Set(nameof(control.FileTypes), control.FileTypes);
                Settings.Set(nameof(control.IncludeSubfolders), control.IncludeSubfolders);
                Settings.Set(nameof(control.KeepFilesOpen), control.KeepFilesOpen);
                search.SearchSoon();
            };
            control.ScopeChanged += (_, _) =>
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                ChangeScope();
            };
            control.StopClicked += (_, _) => search.StopFiles();
            control.UseSelectionClicked += (_, _) =>
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                search.UseSelection();
            };
            control.FindPatternChanged += (_, _) => search.SearchSoon();
            control.FindPreviousClicked += (_, _) => Run(() => search.SelectAsync(false));
            control.FindNextClicked += (_, _) => Run(() => search.SelectAsync(true));
            control.ReplaceClicked += (_, _) => Run(() => search.ReplaceAsync(control.ReplacePattern));
            control.ReplaceAllClicked += (_, _) => Run(() => search.ReplaceAllInFilesAsync(control.ReplacePattern, control.KeepFilesOpen));
            _ = new Templates(control); //The control's events keep it alive
            //The document is only highlighted while this window is showing
            host.IsVisibleChanged += (_, _) =>
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                if (host.IsVisible) search.Start();
                else search.Stop();
            };
        }

        public bool HasFocus => control.ContainsFocus;

        /// <summary>Gets the Find box ready after the user opens or returns to the window.</summary>
        /// <param name="useSelection">Whether to find the text that's selected in the document.</param>
        public void OnOpened(bool useSelection)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (useSelection && search.GetSelectedText() is var (before, text)) control.SetFindPattern(PatternText.FromSelection(before, text));
            //If the window was closed, the box can't get the focus until the window has been drawn
            _ = host.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(control.FocusFindBox));
        }

        /// <summary>Uses the scope that the user chose, or goes back to the previous one if it can't be used.</summary>
        private void ChangeScope()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (control.Scope == SearchScope.Document) search.UseDocument();
            else if (control.Scope == SearchScope.Selection) search.UseSelection();
            else
            {
                var folder = OpenDocument.GetCurrent()?.Path is { } path ? Path.GetDirectoryName(path) : null;
                var (files, problem) = control.Scope switch
                {
                    SearchScope.Project => ((FileScope?)ProjectScope.GetCurrentProject(), "Open a file from a project first."),
                    SearchScope.Solution => (ProjectScope.GetSolution(), "Open a solution first."),
                    SearchScope.FileFolder => (folder is { Length: > 0 } ? new FolderScope(folder) : null, "Open a file from the folder first."),
                    SearchScope.ChosenFolder => (Dialogs.ChooseFolder("Choose the folder to search", folder) is { } chosen ? new FolderScope(chosen) : null, null),
                    _ => throw new InvalidOperationException()
                };
                if (files == null)
                {
                    control.Scope = lastScope;
                    if (problem != null) control.SetStatus(problem);
                    return;
                }
                control.SetScopeName(files.Name);
                search.UseFiles(files);
            }
            lastScope = control.Scope;
        }

        /// <summary>Runs one of the buttons' actions, and shows the message that it returns.</summary>
        private void Run(Func<Task<string>> action) =>
            ThreadHelper.JoinableTaskFactory.RunAsync(async () =>
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                control.SetBusy(true);
                try
                {
                    control.SetStatus(await action());
                }
                catch (Exception e)
                {
                    control.SetStatus(e.Message);
                }
                finally
                {
                    control.SetBusy(false);
                }
            }).FileAndForget("Regexer/Run");

        private void OnThemeChanged(ThemeChangedEventArgs e) => ApplyTheme();

        private void ApplyTheme()
        {
            control.BackColor = VSColorTheme.GetThemedColor(EnvironmentColors.ToolWindowBackgroundColorKey);
            control.ForeColor = VSColorTheme.GetThemedColor(EnvironmentColors.ToolWindowTextColorKey);
        }

        /// <summary>
        /// Visual Studio calls this for each key press, before it looks for a matching keyboard shortcut.
        /// Returning true means the key has been dealt with, so Visual Studio doesn't act on it.
        /// </summary>
        protected override bool PreProcessMessage(ref Message m)
        {
            if (control.IsFileTypesTextBox(m.HWnd) && (int)m.WParam is not ((int)Keys.Tab or (int)Keys.Enter) && KeyRouter.BelongsToTextBox(m, false))
            {
                KeyRouter.SendToTextBox(m);
                return true;
            }
            if (control.GetPatternTextBox(m.HWnd) is not { } textBox) return base.PreProcessMessage(ref m);
            if (!KeyRouter.BelongsToTextBox(m, control.IsSuggesting(textBox))) return false;
            KeyRouter.SendToTextBox(m);
            return true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                VSColorTheme.ThemeChanged -= OnThemeChanged;
                search.Dispose();
                host.Dispose(); //Also disposes the control
            }
            base.Dispose(disposing);
        }
    }
}
