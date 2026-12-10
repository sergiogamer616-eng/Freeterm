using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace mRemoteNG.UI.Freeterm.Toolbox
{
    /// <summary>What a tabular tool needs: its columns, how to fill them and what can be done with a row.</summary>
    internal sealed class ListToolDefinition
    {
        public string Title { get; init; } = string.Empty;
        public (string Name, int Width)[] Columns { get; init; } = Array.Empty<(string, int)>();
        /// <summary>Label of the text box above the list; null when the tool takes no input.</summary>
        public string InputLabel { get; init; }
        public string InputDefault { get; init; } = string.Empty;
        /// <summary>Loads on its own when the window opens. Tools that scan something wait for the button.</summary>
        public bool LoadOnOpen { get; init; } = true;
        /// <summary>Fills the list. Runs on a worker thread; rows may be added from any thread.</summary>
        public Action<string, Action<string[]>, CancellationToken> Load { get; init; }
        public (string Name, Func<string[], bool> Run)[] RowActions { get; init; } = Array.Empty<(string, Func<string[], bool>)>();
        public int Width { get; init; } = 760;
        public int Height { get; init; } = 520;
    }

    /// <summary>A sortable, filterable table with a refresh button, shared by the listing tools.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed class ListToolForm : ToolForm
    {
        private readonly ListToolDefinition _definition;
        private readonly ListView _list = new();
        private readonly TextBox _input = new() { Width = 220 };
        private readonly TextBox _filter = new() { Width = 160 };
        private readonly Label _status = new() { AutoSize = true, Tag = "muted", Margin = new Padding(0, 6, 0, 0) };
        private readonly Button _run;
        private readonly List<string[]> _rows = new();
        private readonly object _pendingLock = new();
        private readonly List<string[]> _pending = new();
        private readonly System.Windows.Forms.Timer _flush = new() { Interval = 150 };
        private CancellationTokenSource _cancel;
        private int _sortColumn = -1;
        private bool _sortDescending;
        private bool _running;

        public ListToolForm(ListToolDefinition definition) : base(definition.Title, definition.Width, definition.Height)
        {
            _definition = definition;

            _list.Dock = DockStyle.Fill;
            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.HideSelection = false;
            _list.BorderStyle = BorderStyle.None;
            foreach ((string name, int width) in definition.Columns) _list.Columns.Add(name, width);
            _list.ColumnClick += (_, e) => SortBy(e.Column);
            _list.KeyDown += (_, e) =>
            {
                if (e.Control && e.KeyCode == Keys.C) { CopySelected(); e.Handled = true; }
                else if (e.KeyCode == Keys.F5) { Start(); e.Handled = true; }
            };

            ContextMenuStrip menu = new();
            foreach ((string name, Func<string[], bool> run) in definition.RowActions)
                menu.Items.Add(name, null, (_, _) => RunAction(run));
            if (definition.RowActions.Length > 0) menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(FreetermStrings.ToolCopy, null, (_, _) => CopySelected());
            _list.ContextMenuStrip = menu;

            _run = MakeButton(definition.InputLabel == null ? FreetermStrings.SftpRefresh : FreetermStrings.ToolStart, Toggle, primary: true);
            List<Control> top = new();
            if (definition.InputLabel != null)
            {
                _input.Text = definition.InputDefault;
                _input.Margin = new Padding(0, 3, 8, 0);
                _input.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Start(); } };
                top.Add(MakeLabel(definition.InputLabel));
                top.Add(_input);
            }

            top.Add(_run);
            top.Add(MakeLabel(FreetermStrings.ToolFilter));
            _filter.Margin = new Padding(0, 3, 8, 0);
            _filter.TextChanged += (_, _) => Rebuild();
            top.Add(_filter);

            Controls.Add(_list);
            Controls.Add(MakeBar(DockStyle.Top, top.ToArray()));
            Controls.Add(MakeBar(DockStyle.Bottom, _status));

            _flush.Tick += (_, _) => FlushPending();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_definition.LoadOnOpen) Start();
        }

        private void Toggle()
        {
            if (_running) _cancel?.Cancel();
            else Start();
        }

        private void Start()
        {
            if (_running || _definition.Load == null) return;
            _running = true;
            _rows.Clear();
            lock (_pendingLock) _pending.Clear();
            _list.Items.Clear();
            _status.Text = FreetermStrings.ToolWorking;
            _run.Text = FreetermStrings.ToolStop;
            _cancel = new CancellationTokenSource();
            CancellationToken token = _cancel.Token;
            string input = _input.Text.Trim();
            _flush.Start();

            Task.Run(() =>
            {
                string error = null;
                try
                {
                    _definition.Load(input, row => { lock (_pendingLock) _pending.Add(row); }, token);
                }
                catch (OperationCanceledException) { /* stopped by the user */ }
                catch (Exception ex) { error = ex.Message; }

                Ui(() =>
                {
                    _flush.Stop();
                    FlushPending();
                    _running = false;
                    _run.Text = _definition.InputLabel == null ? FreetermStrings.SftpRefresh : FreetermStrings.ToolStart;
                    _status.Text = error != null
                        ? string.Format(FreetermStrings.SftpFailed, error)
                        : string.Format(FreetermStrings.SftpItems, _rows.Count);
                    _cancel?.Dispose();
                    _cancel = null;
                });
            });
        }

        private void FlushPending()
        {
            string[][] batch;
            lock (_pendingLock)
            {
                if (_pending.Count == 0) return;
                batch = _pending.ToArray();
                _pending.Clear();
            }

            _rows.AddRange(batch);
            if (_sortColumn >= 0)
            {
                Rebuild();
                return;
            }

            _list.BeginUpdate();
            foreach (string[] row in batch) if (Matches(row)) _list.Items.Add(ToItem(row));
            _list.EndUpdate();
            if (_running) _status.Text = string.Format(FreetermStrings.SftpItems, _rows.Count);
        }

        private bool Matches(string[] row)
        {
            string filter = _filter.Text.Trim();
            return filter.Length == 0 || row.Any(cell => cell != null && cell.Contains(filter, StringComparison.OrdinalIgnoreCase));
        }

        private static ListViewItem ToItem(string[] row)
        {
            ListViewItem item = new(row.Length > 0 ? row[0] ?? string.Empty : string.Empty) { Tag = row };
            for (int i = 1; i < row.Length; i++) item.SubItems.Add(row[i] ?? string.Empty);
            return item;
        }

        private void Rebuild()
        {
            IEnumerable<string[]> rows = _rows.Where(Matches);
            if (_sortColumn >= 0)
            {
                List<string[]> sorted = rows.ToList();
                sorted.Sort((x, y) => CompareCells(Cell(x, _sortColumn), Cell(y, _sortColumn)) * (_sortDescending ? -1 : 1));
                rows = sorted;
            }

            _list.BeginUpdate();
            _list.Items.Clear();
            _list.Items.AddRange(rows.Select(ToItem).ToArray());
            _list.EndUpdate();
        }

        private static string Cell(string[] row, int column) => column < row.Length ? row[column] ?? string.Empty : string.Empty;

        // Numbers sort as numbers, dotted addresses part by part, anything else as text.
        internal static int CompareCells(string a, string b)
        {
            if (double.TryParse(a, out double x) && double.TryParse(b, out double y)) return x.CompareTo(y);
            if (System.Net.IPAddress.TryParse(a, out var ipA) && System.Net.IPAddress.TryParse(b, out var ipB) && ipA.AddressFamily == ipB.AddressFamily)
                return ((IStructuralComparable)ipA.GetAddressBytes()).CompareTo(ipB.GetAddressBytes(), Comparer<byte>.Default);
            return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        }

        private void SortBy(int column)
        {
            _sortDescending = _sortColumn == column && !_sortDescending;
            _sortColumn = column;
            Rebuild();
        }

        private void CopySelected()
        {
            IEnumerable<ListViewItem> items = _list.SelectedItems.Count > 0
                ? _list.SelectedItems.Cast<ListViewItem>()
                : _list.Items.Cast<ListViewItem>();
            StringBuilder text = new();
            foreach (ListViewItem item in items)
                if (item.Tag is string[] row) text.AppendLine(string.Join("\t", row));
            if (text.Length == 0) return;
            try { Clipboard.SetText(text.ToString()); }
            catch (Exception ex) { ShowError(ex); }
        }

        private void RunAction(Func<string[], bool> action)
        {
            if (_list.SelectedItems.Count == 0 || _list.SelectedItems[0].Tag is not string[] row) return;
            try
            {
                if (action(row)) Start();
            }
            catch (Exception ex)
            {
                ShowError(ex);
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _cancel?.Cancel();
            _flush.Dispose();
            base.OnFormClosed(e);
        }
    }
}
