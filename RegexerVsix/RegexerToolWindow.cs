using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace RegexerVsix
{
    /// <summary>The dockable Regexer window.</summary>
    [Guid("90d945d9-66e3-44cd-b022-46f8a87b8a86")]
    public sealed class RegexerToolWindow : ToolWindowPane
    {
        private readonly RegexerControl control = new();
        private readonly WindowsFormsHost host;
        private readonly LiveSearch search;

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
            search = new LiveSearch(() => (control.FindPattern, control.IgnoreCasing, control.ExactWhitespace), control.SetStatus);
            control.OptionsChanged += (_, _) =>
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                Settings.Set(nameof(control.IgnoreCasing), control.IgnoreCasing);
                Settings.Set(nameof(control.ExactWhitespace), control.ExactWhitespace);
                search.SearchSoon();
            };
            control.ScopeChanged += (_, _) =>
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                if (control.Scope == SearchScope.Selection) search.UseSelection();
                else search.UseDocument();
            };
            control.UseSelectionClicked += (_, _) =>
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                search.UseSelection();
            };
            control.FindPatternChanged += (_, _) => search.SearchSoon();
            control.FindPreviousClicked += (_, _) => Run(() => search.SelectAsync(false));
            control.FindNextClicked += (_, _) => Run(() => search.SelectAsync(true));
            control.ReplaceClicked += (_, _) => Run(() => search.ReplaceAsync(control.ReplacePattern));
            control.ReplaceAllClicked += (_, _) => Run(() => search.ReplaceAllAsync(control.ReplacePattern));
            _ = new Templates(control); //The control's events keep it alive
            //The document is only highlighted while this window is showing
            host.IsVisibleChanged += (_, _) =>
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                if (host.IsVisible) search.Start();
                else search.Stop();
            };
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
