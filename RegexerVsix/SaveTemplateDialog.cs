using System.Drawing;
using System.Windows.Forms;

namespace RegexerVsix
{
    /// <summary>Asks for the name of a template.</summary>
    internal sealed class SaveTemplateDialog : Form
    {
        private readonly TextBox nameTextBox = new() { Name = "Template name", AccessibleName = "Template name", Dock = DockStyle.Fill };

        public string TemplateName => nameTextBox.Text.Trim();

        /// <param name="canUse">Asks the user whether to overwrite the template, if there's one with that name.</param>
        public SaveTemplateDialog(string name, Func<string, bool> canUse)
        {
            Text = "Save template";
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Font;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = MaximizeBox = ShowInTaskbar = ShowIcon = false;
            ClientSize = new Size(340, 120);
            Padding = new Padding(9);

            var error = new Label { AutoSize = true, ForeColor = Color.Firebrick };
            var save = new Button { Text = "Save", AutoSize = true };
            var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
            save.Click += (_, _) =>
            {
                if (!TemplateFiles.IsValidName(TemplateName)) error.Text = TemplateName.Length == 0 ? "Type a name first." : "That name can't be used for a file.";
                else if (canUse(TemplateName)) DialogResult = DialogResult.OK;
            };
            nameTextBox.Text = name;
            nameTextBox.TextChanged += (_, _) => error.Text = "";

            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Margin = Padding.Empty };
            buttons.Controls.AddRange([cancel, save]);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1 };
            layout.Controls.Add(new Label { Text = "Template name", AutoSize = true });
            layout.Controls.Add(nameTextBox);
            layout.Controls.Add(error);
            layout.Controls.Add(buttons);
            Controls.Add(layout);
            AcceptButton = save;
            CancelButton = cancel;
        }
    }
}
