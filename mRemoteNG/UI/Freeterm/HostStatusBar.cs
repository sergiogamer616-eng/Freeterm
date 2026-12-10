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
    /// The bar under the terminals with the state of the server of the active SSH session:
    /// name, processor, memory, network traffic, uptime, user and disks. It reads them over a
    /// connection of its own every few seconds and hides itself when there is nothing to show.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class HostStatusBar : StatusStrip
    {
        private const int IntervalMs = 3000;
        private readonly KnownHostsStore _knownHosts;
        private readonly ToolStripStatusLabel _close;
        private readonly List<Image> _ownedImages = new();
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
            SizingGrip = false;
            ShowItemToolTips = true;
            Visible = false;
            RenderMode = ToolStripRenderMode.System;
            _knownHosts = new KnownHostsStore(Path.Combine(SettingsFileInfo.SettingsPath ?? Path.GetTempPath(), "sftp_known_hosts.txt"));
            _close = new ToolStripStatusLabel { Alignment = ToolStripItemAlignment.Right, IsLink = false, ToolTipText = FreetermStrings.StatusBarClose, AccessibleName = FreetermStrings.StatusBarClose };
            _close.Click += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
            ThemeManager.getInstance().ThemeChanged += ApplyTheme;
            ApplyTheme();
        }

        private void ApplyTheme()
        {
            FreetermPalette palette = FreetermPalette.Current();
            BackColor = palette.Surface;
            ForeColor = palette.Text;
            Image old = _close.Image;
            _close.Image = FreetermToolbar.DrawGlyph("", 16, palette.Danger);
            old?.Dispose();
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
                    if (cancel.IsCancellationRequested || !sample.HasData) return; // not a Linux server: no bar
                    HostStatus status = HostStatus.Between(previous, sample, seconds);
                    previous = sample;
                    Post(generation, () => Render(status));
                    if (cancel.WaitHandle.WaitOne(IntervalMs)) return;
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
            List<(string Glyph, string Text, string Tip)> cells = new()
            {
                ("", sample.Host, FreetermStrings.StatusHost),
                ("", string.Format(CultureInfo.InvariantCulture, "{0:0} %", status.CpuPercent), FreetermStrings.StatusCpu),
                ("", status.Memory, FreetermStrings.StatusMemory),
                ("", string.Format(CultureInfo.InvariantCulture, "{0:0.00} Mb/s", status.UploadMbps), FreetermStrings.StatusUpload),
                ("", string.Format(CultureInfo.InvariantCulture, "{0:0.00} Mb/s", status.DownloadMbps), FreetermStrings.StatusDownload),
                ("", status.Uptime, FreetermStrings.StatusUptime),
                ("", sample.Sessions > 0 ? $"{sample.User} (x{sample.Sessions})" : sample.User, FreetermStrings.StatusUser),
            };
            foreach ((string mount, int percent) in sample.Disks) cells.Add((cells.Count == 7 ? "" : null, $"{mount}: {percent} %", FreetermStrings.StatusDisk));

            FreetermPalette palette = FreetermPalette.Current();
            SuspendLayout();
            try
            {
                // The cells are reused: rebuilding them every few seconds would make the bar flicker.
                int wanted = cells.Count;
                while (Items.Count - 1 > wanted) { ToolStripItem extra = Items[Items.Count - 2]; Items.Remove(extra); extra.Dispose(); }
                if (!Items.Contains(_close)) Items.Add(_close);
                while (Items.Count - 1 < wanted)
                {
                    Items.Insert(Items.Count - 1, new ToolStripStatusLabel
                    {
                        BorderSides = ToolStripStatusLabelBorderSides.Right, BorderStyle = Border3DStyle.Etched,
                        ImageAlign = ContentAlignment.MiddleLeft, TextImageRelation = TextImageRelation.ImageBeforeText, Padding = new Padding(4, 0, 6, 0),
                    });
                }

                for (int i = 0; i < wanted; i++)
                {
                    ToolStripStatusLabel label = (ToolStripStatusLabel)Items[i];
                    label.Text = cells[i].Text;
                    label.ToolTipText = cells[i].Tip;
                    label.ForeColor = palette.Text;
                    if (!Equals(label.Tag, cells[i].Glyph))
                    {
                        label.Tag = cells[i].Glyph;
                        if (cells[i].Glyph != null)
                        {
                            Image image = FreetermToolbar.DrawGlyph(cells[i].Glyph, 16, palette.Accent);
                            _ownedImages.Add(image);
                            label.Image = image;
                        }
                        else label.Image = null;
                    }
                }
            }
            finally
            {
                ResumeLayout(true);
            }

            Visible = true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ThemeManager.getInstance().ThemeChanged -= ApplyTheme;
                _generation++;
                _cancel?.Cancel();
                foreach (Image image in _ownedImages) image.Dispose();
                _ownedImages.Clear();
                _close.Image?.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
