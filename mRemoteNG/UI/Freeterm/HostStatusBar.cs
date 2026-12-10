using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using mRemoteNG.App;
using mRemoteNG.App.Info;
using mRemoteNG.Connection;
using mRemoteNG.Freeterm.Sftp;
using mRemoteNG.Themes;
using mRemoteNG.UI.Controls;
using Renci.SshNet;
using ConnectionInfo = mRemoteNG.Connection.ConnectionInfo;

namespace mRemoteNG.UI.Freeterm
{
    /// <summary>
    /// The bar under the terminals with the state of the server of the active SSH session, laid
    /// out as a row of boxed cells: host, processor with a live graph, memory, upload, download,
    /// uptime, user and one cell per disk, with a close button at the far end. It reads the
    /// figures over a connection of its own and hides itself when there is nothing to show.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class HostStatusBar : Control
    {
        private const int IntervalMs = 2000;
        private const int HistoryLength = 40;

        private sealed record Cell(string Glyph, Color IconColor, string Text, bool Graph = false);

        private readonly KnownHostsStore _knownHosts;
        private readonly Dictionary<(string Glyph, int Argb, int Size), Image> _icons = new();
        private readonly Queue<double> _cpuHistory = new();
        private readonly Font _font = new("Segoe UI", 8.25F, FontStyle.Regular, GraphicsUnit.Point);
        private List<Cell> _cells = new();
        private Rectangle _closeBounds;
        private bool _closeHot;
        private CancellationTokenSource _cancel;
        private ConnectionInfo _connection;
        private bool _enabled = true;
        private int _generation;

        /// <summary>Raised when the user closes the bar with its button.</summary>
        public event EventHandler CloseRequested;

        public HostStatusBar()
        {
            Name = "freetermHostStatus";
            Dock = DockStyle.Bottom;
            Height = 24;
            Visible = false;
            TabStop = false;
            AccessibleName = FreetermStrings.ViewStatusBar;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            _knownHosts = new KnownHostsStore(Path.Combine(SettingsFileInfo.SettingsPath ?? Path.GetTempPath(), "sftp_known_hosts.txt"));
            ThemeManager.getInstance().ThemeChanged += Invalidate;
        }

        private float DpiFactor => (IsHandleCreated ? DeviceDpi : 96) / 96f;

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Height = (int)Math.Round(24 * DpiFactor);
        }

        /// <summary>Turns the bar on or off as a whole (the View menu and the bar's own close button).</summary>
        public bool BarEnabled
        {
            get => _enabled;
            set
            {
                if (_enabled == value) return;
                _enabled = value;
                ConnectionInfo connection = _connection;
                _connection = null;
                Follow(connection);
            }
        }

        /// <summary>Points the bar at the session of the active tab.</summary>
        public void Follow(ConnectionInfo connection)
        {
            if (IsDisposed) return;
            if (ReferenceEquals(connection, _connection) && (Visible || !_enabled)) return;
            _connection = connection;
            Stop();
            if (!_enabled || connection == null || !SftpEndpoint.Supports(connection)) return;

            PuttyTerminalSettings terminal = null;
            try
            {
                string puttySession = connection.PuttySession ?? string.Empty;
                if (PuttyTerminalSettings.IsFreetermSession(puttySession)) terminal = new PuttySessionStore().Load(puttySession);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Status bar: reading the proxy settings failed.", ex);
            }

            SftpEndpoint endpoint = SftpEndpoint.FromConnection(connection, terminal);
            // Nothing is asked from here: sessions that need a typed password or a gateway simply have no bar.
            if (!endpoint.HasCredentials || endpoint.JumpHost.Length > 0) return;

            // A control that has never been shown has no window yet, and results can only be posted to a window.
            if (!IsHandleCreated) _ = Handle;

            int generation = _generation;
            _cancel = new CancellationTokenSource();
            CancellationToken cancel = _cancel.Token;
            Task.Run(() => Watch(endpoint, generation, cancel));
        }

        private void Stop()
        {
            _generation++;
            _cancel?.Cancel();
            _cancel?.Dispose();
            _cancel = null;
            _cpuHistory.Clear();
            Visible = false;
        }

        private void Watch(SftpEndpoint endpoint, int generation, CancellationToken cancel)
        {
            try
            {
                using SshClient client = SshConnector.Connect(endpoint, _knownHosts, info => new SshClient(info));
                HostSample previous = null;
                Stopwatch clock = Stopwatch.StartNew();
                while (!cancel.IsCancellationRequested)
                {
                    using SshCommand command = client.CreateCommand(HostSample.Command);
                    command.CommandTimeout = TimeSpan.FromSeconds(10);
                    HostSample sample = HostSample.Parse(command.Execute());
                    double seconds = clock.Elapsed.TotalSeconds;
                    clock.Restart();
                    if (cancel.IsCancellationRequested) return;
                    if (!sample.HasData)
                    {
                        // Not a Linux server: no bar. Noted once, so a missing bar can be explained from the log.
                        Runtime.MessageCollector.AddMessage(mRemoteNG.Messages.MessageClass.InformationMsg, $"Status bar: {endpoint.Host} gave no /proc figures, so no bar is shown.", true);
                        return;
                    }
                    HostStatus status = HostStatus.Between(previous, sample, seconds);
                    bool first = previous == null;
                    previous = sample;
                    // The first reading has no rates yet: the bar appears with the second one, a moment later.
                    if (!first) Post(generation, () => Render(status));
                    if (cancel.WaitHandle.WaitOne(first ? 700 : IntervalMs)) return;
                }
            }
            catch (Exception ex)
            {
                // A server that cannot be reached a second time just leaves the bar hidden.
                if (!cancel.IsCancellationRequested) Runtime.MessageCollector.AddExceptionStackTrace("Status bar: monitoring stopped.", ex);
                Post(generation, () => Visible = false);
            }
        }

        private void Post(int generation, Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(new Action(() => { if (generation == _generation && !IsDisposed) action(); })); }
            catch (InvalidOperationException) { /* closing */ }
        }

        private void Render(HostStatus status)
        {
            HostSample sample = status.Sample;
            CultureInfo culture = CultureInfo.CurrentCulture;
            _cpuHistory.Enqueue(status.CpuPercent);
            while (_cpuHistory.Count > HistoryLength) _cpuHistory.Dequeue();

            Color green = Color.FromArgb(86, 196, 92), blue = Color.FromArgb(70, 150, 235), red = Color.FromArgb(226, 72, 96);
            Color amber = Color.FromArgb(230, 170, 70), grey = Color.FromArgb(150, 170, 190);
            double usedGb = (sample.MemoryTotalKb - sample.MemoryAvailableKb) / 1048576.0, totalGb = sample.MemoryTotalKb / 1048576.0;
            TimeSpan up = TimeSpan.FromSeconds(sample.UptimeSeconds);
            string uptime = up.TotalDays >= 1 ? string.Format(FreetermStrings.StatusDays, (int)up.TotalDays)
                : up.TotalHours >= 1 ? $"{(int)up.TotalHours} h" : $"{(int)up.TotalMinutes} min";

            List<Cell> cells = new()
            {
                new("", red, sample.Host),
                new("", green, string.Format(culture, "{0:0}%", status.CpuPercent)),
                new(null, green, null, Graph: true),
                new("", green, string.Format(culture, "{0:0.00} GB / {1:0.00} GB", usedGb, totalGb)),
                new("", green, string.Format(culture, "{0:0.00} Mb/s", status.UploadMbps)),
                new("", blue, string.Format(culture, "{0:0.00} Mb/s", status.DownloadMbps)),
                new("", grey, uptime),
                new("", amber, sample.Sessions > 0 ? $"{sample.User} (x{sample.Sessions})" : sample.User),
            };
            bool firstDisk = true;
            foreach ((string mount, int percent) in sample.Disks)
            {
                cells.Add(new(firstDisk ? "" : null, grey, $"{mount}: {percent}%"));
                firstDisk = false;
            }

            _cells = cells;
            Visible = true;
            Invalidate();
        }

        private Image Icon(string glyph, Color color, int size)
        {
            var key = (glyph, color.ToArgb(), size);
            if (!_icons.TryGetValue(key, out Image image))
            {
                image = FreetermToolbar.DrawGlyph(glyph, size, color);
                _icons[key] = image;
            }

            return image;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            FreetermPalette palette = FreetermPalette.Current();
            Graphics g = e.Graphics;
            g.Clear(palette.Back);
            float scale = DpiFactor;
            int pad = (int)Math.Round(6 * scale), iconSize = (int)Math.Round(16 * scale), graphWidth = (int)Math.Round(48 * scale);
            int top = 1, height = Height - 2;
            using Pen border = new(palette.Border);
            using SolidBrush cellBack = new(palette.Surface);

            // The close button keeps its place at the far end; cells that do not fit before it are left out.
            _closeBounds = new Rectangle(Width - height - pad, top, height, height);
            int x = (int)Math.Round(2 * scale);
            foreach (Cell cell in _cells)
            {
                int textWidth = cell.Text == null ? 0 : TextRenderer.MeasureText(g, cell.Text, _font, Size.Empty, TextFormatFlags.NoPadding).Width;
                int width = cell.Graph ? graphWidth : pad + (cell.Glyph != null ? iconSize + pad / 2 : 0) + textWidth + pad;
                if (x + width > _closeBounds.Left - pad) break;
                Rectangle bounds = new(x, top, width, height - 1);

                if (cell.Graph)
                {
                    g.FillRectangle(Brushes.Black, bounds);
                    DrawGraph(g, Rectangle.Inflate(bounds, -1, -2), cell.IconColor);
                }
                else
                {
                    g.FillRectangle(cellBack, bounds);
                    int textX = x + pad;
                    if (cell.Glyph != null)
                    {
                        g.DrawImage(Icon(cell.Glyph, cell.IconColor, iconSize), textX, top + (height - iconSize) / 2);
                        textX += iconSize + pad / 2;
                    }

                    TextRenderer.DrawText(g, cell.Text, _font, new Rectangle(textX, top, textWidth + pad, height), palette.Text,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                }

                g.DrawRectangle(border, bounds);
                x += width + (int)Math.Round(2 * scale);
            }

            Color closeColor = _closeHot ? Color.FromArgb(255, 110, 110) : Color.FromArgb(226, 60, 60);
            g.DrawImage(Icon("", closeColor, iconSize), _closeBounds.Left + (_closeBounds.Width - iconSize) / 2, top + (height - iconSize) / 2);
        }

        // The processor use of the last samples, newest at the right, filled under the line.
        private void DrawGraph(Graphics g, Rectangle area, Color color)
        {
            double[] values = _cpuHistory.ToArray();
            if (values.Length < 2 || area.Width < 4 || area.Height < 4) return;
            float step = area.Width / (float)(HistoryLength - 1);
            PointF[] line = new PointF[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                float px = area.Right - (values.Length - 1 - i) * step;
                float py = area.Bottom - (float)(Math.Clamp(values[i], 0, 100) / 100.0 * area.Height);
                line[i] = new PointF(px, py);
            }

            PointF[] fill = new PointF[line.Length + 2];
            line.CopyTo(fill, 0);
            fill[^2] = new PointF(line[^1].X, area.Bottom);
            fill[^1] = new PointF(line[0].X, area.Bottom);
            System.Drawing.Drawing2D.SmoothingMode previous = g.SmoothingMode;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (SolidBrush under = new(Color.FromArgb(90, color))) g.FillPolygon(under, fill);
            using (Pen pen = new(color, 1.2f)) g.DrawLines(pen, line);
            g.SmoothingMode = previous;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool hot = _closeBounds.Contains(e.Location);
            if (hot == _closeHot) return;
            _closeHot = hot;
            Cursor = hot ? Cursors.Hand : Cursors.Default;
            Invalidate(_closeBounds);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!_closeHot) return;
            _closeHot = false;
            Cursor = Cursors.Default;
            Invalidate(_closeBounds);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left && _closeBounds.Contains(e.Location)) CloseRequested?.Invoke(this, EventArgs.Empty);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ThemeManager.getInstance().ThemeChanged -= Invalidate;
                _generation++;
                _cancel?.Cancel();
                foreach (Image image in _icons.Values) image.Dispose();
                _icons.Clear();
                _font.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
