using System;
using System.Text;
using mRemoteNG.Freeterm.Sftp;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace mRemoteNG.Freeterm.Terminal
{
    /// <summary>
    /// An interactive SSH console: the same connection code as the file panel (key or password,
    /// proxy, remembered host key) with a shell channel on top.
    /// </summary>
    public sealed class SshTerminalConnection : IDisposable
    {
        private readonly object _gate = new();
        private SshClient _client;
        private ShellStream _stream;
        private bool _closed;

        /// <summary>Bytes from the server. Raised on a background thread.</summary>
        public event Action<byte[], int> DataReceived;

        /// <summary>The shell ended or the connection dropped; the text is empty for a normal end. Raised once.</summary>
        public event Action<string> Closed;

        public bool IsOpen => !_closed && _client is { IsConnected: true } && _stream != null;

        /// <summary>Connects, authenticates and starts a shell of the given size. Throws when any step fails.</summary>
        public void Open(SftpEndpoint endpoint, KnownHostsStore knownHosts, int columns, int rows)
        {
            SshClient client = SshConnector.Connect(endpoint, knownHosts, info => new SshClient(info));
            try
            {
                ShellStream stream = client.CreateShellStream("xterm-256color", (uint)Math.Max(2, columns), (uint)Math.Max(1, rows), 0, 0, 8192);
                lock (_gate)
                {
                    _client = client;
                    _stream = stream;
                }

                client.ErrorOccurred += (_, e) => Finish(e.Exception?.Message ?? "error");
                stream.Closed += (_, _) => Finish(string.Empty);
                stream.DataReceived += (_, _) => Drain();
                Drain();
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }

        // The stream keeps what arrived until it is read; reading only what is there never blocks.
        private void Drain()
        {
            byte[] buffer = new byte[8192];
            lock (_gate)
            {
                try
                {
                    while (_stream is { DataAvailable: true })
                    {
                        int read = _stream.Read(buffer, 0, buffer.Length);
                        if (read <= 0) break;
                        DataReceived?.Invoke(buffer, read);
                    }
                }
                catch (ObjectDisposedException)
                {
                    // closing
                }
            }
        }

        public void Send(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            try
            {
                ShellStream stream = _stream;
                if (stream == null || _closed) return;
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();
            }
            catch (Exception ex) when (ex is SshException or ObjectDisposedException or InvalidOperationException)
            {
                Finish(ex.Message);
            }
        }

        public void Resize(int columns, int rows)
        {
            try
            {
                if (IsOpen) _stream.ChangeWindowSize((uint)Math.Max(2, columns), (uint)Math.Max(1, rows), 0, 0);
            }
            catch (Exception ex) when (ex is SshException or ObjectDisposedException or InvalidOperationException)
            {
                // A size the server never hears about is not worth ending the session for.
            }
        }

        private void Finish(string reason)
        {
            lock (_gate)
            {
                if (_closed) return;
                _closed = true;
            }

            Closed?.Invoke(reason);
        }

        public void Dispose()
        {
            lock (_gate) _closed = true;
            try { _stream?.Dispose(); } catch (Exception) { /* already gone */ }
            try { _client?.Dispose(); } catch (Exception) { /* already gone */ }
        }
    }
}
