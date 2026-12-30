using System.Drawing;
using System.Windows.Forms;
using FastColoredTextBoxNS;
using RegexerControls;

namespace RegexerVsix
{
    internal enum SearchScope { Document, Selection, Project, Solution, FileFolder, ChosenFolder }

    /// <summary>The contents of the Regexer window.</summary>
    internal sealed class RegexerControl : UserControl
    {
        private readonly FastColoredTextBox findTextBox, replaceTextBox;
        private readonly PatternTextBoxes patternTextBoxes;
        private readonly Button findPreviousButton, findNextButton, replaceButton, replaceAllButton;
        private readonly ComboBox templateList = new()
        {
            Name = "Templates", AccessibleName = "Templates", DropDownStyle = ComboBoxStyle.DropDownList, Anchor = AnchorStyles.Left | AnchorStyles.Right
        };
        private readonly Button saveTemplateButton, deleteTemplateButton, templatesFolderButton;
        private readonly ComboBox scopeList = new() { Name = "Scope", AccessibleName = "Scope", DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
        private readonly Button useSelectionButton, stopButton;
        private readonly Label scopeNameLabel = new() { Name = "Scope name", AutoSize = false, AutoEllipsis = true, Dock = DockStyle.Fill, Height = 18, Visible = false, Margin = new Padding(3, 3, 3, 0) };
        private readonly TextBox fileTypesTextBox = new() { Name = "File types", AccessibleName = "File types", Width = 120 };
        private readonly CheckBox includeSubfoldersCheckBox, keepFilesOpenCheckBox;
        private readonly ToolTip toolTip = new();
        private readonly CheckBox ignoreCasingCheckBox, exactWhitespaceCheckBox;
        private readonly Label statusLabel = new() { Name = "Status", AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(3, 3, 3, 6) };

        public event EventHandler? FindPatternChanged;
        /// <summary>Only for changes by the user.</summary>
        public event EventHandler? OptionsChanged;
        /// <summary>Only for changes by the user.</summary>
        public event EventHandler? ScopeChanged;
        public event EventHandler? UseSelectionClicked;
        public event EventHandler? StopClicked;
        public event EventHandler? TemplateListOpening;
        /// <summary>Only for changes by the user.</summary>
        public event EventHandler? TemplateChosen;
        public event EventHandler? SaveTemplateClicked;
        public event EventHandler? DeleteTemplateClicked;
        public event EventHandler? TemplatesFolderClicked;
        public event EventHandler? FindPreviousClicked;
        public event EventHandler? FindNextClicked;
        public event EventHandler? ReplaceClicked;
        public event EventHandler? ReplaceAllClicked;

        public RegexerControl()
        {
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 12 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            templateList.DropDown += (_, _) => TemplateListOpening?.Invoke(this, EventArgs.Empty);
            templateList.SelectionChangeCommitted += (_, _) => TemplateChosen?.Invoke(this, EventArgs.Empty);
            templateList.SelectedIndexChanged += (_, _) => UpdateDeleteButton();
            saveTemplateButton = CreateButton("Save...", () => SaveTemplateClicked?.Invoke(this, EventArgs.Empty));
            deleteTemplateButton = CreateButton("Delete", () => DeleteTemplateClicked?.Invoke(this, EventArgs.Empty));
            templatesFolderButton = CreateButton("Folder...", () => TemplatesFolderClicked?.Invoke(this, EventArgs.Empty));
            var templates = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = Padding.Empty };
            templates.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (var i = 0; i < 3; i++) templates.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            templates.Controls.Add(templateList);
            templates.Controls.Add(saveTemplateButton);
            templates.Controls.Add(deleteTemplateButton);
            templates.Controls.Add(templatesFolderButton);
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(new Label { Text = "Templates", AutoSize = true, Margin = new Padding(3, 6, 3, 0) });
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(templates);
            UpdateDeleteButton();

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

            scopeList.Items.AddRange(["Current document", "Current selection", "Current project", "Entire solution", "Current file's folder", "Choose folder..."]); //In the same order as SearchScope
            scopeList.SelectedIndex = 0;
            useSelectionButton = CreateButton("Use selection", () => UseSelectionClicked?.Invoke(this, EventArgs.Empty));
            useSelectionButton.Visible = false;
            toolTip.SetToolTip(useSelectionButton, "Search the text that's selected now instead");
            scopeList.SelectionChangeCommitted += (_, _) => ScopeChanged?.Invoke(this, EventArgs.Empty);
            var scope = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
            scope.Controls.AddRange([new Label { Text = "Search in", AutoSize = true, Margin = new Padding(3, 7, 3, 0) }, scopeList, useSelectionButton]);

            includeSubfoldersCheckBox = CreateCheckBox("Include subfolders");
            keepFilesOpenCheckBox = CreateCheckBox("Keep changed files open");
            toolTip.SetToolTip(keepFilesOpenCheckBox, "Replace all opens the files it changes and leaves them unsaved, so you can check or undo the changes. Otherwise, files that aren't open are saved straight away.");
            toolTip.SetToolTip(fileTypesTextBox, "Such as *.cs;*.txt. Leave it empty for all files.");
            fileTypesTextBox.TextChanged += (_, _) => OptionsChanged?.Invoke(this, EventArgs.Empty);
            fileTypesTextBox.KeyDown += (_, e) =>
            {
                if (e.KeyData != (Keys.Control | Keys.A)) return;
                fileTypesTextBox.SelectAll();
                e.SuppressKeyPress = true;
            };
            var fileOptions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty, Visible = false };
            fileOptions.Controls.AddRange([new Label { Text = "File types", AutoSize = true, Margin = new Padding(3, 6, 3, 0) }, fileTypesTextBox, includeSubfoldersCheckBox, keepFilesOpenCheckBox]);
            scopeList.SelectedIndexChanged += (_, _) =>
            {
                useSelectionButton.Visible = Scope == SearchScope.Selection;
                scopeNameLabel.Visible = fileOptions.Visible = Scope >= SearchScope.Project;
                includeSubfoldersCheckBox.Visible = Scope >= SearchScope.FileFolder;
            };

            findPreviousButton = CreateButton("Find previous", () => FindPreviousClicked?.Invoke(this, EventArgs.Empty));
            findNextButton = CreateButton("Find next", () => FindNextClicked?.Invoke(this, EventArgs.Empty));
            replaceButton = CreateButton("Replace", () => ReplaceClicked?.Invoke(this, EventArgs.Empty));
            replaceAllButton = CreateButton("Replace all", () => ReplaceAllClicked?.Invoke(this, EventArgs.Empty));
            stopButton = CreateButton("Stop", () => StopClicked?.Invoke(this, EventArgs.Empty));
            stopButton.Visible = false;
            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
            buttons.Controls.AddRange([findPreviousButton, findNextButton, replaceButton, replaceAllButton, stopButton]);
            for (var i = 0; i < 6; i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(scope);
            //The table moves controls that are hidden at first, unless they have a row number
            layout.Controls.Add(scopeNameLabel, 0, 7);
            layout.Controls.Add(fileOptions, 0, 8);
            layout.Controls.Add(options);
            layout.Controls.Add(buttons);
            layout.Controls.Add(statusLabel);
            Controls.Add(layout);
        }

        public string FindPattern => findTextBox.Text;
        public string ReplacePattern => replaceTextBox.Text;

        /// <summary>Fills in both boxes. The user can undo it in each box.</summary>
        public void SetPatterns(string find, string replace)
        {
            replaceTextBox.Text = replace;
            findTextBox.Text = find;
        }

        /// <summary>Fills in the Find box. The user can undo it.</summary>
        public void SetFindPattern(string find)
        {
            if (findTextBox.Text != find) findTextBox.Text = find;
            findTextBox.GoEnd();
        }

        public void FocusFindBox() => findTextBox.Focus();

        /// <summary>The name of the chosen template, or null if there isn't one.</summary>
        public string? TemplateName
        {
            get => templateList.SelectedItem as string;
            set => templateList.SelectedItem = value;
        }

        /// <summary>Fills the template list, and keeps the current one if it's still there.</summary>
        public void SetTemplates(string[] names, string folder)
        {
            var current = TemplateName;
            templateList.BeginUpdate();
            templateList.Items.Clear();
            templateList.Items.AddRange(names);
            TemplateName = current;
            templateList.EndUpdate();
            UpdateDeleteButton();
            toolTip.SetToolTip(templatesFolderButton, "Change the templates folder. It's now " + folder);
        }

        private void UpdateDeleteButton() => deleteTemplateButton.Enabled = TemplateName != null;

        public SearchScope Scope
        {
            get => (SearchScope)scopeList.SelectedIndex;
            set => scopeList.SelectedIndex = (int)value;
        }

        /// <summary>Shows which project or folder is being searched.</summary>
        public void SetScopeName(string name)
        {
            scopeNameLabel.Text = name;
            toolTip.SetToolTip(scopeNameLabel, name);
        }

        public string FileTypes
        {
            get => fileTypesTextBox.Text;
            set => fileTypesTextBox.Text = value;
        }

        public bool IncludeSubfolders
        {
            get => includeSubfoldersCheckBox.Checked;
            set => includeSubfoldersCheckBox.Checked = value;
        }

        public bool KeepFilesOpen
        {
            get => keepFilesOpenCheckBox.Checked;
            set => keepFilesOpenCheckBox.Checked = value;
        }

        public void ShowStopButton(bool isVisible) => stopButton.Visible = isVisible;

        public bool IsFileTypesTextBox(IntPtr handle) => fileTypesTextBox.IsHandleCreated && fileTypesTextBox.Handle == handle;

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
        public void SetBusy(bool isBusy) =>
            scopeList.Enabled = fileTypesTextBox.Enabled = includeSubfoldersCheckBox.Enabled = keepFilesOpenCheckBox.Enabled = useSelectionButton.Enabled = findPreviousButton.Enabled = findNextButton.Enabled = replaceButton.Enabled = replaceAllButton.Enabled = !isBusy;

        private static Button CreateButton(string text, Action onClick)
        {
            var button = new ThemedButton { Name = text, Text = text, AutoSize = true };
            button.Click += (_, _) => onClick();
            return button;
        }

        private CheckBox CreateCheckBox(string text)
        {
            var checkBox = new ThemedCheckBox { Name = text, Text = text, AutoSize = true };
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
