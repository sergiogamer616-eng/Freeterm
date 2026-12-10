using System;
using System.Drawing;
using System.IO;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using mRemoteNG.App;
using mRemoteNG.App.Info;
using mRemoteNG.Connection;
using mRemoteNG.Connection.Protocol;
using mRemoteNG.Freeterm.Sftp;
using mRemoteNG.Freeterm.Terminal;

namespace mRemoteNG.UI.Freeterm.Terminal
{
    /// <summary>
    /// An SSH session shown in Freeterm's own terminal instead of an embedded PuTTY: Freeterm makes
    /// the connection and draws the text. Chosen per session; PuTTY remains the default.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class ProtocolFreetermSsh : ProtocolBase
    {
        private TerminalControl _terminal;
        private SshTerminalConnection _connection;
        private volatile bool _closing;

        public override bool Initialize()
        {
            _terminal = new TerminalControl();
            try
            {
                // The new terminal uses the defaults of Configuration > Terminal.
                PuttyTerminalSettings defaults = new PuttySessionStore().LoadDefaults();
                _terminal.DefaultForeground = defaults.Foreground;
                _terminal.DefaultBackground = defaults.Background;
                _terminal.SetFont(defaults.FontName, defaults.FontSize);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Freeterm terminal: reading the terminal defaults failed.", ex);
            }

            _terminal.HighlightOutput = mRemoteNG.Freeterm.FreetermSettings.Current.HighlightOutput;
            mRemoteNG.Freeterm.FreetermSettings.Saved += OnSettingsSaved;
            _terminal.Input += text => _connection?.Send(text);
            _terminal.GridResized += (columns, rows) => _connection?.Resize(columns, rows);
            Control = _terminal;
            return base.Initialize();
        }

        public override bool Connect()
        {
            _ = ConnectAsync(InterfaceControl.Info);
            return true;
        }

        private async Task ConnectAsync(ConnectionInfo info)
        {
            try
            {
                PuttyTerminalSettings proxy = null;
                string puttySession = info.PuttySession ?? string.Empty;
                if (PuttyTerminalSettings.IsFreetermSession(puttySession)) proxy = new PuttySessionStore().Load(puttySession);
                SftpEndpoint endpoint = SftpEndpoint.FromConnection(info, proxy);
                if (endpoint.JumpHost.Length > 0)
                {
                    Fail(FreetermStrings.TerminalNoJumpHost);
                    return;
                }

                // Whatever the session does not have saved is asked for here, as any SSH client would.
                string user = endpoint.Username, password = endpoint.Password;
                if (user.Length == 0)
                {
                    user = (await _terminal.PromptAsync("login as: ", secret: false))?.Trim();
                    if (string.IsNullOrEmpty(user)) return;
                }

                bool hasKey = endpoint.PrivateKeyPath.Length > 0 && File.Exists(endpoint.PrivateKeyPath);
                if (password.Length == 0 && !hasKey)
                {
                    password = await _terminal.PromptAsync($"{user}@{endpoint.Host}'s password: ", secret: true);
                    if (password == null) return;
                }

                endpoint = endpoint.WithCredentials(user, password);
                _terminal.WriteLocal(string.Format(FreetermStrings.TerminalConnecting, endpoint.Host, endpoint.Port) + "\n");

                KnownHostsStore knownHosts = new(Path.Combine(SettingsFileInfo.SettingsPath ?? Path.GetTempPath(), "sftp_known_hosts.txt"));
                SshTerminalConnection connection = new();
                connection.DataReceived += (data, count) => _terminal.Feed(data, count);
                connection.Closed += OnConnectionClosed;
                int columns = _terminal.Columns, rows = _terminal.Rows;
                try
                {
                    await Task.Run(() => connection.Open(endpoint, knownHosts, columns, rows));
                }
                catch
                {
                    connection.Dispose();
                    throw;
                }

                if (_closing || _terminal.IsDisposed)
                {
                    connection.Dispose();
                    return;
                }

                _connection = connection;
                connection.Resize(_terminal.Columns, _terminal.Rows);
                base.Connect();
            }
            catch (Exception ex)
            {
                // The message of a failed login never contains the password.
                Runtime.MessageCollector.AddExceptionStackTrace($"Freeterm terminal: connecting to {info.Hostname} failed.", ex);
                Fail(ex.Message);
            }
        }

        private void Fail(string message)
        {
            if (_closing || _terminal == null || _terminal.IsDisposed) return;
            _terminal.WriteLocal("\u001b[0;91m" + string.Format(FreetermStrings.TerminalFailed, message) + "\u001b[0m\n");
        }

        // A shell that ends normally closes its tab, as the PuTTY sessions do; a dropped connection
        // stays on screen with the reason.
        private void OnConnectionClosed(string reason)
        {
            if (_closing || _terminal == null || _terminal.IsDisposed || !_terminal.IsHandleCreated) return;
            try
            {
                _terminal.BeginInvoke(new Action(() =>
                {
                    if (_closing) return;
                    if (string.IsNullOrEmpty(reason)) Close();
                    else _terminal.WriteLocal("\r\n\u001b[0;91m" + string.Format(FreetermStrings.TerminalLost, reason) + "\u001b[0m\n");
                }));
            }
            catch (InvalidOperationException)
            {
                // the tab is closing
            }
        }

        // Switching the highlighting on or off in the settings reaches the terminals already open.
        private void OnSettingsSaved()
        {
            TerminalControl terminal = _terminal;
            if (_closing || terminal == null || terminal.IsDisposed || !terminal.IsHandleCreated) return;
            try
            {
                terminal.BeginInvoke(new Action(() =>
                {
                    terminal.HighlightOutput = mRemoteNG.Freeterm.FreetermSettings.Current.HighlightOutput;
                    terminal.Invalidate();
                }));
            }
            catch (InvalidOperationException)
            {
                // the tab is closing
            }
        }

        public override void Close()
        {
            _closing = true;
            mRemoteNG.Freeterm.FreetermSettings.Saved -= OnSettingsSaved;
            try { _connection?.Dispose(); }
            catch (Exception ex) { Runtime.MessageCollector.AddExceptionStackTrace("Freeterm terminal: closing the connection failed.", ex); }
            base.Close();
        }
    }
}
