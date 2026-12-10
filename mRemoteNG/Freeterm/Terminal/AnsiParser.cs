using System;
using System.Collections.Generic;
using System.Text;

namespace mRemoteNG.Freeterm.Terminal
{
    /// <summary>
    /// Reads what the server sends (UTF-8 text mixed with xterm-style escape sequences) and applies
    /// it to a <see cref="TerminalScreen"/>. Sequences it does not know are swallowed whole, so they
    /// never show up as stray characters.
    /// </summary>
    public sealed class AnsiParser
    {
        private enum State { Ground, Escape, Csi, Osc, OscEscape, Charset, SkipOne, IgnoreString, IgnoreStringEscape }

        // The DEC "special graphics" set programs use to draw boxes and lines.
        private const string LineDrawingFrom = "`afgjklmnopqrstuvwxyz{|}~";
        private const string LineDrawingTo = "◆▒°±┘┐┌└┼⎺⎻─⎼⎽├┤┴┬│≤≥π≠£·";

        private readonly TerminalScreen _screen;
        private readonly Decoder _decoder = new UTF8Encoding(false, false).GetDecoder();
        private readonly List<int> _parameters = new();
        private readonly StringBuilder _text = new();
        private State _state = State.Ground;
        private char _prefix, _intermediate;
        private int _current = -1;
        private int _charsetTarget;
        private readonly bool[] _lineDrawing = new bool[2];
        private int _shift;

        /// <summary>Answers the terminal owes the server (cursor position, identification).</summary>
        public event Action<string> Reply;

        /// <summary>Raised for the bell character.</summary>
        public event Action Bell;

        public AnsiParser(TerminalScreen screen)
        {
            _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        }

        public void Feed(byte[] data, int offset, int count)
        {
            char[] chars = new char[_decoder.GetCharCount(data, offset, count)];
            int decoded = _decoder.GetChars(data, offset, count, chars, 0);
            Feed(chars.AsSpan(0, decoded));
        }

        public void Feed(string text) => Feed(text.AsSpan());

        public void Feed(ReadOnlySpan<char> text)
        {
            foreach (char c in text) Process(c);
        }

        private void Process(char c)
        {
            switch (_state)
            {
                case State.Ground:
                    Ground(c);
                    break;
                case State.Escape:
                    Escape(c);
                    break;
                case State.Csi:
                    Csi(c);
                    break;
                case State.Charset:
                    _lineDrawing[_charsetTarget] = c == '0';
                    _state = State.Ground;
                    break;
                case State.SkipOne:
                    _state = State.Ground;
                    break;
                case State.Osc:
                    if (c == '\a') FinishOsc();
                    else if (c == '\u001b') _state = State.OscEscape;
                    else if (_text.Length < 4096) _text.Append(c);
                    break;
                case State.OscEscape:
                    FinishOsc();
                    if (c != '\\') Escape(c);
                    break;
                case State.IgnoreString:
                    if (c == '\a') _state = State.Ground;
                    else if (c == '\u001b') _state = State.IgnoreStringEscape;
                    break;
                case State.IgnoreStringEscape:
                    _state = c == '\\' ? State.Ground : State.IgnoreString;
                    break;
            }
        }

        private bool Control(char c)
        {
            switch (c)
            {
                case '\r': _screen.CarriageReturn(); return true;
                case '\n': case '\v': case '\f': _screen.LineFeed(); return true;
                case '\b': _screen.Backspace(); return true;
                case '\t': _screen.Tab(); return true;
                case '\a': Bell?.Invoke(); return true;
                case '\u000e': _shift = 1; return true;
                case '\u000f': _shift = 0; return true;
                case '\u001b': _state = State.Escape; return true;
                default: return c < ' ' || c == '\u007f';
            }
        }

        private void Ground(char c)
        {
            if (Control(c)) return;
            if (char.IsSurrogate(c))
            {
                // Characters outside the basic plane take one cell here; show a placeholder for the pair.
                if (char.IsHighSurrogate(c)) _screen.Put('�');
                return;
            }

            if (char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.Format) return;
            if (_lineDrawing[_shift])
            {
                int index = LineDrawingFrom.IndexOf(c);
                if (index >= 0) c = LineDrawingTo[index];
            }

            _screen.Put(c);
        }

        private void Escape(char c)
        {
            _state = State.Ground;
            switch (c)
            {
                case '[':
                    _parameters.Clear();
                    _current = -1;
                    _prefix = _intermediate = '\0';
                    _state = State.Csi;
                    break;
                case ']':
                    _text.Clear();
                    _state = State.Osc;
                    break;
                case 'P': case 'X': case '^': case '_':
                    _state = State.IgnoreString;
                    break;
                case '(': case ')':
                    _charsetTarget = c == '(' ? 0 : 1;
                    _state = State.Charset;
                    break;
                case '*': case '+': case '#': case '%': case ' ':
                    _state = State.SkipOne;   // one more byte follows and none of these change what is drawn
                    break;
                case '7': _screen.SaveCursor(); break;
                case '8': _screen.RestoreCursor(); break;
                case 'D': _screen.LineFeed(); break;
                case 'E': _screen.CarriageReturn(); _screen.LineFeed(); break;
                case 'M': _screen.ReverseIndex(); break;
                case 'c':
                    _screen.Reset();
                    _lineDrawing[0] = _lineDrawing[1] = false;
                    _shift = 0;
                    break;
                case '\u001b': _state = State.Escape; break;
                // '=' and '>' (keypad modes) and anything else: nothing to do.
            }
        }

        private void Csi(char c)
        {
            if (c is >= '0' and <= '9')
            {
                _current = Math.Min((_current < 0 ? 0 : _current) * 10 + (c - '0'), 99999);
                return;
            }

            if (c is ';' or ':')
            {
                _parameters.Add(_current);
                _current = -1;
                return;
            }

            if (c is '?' or '>' or '<' or '=')
            {
                _prefix = c;
                return;
            }

            if (c is >= ' ' and <= '/')
            {
                _intermediate = c;
                return;
            }

            if (c < ' ')
            {
                Control(c);   // control characters act even in the middle of a sequence
                return;
            }

            _parameters.Add(_current);
            _state = State.Ground;
            Execute(c);
        }

        private int Arg(int index, int fallback) =>
            index < _parameters.Count && _parameters[index] > 0 ? _parameters[index] : fallback;

        private void Execute(char final)
        {
            if (_prefix == '?')
            {
                if (final is 'h' or 'l') foreach (int mode in _parameters) PrivateMode(mode, final == 'h');
                return;
            }

            if (_prefix == '>')
            {
                if (final == 'c') Reply?.Invoke("\u001b[>0;10;1c");
                return;
            }

            if (_prefix != '\0' || _intermediate != '\0') return;

            switch (final)
            {
                case 'A': _screen.MoveBy(0, -Arg(0, 1)); break;
                case 'B': case 'e': _screen.MoveBy(0, Arg(0, 1)); break;
                case 'C': case 'a': _screen.MoveBy(Arg(0, 1), 0); break;
                case 'D': _screen.MoveBy(-Arg(0, 1), 0); break;
                case 'E': _screen.MoveBy(0, Arg(0, 1)); _screen.CarriageReturn(); break;
                case 'F': _screen.MoveBy(0, -Arg(0, 1)); _screen.CarriageReturn(); break;
                case 'G': case '`': _screen.MoveTo(Arg(0, 1) - 1, _screen.CursorY); break;
                case 'd': _screen.MoveTo(_screen.CursorX, Arg(0, 1) - 1); break;
                case 'H': case 'f': _screen.MoveTo(Arg(1, 1) - 1, Arg(0, 1) - 1); break;
                case 'J': _screen.EraseInDisplay(Arg(0, 0)); break;
                case 'K': _screen.EraseInLine(Arg(0, 0)); break;
                case 'L': _screen.InsertLines(Arg(0, 1)); break;
                case 'M': _screen.DeleteLines(Arg(0, 1)); break;
                case '@': _screen.InsertChars(Arg(0, 1)); break;
                case 'P': _screen.DeleteChars(Arg(0, 1)); break;
                case 'X': _screen.EraseChars(Arg(0, 1)); break;
                case 'S': _screen.ScrollUp(Arg(0, 1)); break;
                case 'T': _screen.ScrollDown(Arg(0, 1)); break;
                case 'r': _screen.SetScrollRegion(Arg(0, 1) - 1, Arg(1, _screen.Rows) - 1); break;
                case 's': _screen.SaveCursor(); break;
                case 'u': _screen.RestoreCursor(); break;
                case 'm': Sgr(); break;
                case 'h': case 'l':
                    foreach (int mode in _parameters) if (mode == 4) _screen.InsertMode = final == 'h';
                    break;
                case 'n':
                    if (Arg(0, 0) == 6) Reply?.Invoke($"\u001b[{_screen.CursorY + 1};{_screen.CursorX + 1}R");
                    else if (Arg(0, 0) == 5) Reply?.Invoke("\u001b[0n");
                    break;
                case 'c':
                    Reply?.Invoke("\u001b[?1;2c");
                    break;
            }
        }

        private void PrivateMode(int mode, bool on)
        {
            switch (mode)
            {
                case 1: _screen.ApplicationCursorKeys = on; break;
                case 7: _screen.AutoWrap = on; break;
                case 25: _screen.CursorVisible = on; break;
                case 47: case 1047: _screen.SetAlternate(on); break;
                case 1048:
                    if (on) _screen.SaveCursor();
                    else _screen.RestoreCursor();
                    break;
                case 1049:
                    if (on)
                    {
                        _screen.SaveCursor();
                        _screen.SetAlternate(true);
                        _screen.EraseInDisplay(2);
                    }
                    else
                    {
                        _screen.SetAlternate(false);
                        _screen.RestoreCursor();
                    }

                    break;
                case 2004: _screen.BracketedPaste = on; break;
            }
        }

        private void Sgr()
        {
            for (int i = 0; i < _parameters.Count; i++)
            {
                int code = Math.Max(0, _parameters[i]);
                switch (code)
                {
                    case 0:
                        _screen.Foreground = _screen.Background = TerminalColors.Default;
                        _screen.Flags = CellFlags.None;
                        break;
                    case 1: _screen.Flags |= CellFlags.Bold; break;
                    case 2: _screen.Flags |= CellFlags.Dim; break;
                    case 3: _screen.Flags |= CellFlags.Italic; break;
                    case 4: _screen.Flags |= CellFlags.Underline; break;
                    case 7: _screen.Flags |= CellFlags.Inverse; break;
                    case 21: case 22: _screen.Flags &= ~(CellFlags.Bold | CellFlags.Dim); break;
                    case 23: _screen.Flags &= ~CellFlags.Italic; break;
                    case 24: _screen.Flags &= ~CellFlags.Underline; break;
                    case 27: _screen.Flags &= ~CellFlags.Inverse; break;
                    case >= 30 and <= 37: _screen.Foreground = code - 30; break;
                    case 39: _screen.Foreground = TerminalColors.Default; break;
                    case >= 40 and <= 47: _screen.Background = code - 40; break;
                    case 49: _screen.Background = TerminalColors.Default; break;
                    case >= 90 and <= 97: _screen.Foreground = code - 90 + 8; break;
                    case >= 100 and <= 107: _screen.Background = code - 100 + 8; break;
                    case 38: case 48:
                        int color = ExtendedColor(ref i);
                        if (color == int.MinValue) break;
                        if (code == 38) _screen.Foreground = color;
                        else _screen.Background = color;
                        break;
                }
            }
        }

        // 38;5;n is a palette colour, 38;2;r;g;b a direct one.
        private int ExtendedColor(ref int i)
        {
            int kind = i + 1 < _parameters.Count ? _parameters[i + 1] : -1;
            if (kind == 5 && i + 2 < _parameters.Count)
            {
                int index = Math.Clamp(_parameters[i + 2], 0, 255);
                i += 2;
                return index;
            }

            if (kind == 2 && i + 4 < _parameters.Count)
            {
                int color = TerminalColors.Rgb(Math.Max(0, _parameters[i + 2]), Math.Max(0, _parameters[i + 3]), Math.Max(0, _parameters[i + 4]));
                i += 4;
                return color;
            }

            i = _parameters.Count;
            return int.MinValue;
        }

        private void FinishOsc()
        {
            _state = State.Ground;
            string text = _text.ToString();
            int separator = text.IndexOf(';');
            if (separator > 0 && text[..separator] is "0" or "2") _screen.Title = text[(separator + 1)..];
        }
    }
}
