using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using mRemoteNG.Freeterm.Sftp;
using NUnit.Framework;

namespace mRemoteNGTests.Freeterm;

/// <summary>
/// Talks to a real SSH server. Runs only where FREETERM_SFTP_HOST, FREETERM_SFTP_USER and
/// FREETERM_SFTP_KEY are set (the build sets them for a server it starts on the runner).
/// </summary>
public class FreetermSftpIntegrationTests
{
    private string _local;
    private string _knownHosts;
    private SftpEndpoint _endpoint;

    [SetUp]
    public void Setup()
    {
        string host = Environment.GetEnvironmentVariable("FREETERM_SFTP_HOST");
        string user = Environment.GetEnvironmentVariable("FREETERM_SFTP_USER");
        string key = Environment.GetEnvironmentVariable("FREETERM_SFTP_KEY");
        if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(user) || string.IsNullOrEmpty(key))
            Assert.Ignore("No test SSH server configured.");

        _endpoint = new SftpEndpoint { Host = host, Port = 22, Username = user, PrivateKeyPath = key };
        _local = Path.Combine(Path.GetTempPath(), "freeterm-it-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_local);
        _knownHosts = Path.Combine(_local, "known_hosts.txt");
    }

    [TearDown]
    public void Teardown()
    {
        try { if (_local != null && Directory.Exists(_local)) Directory.Delete(_local, recursive: true); }
        catch (IOException) { /* best effort */ }
    }

    // The build creates a throwaway account with a made-up password for this.
    [Test]
    public void LogsInWithAUserAndPassword()
    {
        string user = Environment.GetEnvironmentVariable("FREETERM_PW_USER");
        string password = Environment.GetEnvironmentVariable("FREETERM_PW_PASS");
        if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(password)) Assert.Ignore("No test account configured.");

        SftpEndpoint endpoint = new() { Host = _endpoint.Host, Port = 22, Username = user, Password = password };
        using SftpSession session = new(endpoint, new KnownHostsStore(_knownHosts));
        session.Connect();
        Assert.That(session.IsConnected, Is.True);
    }

    [Test]
    public void BrowseUploadDownloadRenameAndDeleteAgainstARealServer()
    {
        using SftpSession session = new(_endpoint, new KnownHostsStore(_knownHosts));
        session.Connect();
        Assert.That(session.IsConnected, Is.True);
        Assert.That(session.List(session.HomeDirectory), Is.Not.Null);

        string remoteDir = RemotePath.Combine(session.HomeDirectory, "freeterm-it-" + Guid.NewGuid().ToString("N"));
        session.CreateDirectory(remoteDir);
        try
        {
            // Upload one file and see it listed with its size.
            byte[] content = RandomNumberGenerator.GetBytes(200_000);
            string localFile = Path.Combine(_local, "report.bin");
            File.WriteAllBytes(localFile, content);
            long lastDone = 0;
            session.Upload(localFile, remoteDir, (_, done, _) => lastDone = done, CancellationToken.None);
            RemoteEntry uploaded = session.List(remoteDir).Single();
            Assert.That(uploaded.Name, Is.EqualTo("report.bin"));
            Assert.That(uploaded.Size, Is.EqualTo(content.Length));
            Assert.That(uploaded.IsDirectory, Is.False);
            Assert.That(lastDone, Is.EqualTo(content.Length));

            // Download it twice: same bytes, and the second copy does not overwrite the first.
            string downloads = Path.Combine(_local, "downloads");
            Directory.CreateDirectory(downloads);
            session.Download(uploaded, downloads, null, CancellationToken.None);
            session.Download(uploaded, downloads, null, CancellationToken.None);
            Assert.That(File.ReadAllBytes(Path.Combine(downloads, "report.bin")), Is.EqualTo(content));
            Assert.That(File.ReadAllBytes(Path.Combine(downloads, "report (1).bin")), Is.EqualTo(content));

            // Rename on the server.
            session.Rename(uploaded.FullPath, RemotePath.Combine(remoteDir, "renamed.bin"));
            Assert.That(session.List(remoteDir).Select(e => e.Name), Is.EqualTo(new[] { "renamed.bin" }));

            // Upload a folder with a nested file, then download the folder back.
            string localFolder = Path.Combine(_local, "tree");
            Directory.CreateDirectory(Path.Combine(localFolder, "inner"));
            File.WriteAllText(Path.Combine(localFolder, "inner", "note.txt"), "hello");
            session.Upload(localFolder, remoteDir, null, CancellationToken.None);
            RemoteEntry tree = session.List(remoteDir).Single(e => e.Name == "tree");
            Assert.That(tree.IsDirectory, Is.True);
            Assert.That(session.IsDirectory(tree.FullPath), Is.True);
            string back = Path.Combine(_local, "back");
            Directory.CreateDirectory(back);
            session.Download(tree, back, null, CancellationToken.None);
            Assert.That(File.ReadAllText(Path.Combine(back, "tree", "inner", "note.txt")), Is.EqualTo("hello"));

            // Folders sort before files.
            Assert.That(session.List(remoteDir).Select(e => e.Name), Is.EqualTo(new[] { "tree", "renamed.bin" }));

            // Cancelling in the middle of a file stops it and leaves no truncated file behind,
            // on the server or locally.
            string bigFile = Path.Combine(_local, "big.bin");
            File.WriteAllBytes(bigFile, RandomNumberGenerator.GetBytes(1_000_000));
            using (CancellationTokenSource midUpload = new())
            {
                Assert.Catch<OperationCanceledException>(() =>
                    session.Upload(bigFile, remoteDir, (_, done, _) => { if (done > 0) midUpload.Cancel(); }, midUpload.Token));
            }

            Assert.That(session.List(remoteDir).Any(e => e.Name == "big.bin"), Is.False);

            session.Upload(bigFile, remoteDir, null, CancellationToken.None);
            RemoteEntry big = session.List(remoteDir).Single(e => e.Name == "big.bin");
            string partials = Path.Combine(_local, "partials");
            Directory.CreateDirectory(partials);
            using (CancellationTokenSource midDownload = new())
            {
                Assert.Catch<OperationCanceledException>(() =>
                    session.Download(big, partials, (_, done, _) => { if (done > 0) midDownload.Cancel(); }, midDownload.Token));
            }

            Assert.That(Directory.GetFiles(partials), Is.Empty);
            session.Delete(big);
        }
        finally
        {
            RemoteEntry dir = session.List(RemotePath.Parent(remoteDir)).Single(e => e.FullPath == remoteDir);
            session.Delete(dir);
        }

        Assert.That(session.List(RemotePath.Parent(remoteDir)).Any(e => e.FullPath == remoteDir), Is.False);
    }

    [Test]
    public void TheHostKeyIsRememberedAndAChangedOneIsRefused()
    {
        KnownHostsStore store = new(_knownHosts);
        using (SftpSession first = new(_endpoint, store)) first.Connect();
        Assert.That(File.ReadAllText(_knownHosts), Does.StartWith($"{_endpoint.Host}:22 "));
        using (SftpSession second = new(_endpoint, store)) Assert.DoesNotThrow(second.Connect);

        // Pretend the server presented a different key last time.
        string[] parts = File.ReadAllText(_knownHosts).Trim().Split(' ');
        File.WriteAllText(_knownHosts, $"{parts[0]} {parts[1]} not-the-real-fingerprint{Environment.NewLine}");
        using SftpSession third = new(_endpoint, new KnownHostsStore(_knownHosts));
        Assert.Throws<HostKeyChangedException>(third.Connect);
        Assert.That(third.IsConnected, Is.False);
    }

    [Test]
    public void AWrongKeyIsRejectedByTheServer()
    {
        string otherKey = Path.Combine(_local, "other.pem");
        using (RSA rsa = RSA.Create(2048)) File.WriteAllText(otherKey, rsa.ExportRSAPrivateKeyPem());
        SftpEndpoint wrong = new() { Host = _endpoint.Host, Port = 22, Username = _endpoint.Username, PrivateKeyPath = otherKey };
        using SftpSession session = new(wrong, new KnownHostsStore(_knownHosts));
        Assert.Catch(session.Connect);
        Assert.That(session.IsConnected, Is.False);
    }
}
