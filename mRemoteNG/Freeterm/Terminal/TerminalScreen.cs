using System;
using System.Collections.Generic;
using System.Text;

namespace mRemoteNG.Freeterm.Terminal
{
    [Flags]
    public enum CellFlags : byte { None = 0, Bold = 1, Underline = 2, Inverse = 4, Dim = 8, Italic = 16 }

    /// <summary>
    /// One character position. Colours are -1 for the terminal's default, 0–255 for the xterm
    /// palette, or <see cref="TerminalColors.Rgb"/> for a direct colour.
    /// </summary>
    public struct TerminalCell
    {
        public char Char;
        public int Foreground;
        public int Background;
        public CellFlags Flags;

        public static TerminalCell Blank(int background = -1) => new() { Char = ' ', Foreground = -1, Background = background, Flags = CellFlags.None };
    }

    public static class TerminalColors
    {
        public const int Default = -1;
        private const int RgbFlag = 0x1000000;

        public static int Rgb(int r, int g, int b) => RgbFlag | ((r & 255) << 16) | ((g & 255) << 8) | (b & 255);
        public static bool IsRgb(int color) => color >= RgbFlag;

        /// <summary>The red, green and blue of a palette index (0–255) or of a direct colour.</summary>
        public static (int R, int G, int B) ToRgb(int color)
        {
            if (IsRgb(color)) return ((color >> 16) & 255, (color >> 8) & 255, color & 255);
            if (color < 16)
            {
                (int, int, int)[] basic =
                {
                    (0, 0, 0), (205, 49, 49), (13, 188, 121), (229, 229, 16), (59, 142, 234), (188, 63, 188), (17, 168, 205), (229, 229, 229),
                    (102, 102, 102), (241, 76, 76), (35, 209, 139), (245, 245, 67), (95, 170, 255), (214, 112, 214), (41, 184, 219), (255, 255, 255),
                };
                return basic[Math.Clamp(color, 0, 15)];
            }

            if (color < 232)
            {
                int index = color - 16;
                int[] steps = { 0, 95, 135, 175, 215, 255 };
                return (steps[index / 36], steps[index / 6 % 6], steps[index % 6]);
            }

            int grey = 8 + (Math.Clamp(color, 232, 255) - 232) * 10;
            return (grey, grey, grey);
        }
    }

    /// <summary>
    /// The terminal's memory: a grid of cells, the cursor, the scrolling region, the alternate
    /// screen full-screen programs use, and the lines that scrolled off the top. It knows nothing
    /// about escape sequences (see <see cref="AnsiParser"/>) nor about drawing.
    /// </summary>
    public sealed class TerminalScreen
    {
        public const int MaxHistory = 5000;

        private TerminalCell[][] _lines;
        private TerminalCell[][] _savedPrimary;
        private readonly List<TerminalCell[]> _history = new();
        private int _scrollTop, _scrollBottom;
        private int _savedX, _savedY;
        private bool _wrapPending;
        // Lines whose text continues on the next line because it reached the right edge. Kept
        // apart from the cells and forgotten with the line itself.
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<TerminalCell[], object> _wrapped = new();
        private static readonly object WrappedMark = new();

        public int Columns { get; private set; }
        public int Rows { get; private set; }
        public int CursorX { get; private set; }
        public int CursorY { get; private set; }
        public bool CursorVisible { get; set; } = true;
        public bool AutoWrap { get; set; } = true;
        public bool InsertMode { get; set; }
        public bool ApplicationCursorKeys { get; set; }
        public bool BracketedPaste { get; set; }
        public bool AlternateActive { get; private set; }
        public string Title { get; set; } = string.Empty;

        /// <summary>The colours and attributes new characters are written with.</summary>
        public int Foreground { get; set; } = TerminalColors.Default;
        public int Background { get; set; } = TerminalColors.Default;
        public CellFlags Flags { get; set; }

        /// <summary>Lines that scrolled off the top of the main screen, oldest first.</summary>
        public int HistoryCount => _history.Count;

        public TerminalScreen(int columns, int rows)
        {
            Columns = Math.Max(2, columns);
            Rows = Math.Max(1, rows);
            _lines = NewGrid(Columns, Rows);
            _scrollBottom = Rows - 1;
        }

        private static TerminalCell[] NewLine(int columns, int background = -1)
        {
            TerminalCell[] line = new TerminalCell[columns];
            Array.Fill(line, TerminalCell.Blank(background));
            return line;
        }

        private static TerminalCell[][] NewGrid(int columns, int rows)
        {
            TerminalCell[][] grid = new TerminalCell[rows][];
            for (int y = 0; y < rows; y++) grid[y] = NewLine(columns);
            return grid;
        }

        /// <summary>A screen line (0 is the top).</summary>
        public TerminalCell[] Line(int row) => _lines[row];

        /// <summary>A line of the history (0 is the oldest).</summary>
        public TerminalCell[] HistoryLine(int index) => _history[index];

        /// <summary>The line shown at a row when the view is scrolled back by <paramref name="scrollBack"/> lines.</summary>
        public TerminalCell[] ViewLine(int row, int scrollBack)
        {
            int index = _history.Count - scrollBack + row;
            if (index < 0) return null;
            return index < _history.Count ? _history[index] : _lines[index - _history.Count];
        }

        public static string TextOf(TerminalCell[] line, bool trim = true)
        {
            if (line == null) return string.Empty;
            StringBuilder text = new(line.Length);
            foreach (TerminalCell cell in line) text.Append(cell.Char == '\0' ? ' ' : cell.Char);
            return trim ? text.ToString().TrimEnd() : text.ToString();
        }

        public string LineText(int row) => TextOf(_lines[row]);

        private bool IsWrapped(TerminalCell[] line) => _wrapped.TryGetValue(line, out _);

        private void SetWrapped(TerminalCell[] line, bool wrapped)
        {
            if (wrapped) _wrapped.AddOrUpdate(line, WrappedMark);
            else _wrapped.Remove(line);
        }

        #region Writing

        public void Put(char c)
        {
            if (_wrapPending && AutoWrap)
            {
                SetWrapped(_lines[CursorY], true);
                CursorX = 0;
                LineFeed();
            }

            _wrapPending = false;
            TerminalCell[] line = _lines[CursorY];
            if (InsertMode) ShiftRight(line, CursorX, 1);
            line[CursorX] = new TerminalCell { Char = c, Foreground = Foreground, Background = Background, Flags = Flags };
            if (CursorX < Columns - 1) CursorX++;
            else _wrapPending = true;
        }

        public void CarriageReturn()
        {
            CursorX = 0;
            _wrapPending = false;
        }

        public void Backspace()
        {
            if (CursorX > 0) CursorX--;
            _wrapPending = false;
        }

        public void Tab()
        {
            CursorX = Math.Min(Columns - 1, (CursorX / 8 + 1) * 8);
            _wrapPending = false;
        }

        /// <summary>Moves down one line, scrolling the region when the cursor is on its last line.</summary>
        public void LineFeed()
        {
            _wrapPending = false;
            if (CursorY == _scrollBottom) ScrollUp(1);
            else if (CursorY < Rows - 1) CursorY++;
        }

        public void ReverseIndex()
        {
            _wrapPending = false;
            if (CursorY == _scrollTop) ScrollDown(1);
            else if (CursorY > 0) CursorY--;
        }

        public void MoveTo(int x, int y)
        {
            CursorX = Math.Clamp(x, 0, Columns - 1);
            CursorY = Math.Clamp(y, 0, Rows - 1);
            _wrapPending = false;
        }

        public void MoveBy(int dx, int dy)
        {
            // Relative moves stop at the scrolling region when they start inside it.
            int top = CursorY >= _scrollTop ? _scrollTop : 0, bottom = CursorY <= _scrollBottom ? _scrollBottom : Rows - 1;
            CursorX = Math.Clamp(CursorX + dx, 0, Columns - 1);
            CursorY = Math.Clamp(CursorY + dy, top, bottom);
            _wrapPending = false;
        }

        public void SaveCursor()
        {
            _savedX = CursorX;
            _savedY = CursorY;
        }

        public void RestoreCursor() => MoveTo(_savedX, _savedY);

        #endregion

        #region Scrolling and editing

        public void SetScrollRegion(int top, int bottom)
        {
            top = Math.Clamp(top, 0, Rows - 1);
            bottom = Math.Clamp(bottom, 0, Rows - 1);
            if (top >= bottom)
            {
                top = 0;
                bottom = Rows - 1;
            }

            _scrollTop = top;
            _scrollBottom = bottom;
            MoveTo(0, 0);
        }

        public void ScrollUp(int count)
        {
            for (int i = 0; i < Math.Min(count, _scrollBottom - _scrollTop + 1); i++)
            {
                // Only what leaves the top of the whole main screen is worth remembering.
                if (_scrollTop == 0 && !AlternateActive)
                {
                    _history.Add(_lines[0]);
                    if (_history.Count > MaxHistory) _history.RemoveAt(0);
                }

                Array.Copy(_lines, _scrollTop + 1, _lines, _scrollTop, _scrollBottom - _scrollTop);
                _lines[_scrollBottom] = NewLine(Columns, Background);
            }
        }

        public void ScrollDown(int count)
        {
            for (int i = 0; i < Math.Min(count, _scrollBottom - _scrollTop + 1); i++)
            {
                Array.Copy(_lines, _scrollTop, _lines, _scrollTop + 1, _scrollBottom - _scrollTop);
                _lines[_scrollTop] = NewLine(Columns, Background);
            }
        }

        public void InsertLines(int count)
        {
            if (CursorY < _scrollTop || CursorY > _scrollBottom) return;
            for (int i = 0; i < Math.Min(count, _scrollBottom - CursorY + 1); i++)
            {
                Array.Copy(_lines, CursorY, _lines, CursorY + 1, _scrollBottom - CursorY);
                _lines[CursorY] = NewLine(Columns, Background);
            }

            CarriageReturn();
        }

        public void DeleteLines(int count)
        {
            if (CursorY < _scrollTop || CursorY > _scrollBottom) return;
            for (int i = 0; i < Math.Min(count, _scrollBottom - CursorY + 1); i++)
            {
                Array.Copy(_lines, CursorY + 1, _lines, CursorY, _scrollBottom - CursorY);
                _lines[_scrollBottom] = NewLine(Columns, Background);
            }

            CarriageReturn();
        }

        private void ShiftRight(TerminalCell[] line, int from, int count)
        {
            count = Math.Min(count, Columns - from);
            Array.Copy(line, from, line, from + count, Columns - from - count);
            for (int x = from; x < from + count; x++) line[x] = TerminalCell.Blank(Background);
        }

        public void InsertChars(int count) => ShiftRight(_lines[CursorY], CursorX, Math.Max(1, count));

        public void DeleteChars(int count)
        {
            TerminalCell[] line = _lines[CursorY];
            count = Math.Clamp(count, 1, Columns - CursorX);
            Array.Copy(line, CursorX + count, line, CursorX, Columns - CursorX - count);
            for (int x = Columns - count; x < Columns; x++) line[x] = TerminalCell.Blank(Background);
        }

        public void EraseChars(int count)
        {
            TerminalCell[] line = _lines[CursorY];
            for (int x = CursorX; x < Math.Min(Columns, CursorX + Math.Max(1, count)); x++) line[x] = TerminalCell.Blank(Background);
        }

        /// <summary>0 = from the cursor to the end of the line, 1 = from its start to the cursor, 2 = all of it.</summary>
        public void EraseInLine(int mode)
        {
            TerminalCell[] line = _lines[CursorY];
            int from = mode == 0 ? CursorX : 0, to = mode == 1 ? CursorX : Columns - 1;
            for (int x = from; x <= to; x++) line[x] = TerminalCell.Blank(Background);
            if (mode != 1) SetWrapped(line, false);
            _wrapPending = false;
        }

        /// <summary>0 = from the cursor to the end, 1 = from the start to the cursor, 2 = everything, 3 = everything and the history.</summary>
        public void EraseInDisplay(int mode)
        {
            if (mode is 0 or 1)
            {
                EraseInLine(mode);
                int from = mode == 0 ? CursorY + 1 : 0, to = mode == 0 ? Rows - 1 : CursorY - 1;
                for (int y = from; y <= to; y++) _lines[y] = NewLine(Columns, Background);
                return;
            }

            for (int y = 0; y < Rows; y++) _lines[y] = NewLine(Columns, Background);
            if (mode == 3) _history.Clear();
            _wrapPending = false;
        }

        #endregion

        #region Whole-screen changes

        /// <summary>Full-screen programs draw on a second screen and give the first one back when they end.</summary>
        public void SetAlternate(bool on)
        {
            if (on == AlternateActive) return;
            if (on)
            {
                _savedPrimary = _lines;
                _lines = NewGrid(Columns, Rows);
            }
            else
            {
                _lines = _savedPrimary ?? NewGrid(Columns, Rows);
                _savedPrimary = null;
            }

            AlternateActive = on;
            _scrollTop = 0;
            _scrollBottom = Rows - 1;
            _wrapPending = false;
        }

        public void Reset()
        {
            AlternateActive = false;
            _savedPrimary = null;
            _lines = NewGrid(Columns, Rows);
            _scrollTop = 0;
            _scrollBottom = Rows - 1;
            CursorX = CursorY = 0;
            Foreground = Background = TerminalColors.Default;
            Flags = CellFlags.None;
            AutoWrap = CursorVisible = true;
            InsertMode = ApplicationCursorKeys = BracketedPaste = _wrapPending = false;
        }

        /// <summary>
        /// Changes the size. On the main screen the text is laid out again: a line that no longer
        /// fits continues on the next one, and joins up again when there is room. Lines pushed off
        /// the top go to the history. A full-screen program's screen is only cut or padded, since
        /// the program draws it again itself.
        /// </summary>
        public void Resize(int columns, int rows)
        {
            columns = Math.Max(2, columns);
            rows = Math.Max(1, rows);
            if (columns == Columns && rows == Rows) return;

            if (AlternateActive)
            {
                int drop = Math.Max(0, CursorY - (rows - 1));
                _lines = Refit(_lines, drop, columns, rows);
                // The cursor the program will put back when it ends moves with the text too.
                _savedPrimary = Reflow(_savedPrimary ?? NewGrid(Columns, Rows), columns, rows, _savedX, _savedY, out _savedX, out _savedY);
                _savedX = Math.Min(_savedX, columns - 1);
                CursorY -= drop;
            }
            else
            {
                // A cursor waiting to wrap is really one place after the last column.
                _lines = Reflow(_lines, columns, rows, CursorX + (_wrapPending ? 1 : 0), CursorY, out int x, out int y);
                CursorX = x;
                CursorY = y;
            }

            Columns = columns;
            Rows = rows;
            _scrollTop = 0;
            _scrollBottom = rows - 1;
            bool pending = !AlternateActive && CursorX >= columns;
            MoveTo(CursorX, CursorY);
            _wrapPending = pending;
        }

        private static bool IsBlank(TerminalCell cell) =>
            cell.Char is ' ' or '\0' && cell.Background == TerminalColors.Default && (cell.Flags & (CellFlags.Inverse | CellFlags.Underline)) == 0;

        // Lays the history and a main screen out again for a new width and returns the new screen.
        // The cursor (when there is one) stays on the character it was on.
        private TerminalCell[][] Reflow(TerminalCell[][] screen, int columns, int rows, int cursorX, int cursorY, out int newX, out int newY)
        {
            // What is in use: everything down to the last line with text, or to the cursor's line.
            int used = screen.Length;
            while (used > 0 && used - 1 > cursorY && Array.TrueForAll(screen[used - 1], IsBlank)) used--;

            List<TerminalCell[]> old = new(_history.Count + used);
            old.AddRange(_history);
            for (int y = 0; y < used; y++) old.Add(screen[y]);
            int topIndex = _history.Count, cursorIndex = cursorY < 0 ? -1 : _history.Count + cursorY;

            List<TerminalCell[]> laid = new(old.Count);
            int newTop = 0, newCursorLine = -1;
            newX = 0;
            List<TerminalCell> text = new();
            for (int i = 0; i < old.Count;)
            {
                // One written line: its pieces, each but the last one wrapped at the right edge.
                text.Clear();
                int first = laid.Count, cursorOffset = -1;
                bool holdsTop = false;
                while (true)
                {
                    TerminalCell[] piece = old[i];
                    bool continues = IsWrapped(piece) && i + 1 < old.Count;
                    if (i == topIndex) holdsTop = true;
                    if (i == cursorIndex) cursorOffset = text.Count + cursorX;
                    int length = piece.Length;
                    if (!continues)
                    {
                        while (length > 0 && IsBlank(piece[length - 1])) length--;
                    }

                    for (int x = 0; x < length; x++) text.Add(piece[x]);
                    i++;
                    if (!continues) break;
                }

                // Blank cells up to the cursor are kept: the cursor may sit after the text.
                while (text.Count < cursorOffset) text.Add(TerminalCell.Blank());

                int pieces = Math.Max(1, (text.Count + columns - 1) / columns);
                for (int n = 0; n < pieces; n++)
                {
                    TerminalCell[] line = NewLine(columns);
                    int from = n * columns, count = Math.Min(columns, text.Count - from);
                    for (int x = 0; x < count; x++) line[x] = text[from + x];
                    if (n < pieces - 1) SetWrapped(line, true);
                    laid.Add(line);
                }

                // The top of the screen stays at the start of the line it was showing a part of.
                if (holdsTop) newTop = first;
                if (cursorOffset >= 0)
                {
                    // After a full last piece the cursor is left one past the edge: it waits to wrap.
                    int part = Math.Min(cursorOffset / columns, pieces - 1);
                    newCursorLine = first + part;
                    newX = Math.Min(cursorOffset - part * columns, columns);
                }
            }

            // The screen starts where it did, or lower when the cursor would otherwise fall below it.
            if (topIndex >= old.Count) newTop = laid.Count;
            if (newCursorLine >= 0) newTop = Math.Max(newTop, newCursorLine - (rows - 1));
            else newTop = Math.Max(newTop, laid.Count - rows);
            newTop = Math.Clamp(newTop, 0, laid.Count);
            newY = newCursorLine < 0 ? 0 : newCursorLine - newTop;

            _history.Clear();
            int keepFrom = Math.Max(0, newTop - MaxHistory);
            for (int i = keepFrom; i < newTop; i++) _history.Add(laid[i]);

            TerminalCell[][] grid = new TerminalCell[rows][];
            for (int y = 0; y < rows; y++) grid[y] = newTop + y < laid.Count ? laid[newTop + y] : NewLine(columns);
            return grid;
        }

        private static TerminalCell[][] Refit(TerminalCell[][] old, int skip, int columns, int rows)
        {
            TerminalCell[][] grid = new TerminalCell[rows][];
            for (int y = 0; y < rows; y++)
            {
                grid[y] = NewLine(columns);
                if (y + skip < old.Length) Array.Copy(old[y + skip], grid[y], Math.Min(columns, old[y + skip].Length));
            }

            return grid;
        }

        #endregion
    }
}
