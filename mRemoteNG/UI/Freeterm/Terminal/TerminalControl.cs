using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.Versioning;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using mRemoteNG.Freeterm.Terminal;

namespace mRemoteNG.UI.Freeterm.Terminal
{
    /// <summary>
    /// Draws a <see cref="TerminalScreen"/> and turns keyboard and mouse into what the server
    /// expects. Selecting text with the mouse copies it (a double click picks the word, a triple
    /// click the line); the right button pastes; Ctrl + click opens a web address in the browser.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class TerminalControl : Control
    {
        private const TextFormatFlags DrawFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoClipping;

        private readonly object _sync = new();
        private readonly TerminalScreen _screen = new(80, 24);
        private readonly AnsiParser _parser;
        private readonly VScrollBar _scrollBar = new() { Dock = DockStyle.Right, Minimum = 0, SmallChange = 1 };
        private readonly Timer _repaint = new() { Interval = 25 };
        private readonly Timer _blink = new() { Interval = 530 };
        private Font _font, _boldFont;
        private string _fontName = "Consolas";
        private float _fontSize = 10f;
        private Size _cell = new(8, 16);
        private int _scrollBack;
        private bool _dirty, _caretOn = true, _syncingScroll;
        private Point? _selectionStart, _selectionEnd;   // column, absolute line (history included)
        private bool _selecting;
        private TaskCompletionSource<string> _prompt;
        private StringBuilder _promptText;
        private bool _promptSecret;
        private readonly Dictionary<string, int[]> _highlightCache = new();
        private int _zoomSteps;
        private long _lastClickTick;
        private Point _lastClickCell;
        private int _clickCount;
        private (int Line, int Start, int End)? _hoverLink;   // the address under the mouse while Ctrl is held

        /// <summary>Colours words of the output (error, warning, OK, addresses…) that the server sent without a colour.</summary>
        public bool HighlightOutput { get; set; } = true;

        /// <summary>What the user typed or pasted, ready to send to the server.</summary>
        public event Action<string> Input;

        /// <summary>The size in characters changed.</summary>
        public event Action<int, int> GridResized;

        public Color DefaultForeground { get; set; } = Color.FromArgb(204, 204, 204);
        public Color DefaultBackground { get; set; } = Color.FromArgb(12, 12, 12);

        public int Columns => _screen.Columns;
        public int Rows => _screen.Rows;

        public TerminalControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.Selectable | ControlStyles.ResizeRedraw | ControlStyles.Opaque, true);
            TabStop = true;
            Cursor = Cursors.IBeam;
            AccessibleName = "Freeterm terminal";
            _parser = new AnsiParser(_screen);
            _parser.Reply += text => Input?.Invoke(text);
            Controls.Add(_scrollBar);
            _scrollBar.ValueChanged += (_, _) =>
            {
                if (_syncingScroll) return;
                _scrollBack = Math.Max(0, _scrollBar.Maximum - _scrollBar.LargeChange + 1 - _scrollBar.Value);
                Invalidate();
            };
            _repaint.Tick += (_, _) =>
            {
                if (!_dirty) return;
                _dirty = false;
                SyncScrollBar();
                Invalidate();
            };
            _blink.Tick += (_, _) =>
            {
                _caretOn = !_caretOn;
                InvalidateCaret();
            };
            RebuildFont();
        }

        #region Appearance

        /// <summary>Sets the typeface and its normal size, in points.</summary>
        public void SetFont(string name, float size)
        {
            _fontName = string.IsNullOrWhiteSpace(name) ? "Consolas" : name;
            _fontSize = Math.Clamp(size, 5f, 72f);
            RebuildFont();
        }

        /// <summary>The size of the letters, in points, after zooming in or out a number of steps.</summary>
        public static float ZoomedSize(float normalSize, int steps) => Math.Clamp(normalSize + steps, 5f, 72f);

        /// <summary>How many steps the text is enlarged (positive) or reduced (negative) from its normal size.</summary>
        public int ZoomSteps => _zoomSteps;

        /// <summary>Makes the text larger or smaller; the number of columns and rows follows, and the server is told.</summary>
        public void Zoom(int steps)
        {
            int target = _zoomSteps + steps;
            if (ZoomedSize(_fontSize, target) == ZoomedSize(_fontSize, _zoomSteps)) return;
            _zoomSteps = target;
            RebuildFont();
        }

        public void ResetZoom()
        {
            if (_zoomSteps == 0) return;
            _zoomSteps = 0;
            RebuildFont();
        }

        private void RebuildFont()
        {
            Font old = _font, oldBold = _boldFont;
            float size = ZoomedSize(_fontSize, _zoomSteps);
            try
            {
                _font = new Font(_fontName, size, FontStyle.Regular, GraphicsUnit.Point);
            }
            catch (ArgumentException)
            {
                _font = new Font(FontFamily.GenericMonospace, size, FontStyle.Regular, GraphicsUnit.Point);
            }

            _boldFont = new Font(_font, FontStyle.Bold);
            old?.Dispose();
            oldBold?.Dispose();
            Size ten = TextRenderer.MeasureText("WWWWWWWWWW", _font, new Size(int.MaxValue, int.MaxValue), DrawFlags);
            _cell = new Size(Math.Max(3, (int)Math.Round(ten.Width / 10.0)), Math.Max(6, ten.Height));
            FitGrid();
            Invalidate();
        }

        #endregion

        #region Data in

        /// <summary>Bytes from the server. Safe to call from any thread.</summary>
        public void Feed(byte[] data, int count)
        {
            lock (_sync) _parser.Feed(data, 0, count);
            _dirty = true;
        }

        /// <summary>Writes a line of Freeterm's own (not from the server), such as a connection error.</summary>
        public void WriteLocal(string text)
        {
            lock (_sync) _parser.Feed(text.Replace("\r\n", "\n").Replace("\n", "\r\n"));
            _dirty = true;
        }

        /// <summary>
        /// Asks for a line of text inside the terminal, before the connection exists (user name,
        /// password). A secret answer is not echoed. Returns null if the terminal is closed meanwhile.
        /// </summary>
        public Task<string> PromptAsync(string label, bool secret)
        {
            _prompt?.TrySetResult(null);
            _prompt = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            _promptText = new StringBuilder();
            _promptSecret = secret;
            WriteLocal(label);
            return _prompt.Task;
        }

        private bool PromptKey(char c)
        {
            if (_prompt == null) return false;
            if (c == '\r')
            {
                TaskCompletionSource<string> done = _prompt;
                string answer = _promptText.ToString();
                _prompt = null;
                _promptText = null;
                WriteLocal("\n");
                done.TrySetResult(answer);
            }
            else if (c is '\b' or '\u007f')
            {
                if (_promptText.Length > 0)
                {
                    _promptText.Length--;
                    if (!_promptSecret) WriteLocal("\b \b");
                }
            }
            else if (c >= ' ')
            {
                _promptText.Append(c);
                if (!_promptSecret) WriteLocal(c.ToString());
            }

            return true;
        }

        #endregion

        #region Layout and scrolling

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _repaint.Start();
            _blink.Start();
            FitGrid();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            FitGrid();
        }

        private void FitGrid()
        {
            if (_cell.Width <= 0 || _cell.Height <= 0) return;
            int columns = Math.Max(2, (ClientSize.Width - _scrollBar.Width) / _cell.Width);
            int rows = Math.Max(1, ClientSize.Height / _cell.Height);
            bool changed;
            lock (_sync)
            {
                changed = columns != _screen.Columns || rows != _screen.Rows;
                if (changed) _screen.Resize(columns, rows);
            }

            if (!changed) return;
            // The text was laid out again: what was selected is no longer where it was.
            _selectionStart = _selectionEnd = null;
            _selecting = false;
            _hoverLink = null;
            SyncScrollBar();
            GridResized?.Invoke(columns, rows);
        }

        private void SyncScrollBar()
        {
            int history, rows;
            lock (_sync)
            {
                history = _screen.AlternateActive ? 0 : _screen.HistoryCount;
                rows = _screen.Rows;
            }

            _scrollBack = Math.Clamp(_scrollBack, 0, history);
            _syncingScroll = true;
            try
            {
                _scrollBar.LargeChange = Math.Max(1, rows);
                _scrollBar.Maximum = history + rows - 1;
                _scrollBar.Value = Math.Clamp(history - _scrollBack, 0, Math.Max(0, _scrollBar.Maximum - _scrollBar.LargeChange + 1));
                _scrollBar.Enabled = history > 0;
            }
            finally
            {
                _syncingScroll = false;
            }
        }

        private void ScrollBy(int lines)
        {
            int history;
            lock (_sync) history = _screen.AlternateActive ? 0 : _screen.HistoryCount;
            int target = Math.Clamp(_scrollBack + lines, 0, history);
            if (target == _scrollBack) return;
            _scrollBack = target;
            SyncScrollBar();
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if ((ModifierKeys & Keys.Control) != 0) Zoom(Math.Sign(e.Delta));
            else ScrollBy(Math.Sign(e.Delta) * 3);
        }

        #endregion

        #region Painting

        private Color Resolve(int color, bool foreground, bool bold)
        {
            if (color == TerminalColors.Default) return foreground ? DefaultForeground : DefaultBackground;
            // Bold text in one of the eight basic colours is drawn in its bright variant, as xterm does.
            if (foreground && bold && color is >= 0 and < 8) color += 8;
            (int r, int g, int b) = TerminalColors.ToRgb(color);
            return Color.FromArgb(r, g, b);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (SolidBrush back = new(DefaultBackground)) g.FillRectangle(back, ClientRectangle);

            lock (_sync)
            {
                int rows = _screen.Rows, columns = _screen.Columns;
                int firstAbsolute = _screen.HistoryCount - _scrollBack;
                for (int row = 0; row < rows; row++)
                {
                    int y = row * _cell.Height;
                    if (y > e.ClipRectangle.Bottom || y + _cell.Height < e.ClipRectangle.Top) continue;
                    TerminalCell[] line = _screen.ViewLine(row, _scrollBack);
                    if (line == null) continue;
                    // Full-screen programs (editors, monitors) draw their own screen: it is left as they send it.
                    int[] highlight = HighlightOutput && !_screen.AlternateActive ? HighlightFor(line) : null;
                    PaintLine(g, line, Math.Min(columns, line.Length), y, firstAbsolute + row, highlight);
                }

                if (_scrollBack == 0 && _screen.CursorVisible && (_caretOn || !Focused))
                {
                    Rectangle caret = new(_screen.CursorX * _cell.Width, _screen.CursorY * _cell.Height, _cell.Width, _cell.Height);
                    if (Focused)
                    {
                        using SolidBrush brush = new(DefaultForeground);
                        g.FillRectangle(brush, caret);
                        char under = _screen.Line(_screen.CursorY)[_screen.CursorX].Char;
                        if (under > ' ') TextRenderer.DrawText(g, under.ToString(), _font, caret.Location, DefaultBackground, DrawFlags);
                    }
                    else
                    {
                        using Pen pen = new(DefaultForeground);
                        g.DrawRectangle(pen, caret.X, caret.Y, caret.Width - 1, caret.Height - 1);
                    }
                }
            }
        }

        // Cells that look the same are drawn together: one rectangle and one piece of text per run.
        private void PaintLine(Graphics g, TerminalCell[] line, int columns, int y, int absoluteLine, int[] highlight)
        {
            int start = 0;
            while (start < columns)
            {
                (Color fore, Color back, CellFlags flags) = Look(line[start], start, absoluteLine, highlight);
                int end = start + 1;
                while (end < columns && Look(line[end], end, absoluteLine, highlight) == (fore, back, flags)) end++;

                Rectangle area = new(start * _cell.Width, y, (end - start) * _cell.Width, _cell.Height);
                if (back != DefaultBackground)
                {
                    using SolidBrush brush = new(back);
                    g.FillRectangle(brush, area);
                }

                StringBuilder text = new(end - start);
                for (int x = start; x < end; x++) text.Append(line[x].Char < ' ' ? ' ' : line[x].Char);
                string run = text.ToString();
                if (run.Trim().Length > 0)
                {
                    Font font = (flags & CellFlags.Bold) != 0 ? _boldFont : _font;
                    TextRenderer.DrawText(g, run, font, area.Location, fore, DrawFlags);
                }

                if ((flags & CellFlags.Underline) != 0)
                {
                    using Pen pen = new(fore);
                    g.DrawLine(pen, area.Left, area.Bottom - 1, area.Right - 1, area.Bottom - 1);
                }

                start = end;
            }
        }

        // The colours of a line's words, remembered by its text: the same lines are painted many times.
        private int[] HighlightFor(TerminalCell[] line)
        {
            string text = TerminalScreen.TextOf(line);
            if (text.Length == 0) return null;
            if (_highlightCache.TryGetValue(text, out int[] colors)) return colors;
            if (_highlightCache.Count > 2000) _highlightCache.Clear();
            colors = OutputHighlighter.ColorsFor(text);
            _highlightCache[text] = colors;
            return colors;
        }

        private (Color Fore, Color Back, CellFlags Flags) Look(TerminalCell cell, int column, int absoluteLine, int[] highlight)
        {
            bool bold = (cell.Flags & CellFlags.Bold) != 0;
            // A highlight only colours text the server left in the default colour.
            int foreground = cell.Foreground;
            if (foreground == TerminalColors.Default && highlight != null && column < highlight.Length) foreground = highlight[column];
            Color fore = Resolve(foreground, true, bold), back = Resolve(cell.Background, false, false);
            bool inverse = (cell.Flags & CellFlags.Inverse) != 0;
            if (IsSelected(column, absoluteLine)) inverse = !inverse;
            if (inverse) (fore, back) = (back, fore);
            if ((cell.Flags & CellFlags.Dim) != 0) fore = Color.FromArgb((fore.R + back.R) / 2, (fore.G + back.G) / 2, (fore.B + back.B) / 2);
            CellFlags flags = cell.Flags & (CellFlags.Bold | CellFlags.Underline);
            if (_hoverLink is { } link && link.Line == absoluteLine && column >= link.Start && column <= link.End) flags |= CellFlags.Underline;
            return (fore, back, flags);
        }

        private void InvalidateCaret()
        {
            int x, y;
            lock (_sync)
            {
                x = _screen.CursorX;
                y = _screen.CursorY;
            }

            Invalidate(new Rectangle(x * _cell.Width, y * _cell.Height, _cell.Width, _cell.Height));
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            _caretOn = true;
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        #endregion

        #region Keyboard

        protected override bool IsInputKey(Keys keyData) => true;

        protected override bool IsInputChar(char charCode) => true;

        protected override bool ProcessDialogKey(Keys keyData) => false;

        // A key travels to the window's menus before it reaches the control, and a menu with that
        // shortcut keeps it: Ctrl+O opened a connection file instead of saving in nano. Only
        // Freeterm's own few shortcuts are let through; the rest is for the server.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
            KeyEncoder.IsFreetermShortcut(keyData) && base.ProcessCmdKey(ref msg, keyData);

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (e.KeyCode == Keys.ControlKey) UpdateHoverLink();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            Keys key = e.KeyCode;
            if (key == Keys.ControlKey) UpdateHoverLink();

            if (e.Shift && !e.Control && key is Keys.PageUp or Keys.PageDown)
            {
                ScrollBy(key == Keys.PageUp ? Rows - 1 : -(Rows - 1));
                e.Handled = e.SuppressKeyPress = true;
                return;
            }

            if ((e.Control && e.Shift && key == Keys.V) || (e.Shift && !e.Control && key == Keys.Insert))
            {
                Paste();
                e.Handled = e.SuppressKeyPress = true;
                return;
            }

            if (e.Control && !e.Shift && !e.Alt && key is Keys.D0 or Keys.NumPad0)
            {
                ResetZoom();
                e.Handled = e.SuppressKeyPress = true;
                return;
            }

            if (e.Control && e.Shift && key == Keys.C)
            {
                CopySelection();
                e.Handled = e.SuppressKeyPress = true;
                return;
            }

            bool application;
            lock (_sync) application = _screen.ApplicationCursorKeys;
            string sequence = KeyEncoder.Encode(e.KeyData, application);
            if (sequence == null) return;

            e.Handled = e.SuppressKeyPress = true;
            if (_prompt != null)
            {
                if (sequence is "\r" or "\u007f") PromptKey(sequence[0]);
                return;
            }

            Send(sequence);
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            e.Handled = true;
            if (PromptKey(e.KeyChar)) return;
            // Alt + a character is sent as Escape followed by the character, the usual "meta" convention.
            bool alt = (ModifierKeys & Keys.Alt) != 0 && (ModifierKeys & Keys.Control) == 0;
            Send(alt ? "\u001b" + e.KeyChar : e.KeyChar.ToString());
        }

        private void Send(string text)
        {
            if (_scrollBack != 0)
            {
                _scrollBack = 0;
                SyncScrollBar();
                Invalidate();
            }

            ClearSelection();
            Input?.Invoke(text);
        }

        /// <summary>Sends the clipboard's text as if it were typed.</summary>
        public void Paste()
        {
            string text;
            try { text = Clipboard.ContainsText() ? Clipboard.GetText() : string.Empty; }
            catch (System.Runtime.InteropServices.ExternalException) { return; }
            if (text.Length == 0) return;

            if (_prompt != null)
            {
                foreach (char c in text) if (c >= ' ') PromptKey(c);
                return;
            }

            // Line ends travel as the Enter key does. Escape characters are dropped so that pasted
            // text cannot close the "bracketed paste" early and run as commands.
            text = text.Replace("\r\n", "\r").Replace('\n', '\r').Replace("\u001b", string.Empty);
            bool bracketed;
            lock (_sync) bracketed = _screen.BracketedPaste;
            Send(bracketed ? "\u001b[200~" + text + "\u001b[201~" : text);
        }

        #endregion

        #region Mouse and selection

        private Point CellAt(Point location)
        {
            int column, line;
            lock (_sync)
            {
                column = Math.Clamp(location.X / _cell.Width, 0, _screen.Columns - 1);
                int row = Math.Clamp(location.Y / _cell.Height, 0, _screen.Rows - 1);
                line = _screen.HistoryCount - _scrollBack + row;
            }

            return new Point(column, line);
        }

        private bool IsSelected(int column, int absoluteLine)
        {
            if (_selectionStart is not { } a || _selectionEnd is not { } b) return false;
            if (a.Y > b.Y || (a.Y == b.Y && a.X > b.X)) (a, b) = (b, a);
            if (absoluteLine < a.Y || absoluteLine > b.Y) return false;
            if (absoluteLine == a.Y && column < a.X) return false;
            return absoluteLine != b.Y || column <= b.X;
        }

        private void ClearSelection()
        {
            if (_selectionStart == null) return;
            _selectionStart = _selectionEnd = null;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button == MouseButtons.Right)
            {
                Paste();
                return;
            }

            if (e.Button != MouseButtons.Left) return;
            Point at = CellAt(e.Location);
            if ((ModifierKeys & Keys.Control) != 0 && TextPicker.LinkAt(TextAt(at.Y), at.X) is { } link)
            {
                OpenLink(link.Url);
                return;
            }

            // Clicks in a row on the same spot: the second picks the word, the third the line.
            long now = Environment.TickCount64;
            bool again = at == _lastClickCell && now - _lastClickTick <= SystemInformation.DoubleClickTime;
            _clickCount = again ? _clickCount % 3 + 1 : 1;
            _lastClickTick = now;
            _lastClickCell = at;
            if (_clickCount > 1)
            {
                string text = TextAt(at.Y);
                (int start, int end) = _clickCount == 2 ? TextPicker.WordAt(text, at.X) : TextPicker.LineSpan(text);
                _selecting = false;
                if (end < start) _selectionStart = _selectionEnd = null;
                else
                {
                    _selectionStart = new Point(start, at.Y);
                    _selectionEnd = new Point(end, at.Y);
                    CopySelection();
                }

                Invalidate();
                return;
            }

            _selectionStart = at;
            _selectionEnd = null;
            _selecting = true;
            Invalidate();
        }

        // The text of a line counted from the top of the history, as wide as the screen.
        private string TextAt(int absoluteLine)
        {
            lock (_sync)
            {
                int row = absoluteLine - _screen.HistoryCount;
                TerminalCell[] line = absoluteLine < 0 ? null
                    : row < 0 ? _screen.HistoryLine(absoluteLine)
                    : row < _screen.Rows ? _screen.Line(row) : null;
                return TerminalScreen.TextOf(line, trim: false);
            }
        }

        // Only http and https addresses get here. Windows opens them in the default browser, in
        // a new tab of the window that is already open.
        private static void OpenLink(string url)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                mRemoteNG.App.Runtime.MessageCollector.AddExceptionStackTrace("Freeterm terminal: opening " + url + " in the browser failed.", ex);
            }
        }

        // With Ctrl held, the address under the mouse is underlined and the pointer becomes a hand.
        private void UpdateHoverLink()
        {
            (int Line, int Start, int End)? hover = null;
            Point mouse = PointToClient(MousePosition);
            if ((ModifierKeys & Keys.Control) != 0 && !_selecting && ClientRectangle.Contains(mouse))
            {
                Point at = CellAt(mouse);
                if (TextPicker.LinkAt(TextAt(at.Y), at.X) is { } link) hover = (at.Y, link.Start, link.End);
            }

            if (Nullable.Equals(hover, _hoverLink)) return;
            _hoverLink = hover;
            Cursor = hover == null ? Cursors.IBeam : Cursors.Hand;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            UpdateHoverLink();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            UpdateHoverLink();
            if (!_selecting) return;
            Point cell = CellAt(e.Location);
            if (_selectionEnd == cell) return;
            _selectionEnd = cell;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!_selecting) return;
            _selecting = false;
            if (_selectionEnd == null) _selectionStart = null;
            else CopySelection();
            Invalidate();
        }

        /// <summary>The selected text, one line per screen line, without the padding at line ends.</summary>
        public string SelectedText()
        {
            if (_selectionStart is not { } a || _selectionEnd is not { } b) return string.Empty;
            if (a.Y > b.Y || (a.Y == b.Y && a.X > b.X)) (a, b) = (b, a);
            List<string> lines = new();
            lock (_sync)
            {
                for (int absolute = a.Y; absolute <= b.Y; absolute++)
                {
                    TerminalCell[] line = absolute < _screen.HistoryCount ? _screen.HistoryLine(absolute)
                        : absolute - _screen.HistoryCount < _screen.Rows ? _screen.Line(absolute - _screen.HistoryCount) : null;
                    if (line == null) continue;
                    string text = TerminalScreen.TextOf(line, trim: false);
                    int from = absolute == a.Y ? Math.Min(a.X, text.Length) : 0;
                    int to = absolute == b.Y ? Math.Min(b.X + 1, text.Length) : text.Length;
                    lines.Add(text.Substring(from, Math.Max(0, to - from)).TrimEnd());
                }
            }

            return string.Join(Environment.NewLine, lines);
        }

        private void CopySelection()
        {
            string text = SelectedText();
            if (text.Length == 0) return;
            try { Clipboard.SetText(text); }
            catch (System.Runtime.InteropServices.ExternalException) { /* the clipboard is busy; nothing lost */ }
        }

        #endregion

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _prompt?.TrySetResult(null);
                _repaint.Dispose();
                _blink.Dispose();
                _font?.Dispose();
                _boldFont?.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
