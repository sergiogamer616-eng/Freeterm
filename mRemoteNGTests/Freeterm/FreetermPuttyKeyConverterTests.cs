using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using mRemoteNG.Freeterm;
using NUnit.Framework;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Security;

namespace mRemoteNGTests.Freeterm;

public class FreetermPuttyKeyConverterTests
{
    // An independent reader: if SSH.NET accepts the file, the layout and the MAC are right.
    private static void AssertReadableByAnotherImplementation(string ppk)
    {
        using MemoryStream stream = new(Encoding.UTF8.GetBytes(ppk));
        Assert.DoesNotThrow(() => { using Renci.SshNet.PrivateKeyFile key = new(stream); });
    }

    private static byte[] SshString(byte[] value)
    {
        byte[] result = new byte[4 + value.Length];
        result[0] = (byte)(value.Length >> 24);
        result[1] = (byte)(value.Length >> 16);
        result[2] = (byte)(value.Length >> 8);
        result[3] = (byte)value.Length;
        Buffer.BlockCopy(value, 0, result, 4, value.Length);
        return result;
    }

    private static byte[] Mpint(byte[] unsigned)
    {
        byte[] trimmed = unsigned.SkipWhile(b => b == 0).ToArray();
        if (trimmed.Length == 0) trimmed = new byte[] { 0 };
        return (trimmed[0] & 0x80) != 0 ? new byte[] { 0 }.Concat(trimmed).ToArray() : trimmed;
    }

    private static byte[] Concat(params byte[][] parts) => parts.SelectMany(part => part).ToArray();

    // Builds an unencrypted OpenSSH private key file around the given key-specific fields.
    private static string OpenSshFile(string algorithm, byte[] publicBlob, byte[] privateFields, string comment)
    {
        byte[] check = { 1, 2, 3, 4 };
        byte[] privateSection = Concat(check, check, SshString(Encoding.ASCII.GetBytes(algorithm)), privateFields, SshString(Encoding.UTF8.GetBytes(comment)));
        int padding = (8 - privateSection.Length % 8) % 8;
        privateSection = Concat(privateSection, Enumerable.Range(1, padding).Select(i => (byte)i).ToArray());

        byte[] file = Concat(
            Encoding.ASCII.GetBytes("openssh-key-v1\0"),
            SshString(Encoding.ASCII.GetBytes("none")),
            SshString(Encoding.ASCII.GetBytes("none")),
            SshString(Array.Empty<byte>()),
            new byte[] { 0, 0, 0, 1 },
            SshString(publicBlob),
            SshString(privateSection));

        string base64 = Convert.ToBase64String(file);
        StringBuilder text = new("-----BEGIN OPENSSH PRIVATE KEY-----\n");
        for (int i = 0; i < base64.Length; i += 70) text.Append(base64, i, Math.Min(70, base64.Length - i)).Append('\n');
        return text.Append("-----END OPENSSH PRIVATE KEY-----\n").ToString();
    }

    [Test]
    public void RsaPkcs1PemBecomesAReadablePpk()
    {
        using RSA rsa = RSA.Create(2048);
        string ppk = PuttyKeyConverter.ConvertToPpk(rsa.ExportRSAPrivateKeyPem(), "my key");

        Assert.That(ppk, Does.StartWith("PuTTY-User-Key-File-2: ssh-rsa\r\nEncryption: none\r\nComment: my key\r\n"));
        Assert.That(PuttyKeyConverter.IsPpk(ppk), Is.True);
        AssertReadableByAnotherImplementation(ppk);
    }

    [Test]
    public void RsaPkcs8PemBecomesAReadablePpk()
    {
        using RSA rsa = RSA.Create(2048);
        AssertReadableByAnotherImplementation(PuttyKeyConverter.ConvertToPpk(rsa.ExportPkcs8PrivateKeyPem()));
    }

    [Test]
    public void RsaBlobsHoldTheKeyNumbersInPuttyOrder()
    {
        using RSA rsa = RSA.Create(2048);
        RSAParameters p = rsa.ExportParameters(true);
        PrivateKeyData key = PuttyKeyConverter.Parse(rsa.ExportRSAPrivateKeyPem());

        byte[] expectedPublic = Concat(SshString(Encoding.ASCII.GetBytes("ssh-rsa")), SshString(Mpint(p.Exponent)), SshString(Mpint(p.Modulus)));
        byte[] expectedPrivate = Concat(SshString(Mpint(p.D)), SshString(Mpint(p.P)), SshString(Mpint(p.Q)), SshString(Mpint(p.InverseQ)));
        Assert.That(key.PublicBlob, Is.EqualTo(expectedPublic));
        Assert.That(key.PrivateBlob, Is.EqualTo(expectedPrivate));
    }

    [Test]
    public void EcdsaPemBecomesAReadablePpk()
    {
        using ECDsa ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        string ppk = PuttyKeyConverter.ConvertToPpk(ec.ExportECPrivateKeyPem());
        Assert.That(ppk, Does.StartWith("PuTTY-User-Key-File-2: ecdsa-sha2-nistp256\r\n"));
        AssertReadableByAnotherImplementation(ppk);
    }

    [Test]
    public void OpenSshEd25519BecomesAReadablePpkAndKeepsItsComment()
    {
        Ed25519PrivateKeyParameters secret = new(new SecureRandom());
        byte[] seed = secret.GetEncoded();
        byte[] pub = secret.GeneratePublicKey().GetEncoded();
        byte[] publicBlob = Concat(SshString(Encoding.ASCII.GetBytes("ssh-ed25519")), SshString(pub));
        string file = OpenSshFile("ssh-ed25519", publicBlob, Concat(SshString(pub), SshString(Concat(seed, pub))), "ops@laptop");

        PrivateKeyData key = PuttyKeyConverter.Parse(file);
        Assert.That(key.Algorithm, Is.EqualTo("ssh-ed25519"));
        Assert.That(key.Comment, Is.EqualTo("ops@laptop"));
        Assert.That(key.PublicBlob, Is.EqualTo(publicBlob));
        Assert.That(key.PrivateBlob, Is.EqualTo(SshString(seed)));

        string ppk = PuttyKeyConverter.ConvertToPpk(file);
        Assert.That(ppk, Does.Contain("Comment: ops@laptop\r\n"));
        AssertReadableByAnotherImplementation(ppk);
    }

    [Test]
    public void OpenSshRsaBecomesAReadablePpk()
    {
        using RSA rsa = RSA.Create(2048);
        RSAParameters p = rsa.ExportParameters(true);
        byte[] publicBlob = Concat(SshString(Encoding.ASCII.GetBytes("ssh-rsa")), SshString(Mpint(p.Exponent)), SshString(Mpint(p.Modulus)));
        byte[] fields = Concat(SshString(Mpint(p.Modulus)), SshString(Mpint(p.Exponent)), SshString(Mpint(p.D)),
            SshString(Mpint(p.InverseQ)), SshString(Mpint(p.P)), SshString(Mpint(p.Q)));
        string file = OpenSshFile("ssh-rsa", publicBlob, fields, "front");

        PrivateKeyData fromOpenSsh = PuttyKeyConverter.Parse(file);
        PrivateKeyData fromPem = PuttyKeyConverter.Parse(rsa.ExportRSAPrivateKeyPem());
        Assert.That(fromOpenSsh.PublicBlob, Is.EqualTo(fromPem.PublicBlob));
        Assert.That(fromOpenSsh.PrivateBlob, Is.EqualTo(fromPem.PrivateBlob));
        AssertReadableByAnotherImplementation(PuttyKeyConverter.ConvertToPpk(file));
    }

    [Test]
    public void PassphraseProtectedKeysAreRefusedWithThatReason()
    {
        using RSA rsa = RSA.Create(2048);
        string encrypted = rsa.ExportEncryptedPkcs8PrivateKeyPem("secret".AsSpan(),
            new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 1000));
        KeyConversionException error = Assert.Throws<KeyConversionException>(() => PuttyKeyConverter.ConvertToPpk(encrypted));
        Assert.That(error.Problem, Is.EqualTo(KeyConversionProblem.PassphraseProtected));
    }

    [Test]
    public void SomethingThatIsNotAKeyIsRefused()
    {
        KeyConversionException error = Assert.Throws<KeyConversionException>(() => PuttyKeyConverter.ConvertToPpk("hello world"));
        Assert.That(error.Problem, Is.EqualTo(KeyConversionProblem.NotAPrivateKey));
        Assert.That(Assert.Throws<KeyConversionException>(() => PuttyKeyConverter.ConvertToPpk("-----BEGIN OPENSSH PRIVATE KEY-----\nAAAA\n-----END OPENSSH PRIVATE KEY-----")).Problem,
            Is.EqualTo(KeyConversionProblem.Malformed));
    }
}

public class FreetermPpkKeyCacheTests
{
    private string _folder;

    [SetUp]
    public void Setup()
    {
        _folder = Path.Combine(Path.GetTempPath(), "freeterm-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void Teardown()
    {
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { /* best effort */ }
    }

    [Test]
    public void ConvertsOnceLeavesTheOriginalAndReusesTheCopy()
    {
        using RSA rsa = RSA.Create(2048);
        string pemPath = Path.Combine(_folder, "clave explotacion.pem");
        string pem = rsa.ExportRSAPrivateKeyPem();
        File.WriteAllText(pemPath, pem);
        PpkKeyCache cache = new(Path.Combine(_folder, "cache"));

        string first = cache.GetPpkFor(pemPath);
        DateTime written = File.GetLastWriteTimeUtc(first);
        string second = cache.GetPpkFor(pemPath);

        Assert.That(first, Does.EndWith(".ppk"));
        Assert.That(second, Is.EqualTo(first));
        Assert.That(File.GetLastWriteTimeUtc(second), Is.EqualTo(written));
        Assert.That(PuttyKeyConverter.IsPpk(File.ReadAllText(first)), Is.True);
        Assert.That(File.ReadAllText(pemPath), Is.EqualTo(pem));
    }

    [Test]
    public void APpkIsUsedAsIs()
    {
        using RSA rsa = RSA.Create(2048);
        string ppkPath = Path.Combine(_folder, "already.ppk");
        File.WriteAllText(ppkPath, PuttyKeyConverter.ConvertToPpk(rsa.ExportRSAPrivateKeyPem()));
        PpkKeyCache cache = new(Path.Combine(_folder, "cache"));

        Assert.That(cache.GetPpkFor(ppkPath), Is.EqualTo(Path.GetFullPath(ppkPath)));
        Assert.That(Directory.Exists(Path.Combine(_folder, "cache")), Is.False);
    }

    [Test]
    public void AChangedKeyIsConvertedAgain()
    {
        string pemPath = Path.Combine(_folder, "rotating.pem");
        PpkKeyCache cache = new(Path.Combine(_folder, "cache"));

        using (RSA rsa = RSA.Create(2048)) File.WriteAllText(pemPath, rsa.ExportRSAPrivateKeyPem());
        string first = cache.GetPpkFor(pemPath);
        using (RSA rsa = RSA.Create(3072)) File.WriteAllText(pemPath, rsa.ExportRSAPrivateKeyPem());
        File.SetLastWriteTimeUtc(pemPath, DateTime.UtcNow.AddMinutes(1));
        string second = cache.GetPpkFor(pemPath);

        Assert.That(second, Is.Not.EqualTo(first));
    }
}
