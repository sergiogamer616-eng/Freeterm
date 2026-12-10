using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using System.Windows.Forms;
using mRemoteNG.App;
using mRemoteNG.App.Info;
using mRemoteNG.Connection;
using mRemoteNG.Freeterm.Sftp;
using mRemoteNG.Freeterm.Toolbox;
using mRemoteNG.UI.Forms;

namespace mRemoteNG.UI.Freeterm.Toolbox
{
    /// <summary>The SSH tunnel manager: saved port forwardings that are started and stopped from a list.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed class TunnelsForm : ToolForm
    {
        // Tunnels keep running while the window is closed; they stop when Freeterm exits.
        private static readonly Dictionary<TunnelDefinition, RunningTunnel> Running = new();
        private static List<TunnelDefinition> _tunnels;

        private readonly TunnelStore _store;
        private readonly KnownHostsStore _knownHosts;
        private readonly ListView _list = new();
        private readonly Label _status = new() { AutoSize = true, Tag = "muted" };
        private readonly Button _start, _stop, _edit, _delete;
        private readonly System.Windows.Forms.Timer _refresh = new() { Interval = 2000 };
        private readonly HashSet<TunnelDefinition> _starting = new();

        public TunnelsForm() : base(FreetermStrings.ToolTunnels, 820, 420)
        {
            string folder = SettingsFileInfo.SettingsPath ?? Path.GetTempPath();
            _store = new TunnelStore(Path.Combine(folder, "freeterm_tunnels.json"));
            _knownHosts = new KnownHostsStore(Path.Combine(folder, "sftp_known_hosts.txt"));
            if (_tunnels == null)
            {
                try { _tunnels = _store.Load(); }
                catch (Exception ex)
                {
                    _tunnels = new List<TunnelDefinition>();
                    Runtime.MessageCollector.AddExceptionStackTrace("SSH tunnels: the saved tunnels could not be read.", ex);
                }
            }

            _list.Dock = DockStyle.Fill;
            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.HideSelection = false;
            _list.MultiSelect = false;
            _list.BorderStyle = BorderStyle.None;
            _list.Columns.Add(FreetermStrings.SftpName, 170);
            _list.Columns.Add(FreetermStrings.TunnelType, 90);
            _list.Columns.Add(FreetermStrings.TunnelRoute, 290);
            _list.Columns.Add(FreetermStrings.TunnelVia, 160);
            _list.Columns.Add(FreetermStrings.TunnelState, 90);
            _list.SelectedIndexChanged += (_, _) => UpdateButtons();
            _list.ItemActivate += (_, _) => EditSelected();

            _start = MakeButton(FreetermStrings.ToolStart, StartSelected, primary: true);
            _stop = MakeButton(FreetermStrings.ToolStop, StopSelected);
            _edit = MakeButton(FreetermStrings.TunnelEdit, EditSelected);
            _delete = MakeButton(FreetermStrings.SftpDelete, DeleteSelected);

            Controls.Add(_list);
            Controls.Add(MakeBar(DockStyle.Top, MakeButton(FreetermStrings.TunnelNew, NewTunnel), _edit, _delete, _start, _stop));
            Controls.Add(MakeBar(DockStyle.Bottom, _status));

            _refresh.Tick += (_, _) => RefreshStates();
            _refresh.Start();
            Fill();
        }

        /// <summary>Stops every tunnel; called when Freeterm closes.</summary>
        public static void StopAll()
        {
            foreach (RunningTunnel tunnel in Running.Values.ToList())
            {
                try { tunnel.Dispose(); } catch (Exception) { /* exiting */ }
            }

            Running.Clear();
        }

        private TunnelDefinition Selected => _list.SelectedItems.Count == 1 ? _list.SelectedItems[0].Tag as TunnelDefinition : null;

        private static string KindName(TunnelKind kind) => kind switch
        {
            TunnelKind.Local => FreetermStrings.TunnelLocal,
            TunnelKind.Remote => FreetermStrings.TunnelRemote,
            _ => FreetermStrings.TunnelDynamic,
        };

        private string StateOf(TunnelDefinition tunnel)
        {
            if (_starting.Contains(tunnel)) return FreetermStrings.TunnelStarting;
            return Running.TryGetValue(tunnel, out RunningTunnel running) && running.IsAlive ? FreetermStrings.TunnelRunning : FreetermStrings.TunnelStopped;
        }

        private void Fill()
        {
            TunnelDefinition selected = Selected;
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (TunnelDefinition tunnel in _tunnels)
            {
                ListViewItem item = new(tunnel.Name) { Tag = tunnel, Selected = ReferenceEquals(tunnel, selected) };
                item.SubItems.Add(KindName(tunnel.Kind));
                item.SubItems.Add(tunnel.Describe());
                item.SubItems.Add($"{tunnel.SshUser}@{tunnel.SshHost}");
                item.SubItems.Add(StateOf(tunnel));
                _list.Items.Add(item);
            }

            _list.EndUpdate();
            UpdateButtons();
        }

        private void RefreshStates()
        {
            // A tunnel whose connection dropped is released, so it can be started again.
            foreach ((TunnelDefinition tunnel, RunningTunnel running) in Running.ToList())
            {
                if (running.IsAlive) continue;
                if (ReferenceEquals(tunnel, Selected) && running.LastError != null) _status.Text = string.Format(FreetermStrings.SftpFailed, running.LastError);
                running.Dispose();
                Running.Remove(tunnel);
            }

            foreach (ListViewItem item in _list.Items)
            {
                if (item.Tag is not TunnelDefinition tunnel) continue;
                string state = StateOf(tunnel);
                if (item.SubItems[4].Text != state) item.SubItems[4].Text = state;
            }

            UpdateButtons();
        }

        private void UpdateButtons()
        {
            TunnelDefinition tunnel = Selected;
            bool running = tunnel != null && (Running.ContainsKey(tunnel) || _starting.Contains(tunnel));
            _start.Enabled = tunnel != null && !running;
            _stop.Enabled = tunnel != null && Running.ContainsKey(tunnel);
            _edit.Enabled = tunnel != null && !running;
            _delete.Enabled = tunnel != null && !running;
        }

        private void Persist()
        {
            try { _store.Save(_tunnels); }
            catch (Exception ex) { ShowError(ex); }
        }

        private void NewTunnel()
        {
            using TunnelEditDialog dialog = new(new TunnelDefinition());
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            _tunnels.Add(dialog.Tunnel);
            Persist();
            Fill();
        }

        private void EditSelected()
        {
            TunnelDefinition tunnel = Selected;
            if (tunnel == null || Running.ContainsKey(tunnel) || _starting.Contains(tunnel)) return;
            using TunnelEditDialog dialog = new(tunnel);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            Persist();
            Fill();
        }

        private void DeleteSelected()
        {
            TunnelDefinition tunnel = Selected;
            if (tunnel == null || Running.ContainsKey(tunnel)) return;
            string question = string.Format(FreetermStrings.TunnelConfirmDelete, tunnel.Name);
            if (MessageBox.Show(this, question, Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
            _tunnels.Remove(tunnel);
            Persist();
            Fill();
        }

        private void StartSelected()
        {
            TunnelDefinition tunnel = Selected;
            if (tunnel == null || Running.ContainsKey(tunnel) || _starting.Contains(tunnel)) return;

            string password = string.Empty;
            string key = Environment.ExpandEnvironmentVariables(tunnel.PrivateKeyPath ?? string.Empty);
            if (key.Length == 0 || !File.Exists(key))
            {
                using ConnectAsDialog dialog = new(tunnel.Name, tunnel.SshUser);
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                password = dialog.Password;
            }

            _starting.Add(tunnel);
            _status.Text = string.Format(FreetermStrings.SftpConnecting, tunnel.SshHost);
            RefreshStates();
            KnownHostsStore knownHosts = _knownHosts;
            Task.Run(() =>
            {
                RunningTunnel running = null;
                Exception error = null;
                try { running = RunningTunnel.Start(tunnel, password, knownHosts); }
                catch (Exception ex) { error = ex; }

                void Finish()
                {
                    _starting.Remove(tunnel);
                    if (running != null) Running[tunnel] = running;
                    _status.Text = error == null ? string.Empty : string.Format(FreetermStrings.SftpFailed, error.Message);
                    RefreshStates();
                }

                // If the window was closed meanwhile the tunnel still has to be registered, or it could never be stopped.
                if (IsDisposed || !IsHandleCreated)
                {
                    if (running == null) return;
                    try { FrmMain.Default.BeginInvoke(new Action(() => Running[tunnel] = running)); }
                    catch (InvalidOperationException) { running.Dispose(); }
                    return;
                }

                Ui(Finish);
            });
        }

        private void StopSelected()
        {
            TunnelDefinition tunnel = Selected;
            if (tunnel == null || !Running.TryGetValue(tunnel, out RunningTunnel running)) return;
            Running.Remove(tunnel);
            Task.Run(running.Dispose);
            _status.Text = string.Empty;
            RefreshStates();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _refresh.Dispose();
            base.OnFormClosed(e);
        }
    }

    /// <summary>The fields of one tunnel. Changes are written to the tunnel only when accepted.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed class TunnelEditDialog : ToolForm
    {
        private readonly TextBox _name = new();
        private readonly ComboBox _kind = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
        private readonly NumericUpDown _listenPort = Port(0);
        private readonly TextBox _destinationHost = new();
        private readonly NumericUpDown _destinationPort = Port(0);
        private readonly ComboBox _session = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
        private readonly TextBox _sshHost = new();
        private readonly NumericUpDown _sshPort = Port(22);
        private readonly TextBox _sshUser = new();
        private readonly TextBox _key = new();
        private readonly ComboBox _proxyType = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
        private readonly TextBox _proxyHost = new();
        private readonly NumericUpDown _proxyPort = Port(1080);
        private readonly List<ConnectionInfo> _sessions = new();

        public TunnelDefinition Tunnel { get; }

        public TunnelEditDialog(TunnelDefinition tunnel) : base(FreetermStrings.ToolTunnels, 520, 520)
        {
            Tunnel = tunnel;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;

            _kind.Items.AddRange(new object[] { FreetermStrings.TunnelLocalLong, FreetermStrings.TunnelRemoteLong, FreetermStrings.TunnelDynamicLong });
            _proxyType.Items.AddRange(new object[] { FreetermStrings.None, "SOCKS4", "SOCKS5", "HTTP" });

            _session.Items.Add(FreetermStrings.TunnelPickSession);
            try
            {
                foreach (ConnectionInfo connection in Runtime.ConnectionsService.ConnectionTreeModel.GetRecursiveChildList())
                {
                    if (!SftpEndpoint.Supports(connection)) continue;
                    _sessions.Add(connection);
                    _session.Items.Add(connection.Name);
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("SSH tunnels: listing the saved sessions failed.", ex);
            }

            _session.SelectedIndex = 0;
            _session.SelectedIndexChanged += (_, _) => CopyFromSession();

            _name.Text = tunnel.Name;
            _kind.SelectedIndex = (int)tunnel.Kind;
            _listenPort.Value = Clamp(tunnel.ListenPort);
            _destinationHost.Text = tunnel.DestinationHost;
            _destinationPort.Value = Clamp(tunnel.DestinationPort);
            _sshHost.Text = tunnel.SshHost;
            _sshPort.Value = Clamp(tunnel.SshPort);
            _sshUser.Text = tunnel.SshUser;
            _key.Text = tunnel.PrivateKeyPath;
            _proxyType.SelectedIndex = (int)tunnel.ProxyType;
            _proxyHost.Text = tunnel.ProxyHost;
            _proxyPort.Value = Clamp(tunnel.ProxyPort);
            _kind.SelectedIndexChanged += (_, _) => UpdateFields();

            Button ok = MakeButton(FreetermStrings.TunnelSave, Accept, primary: true);
            Button cancel = MakeButton(FreetermStrings.Cancel, () => DialogResult = DialogResult.Cancel);
            AcceptButton = ok;
            CancelButton = cancel;

            Controls.Add(MakeFieldGrid(
                (FreetermStrings.SftpName, _name),
                (FreetermStrings.TunnelType, _kind),
                (FreetermStrings.TunnelListenPort, _listenPort),
                (FreetermStrings.TunnelDestinationHost, _destinationHost),
                (FreetermStrings.TunnelDestinationPort, _destinationPort),
                (FreetermStrings.TunnelCopyFrom, _session),
                (FreetermStrings.TunnelSshServer, _sshHost),
                (FreetermStrings.TunnelSshPort, _sshPort),
                (FreetermStrings.Username, _sshUser),
                (FreetermStrings.PrivateKey, _key),
                (FreetermStrings.TunnelProxy, _proxyType),
                (FreetermStrings.TunnelProxyHost, _proxyHost),
                (FreetermStrings.TunnelProxyPort, _proxyPort)));
            Controls.Add(MakeBar(DockStyle.Bottom, ok, cancel, MakeButton(FreetermStrings.Browse, BrowseKey)));
            UpdateFields();
        }

        private static NumericUpDown Port(int value) => new() { Minimum = 0, Maximum = 65535, Value = value, Width = 90 };

        private static decimal Clamp(int port) => Math.Clamp(port, 0, 65535);

        private void UpdateFields()
        {
            bool dynamic = _kind.SelectedIndex == (int)TunnelKind.Dynamic;
            _destinationHost.Enabled = !dynamic;
            _destinationPort.Enabled = !dynamic;
        }

        private void CopyFromSession()
        {
            int index = _session.SelectedIndex - 1;
            if (index < 0 || index >= _sessions.Count) return;
            ConnectionInfo connection = _sessions[index];
            PuttyTerminalSettings terminal = null;
            try
            {
                string puttySession = connection.PuttySession ?? string.Empty;
                if (PuttyTerminalSettings.IsFreetermSession(puttySession)) terminal = new PuttySessionStore().Load(puttySession);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("SSH tunnels: reading the session's proxy failed.", ex);
            }

            SftpEndpoint endpoint = SftpEndpoint.FromConnection(connection, terminal);
            _sshHost.Text = endpoint.Host;
            _sshPort.Value = Clamp(endpoint.Port);
            _sshUser.Text = endpoint.Username;
            _key.Text = endpoint.PrivateKeyPath;
            _proxyType.SelectedIndex = (int)endpoint.ProxyType;
            _proxyHost.Text = endpoint.ProxyHost;
            _proxyPort.Value = Clamp(endpoint.ProxyPort);
        }

        private void BrowseKey()
        {
            using OpenFileDialog dialog = new() { CheckFileExists = true };
            if (dialog.ShowDialog(this) == DialogResult.OK) _key.Text = dialog.FileName;
        }

        private void Accept()
        {
            TunnelDefinition candidate = new()
            {
                Name = _name.Text.Trim(),
                Kind = (TunnelKind)_kind.SelectedIndex,
                ListenPort = (int)_listenPort.Value,
                DestinationHost = _destinationHost.Text.Trim(),
                DestinationPort = (int)_destinationPort.Value,
                SshHost = _sshHost.Text.Trim(),
                SshPort = (int)_sshPort.Value,
                SshUser = _sshUser.Text.Trim(),
                PrivateKeyPath = _key.Text.Trim(),
                ProxyType = (TerminalProxyType)_proxyType.SelectedIndex,
                ProxyHost = _proxyHost.Text.Trim(),
                ProxyPort = (int)_proxyPort.Value,
            };

            if (candidate.Problem() != null)
            {
                ShowError(FreetermStrings.TunnelIncomplete);
                return;
            }

            Tunnel.Name = candidate.Name;
            Tunnel.Kind = candidate.Kind;
            Tunnel.ListenPort = candidate.ListenPort;
            Tunnel.DestinationHost = candidate.DestinationHost;
            Tunnel.DestinationPort = candidate.DestinationPort;
            Tunnel.SshHost = candidate.SshHost;
            Tunnel.SshPort = candidate.SshPort;
            Tunnel.SshUser = candidate.SshUser;
            Tunnel.PrivateKeyPath = candidate.PrivateKeyPath;
            Tunnel.ProxyType = candidate.ProxyType;
            Tunnel.ProxyHost = candidate.ProxyHost;
            Tunnel.ProxyPort = candidate.ProxyPort;
            DialogResult = DialogResult.OK;
        }
    }
}
