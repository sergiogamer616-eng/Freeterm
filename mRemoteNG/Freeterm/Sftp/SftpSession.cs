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
            SftpClient client = SshConnector.Connect(_endpoint, _knownHosts, info => new SftpClient(info));
            _client = client;
            HomeDirectory = RemotePath.Normalize(client.WorkingDirectory);
        }

        public void CreateFile(string path)
        {
            SftpClient client = Client();
            if (client.Exists(path)) throw new IOException($"\"{RemotePath.FileName(path)}\" already exists.");
            using SftpFileStream stream = client.Open(path, FileMode.CreateNew, FileAccess.Write);
        }

        /// <summary>Reads a whole remote file; refuses files larger than <paramref name="maxBytes"/>.</summary>
        public byte[] ReadFile(string path, int maxBytes)
        {
            SftpClient client = Client();
            long length = client.GetAttributes(path).Size;
            if (length > maxBytes) throw new IOException($"The file is larger than {maxBytes / (1024 * 1024)} MB.");
            using SftpFileStream remote = client.OpenRead(path);
            using MemoryStream buffer = new();
            remote.CopyTo(buffer);
            return buffer.ToArray();
        }

        /// <summary>Replaces a remote file's content, keeping the file itself (owner and permissions stay).</summary>
        public void WriteFile(string path, byte[] content)
        {
            using SftpFileStream remote = Client().Open(path, FileMode.Create, FileAccess.Write);
            remote.Write(content, 0, content.Length);
            remote.Flush();
        }

        /// <summary>Sets the permission bits from an octal text such as "644" or "0755".</summary>
        public void ChangePermissions(string path, string octal)
        {
            Client().ChangePermissions(path, ParseMode(octal));
        }

        public static short ParseMode(string octal)
        {
            octal = (octal ?? string.Empty).Trim();
            if (octal.Length is < 3 or > 4) throw new FormatException("Permissions are three or four octal digits, for example 644.");
            foreach (char digit in octal)
                if (digit is < '0' or > '7') throw new FormatException("Permissions are three or four octal digits, for example 644.");
            // SSH.NET takes the digits as a decimal number: 755 means rwxr-xr-x.
            return short.Parse(octal);
        }

        /// <summary>The permission digits ("755") of the "drwxr-xr-x" text shown in the listing.</summary>
        public static string ModeOf(string permissions)
        {
            if (permissions == null || permissions.Length != 10) return string.Empty;
            char[] digits = new char[3];
            for (int group = 0; group < 3; group++)
            {
                int value = 0;
                if (permissions[1 + group * 3] != '-') value += 4;
                if (permissions[2 + group * 3] != '-') value += 2;
                if (permissions[3 + group * 3] != '-') value += 1;
                digits[group] = (char)('0' + value);
            }

            return new string(digits);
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

        private readonly object _reconnectLock = new();

        // The connection in use. One that was dropped (idle timeout, network change) is opened again
        // here, so the operation that found it closed still goes through.
        private SftpClient Client()
        {
            SftpClient client = _client;
            if (client is { IsConnected: true }) return client;
            if (client == null) throw new InvalidOperationException("The file panel is not connected.");

            lock (_reconnectLock)
            {
                if (_client is { IsConnected: true }) return _client;
                if (_client == null) throw new InvalidOperationException("The file panel is not connected.");
                SftpClient fresh = SshConnector.Connect(_endpoint, _knownHosts, info => new SftpClient(info));
                SftpClient old = _client;
                _client = fresh;
                Reconnections++;
                try { old.Dispose(); } catch (Exception) { /* it was broken already */ }
                return fresh;
            }
        }

        /// <summary>How many times a dropped connection was opened again.</summary>
        public int Reconnections { get; private set; }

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
