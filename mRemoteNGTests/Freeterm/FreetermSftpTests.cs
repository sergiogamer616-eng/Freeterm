using System;
using System.IO;
using mRemoteNG.Connection;
using mRemoteNG.Connection.Protocol;
using mRemoteNG.Freeterm.Sftp;
using mRemoteNG.UI.Freeterm;
using NUnit.Framework;

namespace mRemoteNGTests.Freeterm;

public class FreetermRemotePathTests
{
    [TestCase("/home/l1", "docs", "/home/l1/docs")]
    [TestCase("/home/l1/", "docs", "/home/l1/docs")]
    [TestCase("/", "etc", "/etc")]
    [TestCase("/home/l1", "/var/log", "/var/log")]
    [TestCase("/home/l1", "", "/home/l1")]
    public void Combine(string directory, string name, string expected) =>
        Assert.That(RemotePath.Combine(directory, name), Is.EqualTo(expected));

    [TestCase("/home/l1/docs", "/home/l1")]
    [TestCase("/home", "/")]
    [TestCase("/", "/")]
    [TestCase("/home/l1/", "/home")]
    public void Parent(string path, string expected) =>
        Assert.That(RemotePath.Parent(path), Is.EqualTo(expected));

    [TestCase("/home//l1/./docs/", "/home/l1/docs")]
    [TestCase("/home/l1/../l2", "/home/l2")]
    [TestCase("/../..", "/")]
    [TestCase("", "/")]
    [TestCase("relative/path", "/relative/path")]
    public void Normalize(string path, string expected) =>
        Assert.That(RemotePath.Normalize(path), Is.EqualTo(expected));

    [TestCase("report.txt", true)]
    [TestCase(".zshrc", true)]
    [TestCase("..", false)]
    [TestCase("a/b", false)]
    [TestCase("a\\b", false)]
    [TestCase("C:evil", false)]
    [TestCase("", false)]
    public void LocalNameSafety(string name, bool expected) =>
        Assert.That(RemotePath.IsSafeLocalName(name), Is.EqualTo(expected));
}

public class FreetermKnownHostsStoreTests
{
    private string _file;

    [SetUp]
    public void Setup() => _file = Path.Combine(Path.GetTempPath(), "freeterm-known-" + Guid.NewGuid().ToString("N") + ".txt");

    [TearDown]
    public void Teardown()
    {
        if (File.Exists(_file)) File.Delete(_file);
    }

    [Test]
    public void FirstSightIsRememberedThenMatches()
    {
        KnownHostsStore store = new(_file);
        Assert.That(store.Check("Server.Example.Test", 22, "ssh-ed25519", "AAA"), Is.EqualTo(HostKeyVerdict.NewAndRemembered));
        Assert.That(store.Check("server.example.test", 22, "ssh-ed25519", "AAA"), Is.EqualTo(HostKeyVerdict.Match));
        Assert.That(new KnownHostsStore(_file).Check("server.example.test", 22, "ssh-ed25519", "AAA"), Is.EqualTo(HostKeyVerdict.Match));
    }

    [Test]
    public void ADifferentKeyOrKeyTypeIsReportedAsChanged()
    {
        KnownHostsStore store = new(_file);
        store.Check("server.example.test", 22, "ssh-ed25519", "AAA");
        Assert.That(store.Check("server.example.test", 22, "ssh-ed25519", "BBB"), Is.EqualTo(HostKeyVerdict.Changed));
        Assert.That(store.Check("server.example.test", 22, "ssh-rsa", "CCC"), Is.EqualTo(HostKeyVerdict.Changed));
        // A refused key is never written down.
        Assert.That(store.Check("server.example.test", 22, "ssh-ed25519", "AAA"), Is.EqualTo(HostKeyVerdict.Match));
    }

    [Test]
    public void PortsAreSeparateServersAndForgetAllowsANewKey()
    {
        KnownHostsStore store = new(_file);
        store.Check("server.example.test", 22, "ssh-ed25519", "AAA");
        Assert.That(store.Check("server.example.test", 2222, "ssh-ed25519", "ZZZ"), Is.EqualTo(HostKeyVerdict.NewAndRemembered));

        store.Forget("server.example.test", 22);
        Assert.That(store.Check("server.example.test", 22, "ssh-ed25519", "BBB"), Is.EqualTo(HostKeyVerdict.NewAndRemembered));
        Assert.That(store.Check("server.example.test", 2222, "ssh-ed25519", "ZZZ"), Is.EqualTo(HostKeyVerdict.Match));
    }
}

public class FreetermSftpEndpointTests
{
    [Test]
    public void ReadsHostUserKeyAndProxyFromTheSession()
    {
        ConnectionInfo connection = new()
        {
            Protocol = ProtocolType.SSH2,
            Hostname = " 10.0.0.5 ",
            Port = 2222,
            Username = "l1",
            SSHOptions = "-C -i \"C:\\keys\\front_rsa\"",
        };
        PuttyTerminalSettings terminal = new() { ProxyType = TerminalProxyType.Socks5, ProxyHost = "127.0.0.1", ProxyPort = 1080 };

        SftpEndpoint endpoint = SftpEndpoint.FromConnection(connection, terminal);

        Assert.That(endpoint.Host, Is.EqualTo("10.0.0.5"));
        Assert.That(endpoint.Port, Is.EqualTo(2222));
        Assert.That(endpoint.Username, Is.EqualTo("l1"));
        Assert.That(endpoint.PrivateKeyPath, Is.EqualTo("C:\\keys\\front_rsa"));
        Assert.That(endpoint.ProxyType, Is.EqualTo(TerminalProxyType.Socks5));
        Assert.That(endpoint.ProxyHost, Is.EqualTo("127.0.0.1"));
        Assert.That(endpoint.HasCredentials, Is.True);
    }

    [Test]
    public void WithoutPasswordOrKeyThereAreNoCredentials()
    {
        ConnectionInfo connection = new() { Protocol = ProtocolType.SSH2, Hostname = "host", Username = "me" };
        SftpEndpoint endpoint = SftpEndpoint.FromConnection(connection);
        Assert.That(endpoint.HasCredentials, Is.False);
        Assert.That(endpoint.ProxyType, Is.EqualTo(TerminalProxyType.None));
        Assert.That(endpoint.WithCredentials("me", "pw").HasCredentials, Is.True);
    }

    [Test]
    public void OnlySshSessionsWithAHostAreSupported()
    {
        Assert.That(SftpEndpoint.Supports(new ConnectionInfo { Protocol = ProtocolType.SSH2, Hostname = "host" }), Is.True);
        Assert.That(SftpEndpoint.Supports(new ConnectionInfo { Protocol = ProtocolType.RDP, Hostname = "host" }), Is.False);
        Assert.That(SftpEndpoint.Supports(new ConnectionInfo { Protocol = ProtocolType.SSH2, Hostname = " " }), Is.False);
        Assert.That(SftpEndpoint.Supports(null), Is.False);
    }
}

public class FreetermSftpLocalPathTests
{
    [Test]
    public void ASecondDownloadGetsANumberedName()
    {
        string folder = Path.Combine(Path.GetTempPath(), "freeterm-dl-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string first = Path.Combine(folder, "login.log");
            Assert.That(SftpSession.UniqueLocalPath(first), Is.EqualTo(first));
            File.WriteAllText(first, "x");
            string second = SftpSession.UniqueLocalPath(first);
            Assert.That(second, Is.EqualTo(Path.Combine(folder, "login (1).log")));
            File.WriteAllText(second, "x");
            Assert.That(SftpSession.UniqueLocalPath(first), Is.EqualTo(Path.Combine(folder, "login (2).log")));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
