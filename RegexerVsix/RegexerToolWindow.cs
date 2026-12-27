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

        public RegexerToolWindow() : base(null)
        {
            Caption = "Regexer";
            //Visual Studio's windows are WPF, so the Windows Forms controls need a host
            host = new WindowsFormsHost { Child = control };
            Content = host;
            ApplyTheme();
            VSColorTheme.ThemeChanged += OnThemeChanged;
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
