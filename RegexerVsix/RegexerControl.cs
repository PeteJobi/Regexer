using System.Drawing;
using System.Windows.Forms;
using FastColoredTextBoxNS;

namespace RegexerVsix
{
    /// <summary>The contents of the Regexer window.</summary>
    internal sealed class RegexerControl : UserControl
    {
        private readonly Dictionary<FastColoredTextBox, AutocompleteMenu> suggestionMenus = [];

        public RegexerControl()
        {
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            AddPatternTextBox(layout, "Find");
            AddPatternTextBox(layout, "Replace");
            Controls.Add(layout);
        }

        /// <summary>Gets the pattern text box with the given window handle, or null if it's something else.</summary>
        public FastColoredTextBox? GetPatternTextBox(IntPtr handle) =>
            FromChildHandle(handle) is FastColoredTextBox textBox && suggestionMenus.ContainsKey(textBox) ? textBox : null;

        public bool IsSuggesting(FastColoredTextBox textBox) => suggestionMenus[textBox].Visible;

        private void AddPatternTextBox(TableLayoutPanel layout, string name)
        {
            var textBox = new FastColoredTextBox
            {
                Name = name,
                AccessibleName = name,
                Dock = DockStyle.Fill,
                Font = new Font("Consolas", 11.25F, FontStyle.Regular, GraphicsUnit.Point),
                BorderStyle = BorderStyle.FixedSingle,
                //Set here so they don't follow the window's theme colours. The pattern colours are for a light background.
                BackColor = Color.White,
                ForeColor = Color.Black,
                ShowLineNumbers = false,
                WordWrap = false
            };
            //The text box only has Ctrl+R for redo
            textBox.HotkeysMapping[Keys.Control | Keys.Y] = FCTBAction.Redo;
            textBox.HotkeysMapping[Keys.Control | Keys.Shift | Keys.Z] = FCTBAction.Redo;
            suggestionMenus.Add(textBox, CreateSuggestionMenu(textBox));

            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            layout.Controls.Add(new Label { Text = name, AutoSize = true, Margin = new Padding(3, 6, 3, 3) });
            layout.Controls.Add(textBox);
        }

        //TODO: Replace with the app's suggestions. These are only for testing the menu's keyboard handling.
        private static AutocompleteMenu CreateSuggestionMenu(FastColoredTextBox textBox)
        {
            var menu = new AutocompleteMenu(textBox) { MinFragmentLength = 1000 }; //Only shows on Ctrl+Space
            menu.Items.SetAutocompleteItems(new[] { "first", "second", "third" });
            textBox.KeyDown += (_, args) =>
            {
                if (args is not { Control: true, KeyCode: Keys.Space }) return;
                menu.Show(true);
                args.Handled = true;
            };
            return menu;
        }
    }
}
