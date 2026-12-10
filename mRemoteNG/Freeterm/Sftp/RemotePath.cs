using System;
using System.Collections.Generic;

namespace mRemoteNG.Freeterm.Sftp
{
    /// <summary>Path arithmetic for remote (POSIX) paths, which never use the local separator.</summary>
    public static class RemotePath
    {
        public static string Combine(string directory, string name)
        {
            if (string.IsNullOrEmpty(name)) return Normalize(directory);
            if (name.StartsWith("/", StringComparison.Ordinal)) return Normalize(name);
            string dir = string.IsNullOrEmpty(directory) ? "/" : directory;
            return Normalize(dir.EndsWith("/", StringComparison.Ordinal) ? dir + name : dir + "/" + name);
        }

        public static string Parent(string path)
        {
            string normalized = Normalize(path);
            if (normalized == "/") return "/";
            int slash = normalized.LastIndexOf('/');
            return slash <= 0 ? "/" : normalized.Substring(0, slash);
        }

        public static string FileName(string path)
        {
            string normalized = Normalize(path);
            if (normalized == "/") return "/";
            return normalized.Substring(normalized.LastIndexOf('/') + 1);
        }

        /// <summary>An absolute path without ".", "..", doubled or trailing slashes.</summary>
        public static string Normalize(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "/";
            List<string> parts = new();
            foreach (string part in path.Trim().Split('/'))
            {
                if (part.Length == 0 || part == ".") continue;
                if (part == "..")
                {
                    if (parts.Count > 0) parts.RemoveAt(parts.Count - 1);
                    continue;
                }

                parts.Add(part);
            }

            return "/" + string.Join("/", parts);
        }

        /// <summary>True when a name is safe to create locally: one path segment, no traversal.</summary>
        public static bool IsSafeLocalName(string name) =>
            !string.IsNullOrWhiteSpace(name) && name != "." && name != ".." &&
            name.IndexOfAny(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }) < 0 &&
            name.IndexOf('\0') < 0;
    }
}
