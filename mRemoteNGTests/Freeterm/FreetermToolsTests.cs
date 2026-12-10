using System;
using System.IO;
using System.Linq;
using System.Text;
using mRemoteNG.Freeterm.Macros;
using mRemoteNG.Freeterm.Sftp;
using mRemoteNG.Freeterm.Toolbox;
using mRemoteNG.UI.Freeterm.Toolbox;
using NUnit.Framework;
using Renci.SshNet;

namespace mRemoteNGTests.Freeterm;

public class FreetermLineDiffTests
{
    [Test]
    public void IdenticalTextsHaveNoChanges() =>
        Assert.That(LineDiff.Compare("a\nb\nc", "a\r\nb\r\nc").All(line => line.Kind == DiffKind.Same), Is.True);

    [Test]
    public void AChangedLineIsRemovedThenAdded()
    {
        var diff = LineDiff.Compare("one\ntwo\nthree", "one\nTWO\nthree");
        Assert.That(diff.Select(line => line.Kind), Is.EqualTo(new[] { DiffKind.Same, DiffKind.Removed, DiffKind.Added, DiffKind.Same }));
        Assert.That(diff[1].Text, Is.EqualTo("two"));
        Assert.That(diff[1].LeftNumber, Is.EqualTo(2));
        Assert.That(diff[2].Text, Is.EqualTo("TWO"));
        Assert.That(diff[2].RightNumber, Is.EqualTo(2));
        Assert.That(diff[3].LeftNumber, Is.EqualTo(3));
    }

    [Test]
    public void InsertedLinesKeepTheRestAligned()
    {
        var diff = LineDiff.Compare("a\nb\nc\nd", "a\nx\nb\nc\ny\nd");
        Assert.That(diff.Where(line => line.Kind == DiffKind.Added).Select(line => line.Text), Is.EqualTo(new[] { "x", "y" }));
        Assert.That(diff.Count(line => line.Kind == DiffKind.Removed), Is.EqualTo(0));
        Assert.That(diff.Last().RightNumber, Is.EqualTo(6));
    }
}

public class FreetermNetstatParserTests
{
    private const string Sample =
        "\r\nActive Connections\r\n\r\n  Proto  Local Address          Foreign Address        State           PID\r\n" +
        "  TCP    0.0.0.0:135            0.0.0.0:0              LISTENING       1128\r\n" +
        "  TCP    192.168.1.20:51515     140.82.112.25:443      ESTABLISHED     9042\r\n" +
        "  TCP    [::]:445               [::]:0                 ESCUCHANDO      4\r\n" +
        "  UDP    0.0.0.0:5353           *:*                                    2400\r\n" +
        "  UDP    [::1]:1900             *:*                                    7716\r\n";

    [Test]
    public void OnlyListeningPortsAreKept()
    {
        var ports = NetstatParser.Parse(Sample);
        Assert.That(ports.Select(port => port.Port), Is.EqualTo(new[] { 135, 445, 1900, 5353 }));
        Assert.That(ports[0], Is.EqualTo(new OpenPort("TCP", "0.0.0.0", 135, 1128)));
        Assert.That(ports[1].Address, Is.EqualTo("[::]"));
        Assert.That(ports[3].Protocol, Is.EqualTo("UDP"));
    }

    [Test]
    public void GarbageGivesNoPorts() => Assert.That(NetstatParser.Parse("nothing here\nTCP x y z"), Is.Empty);
}

public class FreetermIpRangeTests
{
    [Test]
    public void APrefixLeavesOutNetworkAndBroadcast() =>
        Assert.That(IpRange.Parse("192.168.1.0/30").Select(a => a.ToString()), Is.EqualTo(new[] { "192.168.1.1", "192.168.1.2" }));

    [Test]
    public void AShortEndRepeatsTheFirstThreeNumbers() =>
        Assert.That(IpRange.Parse("10.95.4.8-10").Select(a => a.ToString()), Is.EqualTo(new[] { "10.95.4.8", "10.95.4.9", "10.95.4.10" }));

    [Test]
    public void AFullEndAndASingleAddressWork()
    {
        Assert.That(IpRange.Parse("10.0.0.254-10.0.1.1").Count, Is.EqualTo(4));
        Assert.That(IpRange.Parse(" 127.0.0.1 ").Single().ToString(), Is.EqualTo("127.0.0.1"));
    }

    [TestCase("")]
    [TestCase("10.0.0.0/8")]
    [TestCase("10.0.0.9-3")]
    [TestCase("host.example")]
    [TestCase("10.0.0.1/40")]
    public void BadRangesAreRefused(string text) => Assert.Throws<FormatException>(() => IpRange.Parse(text));
}

public class FreetermSshKeyGeneratorTests
{
    [TestCase(SshKeyType.Ed25519, "ssh-ed25519")]
    [TestCase(SshKeyType.Rsa2048, "ssh-rsa")]
    [TestCase(SshKeyType.EcdsaP256, "ecdsa-sha2-nistp256")]
    [TestCase(SshKeyType.EcdsaP521, "ecdsa-sha2-nistp521")]
    public void GeneratedKeysAreAcceptedBySshNet(SshKeyType type, string algorithm)
    {
        GeneratedSshKey key = SshKeyGenerator.Generate(type, "sergio@test");

        Assert.That(key.PublicKey, Does.StartWith(algorithm + " "));
        Assert.That(key.PublicKey, Does.EndWith(" sergio@test"));
        Assert.That(key.Fingerprint, Does.StartWith("SHA256:"));
        Assert.That(key.PuttyKey, Does.StartWith("PuTTY-User-Key-File-2: " + algorithm));

        using MemoryStream stream = new(Encoding.ASCII.GetBytes(key.PrivateKey));
        using PrivateKeyFile loaded = new(stream);
        Assert.That(loaded.HostKeyAlgorithms, Is.Not.Empty);
    }

    [Test]
    public void TwoKeysAreNeverTheSame() =>
        Assert.That(SshKeyGenerator.Generate(SshKeyType.Ed25519, "").PublicKey, Is.Not.EqualTo(SshKeyGenerator.Generate(SshKeyType.Ed25519, "").PublicKey));
}

public class FreetermMacroScriptTests
{
    [Test]
    public void TextAndKeysAreParsedInOrder()
    {
        var steps = MacroScript.Parse("ls -la{ENTER}\r\ncd /tmp{enter}{CTRL+c}{WAIT 500}{F5}{{x}}");
        Assert.That(steps, Is.EqualTo(new[]
        {
            MacroStep.Type("ls -la"), MacroStep.Press(MacroKey.Enter), MacroStep.Type("cd /tmp"), MacroStep.Press(MacroKey.Enter),
            MacroStep.Ctrl('C'), MacroStep.Pause(500), MacroStep.Press(MacroKey.F5), MacroStep.Type("{x}"),
        }));
    }

    [Test]
    public void FormatAndParseAreInverse()
    {
        MacroStep[] steps =
        {
            MacroStep.Type("echo ${HOME} | awk '{print $1}'"), MacroStep.Press(MacroKey.Enter), MacroStep.Press(MacroKey.Up),
            MacroStep.Press(MacroKey.F12), MacroStep.Ctrl('D'), MacroStep.Pause(1500), MacroStep.Type("exit"), MacroStep.Press(MacroKey.Tab),
        };
        Assert.That(MacroScript.Parse(MacroScript.Format(steps)), Is.EqualTo(steps));
    }

    [TestCase("{NOPE}")]
    [TestCase("{ENTER")]
    [TestCase("{F13}")]
    [TestCase("{WAIT abc}")]
    [TestCase("{WAIT 999999}")]
    [TestCase("{CTRL+1}")]
    public void UnknownTokensAreRefused(string script) => Assert.Throws<FormatException>(() => MacroScript.Parse(script));

    [Test]
    public void StoreRoundTripsAndNamesStayUnique()
    {
        string path = Path.Combine(Path.GetTempPath(), "freeterm_macros_" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            MacroStore store = new(path);
            Assert.That(store.Load(), Is.Empty);
            store.Save(new[] { new Macro { Name = "Macro", Script = "ls{ENTER}" }, new Macro { Name = "Macro 2", Script = "ñ €" } });
            var loaded = store.Load();
            Assert.That(loaded.Select(m => m.Name), Is.EqualTo(new[] { "Macro", "Macro 2" }));
            Assert.That(loaded[1].Script, Is.EqualTo("ñ €"));
            Assert.That(MacroStore.UniqueName(loaded, "macro"), Is.EqualTo("macro 3"));
            Assert.That(MacroStore.UniqueName(loaded, " Deploy "), Is.EqualTo("Deploy"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void EveryKeyHasAVirtualKeyCode()
    {
        Assert.That(MacroPlayer.VirtualKey(MacroKey.Enter), Is.EqualTo(0x0D));
        Assert.That(MacroPlayer.VirtualKey(MacroKey.F1), Is.EqualTo(0x70));
        Assert.That(MacroPlayer.VirtualKey(MacroKey.F12), Is.EqualTo(0x7B));
        Assert.That(Enum.GetValues<MacroKey>().Select(MacroPlayer.VirtualKey).Distinct().Count(), Is.EqualTo(Enum.GetValues<MacroKey>().Length));
    }
}

public class FreetermSftpAdditionsTests
{
    [TestCase("644", 644)]
    [TestCase("0755", 755)]
    [TestCase(" 600 ", 600)]
    public void OctalPermissionsAreAccepted(string text, short expected) => Assert.That(SftpSession.ParseMode(text), Is.EqualTo(expected));

    [TestCase("")]
    [TestCase("68")]
    [TestCase("789")]
    [TestCase("rwx")]
    [TestCase("12345")]
    public void BadPermissionsAreRefused(string text) => Assert.Throws<FormatException>(() => SftpSession.ParseMode(text));

    [TestCase("-rw-r--r--", "644")]
    [TestCase("drwxr-xr-x", "755")]
    [TestCase("lrwxrwxrwx", "777")]
    [TestCase("----------", "000")]
    [TestCase("", "")]
    public void ListedPermissionsBecomeDigits(string listed, string expected) => Assert.That(SftpSession.ModeOf(listed), Is.EqualTo(expected));

    [Test]
    public void RemoteStatsAreReadFromTheCommandOutput()
    {
        const string output =
            "0.52 0.41 0.30 1/312 20811\n---\n4\n---\nMemTotal:        8040968 kB\nMemAvailable:    4020484 kB\n---\n/dev/sda1 50000000 30500000 19500000 61% /\n";
        RemoteStats stats = RemoteStats.Parse(output);
        Assert.That(stats.Load, Is.EqualTo(0.52).Within(0.001));
        Assert.That(stats.Processors, Is.EqualTo(4));
        Assert.That(stats.DiskUsedPercent, Is.EqualTo(61));
        Assert.That(stats.Describe(), Is.EqualTo("CPU 13 %  ·  RAM 3.8/7.7 GB  ·  / 61 %"));
    }

    [Test]
    public void AServerWithoutProcGivesNoData() => Assert.That(RemoteStats.Parse("---\n---\n---\n").HasData, Is.False);

    [Test]
    public void TextDocumentsKeepTheirLineEndingsAndBom()
    {
        byte[] unix = Encoding.UTF8.GetBytes("uno\ndos\n");
        TextDocument document = TextDocument.FromBytes(unix);
        Assert.That(document.Text, Is.EqualTo("uno\r\ndos\r\n"));
        Assert.That(document.ToBytes(document.Text), Is.EqualTo(unix));

        byte[] windows = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("año\r\n")).ToArray();
        TextDocument withBom = TextDocument.FromBytes(windows);
        Assert.That(withBom.Text, Is.EqualTo("año\r\n"));
        Assert.That(withBom.ToBytes("año\r\nfin"), Is.EqualTo(windows.Concat(Encoding.UTF8.GetBytes("fin")).ToArray()));

        Assert.Throws<IOException>(() => TextDocument.FromBytes(new byte[] { 1, 0, 2 }));
    }

    [Test]
    public void ATunnelSaysWhatIsMissing()
    {
        TunnelDefinition tunnel = new() { Name = "db", Kind = TunnelKind.Local, ListenPort = 5433, SshHost = "bastion", SshUser = "l1" };
        Assert.That(tunnel.Problem(), Is.Not.Null);
        tunnel.DestinationHost = "10.95.0.7";
        tunnel.DestinationPort = 5432;
        Assert.That(tunnel.Problem(), Is.Null);
        Assert.That(tunnel.Describe(), Is.EqualTo("localhost:5433 -> 10.95.0.7:5432"));

        TunnelDefinition socks = new() { Name = "socks", Kind = TunnelKind.Dynamic, ListenPort = 1080, SshHost = "bastion", SshUser = "l1" };
        Assert.That(socks.Problem(), Is.Null);
    }
}
