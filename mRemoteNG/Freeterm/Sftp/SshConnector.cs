using System;
using System.Collections.Generic;
using System.IO;
using mRemoteNG.UI.Freeterm;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace mRemoteNG.Freeterm.Sftp
{
    /// <summary>
    /// Opens SSH.NET clients (SFTP, commands, port forwarding) for an endpoint the same way:
    /// key or password, optional proxy, and the remembered host key checked before anything is sent.
    /// </summary>
    public static class SshConnector
    {
        public static T Connect<T>(SftpEndpoint endpoint, KnownHostsStore knownHosts, Func<Renci.SshNet.ConnectionInfo, T> create)
            where T : BaseClient
        {
            if (endpoint == null) throw new ArgumentNullException(nameof(endpoint));
            if (knownHosts == null) throw new ArgumentNullException(nameof(knownHosts));

            List<AuthenticationMethod> methods = new();
            List<IDisposable> keys = new();
            T client = null;
            bool hostKeyChanged = false;

            try
            {
                if (endpoint.PrivateKeyPath.Length > 0 && File.Exists(endpoint.PrivateKeyPath))
                {
                    PrivateKeyFile key = new(endpoint.PrivateKeyPath);
                    keys.Add(key);
                    methods.Add(new PrivateKeyAuthenticationMethod(endpoint.Username, key));
                }

                if (endpoint.Password.Length > 0)
                {
                    methods.Add(new PasswordAuthenticationMethod(endpoint.Username, endpoint.Password));
                    // Many servers ask for the password through "keyboard-interactive" instead.
                    KeyboardInteractiveAuthenticationMethod interactive = new(endpoint.Username);
                    interactive.AuthenticationPrompt += (_, e) =>
                    {
                        foreach (AuthenticationPrompt prompt in e.Prompts)
                            if (prompt.Request.Contains("assword", StringComparison.OrdinalIgnoreCase)) prompt.Response = endpoint.Password;
                    };
                    methods.Add(interactive);
                }

                if (methods.Count == 0)
                    throw new InvalidOperationException("No password or private key is available for this session.");

                ProxyTypes proxyType = endpoint.ProxyType switch
                {
                    TerminalProxyType.Socks4 => ProxyTypes.Socks4,
                    TerminalProxyType.Socks5 => ProxyTypes.Socks5,
                    TerminalProxyType.Http => ProxyTypes.Http,
                    _ => ProxyTypes.None,
                };

                Renci.SshNet.ConnectionInfo info = proxyType == ProxyTypes.None
                    ? new Renci.SshNet.ConnectionInfo(endpoint.Host, endpoint.Port, endpoint.Username, methods.ToArray())
                    : new Renci.SshNet.ConnectionInfo(endpoint.Host, endpoint.Port, endpoint.Username, proxyType,
                        endpoint.ProxyHost, endpoint.ProxyPort, endpoint.ProxyUser, string.Empty, methods.ToArray());
                info.Timeout = TimeSpan.FromSeconds(20);

                client = create(info);
                client.HostKeyReceived += (_, e) =>
                {
                    HostKeyVerdict verdict = knownHosts.Check(endpoint.Host, endpoint.Port, e.HostKeyName, e.FingerPrintSHA256);
                    hostKeyChanged = verdict == HostKeyVerdict.Changed;
                    e.CanTrust = !hostKeyChanged;
                };

                client.Connect();
                // Bastions, proxies and firewalls drop connections that stay silent: a keep-alive every half minute prevents it.
                client.KeepAliveInterval = mRemoteNG.Freeterm.FreetermSettings.Current.SshKeepAliveInterval;
                return client;
            }
            catch (Exception) when (hostKeyChanged)
            {
                client?.Dispose();
                throw new HostKeyChangedException(endpoint.Host, endpoint.Port);
            }
            catch
            {
                client?.Dispose();
                throw;
            }
            finally
            {
                foreach (IDisposable key in keys) key.Dispose();
            }
        }
    }
}
