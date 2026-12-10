using System;
using System.IO;
using System.Threading;

namespace mRemoteNG.Freeterm.Servers
{
    /// <summary>What the embedded file servers share: a folder to serve, a port, and start/stop.</summary>
    public abstract class FileServerBase : IDisposable
    {
        private CancellationTokenSource _cancel;

        public abstract string Name { get; }
        public abstract int DefaultPort { get; }
        public bool IsRunning => _cancel != null;
        public int Port { get; private set; }
        public string Root { get; private set; } = string.Empty;

        /// <summary>Raised from worker threads with one line per request served or refused.</summary>
        public event Action<string> Activity;

        public void Start(string root, int port)
        {
            if (IsRunning) throw new InvalidOperationException($"The {Name} server is already running.");
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) throw new DirectoryNotFoundException("The folder to serve does not exist.");
            if (port is < 0 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));

            Root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            CancellationTokenSource cancel = new();
            try { Port = Open(port, cancel.Token); }
            catch
            {
                cancel.Dispose();
                throw;
            }

            _cancel = cancel;
        }

        public void Stop()
        {
            CancellationTokenSource cancel = Interlocked.Exchange(ref _cancel, null);
            if (cancel == null) return;
            cancel.Cancel();
            try { Close(); } catch (Exception) { /* closing anyway */ }
            cancel.Dispose();
        }

        /// <summary>Starts listening and returns the port in use (the system picks one when 0 is asked for).</summary>
        protected abstract int Open(int port, CancellationToken cancel);

        protected abstract void Close();

        protected void Report(string line) => Activity?.Invoke(line);

        /// <summary>
        /// The local file or folder a client's path stands for, or null when the path would
        /// leave the served folder. Every server resolves every path through here.
        /// </summary>
        public string Resolve(string clientPath) => ResolveUnder(Root, clientPath);

        public static string ResolveUnder(string root, string clientPath)
        {
            if (string.IsNullOrEmpty(root) || clientPath == null || clientPath.IndexOf('\0') >= 0) return null;
            string relative = clientPath.Replace('\\', '/').TrimStart('/');
            // A drive letter or a stream name would let a path point somewhere else on Windows.
            if (relative.Contains(':')) return null;
            string full;
            try { full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar))); }
            catch (Exception) { return null; }
            string prefix = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            bool inside = full.Equals(root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase) ||
                          full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
            return inside ? full : null;
        }

        public void Dispose() => Stop();
    }
}
