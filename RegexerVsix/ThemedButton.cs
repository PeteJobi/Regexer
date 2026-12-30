using System.Drawing;
using System.Windows.Forms;

namespace RegexerVsix
{
    /// <summary>A flat button in the window's theme colours. Windows Forms draws disabled buttons with dark text, which can't be read in the dark theme.</summary>
    internal sealed class ThemedButton : Button
    {
        public ThemedButton()
        {
            FlatStyle = FlatStyle.Flat;
            UseVisualStyleBackColor = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Enabled)
            {
                base.OnPaint(e);
                return;
            }
            var faded = GetDisabledColor(this);
            e.Graphics.Clear(BackColor);
            ControlPaint.DrawBorder(e.Graphics, ClientRectangle, faded, ButtonBorderStyle.Solid);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, faded, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        /// <summary>Gets a colour between the control's text and background.</summary>
        public static Color GetDisabledColor(Control control)
        {
            var (text, back) = (control.ForeColor, control.BackColor);
            return Color.FromArgb((text.R + back.R) / 2, (text.G + back.G) / 2, (text.B + back.B) / 2);
        }
    }
}
