using System.Drawing;
using System.Windows.Forms;

namespace RegexerVsix
{
    /// <summary>A check box whose text can also be read in the dark theme when it's disabled. See <see cref="ThemedButton"/>.</summary>
    internal sealed class ThemedCheckBox : CheckBox
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Enabled) return;
            //Draws over the text, but keeps the box
            var boxWidth = CheckBoxRenderer.GetGlyphSize(e.Graphics, System.Windows.Forms.VisualStyles.CheckBoxState.UncheckedDisabled).Width;
            using (var background = new SolidBrush(BackColor)) e.Graphics.FillRectangle(background, boxWidth + 1, 0, Width, Height);
            //Where the text is when it's enabled
            var area = new Rectangle(boxWidth + 3, 0, Width - boxWidth - 3, Height - 2);
            TextRenderer.DrawText(e.Graphics, Text, Font, area, ThemedButton.GetDisabledColor(this), TextFormatFlags.VerticalCenter);
        }
    }
}
