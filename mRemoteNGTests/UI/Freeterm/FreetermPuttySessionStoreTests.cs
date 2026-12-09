using System;
using System.Drawing;
using System.Runtime.Versioning;
using Microsoft.Win32;
using mRemoteNG.UI.Freeterm;
using NUnit.Framework;

namespace mRemoteNGTests.UI.Freeterm;

[SupportedOSPlatform("windows")]
public class FreetermPuttySessionStoreTests
{
    private string _root;
    private PuttySessionStore _store;

    [SetUp]
    public void Setup()
    {
        // A throwaway key, so the tests never touch real PuTTY sessions.
        _root = "Software\\FreetermTests\\" + Guid.NewGuid().ToString("N");
        _store = new PuttySessionStore(_root + "\\Sessions");
    }

    [TearDown]
    public void Teardown()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_root, throwOnMissingSubKey: false);
    }

    [Test]
    public void MissingSessionLoadsDefaults()
    {
        Assert.That(_store.Exists("Freeterm-none"), Is.False);
        Assert.That(_store.Load("Freeterm-none").IsDefault(), Is.True);
    }

    [Test]
    public void SettingsRoundTrip()
    {
        PuttyTerminalSettings settings = new()
        {
            FontName = "Cascadia Mono",
            FontSize = 12,
            Foreground = Color.FromArgb(236, 236, 236),
            Background = Color.FromArgb(30, 30, 30),
            TerminalType = "xterm-256color",
            BackspaceSendsCtrlH = true,
            LogToFile = true,
            LogFile = "C:\\logs\\session.log",
            ProxyType = TerminalProxyType.Socks5,
            ProxyHost = "127.0.0.1",
            ProxyPort = 1080,
            ProxyUser = "me",
        };

        _store.Save("Freeterm-a", settings);
        PuttyTerminalSettings loaded = _store.Load("Freeterm-a");

        Assert.That(loaded.FontName, Is.EqualTo("Cascadia Mono"));
        Assert.That(loaded.FontSize, Is.EqualTo(12));
        Assert.That(loaded.Foreground.ToArgb(), Is.EqualTo(settings.Foreground.ToArgb()));
        Assert.That(loaded.Background.ToArgb(), Is.EqualTo(settings.Background.ToArgb()));
        Assert.That(loaded.TerminalType, Is.EqualTo("xterm-256color"));
        Assert.That(loaded.BackspaceSendsCtrlH, Is.True);
        Assert.That(loaded.LogToFile, Is.True);
        Assert.That(loaded.LogFile, Is.EqualTo("C:\\logs\\session.log"));
        Assert.That(loaded.ProxyType, Is.EqualTo(TerminalProxyType.Socks5));
        Assert.That(loaded.ProxyHost, Is.EqualTo("127.0.0.1"));
        Assert.That(loaded.ProxyUser, Is.EqualTo("me"));
        Assert.That(loaded.IsDefault(), Is.False);
    }

    [Test]
    public void WritesTheValueNamesPuttyReads()
    {
        _store.Save("Freeterm-b", new PuttyTerminalSettings { BackspaceSendsCtrlH = true, ProxyType = TerminalProxyType.Http, ProxyHost = "proxy.example.test", ProxyPort = 3128 });
        using RegistryKey key = Registry.CurrentUser.OpenSubKey(_root + "\\Sessions\\Freeterm-b");
        Assert.That(key, Is.Not.Null);
        Assert.That(key.GetValue("Present"), Is.EqualTo(1));
        Assert.That(key.GetValue("BackspaceIsDelete"), Is.EqualTo(0));
        Assert.That(key.GetValue("ProxyMethod"), Is.EqualTo(3));
        Assert.That(key.GetValue("ProxyPort"), Is.EqualTo(3128));
        Assert.That(key.GetValue("Colour2"), Is.EqualTo("0,0,0"));
        Assert.That(key.GetValue("LogType"), Is.EqualTo(0));
    }

    [Test]
    public void NewSessionStartsFromPuttyDefaultsButNeverCopiesTheHost()
    {
        using (RegistryKey defaults = Registry.CurrentUser.CreateSubKey(_root + "\\Sessions\\Default%20Settings"))
        {
            defaults.SetValue("ScrollbackLines", 9000, RegistryValueKind.DWord);
            defaults.SetValue("HostName", "should.not.copy", RegistryValueKind.String);
        }

        _store.Save("Freeterm-c", new PuttyTerminalSettings());
        using RegistryKey key = Registry.CurrentUser.OpenSubKey(_root + "\\Sessions\\Freeterm-c");
        Assert.That(key.GetValue("ScrollbackLines"), Is.EqualTo(9000));
        Assert.That(key.GetValue("HostName"), Is.Null);
    }

    [Test]
    public void CopyAndDelete()
    {
        _store.Save("Freeterm-d", new PuttyTerminalSettings { FontSize = 14 });
        _store.Copy("Freeterm-d", "Freeterm-e");
        Assert.That(_store.Load("Freeterm-e").FontSize, Is.EqualTo(14));
        _store.Delete("Freeterm-d");
        Assert.That(_store.Exists("Freeterm-d"), Is.False);
        Assert.That(_store.Exists("Freeterm-e"), Is.True);
    }

    [Test]
    public void RecognisesItsOwnSessionNames()
    {
        Assert.That(PuttyTerminalSettings.IsFreetermSession(PuttyTerminalSettings.SessionNameFor("abc")), Is.True);
        Assert.That(PuttyTerminalSettings.IsFreetermSession("Default Settings"), Is.False);
        Assert.That(PuttyTerminalSettings.IsFreetermSession(null), Is.False);
    }
}
