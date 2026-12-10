using System;
using System.Runtime.Versioning;
using mRemoteNG.Connection;
using mRemoteNG.Connection.Protocol;
using mRemoteNG.UI.Freeterm;

namespace mRemoteNG.Freeterm.Sftp
{
    /// <summary>Everything the file panel needs to reach the server of an SSH session.</summary>
    public sealed class SftpEndpoint
    {
        public string Host { get; init; } = string.Empty;
        public int Port { get; init; } = 22;
        public string Username { get; init; } = string.Empty;
        public string Password { get; init; } = string.Empty;
        public string PrivateKeyPath { get; init; } = string.Empty;
        public TerminalProxyType ProxyType { get; init; } = TerminalProxyType.None;
        public string ProxyHost { get; init; } = string.Empty;
        public int ProxyPort { get; init; } = 1080;
        public string ProxyUser { get; init; } = string.Empty;
        /// <summary>Name of the SSH gateway session, when the session connects through one.</summary>
        public string JumpHost { get; init; } = string.Empty;

        public string Id => $"{Username}@{Host}:{Port}";
        public bool HasCredentials => Username.Length > 0 && (Password.Length > 0 || PrivateKeyPath.Length > 0);

        public static bool Supports(ConnectionInfo connection) =>
            connection != null && connection.Protocol is ProtocolType.SSH2 && !string.IsNullOrWhiteSpace(connection.Hostname);

        /// <summary>Reads the endpoint from a session, with proxy settings supplied by the caller.</summary>
        public static SftpEndpoint FromConnection(ConnectionInfo connection, PuttyTerminalSettings terminal = null)
        {
            if (connection == null) throw new ArgumentNullException(nameof(connection));
            SshOptionsText options = SshOptionsText.Parse(connection.SSHOptions);
            terminal ??= new PuttyTerminalSettings();
            bool proxy = terminal.ProxyType != TerminalProxyType.None && !string.IsNullOrWhiteSpace(terminal.ProxyHost);

            return new SftpEndpoint
            {
                Host = (connection.Hostname ?? string.Empty).Trim(),
                Port = connection.Port is > 0 and <= 65535 ? connection.Port : 22,
                Username = (connection.Username ?? string.Empty).Trim(),
                Password = connection.Password ?? string.Empty,
                PrivateKeyPath = Environment.ExpandEnvironmentVariables((options.PrivateKeyPath ?? string.Empty).Trim()),
                ProxyType = proxy ? terminal.ProxyType : TerminalProxyType.None,
                ProxyHost = proxy ? terminal.ProxyHost.Trim() : string.Empty,
                ProxyPort = terminal.ProxyPort,
                ProxyUser = proxy ? terminal.ProxyUser : string.Empty,
                JumpHost = (connection.SSHTunnelConnectionName ?? string.Empty).Trim(),
            };
        }

        public SftpEndpoint WithCredentials(string username, string password) => new()
        {
            Host = Host, Port = Port, Username = username ?? string.Empty, Password = password ?? string.Empty,
            PrivateKeyPath = PrivateKeyPath, ProxyType = ProxyType, ProxyHost = ProxyHost, ProxyPort = ProxyPort,
            ProxyUser = ProxyUser, JumpHost = JumpHost,
        };
    }
}
