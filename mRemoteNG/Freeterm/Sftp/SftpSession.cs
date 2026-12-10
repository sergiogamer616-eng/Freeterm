using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using mRemoteNG.UI.Freeterm;
using Renci.SshNet;
using Renci.SshNet.Common;
using Renci.SshNet.Sftp;

namespace mRemoteNG.Freeterm.Sftp
{
    public sealed class RemoteEntry
    {
        public string Name { get; init; } = string.Empty;
        public string FullPath { get; init; } = string.Empty;
        public bool IsDirectory { get; init; }
        public bool IsLink { get; init; }
        public long Size { get; init; }
        public DateTime Modified { get; init; }
        public string Permissions { get; init; } = string.Empty;
    }

    public sealed class HostKeyChangedException : Exception
    {
        public HostKeyChangedException(string host, int port)
            : base($"The host key of {host}:{port} is different from the one remembered. The connection was refused.")
        {
        }
    }

    /// <summary>One SFTP connection to a server, with the handful of file operations the panel offers.</summary>
    public sealed class SftpSession : IDisposable
    {
        private readonly SftpEndpoint _endpoint;
        private readonly KnownHostsStore _knownHosts;
        private SftpClient _client;
        private bool _hostKeyChanged;

        public SftpSession(SftpEndpoint endpoint, KnownHostsStore knownHosts)
        {
            _endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
            _knownHosts = knownHosts ?? throw new ArgumentNullException(nameof(knownHosts));
        }

        public SftpEndpoint Endpoint => _endpoint;
        public bool IsConnected => _client?.IsConnected == true;
        public string HomeDirectory { get; private set; } = "/";

        public void Connect()
        {
            List<AuthenticationMethod> methods = new();
            List<IDisposable> keys = new();

            if (_endpoint.PrivateKeyPath.Length > 0 && File.Exists(_endpoint.PrivateKeyPath))
            {
                PrivateKeyFile key = new(_endpoint.PrivateKeyPath);
                keys.Add(key);
                methods.Add(new PrivateKeyAuthenticationMethod(_endpoint.Username, key));
            }

            if (_endpoint.Password.Length > 0)
            {
                methods.Add(new PasswordAuthenticationMethod(_endpoint.Username, _endpoint.Password));
                // Many servers ask for the password through "keyboard-interactive" instead.
                KeyboardInteractiveAuthenticationMethod interactive = new(_endpoint.Username);
                interactive.AuthenticationPrompt += (_, e) =>
                {
                    foreach (AuthenticationPrompt prompt in e.Prompts)
                        if (prompt.Request.Contains("assword", StringComparison.OrdinalIgnoreCase)) prompt.Response = _endpoint.Password;
                };
                methods.Add(interactive);
            }

            if (methods.Count == 0)
                throw new InvalidOperationException("No password or private key is available for this session.");

            ProxyTypes proxyType = _endpoint.ProxyType switch
            {
                TerminalProxyType.Socks4 => ProxyTypes.Socks4,
                TerminalProxyType.Socks5 => ProxyTypes.Socks5,
                TerminalProxyType.Http => ProxyTypes.Http,
                _ => ProxyTypes.None,
            };

            Renci.SshNet.ConnectionInfo info = proxyType == ProxyTypes.None
                ? new Renci.SshNet.ConnectionInfo(_endpoint.Host, _endpoint.Port, _endpoint.Username, methods.ToArray())
                : new Renci.SshNet.ConnectionInfo(_endpoint.Host, _endpoint.Port, _endpoint.Username, proxyType,
                    _endpoint.ProxyHost, _endpoint.ProxyPort, _endpoint.ProxyUser, string.Empty, methods.ToArray());
            info.Timeout = TimeSpan.FromSeconds(20);

            SftpClient client = new(info);
            client.HostKeyReceived += (_, e) =>
            {
                HostKeyVerdict verdict = _knownHosts.Check(_endpoint.Host, _endpoint.Port, e.HostKeyName, e.FingerPrintSHA256);
                _hostKeyChanged = verdict == HostKeyVerdict.Changed;
                e.CanTrust = !_hostKeyChanged;
            };

            try
            {
                client.Connect();
            }
            catch (Exception) when (_hostKeyChanged)
            {
                client.Dispose();
                throw new HostKeyChangedException(_endpoint.Host, _endpoint.Port);
            }
            catch
            {
                client.Dispose();
                throw;
            }
            finally
            {
                foreach (IDisposable key in keys) key.Dispose();
            }

            _client = client;
            HomeDirectory = RemotePath.Normalize(client.WorkingDirectory);
        }

        public List<RemoteEntry> List(string path)
        {
            SftpClient client = Client();
            List<RemoteEntry> entries = new();
            foreach (ISftpFile file in client.ListDirectory(path))
            {
                if (file.Name is "." or "..") continue;
                entries.Add(new RemoteEntry
                {
                    Name = file.Name,
                    FullPath = RemotePath.Combine(path, file.Name),
                    IsDirectory = file.IsDirectory,
                    IsLink = file.IsSymbolicLink,
                    Size = file.Length,
                    Modified = file.LastWriteTime,
                    Permissions = Permissions(file),
                });
            }

            return entries.OrderByDescending(e => e.IsDirectory).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Follows a link (or checks a typed path) and says whether it is a folder.</summary>
        public bool IsDirectory(string path)
        {
            try { return Client().GetAttributes(path).IsDirectory; }
            catch (SftpPathNotFoundException) { return false; }
        }

        public void Download(RemoteEntry entry, string localFolder, Action<string, long, long> progress, CancellationToken cancel)
        {
            if (!RemotePath.IsSafeLocalName(entry.Name))
                throw new IOException($"The remote name \"{entry.Name}\" cannot be used as a local file name.");

            string target = Path.Combine(localFolder, entry.Name);
            if (entry.IsDirectory || (entry.IsLink && IsDirectory(entry.FullPath)))
            {
                Directory.CreateDirectory(target);
                foreach (RemoteEntry child in List(entry.FullPath))
                {
                    cancel.ThrowIfCancellationRequested();
                    // Links inside a folder are skipped: following them can loop or leave the folder.
                    if (child.IsLink) continue;
                    Download(child, target, progress, cancel);
                }

                return;
            }

            cancel.ThrowIfCancellationRequested();
            long total = entry.Size;
            // Never overwrite a local file: a second download becomes "name (1).ext".
            target = UniqueLocalPath(target);
            try
            {
                using SftpFileStream remote = Client().OpenRead(entry.FullPath);
                using FileStream local = new(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                Copy(remote, local, entry.Name, total, progress, cancel);
            }
            catch
            {
                // Half a file is worse than none: it looks complete in a folder listing.
                try { if (File.Exists(target)) File.Delete(target); } catch (IOException) { /* reported by the original error */ }
                throw;
            }
        }

        // Copies in blocks on the calling thread, so progress arrives in order and a cancel
        // takes effect at the next block instead of after the whole file.
        private static void Copy(Stream source, Stream destination, string name, long total, Action<string, long, long> progress, CancellationToken cancel)
        {
            byte[] buffer = new byte[64 * 1024];
            long done = 0;
            progress?.Invoke(name, 0, total);
            while (true)
            {
                cancel.ThrowIfCancellationRequested();
                int read = source.Read(buffer, 0, buffer.Length);
                if (read <= 0) break;
                destination.Write(buffer, 0, read);
                done += read;
                progress?.Invoke(name, done, total);
            }

            destination.Flush();
        }

        public void Upload(string localPath, string remoteFolder, Action<string, long, long> progress, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            string name = Path.GetFileName(localPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            string target = RemotePath.Combine(remoteFolder, name);

            if (Directory.Exists(localPath))
            {
                if (!Client().Exists(target)) Client().CreateDirectory(target);
                foreach (string child in Directory.EnumerateFileSystemEntries(localPath))
                    Upload(child, target, progress, cancel);
                return;
            }

            long total = new FileInfo(localPath).Length;
            try
            {
                using FileStream local = new(localPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                using SftpFileStream remote = Client().Open(target, FileMode.Create, FileAccess.Write);
                Copy(local, remote, name, total, progress, cancel);
            }
            catch
            {
                // Do not leave a truncated file on the server under the real name.
                try { if (_client is { IsConnected: true } && _client.Exists(target)) _client.DeleteFile(target); }
                catch (Exception) { /* reported by the original error */ }
                throw;
            }
        }

        public static string UniqueLocalPath(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return path;
            string folder = Path.GetDirectoryName(path) ?? string.Empty;
            string name = Path.GetFileNameWithoutExtension(path);
            string extension = Path.GetExtension(path);
            for (int i = 1; i < 10000; i++)
            {
                string candidate = Path.Combine(folder, $"{name} ({i}){extension}");
                if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
            }

            throw new IOException($"Too many copies of {Path.GetFileName(path)} already exist.");
        }

        public void CreateDirectory(string path) => Client().CreateDirectory(path);

        public void Rename(string from, string to) => Client().RenameFile(from, to);

        public void Delete(RemoteEntry entry)
        {
            SftpClient client = Client();
            // A link is removed as a link, never followed: deleting through it would empty its target.
            if (entry.IsDirectory && !entry.IsLink)
            {
                foreach (RemoteEntry child in List(entry.FullPath)) Delete(child);
                client.DeleteDirectory(entry.FullPath);
            }
            else
            {
                client.DeleteFile(entry.FullPath);
            }
        }

        private SftpClient Client() =>
            _client is { IsConnected: true } ? _client : throw new InvalidOperationException("The file panel is not connected.");

        private static string Permissions(ISftpFile file)
        {
            SftpFileAttributes a = file.Attributes;
            if (a == null) return string.Empty;
            char type = file.IsSymbolicLink ? 'l' : file.IsDirectory ? 'd' : '-';
            return string.Concat(type,
                a.OwnerCanRead ? 'r' : '-', a.OwnerCanWrite ? 'w' : '-', a.OwnerCanExecute ? 'x' : '-',
                a.GroupCanRead ? 'r' : '-', a.GroupCanWrite ? 'w' : '-', a.GroupCanExecute ? 'x' : '-',
                a.OthersCanRead ? 'r' : '-', a.OthersCanWrite ? 'w' : '-', a.OthersCanExecute ? 'x' : '-');
        }

        public void Dispose()
        {
            SftpClient client = _client;
            _client = null;
            if (client == null) return;
            try { if (client.IsConnected) client.Disconnect(); } catch (Exception) { /* closing anyway */ }
            client.Dispose();
        }
    }
}
