using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace mRemoteNG.Freeterm
{
    public enum KeyConversionProblem
    {
        NotAPrivateKey,
        PassphraseProtected,
        UnsupportedKeyType,
        Malformed,
    }

    public sealed class KeyConversionException : Exception
    {
        public KeyConversionProblem Problem { get; }

        public KeyConversionException(KeyConversionProblem problem, string message, Exception inner = null)
            : base(message, inner)
        {
            Problem = problem;
        }
    }

    /// <summary>A private key reduced to what a PuTTY key file stores.</summary>
    public sealed class PrivateKeyData
    {
        public string Algorithm { get; init; } = string.Empty;
        public byte[] PublicBlob { get; init; } = Array.Empty<byte>();
        public byte[] PrivateBlob { get; init; } = Array.Empty<byte>();
        public string Comment { get; init; } = string.Empty;
    }

    /// <summary>
    /// Converts private keys in PEM (PKCS#1, PKCS#8, SEC1) and OpenSSH format to the PuTTY
    /// <c>.ppk</c> format (version 2, unencrypted), which is the only one the embedded
    /// terminal loads. RSA, ECDSA (NIST P-256/384/521) and Ed25519 keys are supported;
    /// passphrase-protected keys are not.
    /// </summary>
    public static class PuttyKeyConverter
    {
        private const string OpenSshBegin = "-----BEGIN OPENSSH PRIVATE KEY-----";
        private const string OpenSshEnd = "-----END OPENSSH PRIVATE KEY-----";
        private const string OpenSshMagic = "openssh-key-v1\0";

        public static bool IsPpk(string keyText) =>
            keyText != null && keyText.TrimStart().StartsWith("PuTTY-User-Key-File-", StringComparison.Ordinal);

        /// <summary>Returns the key as the text of a .ppk file.</summary>
        public static string ConvertToPpk(string keyText, string fallbackComment = "imported-key")
        {
            PrivateKeyData key = Parse(keyText);
            string comment = string.IsNullOrWhiteSpace(key.Comment) ? fallbackComment : key.Comment;
            return WritePpk(key, comment);
        }

        public static PrivateKeyData Parse(string keyText)
        {
            if (string.IsNullOrWhiteSpace(keyText))
                throw new KeyConversionException(KeyConversionProblem.NotAPrivateKey, "The file is empty.");

            if (keyText.Contains(OpenSshBegin, StringComparison.Ordinal))
                return ParseOpenSsh(keyText);

            if (keyText.Contains("ENCRYPTED", StringComparison.Ordinal))
                throw new KeyConversionException(KeyConversionProblem.PassphraseProtected, "The key is protected with a passphrase.");

            if (keyText.Contains("-----BEGIN RSA PRIVATE KEY-----", StringComparison.Ordinal))
                return FromRsaPem(keyText);

            if (keyText.Contains("-----BEGIN EC PRIVATE KEY-----", StringComparison.Ordinal))
                return FromEcPem(keyText);

            if (keyText.Contains("-----BEGIN PRIVATE KEY-----", StringComparison.Ordinal))
            {
                // PKCS#8 does not say the key type up front: try the types it can hold.
                try { return FromRsaPem(keyText); }
                catch (KeyConversionException) { /* not RSA */ }
                try { return FromEcPem(keyText); }
                catch (KeyConversionException) { /* not ECDSA */ }
                throw new KeyConversionException(KeyConversionProblem.UnsupportedKeyType,
                    "Only RSA and ECDSA keys are supported in this PEM format. Save the key in OpenSSH format instead.");
            }

            if (keyText.Contains("-----BEGIN DSA PRIVATE KEY-----", StringComparison.Ordinal))
                throw new KeyConversionException(KeyConversionProblem.UnsupportedKeyType, "DSA keys are not supported.");

            throw new KeyConversionException(KeyConversionProblem.NotAPrivateKey, "The file is not a private key in a known format.");
        }

        /// <summary>Writes an unencrypted PuTTY key file, version 2.</summary>
        public static string WritePpk(PrivateKeyData key, string comment)
        {
            comment = (comment ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
            const string encryption = "none";

            // The MAC covers every field, so a file edited by hand is rejected by PuTTY.
            byte[] macKey = SHA1.HashData(Encoding.ASCII.GetBytes("putty-private-key-file-mac-key"));
            using MemoryStream macData = new();
            WriteString(macData, Encoding.ASCII.GetBytes(key.Algorithm));
            WriteString(macData, Encoding.ASCII.GetBytes(encryption));
            WriteString(macData, Encoding.UTF8.GetBytes(comment));
            WriteString(macData, key.PublicBlob);
            WriteString(macData, key.PrivateBlob);
            string mac = Convert.ToHexString(HMACSHA1.HashData(macKey, macData.ToArray())).ToLowerInvariant();

            List<string> publicLines = Base64Lines(key.PublicBlob);
            List<string> privateLines = Base64Lines(key.PrivateBlob);

            StringBuilder text = new();
            text.Append("PuTTY-User-Key-File-2: ").Append(key.Algorithm).Append("\r\n");
            text.Append("Encryption: ").Append(encryption).Append("\r\n");
            text.Append("Comment: ").Append(comment).Append("\r\n");
            text.Append("Public-Lines: ").Append(publicLines.Count).Append("\r\n");
            foreach (string line in publicLines) text.Append(line).Append("\r\n");
            text.Append("Private-Lines: ").Append(privateLines.Count).Append("\r\n");
            foreach (string line in privateLines) text.Append(line).Append("\r\n");
            text.Append("Private-MAC: ").Append(mac).Append("\r\n");
            return text.ToString();
        }

        #region PEM

        private static PrivateKeyData FromRsaPem(string pem)
        {
            RSAParameters p;
            try
            {
                using RSA rsa = RSA.Create();
                rsa.ImportFromPem(pem);
                p = rsa.ExportParameters(includePrivateParameters: true);
            }
            catch (Exception ex) when (ex is CryptographicException or ArgumentException)
            {
                throw new KeyConversionException(KeyConversionProblem.Malformed, "The RSA key could not be read.", ex);
            }

            using MemoryStream publicBlob = new();
            WriteString(publicBlob, Encoding.ASCII.GetBytes("ssh-rsa"));
            WriteMpint(publicBlob, p.Exponent);
            WriteMpint(publicBlob, p.Modulus);

            using MemoryStream privateBlob = new();
            WriteMpint(privateBlob, p.D);
            WriteMpint(privateBlob, p.P);
            WriteMpint(privateBlob, p.Q);
            WriteMpint(privateBlob, p.InverseQ);

            return new PrivateKeyData { Algorithm = "ssh-rsa", PublicBlob = publicBlob.ToArray(), PrivateBlob = privateBlob.ToArray() };
        }

        private static PrivateKeyData FromEcPem(string pem)
        {
            ECParameters p;
            try
            {
                using ECDsa ec = ECDsa.Create();
                ec.ImportFromPem(pem);
                p = ec.ExportParameters(includePrivateParameters: true);
            }
            catch (Exception ex) when (ex is CryptographicException or ArgumentException)
            {
                throw new KeyConversionException(KeyConversionProblem.Malformed, "The ECDSA key could not be read.", ex);
            }

            string curve = (p.Q.X?.Length ?? 0) switch
            {
                32 => "nistp256",
                48 => "nistp384",
                66 => "nistp521",
                _ => throw new KeyConversionException(KeyConversionProblem.UnsupportedKeyType, "Only the NIST P-256, P-384 and P-521 curves are supported."),
            };
            string algorithm = "ecdsa-sha2-" + curve;

            byte[] point = new byte[1 + p.Q.X.Length + p.Q.Y.Length];
            point[0] = 0x04;   // uncompressed point
            Buffer.BlockCopy(p.Q.X, 0, point, 1, p.Q.X.Length);
            Buffer.BlockCopy(p.Q.Y, 0, point, 1 + p.Q.X.Length, p.Q.Y.Length);

            using MemoryStream publicBlob = new();
            WriteString(publicBlob, Encoding.ASCII.GetBytes(algorithm));
            WriteString(publicBlob, Encoding.ASCII.GetBytes(curve));
            WriteString(publicBlob, point);

            using MemoryStream privateBlob = new();
            WriteMpint(privateBlob, p.D);

            return new PrivateKeyData { Algorithm = algorithm, PublicBlob = publicBlob.ToArray(), PrivateBlob = privateBlob.ToArray() };
        }

        #endregion

        #region OpenSSH

        private static PrivateKeyData ParseOpenSsh(string keyText)
        {
            int begin = keyText.IndexOf(OpenSshBegin, StringComparison.Ordinal) + OpenSshBegin.Length;
            int end = keyText.IndexOf(OpenSshEnd, begin, StringComparison.Ordinal);
            if (end < 0) throw new KeyConversionException(KeyConversionProblem.Malformed, "The OpenSSH key has no end marker.");

            byte[] data;
            try
            {
                data = Convert.FromBase64String(new string(keyText.Substring(begin, end - begin).Where(c => !char.IsWhiteSpace(c)).ToArray()));
            }
            catch (FormatException ex)
            {
                throw new KeyConversionException(KeyConversionProblem.Malformed, "The OpenSSH key is not valid base64.", ex);
            }

            try
            {
                Reader reader = new(data);
                byte[] magic = Encoding.ASCII.GetBytes(OpenSshMagic);
                if (!reader.ReadRaw(magic.Length).SequenceEqual(magic))
                    throw new KeyConversionException(KeyConversionProblem.Malformed, "The OpenSSH key has an unknown header.");

                string cipher = Encoding.ASCII.GetString(reader.ReadString());
                reader.ReadString();   // KDF name
                reader.ReadString();   // KDF options
                uint count = reader.ReadUInt32();
                if (count != 1)
                    throw new KeyConversionException(KeyConversionProblem.UnsupportedKeyType, "Files holding more than one key are not supported.");

                byte[] publicBlob = reader.ReadString();
                byte[] privateSection = reader.ReadString();
                if (cipher != "none")
                    throw new KeyConversionException(KeyConversionProblem.PassphraseProtected, "The key is protected with a passphrase.");

                Reader priv = new(privateSection);
                if (priv.ReadUInt32() != priv.ReadUInt32())
                    throw new KeyConversionException(KeyConversionProblem.Malformed, "The OpenSSH key failed its integrity check.");

                string algorithm = Encoding.ASCII.GetString(priv.ReadString());
                using MemoryStream privateBlob = new();

                if (algorithm == "ssh-rsa")
                {
                    priv.ReadString();                    // n
                    priv.ReadString();                    // e
                    byte[] d = priv.ReadString();
                    byte[] iqmp = priv.ReadString();
                    byte[] p = priv.ReadString();
                    byte[] q = priv.ReadString();
                    // Already encoded as SSH big integers: only the order differs in a .ppk.
                    WriteString(privateBlob, d);
                    WriteString(privateBlob, p);
                    WriteString(privateBlob, q);
                    WriteString(privateBlob, iqmp);
                }
                else if (algorithm == "ssh-ed25519")
                {
                    priv.ReadString();                    // public key
                    byte[] secret = priv.ReadString();    // 32-byte seed followed by the public key
                    if (secret.Length < 32)
                        throw new KeyConversionException(KeyConversionProblem.Malformed, "The Ed25519 key is too short.");
                    WriteString(privateBlob, secret.Take(32).ToArray());
                }
                else if (algorithm.StartsWith("ecdsa-sha2-nistp", StringComparison.Ordinal))
                {
                    priv.ReadString();                    // curve name
                    priv.ReadString();                    // public point
                    WriteString(privateBlob, priv.ReadString());
                }
                else
                {
                    throw new KeyConversionException(KeyConversionProblem.UnsupportedKeyType, $"Keys of type {algorithm} are not supported.");
                }

                string comment = Encoding.UTF8.GetString(priv.ReadString());
                return new PrivateKeyData { Algorithm = algorithm, PublicBlob = publicBlob, PrivateBlob = privateBlob.ToArray(), Comment = comment };
            }
            catch (EndOfStreamException ex)
            {
                throw new KeyConversionException(KeyConversionProblem.Malformed, "The OpenSSH key is truncated.", ex);
            }
        }

        private sealed class Reader
        {
            private readonly byte[] _data;
            private int _position;

            public Reader(byte[] data) => _data = data;

            public byte[] ReadRaw(int length)
            {
                if (length < 0 || _position + (long)length > _data.Length) throw new EndOfStreamException();
                byte[] result = new byte[length];
                Buffer.BlockCopy(_data, _position, result, 0, length);
                _position += length;
                return result;
            }

            public uint ReadUInt32()
            {
                byte[] b = ReadRaw(4);
                return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
            }

            public byte[] ReadString()
            {
                uint length = ReadUInt32();
                if (length > int.MaxValue) throw new EndOfStreamException();
                return ReadRaw((int)length);
            }
        }

        #endregion

        #region SSH wire encoding

        private static void WriteUInt32(Stream stream, uint value)
        {
            stream.WriteByte((byte)(value >> 24));
            stream.WriteByte((byte)(value >> 16));
            stream.WriteByte((byte)(value >> 8));
            stream.WriteByte((byte)value);
        }

        private static void WriteString(Stream stream, byte[] value)
        {
            WriteUInt32(stream, (uint)value.Length);
            stream.Write(value, 0, value.Length);
        }

        // An unsigned big-endian number as an SSH "mpint": no leading zeros, and one zero byte
        // in front when the top bit is set so it is not read as negative.
        private static void WriteMpint(Stream stream, byte[] unsignedBigEndian)
        {
            int start = 0;
            while (start < unsignedBigEndian.Length - 1 && unsignedBigEndian[start] == 0) start++;
            int length = unsignedBigEndian.Length - start;
            bool pad = (unsignedBigEndian[start] & 0x80) != 0;
            WriteUInt32(stream, (uint)(length + (pad ? 1 : 0)));
            if (pad) stream.WriteByte(0);
            stream.Write(unsignedBigEndian, start, length);
        }

        private static List<string> Base64Lines(byte[] data)
        {
            string base64 = Convert.ToBase64String(data);
            List<string> lines = new();
            for (int i = 0; i < base64.Length; i += 64)
                lines.Add(base64.Substring(i, Math.Min(64, base64.Length - i)));
            return lines;
        }

        #endregion
    }
}
