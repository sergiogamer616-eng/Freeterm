using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace mRemoteNG.Freeterm
{
    /// <summary>
    /// Gives the embedded terminal a <c>.ppk</c> for any supported private key. A key that is
    /// not a .ppk is converted once and the result kept in a folder of the user's profile; the
    /// original file is never changed.
    /// </summary>
    public sealed class PpkKeyCache
    {
        private readonly string _folder;

        public PpkKeyCache(string folder)
        {
            _folder = folder ?? throw new ArgumentNullException(nameof(folder));
        }

        /// <summary>
        /// The path of a .ppk equivalent to <paramref name="keyPath"/>: the same path when it
        /// already is one, otherwise the converted copy.
        /// </summary>
        /// <exception cref="KeyConversionException">The key cannot be converted.</exception>
        /// <exception cref="IOException">The key cannot be read, or the copy cannot be written.</exception>
        public string GetPpkFor(string keyPath)
        {
            string fullPath = Path.GetFullPath(keyPath);
            string text = File.ReadAllText(fullPath);
            if (PuttyKeyConverter.IsPpk(text)) return fullPath;

            // The copy's name changes with the source's path, size and date, so an edited or
            // replaced key is converted again instead of using a stale copy.
            FileInfo info = new(fullPath);
            string identity = $"{fullPath.ToLowerInvariant()}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
            string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)), 0, 8).ToLowerInvariant();
            string target = Path.Combine(_folder, $"{SafeName(Path.GetFileNameWithoutExtension(fullPath))}-{hash}.ppk");
            if (File.Exists(target)) return target;

            string ppk = PuttyKeyConverter.ConvertToPpk(text, Path.GetFileName(fullPath));
            Directory.CreateDirectory(_folder);
            File.WriteAllText(target, ppk, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return target;
        }

        private static string SafeName(string name)
        {
            StringBuilder safe = new();
            foreach (char c in name)
                safe.Append(char.IsLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_');
            return safe.Length == 0 ? "key" : safe.ToString();
        }
    }
}
