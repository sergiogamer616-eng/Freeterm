using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Windows.Forms;
using mRemoteNG.Freeterm.Servers;

namespace mRemoteNG.UI.Freeterm.Toolbox
{
    /// <summary>
    /// Starts and stops Freeterm's embedded servers. Each one serves a single folder; they keep
    /// running while this window is closed and stop when Freeterm exits.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class ServersForm : ToolForm
    {
        private static readonly FileServerBase[] Servers = { new TftpServer(), new FtpServer(), new HttpFileServer() };
        private static readonly Dictionary<FileServerBase, (string Folder, int Port)> Remembered = new();
        private static readonly List<string> Log = new();
        private static event Action LogChanged;

        private readonly List<Row> _rows = new();
        private readonly TextBox _log = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, WordWrap = false };
        private readonly TextBox _ftpUser = new() { Width = 120 };
        private readonly TextBox _ftpPassword = new() { Width = 120, UseSystemPasswordChar = true };
        private readonly Label _addresses = new() { AutoSize = true, Tag = "muted" };

        private sealed record Row(FileServerBase Server, TextBox Folder, NumericUpDown Port, Button Toggle, Label State);

        static ServersForm()
        {
            foreach (FileServerBase server in Servers)
            {
                string name = server.Name;
                server.Activity += line =>
                {
                    lock (Log)
                    {
                        Log.Add($"{DateTime.Now:HH:mm:ss} {name} {line}");
                        if (Log.Count > 500) Log.RemoveRange(0, 100);
                    }

                    LogChanged?.Invoke();
                };
            }
        }

        public ServersForm() : base(FreetermStrings.Servers, 860, 430)
        {
            string defaultFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            if (!Directory.Exists(defaultFolder)) defaultFolder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

            TableLayoutPanel grid = new() { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 6, Padding = new Padding(12, 10, 12, 6) };
            for (int i = 0; i < 6; i++) grid.ColumnStyles.Add(new ColumnStyle(i == 1 ? SizeType.Percent : SizeType.AutoSize, i == 1 ? 100 : 0));
            foreach (FileServerBase server in Servers)
            {
                (string folder, int port) = Remembered.TryGetValue(server, out var saved) ? saved : (defaultFolder, server.DefaultPort);
                if (server.IsRunning) { folder = server.Root; port = server.Port; }

                TextBox folderBox = new() { Text = folder, Dock = DockStyle.Fill, Margin = new Padding(0, 3, 4, 5), AccessibleName = server.Name + " " + FreetermStrings.ServerFolder };
                NumericUpDown portBox = new() { Minimum = 1, Maximum = 65535, Value = Math.Clamp(port, 1, 65535), Width = 70, Margin = new Padding(0, 3, 8, 5) };
                Label state = new() { AutoSize = true, Margin = new Padding(0, 7, 0, 0), Tag = "muted" };
                Row row = null;
                Button toggle = MakeButton(FreetermStrings.ToolStart, () => Toggle(row));
                toggle.AccessibleName = server.Name + " " + FreetermStrings.ToolStart;
                toggle.Margin = new Padding(0, 1, 8, 3);
                Button browse = MakeButton("…", () =>
                {
                    using FolderBrowserDialog dialog = new() { SelectedPath = folderBox.Text };
                    if (dialog.ShowDialog(this) == DialogResult.OK) folderBox.Text = dialog.SelectedPath;
                });
                browse.Margin = new Padding(0, 1, 8, 3);
                row = new Row(server, folderBox, portBox, toggle, state);
                _rows.Add(row);

                int index = grid.RowCount++;
                grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                grid.Controls.Add(new Label { Text = string.Format(FreetermStrings.ServerName, server.Name), AutoSize = true, Margin = new Padding(0, 7, 10, 0) }, 0, index);
                grid.Controls.Add(folderBox, 1, index);
                grid.Controls.Add(browse, 2, index);
                grid.Controls.Add(portBox, 3, index);
                grid.Controls.Add(toggle, 4, index);
                grid.Controls.Add(state, 5, index);
            }

            FtpServer ftp = Servers.OfType<FtpServer>().First();
            _ftpUser.Text = ftp.UserName;
            _ftpPassword.Text = ftp.Password;
            _ftpUser.Margin = _ftpPassword.Margin = new Padding(0, 3, 12, 0);

            Panel logPanel = new() { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 12, 8) };
            logPanel.Controls.Add(_log);

            Controls.Add(logPanel);
            Controls.Add(MakeBar(DockStyle.Top, _addresses));
            Controls.Add(MakeBar(DockStyle.Top, MakeLabel(FreetermStrings.ServerFtpUser), _ftpUser, MakeLabel(FreetermStrings.Password), _ftpPassword, MakeLabel(FreetermStrings.ServerFtpHint, muted: true)));
            Controls.Add(grid);

            _addresses.Text = string.Format(FreetermStrings.ServerAddresses, string.Join(", ", LocalAddresses()));
            LogChanged += OnLogChanged;
            RefreshRows();
            RefreshLog();
        }

        /// <summary>Stops every server; called when Freeterm closes.</summary>
        public static void StopAll()
        {
            foreach (FileServerBase server in Servers)
            {
                try { server.Stop(); } catch (Exception) { /* exiting */ }
            }
        }

        private static IEnumerable<string> LocalAddresses()
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces()
                    .Where(nic => nic.OperationalStatus == OperationalStatus.Up && nic.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    .SelectMany(nic => nic.GetIPProperties().UnicastAddresses)
                    .Where(address => address.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(address => address.Address.ToString()).Distinct().ToList();
            }
            catch (NetworkInformationException)
            {
                return new[] { IPAddress.Loopback.ToString() };
            }
        }

        private void Toggle(Row row)
        {
            FileServerBase server = row.Server;
            try
            {
                if (server.IsRunning)
                {
                    server.Stop();
                }
                else
                {
                    if (server is FtpServer ftp)
                    {
                        ftp.UserName = _ftpUser.Text.Trim();
                        ftp.Password = _ftpPassword.Text;
                    }

                    server.Start(row.Folder.Text.Trim(), (int)row.Port.Value);
                    Remembered[server] = (server.Root, server.Port);
                }
            }
            catch (SocketException ex)
            {
                ShowError(string.Format(FreetermStrings.ServerPortBusy, (int)row.Port.Value, ex.Message));
            }
            catch (Exception ex)
            {
                ShowError(ex);
            }

            RefreshRows();
        }

        private void RefreshRows()
        {
            foreach (Row row in _rows)
            {
                bool running = row.Server.IsRunning;
                string words = running ? FreetermStrings.ToolStop : FreetermStrings.ToolStart;
                row.Toggle.Text = words;
                row.Toggle.AccessibleName = row.Server.Name + " " + words;
                row.Folder.Enabled = !running;
                row.Port.Enabled = !running;
                row.State.Text = running ? string.Format(FreetermStrings.ServerRunning, row.Server.Port) : FreetermStrings.TunnelStopped;
            }

            bool ftpRunning = Servers.OfType<FtpServer>().First().IsRunning;
            _ftpUser.Enabled = !ftpRunning;
            _ftpPassword.Enabled = !ftpRunning;
        }

        private void OnLogChanged() => Ui(RefreshLog);

        private void RefreshLog()
        {
            string text;
            lock (Log) text = string.Join("\r\n", Log);
            _log.Text = text;
            _log.SelectionStart = _log.TextLength;
            _log.ScrollToCaret();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            LogChanged -= OnLogChanged;
            base.OnFormClosed(e);
        }
    }
}
