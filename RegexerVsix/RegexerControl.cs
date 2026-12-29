using System.Drawing;
using System.Windows.Forms;
using FastColoredTextBoxNS;
using RegexerControls;

namespace RegexerVsix
{
    /// <summary>The contents of the Regexer window.</summary>
    internal sealed class RegexerControl : UserControl
    {
        private readonly FastColoredTextBox findTextBox, replaceTextBox;
        private readonly PatternTextBoxes patternTextBoxes;
        private readonly Button findPreviousButton, findNextButton, replaceButton, replaceAllButton;
        private readonly CheckBox ignoreCasingCheckBox, exactWhitespaceCheckBox;
        private readonly Label statusLabel = new() { Name = "Status", AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(3, 3, 3, 6) };

        public event EventHandler? FindPatternChanged;
        /// <summary>Only for changes by the user.</summary>
        public event EventHandler? OptionsChanged;
        public event EventHandler? FindPreviousClicked;
        public event EventHandler? FindNextClicked;
        public event EventHandler? ReplaceClicked;
        public event EventHandler? ReplaceAllClicked;

        public RegexerControl()
        {
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            findTextBox = AddPatternTextBox(layout, "Find");
            replaceTextBox = AddPatternTextBox(layout, "Replace");
            patternTextBoxes = new PatternTextBoxes(findTextBox, replaceTextBox);
            findTextBox.TextChanged += (_, _) =>
            {
                patternTextBoxes.HighlightAndSuggest(findTextBox, false);
                FindPatternChanged?.Invoke(this, EventArgs.Empty);
            };
            replaceTextBox.TextChanged += (_, _) => patternTextBoxes.HighlightAndSuggest(replaceTextBox, true);

            ignoreCasingCheckBox = CreateCheckBox("Ignore casing");
            exactWhitespaceCheckBox = CreateCheckBox("Exact whitespace");
            var options = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
            options.Controls.AddRange([ignoreCasingCheckBox, exactWhitespaceCheckBox]);

            findPreviousButton = CreateButton("Find previous", () => FindPreviousClicked?.Invoke(this, EventArgs.Empty));
            findNextButton = CreateButton("Find next", () => FindNextClicked?.Invoke(this, EventArgs.Empty));
            replaceButton = CreateButton("Replace", () => ReplaceClicked?.Invoke(this, EventArgs.Empty));
            replaceAllButton = CreateButton("Replace all", () => ReplaceAllClicked?.Invoke(this, EventArgs.Empty));
            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
            buttons.Controls.AddRange([findPreviousButton, findNextButton, replaceButton, replaceAllButton]);
            for (var i = 0; i < 3; i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(options);
            layout.Controls.Add(buttons);
            layout.Controls.Add(statusLabel);
            Controls.Add(layout);
        }

        public string FindPattern => findTextBox.Text;
        public string ReplacePattern => replaceTextBox.Text;

        public bool IgnoreCasing
        {
            get => ignoreCasingCheckBox.Checked;
            set => ignoreCasingCheckBox.Checked = value;
        }

        public bool ExactWhitespace
        {
            get => exactWhitespaceCheckBox.Checked;
            set => exactWhitespaceCheckBox.Checked = value;
        }

        public void SetStatus(string text) => statusLabel.Text = text;

        /// <summary>Prevents another search from starting while one is running.</summary>
        public void SetBusy(bool isBusy) => findPreviousButton.Enabled = findNextButton.Enabled = replaceButton.Enabled = replaceAllButton.Enabled = !isBusy;

        //Flat buttons use the window's theme colours
        private static Button CreateButton(string text, Action onClick)
        {
            var button = new Button { Name = text, Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false };
            button.Click += (_, _) => onClick();
            return button;
        }

        private CheckBox CreateCheckBox(string text)
        {
            var checkBox = new CheckBox { Name = text, Text = text, AutoSize = true };
            checkBox.Click += (_, _) => OptionsChanged?.Invoke(this, EventArgs.Empty);
            return checkBox;
        }

        /// <summary>Gets the pattern text box with the given window handle, or null if it's something else.</summary>
        public FastColoredTextBox? GetPatternTextBox(IntPtr handle) =>
            FromChildHandle(handle) is FastColoredTextBox textBox && (textBox == findTextBox || textBox == replaceTextBox) ? textBox : null;

        public bool IsSuggesting(FastColoredTextBox textBox) => patternTextBoxes.IsSuggesting(textBox);

        private FastColoredTextBox AddPatternTextBox(TableLayoutPanel layout, string name)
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

            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            layout.Controls.Add(new Label { Text = name, AutoSize = true, Margin = new Padding(3, 6, 3, 3) });
            layout.Controls.Add(textBox);
            return textBox;
        }
    }
}
