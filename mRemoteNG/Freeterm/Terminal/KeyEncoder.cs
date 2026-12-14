using System.Windows.Forms;

namespace mRemoteNG.Freeterm.Terminal
{
    /// <summary>Turns the keys that are not plain characters into what an xterm sends for them.</summary>
    public static class KeyEncoder
    {
        /// <summary>The bytes for a key, or null when the key is an ordinary character (or nothing to send).</summary>
        public static string Encode(Keys keyData, bool applicationCursorKeys)
        {
            Keys key = keyData & Keys.KeyCode;
            bool control = (keyData & Keys.Control) != 0, shift = (keyData & Keys.Shift) != 0, alt = (keyData & Keys.Alt) != 0;
            // xterm's modifier number: 2 shift, 3 alt, 5 control, and their sums.
            int modifier = 1 + (shift ? 1 : 0) + (alt ? 2 : 0) + (control ? 4 : 0);

            // Control and a letter is the control character of that letter (Ctrl+C is 3, Ctrl+O is 15…).
            // Control with Alt is AltGr on many keyboards and writes a character instead.
            if (control && !alt && key >= Keys.A && key <= Keys.Z) return ((char)(key - Keys.A + 1)).ToString();

            switch (key)
            {
                case Keys.Enter: return alt ? "\u001b\r" : "\r";
                case Keys.Back: return alt ? "\u001b\u007f" : control ? "\b" : "\u007f";
                case Keys.Tab: return shift ? "\u001b[Z" : "\t";
                case Keys.Escape: return "\u001b";
                case Keys.Space when control: return "\0";
                case Keys.Up: return Cursor('A', modifier, applicationCursorKeys);
                case Keys.Down: return Cursor('B', modifier, applicationCursorKeys);
                case Keys.Right: return Cursor('C', modifier, applicationCursorKeys);
                case Keys.Left: return Cursor('D', modifier, applicationCursorKeys);
                case Keys.Home: return Cursor('H', modifier, applicationCursorKeys);
                case Keys.End: return Cursor('F', modifier, applicationCursorKeys);
                case Keys.Insert: return Tilde(2, modifier);
                case Keys.Delete: return Tilde(3, modifier);
                case Keys.PageUp: return Tilde(5, modifier);
                case Keys.PageDown: return Tilde(6, modifier);
                case Keys.F1: return modifier == 1 ? "\u001bOP" : $"\u001b[1;{modifier}P";
                case Keys.F2: return modifier == 1 ? "\u001bOQ" : $"\u001b[1;{modifier}Q";
                case Keys.F3: return modifier == 1 ? "\u001bOR" : $"\u001b[1;{modifier}R";
                case Keys.F4: return modifier == 1 ? "\u001bOS" : $"\u001b[1;{modifier}S";
                case Keys.F5: return Tilde(15, modifier);
                case Keys.F6: return Tilde(17, modifier);
                case Keys.F7: return Tilde(18, modifier);
                case Keys.F8: return Tilde(19, modifier);
                case Keys.F9: return Tilde(20, modifier);
                case Keys.F10: return Tilde(21, modifier);
                case Keys.F11: return Tilde(23, modifier);
                case Keys.F12: return Tilde(24, modifier);
                default: return null;
            }
        }

        /// <summary>
        /// Whether a key pressed in the terminal is one of Freeterm's own shortcuts: changing tab
        /// or session, full screen and whatever uses Alt (the menus, Alt+F4). Every other key is
        /// for the program running in the terminal, even when a menu has the same shortcut.
        /// </summary>
        public static bool IsFreetermShortcut(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if ((keyData & Keys.Alt) != 0) return true;
            if (key == Keys.F11) return true;
            if ((keyData & Keys.Control) == 0) return false;
            return key is Keys.Tab or Keys.PageUp or Keys.PageDown || (key >= Keys.D1 && key <= Keys.D9);
        }

        private static string Cursor(char letter, int modifier, bool application) =>
            modifier != 1 ? $"\u001b[1;{modifier}{letter}" : application ? $"\u001bO{letter}" : $"\u001b[{letter}";

        private static string Tilde(int number, int modifier) =>
            modifier == 1 ? $"\u001b[{number}~" : $"\u001b[{number};{modifier}~";
    }
}
