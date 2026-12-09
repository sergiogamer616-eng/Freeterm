using mRemoteNG.UI.Freeterm;
using NUnit.Framework;

namespace mRemoteNGTests.UI.Freeterm;

public class FreetermSshOptionsTextTests
{
    [Test]
    public void ParsesKnownSwitchesAndKeepsTheRest()
    {
        SshOptionsText options = SshOptionsText.Parse("-X -C -i \"C:\\my keys\\id.ppk\" -L 8080:localhost:80 -v");
        Assert.That(options.X11Forwarding, Is.True);
        Assert.That(options.Compression, Is.True);
        Assert.That(options.PrivateKeyPath, Is.EqualTo("C:\\my keys\\id.ppk"));
        Assert.That(options.Extra, Is.EqualTo("-L 8080:localhost:80 -v"));
    }

    [Test]
    public void EmptyOrNullGivesNothing()
    {
        Assert.That(SshOptionsText.Parse(null).ToString(), Is.Empty);
        Assert.That(SshOptionsText.Parse("   ").ToString(), Is.Empty);
    }

    [Test]
    public void RoundTripsAndQuotesAKeyPathWithSpaces()
    {
        SshOptionsText options = new() { Compression = true, PrivateKeyPath = "C:\\my keys\\id.ppk", Extra = "-v" };
        string text = options.ToString();
        Assert.That(text, Is.EqualTo("-C -i \"C:\\my keys\\id.ppk\" -v"));
        Assert.That(SshOptionsText.Parse(text).ToString(), Is.EqualTo(text));
    }

    [Test]
    public void UnquotedKeyPathIsRead()
    {
        SshOptionsText options = SshOptionsText.Parse("-i C:\\keys\\id.ppk");
        Assert.That(options.PrivateKeyPath, Is.EqualTo("C:\\keys\\id.ppk"));
        Assert.That(options.ToString(), Is.EqualTo("-i C:\\keys\\id.ppk"));
    }

    [Test]
    public void ASecondKeySwitchStaysInExtra()
    {
        SshOptionsText options = SshOptionsText.Parse("-i a.ppk -i b.ppk");
        Assert.That(options.PrivateKeyPath, Is.EqualTo("a.ppk"));
        Assert.That(options.Extra, Is.EqualTo("-i b.ppk"));
    }
}
