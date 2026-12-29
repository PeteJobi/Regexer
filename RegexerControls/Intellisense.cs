using FastColoredTextBoxNS;
using RegexerShared;
using System.Collections;
using System.Windows.Forms;
using static RegexerV2.SyntaxStructure;

namespace RegexerControls
{
    /// <summary>The suggestions for a pattern text box, in the form that <see cref="AutocompleteMenu"/> needs.</summary>
    public class Intellisense: IEnumerable<AutocompleteItem>
    {
        private readonly bool _isReplace;
        private readonly FastColoredTextBox _textBox;
        private readonly AutocompleteMenu _autocompleteMenu;
        private bool _manuallyTriggered;
        private IEnumerable<string> _typedLabels = [];
        private readonly Func<IEnumerable<string>> _getTypedLabels;
        private readonly Func<List<SuggestionToken>> _getSuggestionTokens;
        private readonly Func<bool> _showOnCommand;
        private bool _shouldRefreshLabelSuggestions;

        public Intellisense(FastColoredTextBox textBox, AutocompleteMenu autocompleteMenu, bool isReplace,
            Func<IEnumerable<string>> getTypedLabels, Func<List<SuggestionToken>> getSuggestionTokens, Func<bool> showOnCommand)
        {
            _textBox = textBox;
            _isReplace = isReplace;
            _autocompleteMenu = autocompleteMenu;
            _getTypedLabels = getTypedLabels;
            _getSuggestionTokens = getSuggestionTokens;
            _showOnCommand = showOnCommand;
            textBox.KeyDown += (sender, args) =>
            {
                if (args is not { Control: true, KeyCode: Keys.Space }) return; //If CTRL+SPACE is not pressed, return
                _manuallyTriggered = true;
                _autocompleteMenu.Show(true);
                args.Handled = true;
            };
            textBox.LostFocus += (sender, args) => _shouldRefreshLabelSuggestions = true;
            _shouldRefreshLabelSuggestions = true;
            autocompleteMenu.Selecting += (sender, args) =>
            {
                var intellisenseItem = (IntellisenseItem)args.Item;
                _autocompleteMenu.Fragment.Start = intellisenseItem.TextInsertionIndex != null 
                    ? textBox.GetRange(intellisenseItem.TextInsertionIndex.Value, intellisenseItem.TextInsertionIndex.Value).Start 
                    : _textBox.Selection.Start;
                _autocompleteMenu.Fragment.End = _textBox.Selection.End;
            };
        }

        public IEnumerator<AutocompleteItem> GetEnumerator()
        {
            if (_manuallyTriggered) _manuallyTriggered = false;
            else if (_showOnCommand())
            {
                _manuallyTriggered = false;
                yield break; //If the suggestionItems are only to be shown on user command, the suggestions won't show unless the user manually triggers it (by pressing CTRL+SPACE)
            }
            var suggestionItems = PatternSuggestions.Get(_getSuggestionTokens(), _isReplace, GetTypedLabels);
            if(suggestionItems.Count == 0) yield break;

            foreach (var suggestionItem in suggestionItems)
            {
                yield return new IntellisenseItem(suggestionItem.Suggestion, suggestionItem.TextToInsert, suggestionItem.TextInsertionIndex, suggestionItem.TipTitle, suggestionItem.TipText);
            }
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        private IEnumerable<string> GetTypedLabels()
        {
            if (_shouldRefreshLabelSuggestions)
            {
                _typedLabels = _getTypedLabels();
                _shouldRefreshLabelSuggestions = false;
            }
            return _typedLabels;
        }
    }

    public class IntellisenseItem: AutocompleteItem
    {
        public int? TextInsertionIndex { get; set; }
        public IntellisenseItem(string menuText, string textToInsert) : base(textToInsert, -1, menuText){}

        public IntellisenseItem(string menuText, string textToInsert, int? textInsertionIndex, string tipTitle,
            string tipText) : base(textToInsert, -1, menuText, tipTitle, tipText)
        {
            TextInsertionIndex = textInsertionIndex;
        }

        public override CompareResult Compare(string fragmentText)
        {
            return CompareResult.Visible;
        }
    }
}
