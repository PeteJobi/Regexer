using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using RegexerV2;
using Task = System.Threading.Tasks.Task;

namespace RegexerVsix
{
    /// <summary>The dockable Regexer window.</summary>
    [Guid("90d945d9-66e3-44cd-b022-46f8a87b8a86")]
    public sealed class RegexerToolWindow : ToolWindowPane
    {
        private const string NoMatches = "No matches found";
        private const string DocumentChanged = "The document changed during the search. Try again.";
        private static readonly TimeSpan SearchTimeout = TimeSpan.FromSeconds(10);

        private readonly RegexerControl control = new();
        private readonly WindowsFormsHost host;

        public RegexerToolWindow() : base(null)
        {
            Caption = "Regexer";
            //Visual Studio's windows are WPF, so the Windows Forms controls need a host
            host = new WindowsFormsHost { Child = control };
            Content = host;
            ApplyTheme();
            VSColorTheme.ThemeChanged += OnThemeChanged;
            control.FindNextClicked += (_, _) => Run(FindNextAsync);
            control.ReplaceAllClicked += (_, _) => Run(ReplaceAllAsync);
        }

        private void Run(Func<OpenDocument, Task<string>> action) =>
            ThreadHelper.JoinableTaskFactory.RunAsync(() => RunAsync(action)).FileAndForget("Regexer/Run");

        /// <summary>Runs one of the buttons' actions on the current document, and shows the message that it returns.</summary>
        private async Task RunAsync(Func<OpenDocument, Task<string>> action)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (control.FindPattern.Length == 0)
            {
                control.SetStatus("Type something to find first.");
                return;
            }
            control.SetBusy(true);
            control.SetStatus("Searching...");
            try
            {
                control.SetStatus(OpenDocument.GetCurrent() is { } document ? await action(document) : "Open a text document first.");
            }
            catch (RegexMatchTimeoutException)
            {
                control.SetStatus("The search took too long, so it was stopped.");
            }
            catch (Exception e) //Patterns with mistakes in them can cause many kinds
            {
                control.SetStatus(e.Message);
            }
            finally
            {
                control.SetBusy(false);
            }
        }

        private async Task<string> FindNextAsync(OpenDocument document)
        {
            if (await GetMatchesAsync(document, control.FindPattern, "") is not { } matches) return NoMatches;
            if (document.HasChanged) return DocumentChanged;
            return $"Match {document.SelectNext(matches) + 1} of {matches.Length}";
        }

        private async Task<string> ReplaceAllAsync(OpenDocument document)
        {
            if (await GetMatchesAsync(document, control.FindPattern, control.ReplacePattern) is not { } matches) return NoMatches;
            if (document.HasChanged) return DocumentChanged;
            if (!document.ReplaceAll(matches)) return "Nothing was replaced, because the document can't be edited.";
            return matches.Length == 1 ? "Replaced 1 match" : $"Replaced {matches.Length} matches";
        }

        /// <summary>Runs Regexer in the background, so that Visual Studio doesn't freeze. Returns null if there are no matches.</summary>
        private static async Task<RegexerMatchPair[]?> GetMatchesAsync(OpenDocument document, string find, string replace)
        {
            var regexer = new Regexer();
            regexer.SetRegexTimeout(SearchTimeout);
            regexer.SetFallbackLineEnding(document.LineEnding);
            var text = document.Text;
            return (await Task.Run(() => regexer.AutoRegex(text, find, replace))).Matches;
        }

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
                VSColorTheme.ThemeChanged -= OnThemeChanged;
                host.Dispose(); //Also disposes the control
            }
            base.Dispose(disposing);
        }
    }
}
