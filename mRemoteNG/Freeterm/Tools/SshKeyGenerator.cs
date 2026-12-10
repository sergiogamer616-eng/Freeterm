using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Security;

namespace mRemoteNG.Freeterm.Toolbox
{
    public enum SshKeyType { Ed25519, Rsa2048, Rsa3072, Rsa4096, EcdsaP256, EcdsaP384, EcdsaP521 }

    public sealed class GeneratedSshKey
    {
        /// <summary>Private key as text: OpenSSH format for Ed25519, PEM for RSA and ECDSA.</summary>
        public string PrivateKey { get; init; } = string.Empty;
        /// <summary>The same private key as an unencrypted PuTTY .ppk file.</summary>
        public string PuttyKey { get; init; } = string.Empty;
        /// <summary>One line for <c>authorized_keys</c>.</summary>
        public string PublicKey { get; init; } = string.Empty;
        /// <summary>SHA256 fingerprint, as <c>ssh-keygen -l</c> prints it.</summary>
        public string Fingerprint { get; init; } = string.Empty;
    }

    /// <summary>Creates SSH key pairs. Keys are not protected with a passphrase.</summary>
    public static class SshKeyGenerator
    {
        public static GeneratedSshKey Generate(SshKeyType type, string comment)
        {
            comment = (comment ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
            string privateText = type switch
            {
                SshKeyType.Ed25519 => GenerateEd25519(comment),
                SshKeyType.Rsa2048 => GenerateRsa(2048),
                SshKeyType.Rsa3072 => GenerateRsa(3072),
                SshKeyType.Rsa4096 => GenerateRsa(4096),
                SshKeyType.EcdsaP256 => GenerateEcdsa(ECCurve.NamedCurves.nistP256),
                SshKeyType.EcdsaP384 => GenerateEcdsa(ECCurve.NamedCurves.nistP384),
                SshKeyType.EcdsaP521 => GenerateEcdsa(ECCurve.NamedCurves.nistP521),
                _ => throw new ArgumentOutOfRangeException(nameof(type)),
            };

            // The converter already knows how to read every format written here, and yields the public half.
            PrivateKeyData data = PuttyKeyConverter.Parse(privateText);
            string publicLine = data.Algorithm + " " + Convert.ToBase64String(data.PublicBlob) + (comment.Length > 0 ? " " + comment : string.Empty);
            string fingerprint = "SHA256:" + Convert.ToBase64String(SHA256.HashData(data.PublicBlob)).TrimEnd('=');

            return new GeneratedSshKey
            {
                PrivateKey = privateText,
                PuttyKey = PuttyKeyConverter.WritePpk(data, comment.Length > 0 ? comment : "freeterm-key"),
                PublicKey = publicLine,
                Fingerprint = fingerprint,
            };
        }

        private static string GenerateRsa(int bits)
        {
            using RSA rsa = RSA.Create(bits);
            return rsa.ExportRSAPrivateKeyPem() + "\n";
        }

        private static string GenerateEcdsa(ECCurve curve)
        {
            using ECDsa ecdsa = ECDsa.Create(curve);
            return ecdsa.ExportECPrivateKeyPem() + "\n";
        }

        private static string GenerateEd25519(string comment)
        {
            Ed25519KeyPairGenerator generator = new();
            generator.Init(new Ed25519KeyGenerationParameters(new SecureRandom()));
            var pair = generator.GenerateKeyPair();
            byte[] publicKey = ((Ed25519PublicKeyParameters)pair.Public).GetEncoded();
            byte[] seed = ((Ed25519PrivateKeyParameters)pair.Private).GetEncoded();
            return WriteOpenSshEd25519(publicKey, seed, comment);
        }

        /// <summary>Writes an unencrypted "openssh-key-v1" file for an Ed25519 key.</summary>
        internal static string WriteOpenSshEd25519(byte[] publicKey, byte[] seed, string comment)
        {
            byte[] keyType = Encoding.ASCII.GetBytes("ssh-ed25519");

            using MemoryStream publicBlob = new();
            WriteString(publicBlob, keyType);
            WriteString(publicBlob, publicKey);

            byte[] check = RandomNumberGenerator.GetBytes(4);
            using MemoryStream secret = new();
            secret.Write(check);
            secret.Write(check);
            WriteString(secret, keyType);
            WriteString(secret, publicKey);
            byte[] both = new byte[seed.Length + publicKey.Length];
            Buffer.BlockCopy(seed, 0, both, 0, seed.Length);
            Buffer.BlockCopy(publicKey, 0, both, seed.Length, publicKey.Length);
            WriteString(secret, both);
            WriteString(secret, Encoding.UTF8.GetBytes(comment ?? string.Empty));
            for (byte pad = 1; secret.Length % 8 != 0; pad++) secret.WriteByte(pad);

            using MemoryStream file = new();
            file.Write(Encoding.ASCII.GetBytes("openssh-key-v1\0"));
            WriteString(file, Encoding.ASCII.GetBytes("none"));
            WriteString(file, Encoding.ASCII.GetBytes("none"));
            WriteString(file, Array.Empty<byte>());
            WriteUInt32(file, 1);
            WriteString(file, publicBlob.ToArray());
            WriteString(file, secret.ToArray());

            StringBuilder text = new("-----BEGIN OPENSSH PRIVATE KEY-----\n");
            string base64 = Convert.ToBase64String(file.ToArray());
            for (int i = 0; i < base64.Length; i += 70) text.Append(base64, i, Math.Min(70, base64.Length - i)).Append('\n');
            return text.Append("-----END OPENSSH PRIVATE KEY-----\n").ToString();
        }

        private static void WriteUInt32(Stream stream, uint value)
        {
            stream.WriteByte((byte)(value >> 24));
            stream.WriteByte((byte)(value >> 16));
            stream.WriteByte((byte)(value >> 8));
            stream.WriteByte((byte)value);
        }

        private static void WriteString(Stream stream, byte[] data)
        {
            WriteUInt32(stream, (uint)data.Length);
            stream.Write(data, 0, data.Length);
        }
    }
}
