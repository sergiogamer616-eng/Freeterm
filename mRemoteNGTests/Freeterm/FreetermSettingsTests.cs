using System;
using System.Drawing;
using System.IO;
using System.Runtime.Versioning;
using Microsoft.Win32;
using mRemoteNG.Freeterm;
using mRemoteNG.UI.Freeterm;
using NUnit.Framework;

namespace mRemoteNGTests.Freeterm;

[SupportedOSPlatform("windows")]
public class FreetermSettingsTests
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
    public void Teardown() => Registry.CurrentUser.DeleteSubKeyTree(_root, throwOnMissingSubKey: false);

    private int? ReadInt(string session, string name)
    {
        using RegistryKey key = Registry.CurrentUser.OpenSubKey(_root + "\\Sessions\\" + session);
        return key?.GetValue(name) as int?;
    }

    [Test]
    public void TheStandardToolbarIsUsedUntilOneIsSaved()
    {
        Assert.That(FreetermSettings.NormalizeToolbar(null), Is.EqualTo(FreetermSettings.StandardToolbar));
        Assert.That(new FreetermSettings().ToolbarButtons, Is.Null);
    }

    [Test]
    public void ASavedToolbarKeepsItsOrderAndDropsWhatItDoesNotKnow()
    {
        var bar = FreetermSettings.NormalizeToolbar(new[] { "tools", "session", "nonsense", "tools", "settings", "exit" });
        Assert.That(bar, Is.EqualTo(new[] { "tools", "session", "settings", "exit" }));
    }

    [Test]
    public void TheSettingsButtonCannotBeHidden()
    {
        Assert.That(FreetermSettings.NormalizeToolbar(new[] { "session" }), Is.EqualTo(new[] { "session", "settings" }));
        Assert.That(FreetermSettings.NormalizeToolbar(Array.Empty<string>()), Is.EqualTo(new[] { "settings" }));
    }

    [Test]
    public void KeepAliveOfZeroMeansNone()
    {
        Assert.That(new FreetermSettings { SshKeepAliveSeconds = 45 }.SshKeepAliveInterval, Is.EqualTo(TimeSpan.FromSeconds(45)));
        Assert.That(new FreetermSettings { SshKeepAliveSeconds = 0 }.SshKeepAliveInterval, Is.EqualTo(TimeSpan.FromMilliseconds(-1)));
    }

    [Test]
    public void SettingsRoundTripAndAreRepaired()
    {
        string path = Path.Combine(Path.GetTempPath(), "freeterm_settings_" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            new FreetermSettings
            {
                OpenHomeAtStartup = false, StartXServerAtStartup = true, SshKeepAliveSeconds = 99999, SftpAutoSwitch = false,
                TerminalLogEnabled = true, TerminalLogFolder = "  ", ToolbarButtons = new() { "exit", "bogus" },
            }.Save(path);
            FreetermSettings loaded = FreetermSettings.Load(path);
            Assert.That(loaded.OpenHomeAtStartup, Is.False);
            Assert.That(loaded.StartXServerAtStartup, Is.True);
            Assert.That(loaded.SftpAutoSwitch, Is.False);
            Assert.That(loaded.SftpPanelEnabled, Is.True);
            Assert.That(loaded.SshKeepAliveSeconds, Is.EqualTo(3600));
            Assert.That(loaded.TerminalLogEnabled, Is.False, "logging without a folder cannot be on");
            Assert.That(loaded.ToolbarButtons, Is.EqualTo(new[] { "exit", "settings" }));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void WithoutSavedDefaultsASessionKeepsPuttysOwn()
    {
        Assert.That(_store.Resolve("Default Settings"), Is.EqualTo("Default Settings"));
        Assert.That(_store.Resolve(""), Is.EqualTo(""));
        Assert.That(_store.LoadDefaults().IsDefault(), Is.True);
    }

    [Test]
    public void SavedDefaultsAreUsedBySessionsWithoutTheirOwn()
    {
        PuttyTerminalSettings defaults = new() { FontName = "Cascadia Mono", FontSize = 13, Foreground = Color.FromArgb(1, 2, 3), Background = Color.FromArgb(4, 5, 6) };
        _store.SaveDefaults(defaults, 20);

        Assert.That(_store.Resolve("Default Settings"), Is.EqualTo(PuttyTerminalSettings.DefaultsSession));
        Assert.That(_store.Resolve(null), Is.EqualTo(PuttyTerminalSettings.DefaultsSession));
        Assert.That(_store.Resolve("Freeterm-abc"), Is.EqualTo("Freeterm-abc"));
        Assert.That(_store.Resolve("my own putty session"), Is.EqualTo("my own putty session"));

        PuttyTerminalSettings loaded = _store.LoadDefaults();
        Assert.That(loaded.FontName, Is.EqualTo("Cascadia Mono"));
        Assert.That(loaded.FontSize, Is.EqualTo(13));
        Assert.That(loaded.Foreground.ToArgb(), Is.EqualTo(Color.FromArgb(1, 2, 3).ToArgb()));
        Assert.That(loaded.IsDefault(), Is.False);
        Assert.That(loaded.IsDefault(_store.LoadDefaults()), Is.True, "a session equal to the saved defaults needs no session of its own");
    }

    [Test]
    public void TheKeepAliveReachesEverySessionFreetermManagesAndNoOther()
    {
        _store.Save("Freeterm-one", new PuttyTerminalSettings { FontSize = 12 });
        using (RegistryKey foreign = Registry.CurrentUser.CreateSubKey(_root + "\\Sessions\\work")) foreign.SetValue("PingIntervalSecs", 7, RegistryValueKind.DWord);

        _store.SaveDefaults(new PuttyTerminalSettings(), 25);
        Assert.That(ReadInt(PuttyTerminalSettings.DefaultsSession, "PingIntervalSecs"), Is.EqualTo(25));
        Assert.That(ReadInt("Freeterm-one", "PingIntervalSecs"), Is.EqualTo(25));
        Assert.That(ReadInt("work", "PingIntervalSecs"), Is.EqualTo(7));

        // A session created afterwards starts from the defaults, keepalive included.
        _store.Save("Freeterm-two", new PuttyTerminalSettings { FontSize = 9 });
        Assert.That(ReadInt("Freeterm-two", "PingIntervalSecs"), Is.EqualTo(25));

        _store.SaveDefaults(new PuttyTerminalSettings(), 0);
        Assert.That(ReadInt("Freeterm-two", "PingIntervalSecs"), Is.EqualTo(0));
    }

    [Test]
    public void LoggingToAFolderUsesOneFilePerHostAndDay()
    {
        string file = PuttySessionStore.LogFileIn(@"C:\logs ");
        Assert.That(file, Is.EqualTo(@"C:\logs\&H_&Y&M&D.log"));
        _store.SaveDefaults(new PuttyTerminalSettings { LogToFile = true, LogFile = file }, 30);
        PuttyTerminalSettings loaded = _store.LoadDefaults();
        Assert.That(loaded.LogToFile, Is.True);
        Assert.That(loaded.LogFile, Is.EqualTo(file));
        Assert.That(new PuttyTerminalSettings { LogToFile = true, LogFile = file }.IsDefault(loaded), Is.True);
        Assert.That(new PuttyTerminalSettings().IsDefault(loaded), Is.False);
    }
}
