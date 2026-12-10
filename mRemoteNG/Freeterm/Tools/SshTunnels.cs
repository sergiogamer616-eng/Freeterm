using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using mRemoteNG.Freeterm.Sftp;
using mRemoteNG.UI.Freeterm;
using Renci.SshNet;

namespace mRemoteNG.Freeterm.Toolbox
{
    public enum TunnelKind
    {
        /// <summary>A port on this PC leads to a host reachable from the SSH server.</summary>
        Local,
        /// <summary>A port on the SSH server leads to a host reachable from this PC.</summary>
        Remote,
        /// <summary>A SOCKS proxy on this PC that goes out through the SSH server.</summary>
        Dynamic,
    }

    /// <summary>One saved SSH tunnel. Passwords are never stored: they are asked for when the tunnel starts.</summary>
    public sealed class TunnelDefinition
    {
        public string Name { get; set; } = string.Empty;
        public TunnelKind Kind { get; set; } = TunnelKind.Local;
        public int ListenPort { get; set; }
        public string DestinationHost { get; set; } = string.Empty;
        public int DestinationPort { get; set; }
        public string SshHost { get; set; } = string.Empty;
        public int SshPort { get; set; } = 22;
        public string SshUser { get; set; } = string.Empty;
        public string PrivateKeyPath { get; set; } = string.Empty;
        public TerminalProxyType ProxyType { get; set; } = TerminalProxyType.None;
        public string ProxyHost { get; set; } = string.Empty;
        public int ProxyPort { get; set; } = 1080;

        /// <summary>Null when the tunnel can be started; otherwise what is missing.</summary>
        public string Problem()
        {
            if (string.IsNullOrWhiteSpace(Name)) return "The tunnel needs a name.";
            if (string.IsNullOrWhiteSpace(SshHost) || string.IsNullOrWhiteSpace(SshUser)) return "The SSH server and its user are required.";
            if (SshPort is < 1 or > 65535 || ListenPort is < 1 or > 65535) return "Ports go from 1 to 65535.";
            if (Kind != TunnelKind.Dynamic && (string.IsNullOrWhiteSpace(DestinationHost) || DestinationPort is < 1 or > 65535))
                return "The destination host and port are required.";
            return null;
        }

        public string Describe() => Kind switch
        {
            TunnelKind.Local => $"localhost:{ListenPort} -> {DestinationHost}:{DestinationPort}",
            TunnelKind.Remote => $"{SshHost}:{ListenPort} -> {DestinationHost}:{DestinationPort}",
            _ => $"SOCKS localhost:{ListenPort}",
        };

        public SftpEndpoint ToEndpoint(string password) => new()
        {
            Host = SshHost.Trim(), Port = SshPort, Username = SshUser.Trim(), Password = password ?? string.Empty,
            PrivateKeyPath = Environment.ExpandEnvironmentVariables((PrivateKeyPath ?? string.Empty).Trim()),
            ProxyType = string.IsNullOrWhiteSpace(ProxyHost) ? TerminalProxyType.None : ProxyType,
            ProxyHost = (ProxyHost ?? string.Empty).Trim(), ProxyPort = ProxyPort,
        };
    }

    /// <summary>The saved tunnels, kept as a JSON file in the settings folder.</summary>
    public sealed class TunnelStore
    {
        private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
        private readonly string _path;

        public TunnelStore(string path) => _path = path ?? throw new ArgumentNullException(nameof(path));

        public List<TunnelDefinition> Load()
        {
            if (!File.Exists(_path)) return new List<TunnelDefinition>();
            return JsonSerializer.Deserialize<List<TunnelDefinition>>(File.ReadAllText(_path), Options) ?? new List<TunnelDefinition>();
        }

        public void Save(IEnumerable<TunnelDefinition> tunnels)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path)) ?? ".");
            // Written aside and swapped in, so a crash mid-write cannot leave half a file.
            string temporary = _path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(tunnels.ToList(), Options));
            File.Move(temporary, _path, overwrite: true);
        }
    }

    /// <summary>A started tunnel: the SSH connection and the forwarded port that lives on it.</summary>
    public sealed class RunningTunnel : IDisposable
    {
        private readonly SshClient _client;
        private readonly ForwardedPort _port;

        private RunningTunnel(SshClient client, ForwardedPort port)
        {
            _client = client;
            _port = port;
        }

        public bool IsAlive => _client.IsConnected && _port.IsStarted;

        /// <summary>The last error reported while forwarding, if any.</summary>
        public string LastError { get; private set; }

        public static RunningTunnel Start(TunnelDefinition tunnel, string password, KnownHostsStore knownHosts)
        {
            string problem = tunnel.Problem();
            if (problem != null) throw new InvalidOperationException(problem);

            SshClient client = SshConnector.Connect(tunnel.ToEndpoint(password), knownHosts, info => new SshClient(info));
            try
            {
                client.KeepAliveInterval = mRemoteNG.Freeterm.FreetermSettings.Current.SshKeepAliveInterval;
                ForwardedPort port = tunnel.Kind switch
                {
                    TunnelKind.Local => new ForwardedPortLocal("127.0.0.1", (uint)tunnel.ListenPort, tunnel.DestinationHost.Trim(), (uint)tunnel.DestinationPort),
                    TunnelKind.Remote => new ForwardedPortRemote((uint)tunnel.ListenPort, tunnel.DestinationHost.Trim(), (uint)tunnel.DestinationPort),
                    _ => new ForwardedPortDynamic("127.0.0.1", (uint)tunnel.ListenPort),
                };

                RunningTunnel running = new(client, port);
                port.Exception += (_, e) => running.LastError = e.Exception?.Message;
                client.AddForwardedPort(port);
                port.Start();
                return running;
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            try { if (_port.IsStarted) _port.Stop(); } catch (Exception) { /* closing anyway */ }
            try { if (_client.IsConnected) _client.Disconnect(); } catch (Exception) { /* closing anyway */ }
            _client.Dispose();
        }
    }
}
