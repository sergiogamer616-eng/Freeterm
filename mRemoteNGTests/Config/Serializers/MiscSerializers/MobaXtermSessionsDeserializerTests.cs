using System.Linq;
using System.Runtime.Versioning;
using mRemoteNG.Config.Serializers.MiscSerializers;
using mRemoteNG.Connection;
using mRemoteNG.Connection.Protocol;
using mRemoteNG.Container;
using mRemoteNG.Tree;
using NUnit.Framework;

namespace mRemoteNGTests.Config.Serializers.MiscSerializers;

[SupportedOSPlatform("windows")]
public class MobaXtermSessionsDeserializerTests
{
    // Invented hosts and users; the layout matches a real export.
    private const string Export =
        "[Bookmarks]\r\n" +
        "SubRep=Lab\r\n" +
        "ImgNum=42\r\n" +
        "web01 (deploy)=#109#0%web01.example.test%2222%deploy%%-1%-1%%%%%0%0%0%C:\\keys\\deploy.ppk%%-1%0%0%0%%1080%%0%0%1#MobaFont%10%0#0# #-1\r\n" +
        "db01=#109#0%db01.example.test%22%admin%%-1%-1%%%%%0%0%0%_MyDocuments_\\keys\\id_ed25519%%-1%0%0%0%%1080%%0%0%1#MobaFont%10%0#0# #-1\r\n" +
        "exit note=;  logout#64#0%10.0.0.5%22%guest%%-1%-1%%%%%0%0%0%%%-1%0%0%0%%1080%%0%0%1#MobaFont%10%0#0# #-1\r\n" +
        "switch=#98#1%switch.example.test%23%%#MobaFont%10%0#0# #-1\r\n" +
        "desktop=#91#4%win01.example.test%3389%EXAMPLE\\alice%0%0#MobaFont%10%0#0# #-1\r\n" +
        "files=#130#6%ftp.example.test%21%anonymous%#MobaFont%10%0#0# #-1\r\n" +
        "WSL-Default=#105#14%1%\r\n" +
        "WSL-Named=#105#14%Ubuntu-18.04%\r\n" +
        "\r\n" +
        "[Bookmarks_1]\r\n" +
        "SubRep=Lab\\Nested folder\r\n" +
        "ImgNum=208\r\n" +
        "screen=#128#5%vnc.example.test%5901%-1#MobaFont%10%0#0# #-1\r\n" +
        "\r\n" +
        "[Other]\r\n" +
        "ignored=#109#0%nope.example.test%22%x\r\n";

    private MobaXtermSessionsDeserializer _deserializer;
    private ContainerInfo _lab;

    [OneTimeSetUp]
    public void OnetimeSetup()
    {
        _deserializer = new MobaXtermSessionsDeserializer();
        ConnectionTreeModel model = _deserializer.Deserialize(Export);
        _lab = model.RootNodes.First().Children.OfType<ContainerInfo>().Single(folder => folder.Name == "Lab");
    }

    private ConnectionInfo Session(string name) => _lab.Children.Single(child => child.Name == name);

    [Test]
    public void SshSessionHasHostPortUserAndPpkKeyOption()
    {
        ConnectionInfo session = Session("web01 (deploy)");
        Assert.That(session.Protocol, Is.EqualTo(ProtocolType.SSH2));
        Assert.That(session.Hostname, Is.EqualTo("web01.example.test"));
        Assert.That(session.Port, Is.EqualTo(2222));
        Assert.That(session.Username, Is.EqualTo("deploy"));
        Assert.That(session.SSHOptions, Is.EqualTo("-i \"C:\\keys\\deploy.ppk\""));
    }

    [Test]
    public void NonPpkKeyIsNotedButNotPassedToPutty()
    {
        ConnectionInfo session = Session("db01");
        Assert.That(session.SSHOptions, Is.Empty.Or.Null);
        Assert.That(session.Description, Does.StartWith("Private key: "));
        Assert.That(session.Description, Does.EndWith("\\keys\\id_ed25519"));
        Assert.That(session.Description, Does.Not.Contain("_MyDocuments_"));
    }

    [Test]
    public void TextBeforeTheFirstHashIsIgnored()
    {
        ConnectionInfo session = Session("exit note");
        Assert.That(session.Hostname, Is.EqualTo("10.0.0.5"));
        Assert.That(session.Username, Is.EqualTo("guest"));
    }

    [Test]
    public void TelnetRdpAndVncAreMapped()
    {
        Assert.That(Session("switch").Protocol, Is.EqualTo(ProtocolType.Telnet));
        Assert.That(Session("switch").Port, Is.EqualTo(23));
        Assert.That(Session("desktop").Protocol, Is.EqualTo(ProtocolType.RDP));
        Assert.That(Session("desktop").Username, Is.EqualTo("EXAMPLE\\alice"));

        ContainerInfo nested = _lab.Children.OfType<ContainerInfo>().Single(folder => folder.Name == "Nested folder");
        ConnectionInfo vnc = nested.Children.Single();
        Assert.That(vnc.Protocol, Is.EqualTo(ProtocolType.VNC));
        Assert.That(vnc.Port, Is.EqualTo(5901));
    }

    [Test]
    public void WslKeepsANamedDistributionOnly()
    {
        Assert.That(Session("WSL-Default").Protocol, Is.EqualTo(ProtocolType.WSL));
        Assert.That(Session("WSL-Default").Hostname, Is.Empty.Or.Null);
        Assert.That(Session("WSL-Named").Hostname, Is.EqualTo("Ubuntu-18.04"));
    }

    [Test]
    public void UnsupportedTypesAreReportedAndOtherSectionsIgnored()
    {
        Assert.That(_deserializer.SkippedSessions, Is.EqualTo(new[] { "files" }));
        Assert.That(_lab.Children.Any(child => child.Name == "files"), Is.False);
        Assert.That(_lab.Children.Any(child => child.Name == "ignored"), Is.False);
    }
}
