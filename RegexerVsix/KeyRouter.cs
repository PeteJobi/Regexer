using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RegexerVsix
{
    /// <summary>
    /// Decides which key presses go to the pattern text boxes and which are left for Visual Studio. Without this,
    /// Visual Studio would treat keys such as Delete and Ctrl+Z as its own shortcuts.
    /// </summary>
    internal static class KeyRouter
    {
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_CHAR = 0x0102;
        private const int VK_RMENU = 0xA5; //Right Alt (AltGr)

        public static bool BelongsToTextBox(Message message, bool isSuggesting) => message.Msg switch
        {
            WM_KEYDOWN => BelongsToTextBox((Keys)(int)message.WParam | Control.ModifierKeys, isSuggesting, GetKeyState(VK_RMENU) < 0),
            WM_CHAR => true, //Only follows a key press that was sent to the text box
            _ => false
        };

        public static bool BelongsToTextBox(Keys keyData, bool isSuggesting, bool isAltGr)
        {
            var key = keyData & Keys.KeyCode;
            var modifiers = keyData & Keys.Modifiers;

            //Many keyboard layouts type [, ], { and } with AltGr, which Windows reports as Ctrl+Alt
            if (isAltGr && modifiers.HasFlag(Keys.Control | Keys.Alt)) return true;
            if (modifiers.HasFlag(Keys.Alt)) return false;
            if (modifiers.HasFlag(Keys.Control))
                return key switch
                {
                    Keys.Space => true,
                    Keys.A or Keys.C or Keys.X or Keys.V or Keys.Z or Keys.Y => true,
                    Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End => true,
                    Keys.Back or Keys.Delete or Keys.Insert => true,
                    Keys.ControlKey or Keys.ShiftKey => true,
                    _ => false //Such as Ctrl+S and Ctrl+Tab
                };
            if (key == Keys.Escape) return isSuggesting; //Otherwise, Escape returns to the document as it does in other windows
            return key is < Keys.F1 or > Keys.F24;
        }

        public static void SendToTextBox(Message message)
        {
            var msg = new MSG { hwnd = message.HWnd, message = message.Msg, wParam = message.WParam, lParam = message.LParam };
            TranslateMessage(ref msg); //Makes the WM_CHAR message for keys that type something
            DispatchMessage(ref msg);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MSG
        {
            public IntPtr hwnd;
            public int message;
            public IntPtr wParam;
            public IntPtr lParam;
            public int time;
            public int x;
            public int y;
        }

        [DllImport("user32.dll")]
        private static extern short GetKeyState(int key);

        [DllImport("user32.dll")]
        private static extern bool TranslateMessage(ref MSG message);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr DispatchMessage(ref MSG message);
    }
}
