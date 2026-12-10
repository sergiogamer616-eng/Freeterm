using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace mRemoteNG.Freeterm.Sftp
{
    public enum HostKeyVerdict
    {
        /// <summary>First time this server is seen: the key was remembered.</summary>
        NewAndRemembered,
        /// <summary>Same key as last time.</summary>
        Match,
        /// <summary>A different key than the one remembered: the server may not be who it claims.</summary>
        Changed,
    }

    /// <summary>
    /// Remembers the host key of each server the file panel connects to and notices when it
    /// changes. One line per server: <c>host:port algorithm fingerprint</c>.
    /// </summary>
    public sealed class KnownHostsStore
    {
        private readonly string _file;
        private readonly object _lock = new();

        public KnownHostsStore(string file)
        {
            _file = file ?? throw new ArgumentNullException(nameof(file));
        }

        public HostKeyVerdict Check(string host, int port, string algorithm, string fingerprint)
        {
            string id = Id(host, port);
            lock (_lock)
            {
                Dictionary<string, List<(string Algorithm, string Fingerprint)>> known = Load();
                if (known.TryGetValue(id, out List<(string Algorithm, string Fingerprint)> keys))
                {
                    foreach ((string knownAlgorithm, string knownFingerprint) in keys)
                    {
                        if (!string.Equals(knownAlgorithm, algorithm, StringComparison.Ordinal)) continue;
                        return string.Equals(knownFingerprint, fingerprint, StringComparison.Ordinal)
                            ? HostKeyVerdict.Match
                            : HostKeyVerdict.Changed;
                    }

                    // A server known by one key type that now offers another is treated as changed:
                    // silently adding it would let an impostor in with a key of a different type.
                    return HostKeyVerdict.Changed;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_file)) ?? ".");
                File.AppendAllText(_file, $"{id} {algorithm} {fingerprint}{Environment.NewLine}", new UTF8Encoding(false));
                return HostKeyVerdict.NewAndRemembered;
            }
        }

        /// <summary>Forgets a server, so the next connection remembers whatever key it offers.</summary>
        public void Forget(string host, int port)
        {
            string id = Id(host, port);
            lock (_lock)
            {
                if (!File.Exists(_file)) return;
                List<string> kept = new();
                foreach (string line in File.ReadAllLines(_file))
                    if (!line.StartsWith(id + " ", StringComparison.Ordinal)) kept.Add(line);
                File.WriteAllLines(_file, kept, new UTF8Encoding(false));
            }
        }

        private static string Id(string host, int port) => $"{(host ?? string.Empty).Trim().ToLowerInvariant()}:{port}";

        private Dictionary<string, List<(string, string)>> Load()
        {
            Dictionary<string, List<(string, string)>> known = new(StringComparer.Ordinal);
            if (!File.Exists(_file)) return known;
            foreach (string line in File.ReadAllLines(_file))
            {
                string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 3) continue;
                if (!known.TryGetValue(parts[0], out List<(string, string)> keys))
                    known[parts[0]] = keys = new List<(string, string)>();
                keys.Add((parts[1], parts[2]));
            }

            return known;
        }
    }
}
