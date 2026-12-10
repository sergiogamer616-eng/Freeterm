using System;
using System.IO;
using System.Linq;
using mRemoteNG.Connection;
using mRemoteNG.Connection.Protocol;
using mRemoteNG.Container;
using mRemoteNG.Freeterm;
using mRemoteNG.Freeterm.Passwords;
using mRemoteNG.Tree.Root;
using NUnit.Framework;

namespace mRemoteNGTests.Freeterm;

// Every password in these tests is made up.
public class FreetermPasswordsTests
{
    private RootNodeInfo _root;
    private ContainerInfo _folder;
    private ConnectionInfo _withPassword, _withoutPassword, _inheriting;

    [SetUp]
    public void BuildTree()
    {
        _root = new RootNodeInfo(RootNodeType.Connection);
        _folder = new ContainerInfo { Name = "Lab", Username = "folderuser", Password = "folder-invented-1" };
        ContainerInfo inner = new() { Name = "Inner" };
        _withPassword = new ConnectionInfo { Name = "alpha", Hostname = "alpha.example.test", Username = "ana", Password = "invented-2", Protocol = ProtocolType.SSH2 };
        _withoutPassword = new ConnectionInfo { Name = "beta", Hostname = "beta.example.test", Username = "ben" };
        _inheriting = new ConnectionInfo { Name = "gamma", Hostname = "gamma.example.test" };
        _root.AddChild(_folder);
        _root.AddChild(_withoutPassword);
        _folder.AddChild(_withPassword);
        _folder.AddChild(inner);
        inner.AddChild(_inheriting);
        // Other tests switch the default inheritance on for every new session; be explicit here.
        foreach (ConnectionInfo node in new[] { _folder, inner, _withPassword, _withoutPassword, _inheriting })
            node.Inheritance.TurnOffInheritanceCompletely();
        _inheriting.Inheritance.Password = true;
    }

    [Test]
    public void ListsOnlyNodesThatStoreAPasswordThemselves()
    {
        var entries = PasswordVault.List(new[] { (ContainerInfo)_root });
        Assert.That(entries.Select(entry => entry.Connection), Is.EquivalentTo(new[] { _folder, _withPassword }));
        var alpha = entries.Single(entry => entry.Connection == _withPassword);
        Assert.That(alpha.Path, Is.EqualTo("Lab / alpha"));
        Assert.That(alpha.Protocol, Is.EqualTo("SSH2"));
        Assert.That(alpha.Username, Is.EqualTo("ana"));
        Assert.That(alpha.Host, Is.EqualTo("alpha.example.test"));
    }

    [Test]
    public void AnInheritedPasswordIsNotListedTwice()
    {
        _inheriting.Password = "invented-own-6";
        Assert.That(PasswordVault.List(new[] { (ContainerInfo)_root }).Select(entry => entry.Connection), Does.Not.Contain(_inheriting));
        Assert.That(PasswordVault.HasOwnPassword(_inheriting), Is.False);
    }

    [Test]
    public void ThePuttySessionsRootIsIgnored()
    {
        var puttyRoot = new RootPuttySessionsNodeInfo();
        Assert.That(PasswordVault.List(new ContainerInfo[] { puttyRoot }), Is.Empty);
        Assert.That(PasswordVault.List(null), Is.Empty);
    }

    [Test]
    public void ClearForgetsThePasswordAndKeepsTheSession()
    {
        var entries = PasswordVault.List(new[] { (ContainerInfo)_root });
        Assert.That(PasswordVault.Clear(entries.Where(entry => entry.Connection == _withPassword)), Is.EqualTo(1));
        Assert.That(_withPassword.Password, Is.Empty);
        Assert.That(_folder.Children, Does.Contain(_withPassword));
        Assert.That(PasswordVault.List(new[] { (ContainerInfo)_root }).Select(entry => entry.Connection), Is.EqualTo(new[] { _folder }));
    }

    [Test]
    public void AFreshFileHasNoMasterPassword()
    {
        Assert.That(PasswordVault.HasMaster(_root), Is.False);
        Assert.That(PasswordVault.HasMaster(null), Is.False);
        Assert.That(PasswordVault.IsMaster(_root, _root.DefaultPassword), Is.False, "the built-in key must never unlock anything");
        Assert.That(PasswordVault.IsMaster(_root, ""), Is.False);
    }

    [Test]
    public void SettingTheMasterPasswordProtectsTheRootNode()
    {
        PasswordVault.SetMaster(_root, "invented-master-3");
        Assert.That(PasswordVault.HasMaster(_root), Is.True);
        Assert.That(_root.Password, Is.True);
        Assert.That(_root.PasswordString, Is.EqualTo("invented-master-3"));
        Assert.That(PasswordVault.IsMaster(_root, "invented-master-3"), Is.True);
        Assert.That(PasswordVault.IsMaster(_root, "invented-master-4"), Is.False);
        Assert.That(PasswordVault.IsMaster(_root, null), Is.False);
    }

    [Test]
    public void TheBuiltInKeyAndAnEmptyTextAreRefusedAsMaster()
    {
        Assert.That(PasswordVault.IsAcceptableMaster(_root, ""), Is.False);
        Assert.That(PasswordVault.IsAcceptableMaster(_root, _root.DefaultPassword), Is.False);
        Assert.Throws<ArgumentException>(() => PasswordVault.SetMaster(_root, _root.DefaultPassword));
        Assert.That(PasswordVault.HasMaster(_root), Is.False);
    }

    [Test]
    public void RemovingTheMasterGoesBackToTheUnprotectedState()
    {
        PasswordVault.SetMaster(_root, "invented-master-3");
        PasswordVault.RemoveMaster(_root);
        Assert.That(PasswordVault.HasMaster(_root), Is.False);
        Assert.That(_root.Password, Is.False);
        Assert.That(_root.PasswordString, Is.EqualTo(_root.DefaultPassword));
        Assert.That(PasswordVault.IsMaster(_root, "invented-master-3"), Is.False);
    }

    [Test]
    public void ThePolicyDecidesWithoutAskingUnlessItIsAsk()
    {
        int asked = 0;
        Assert.That(PasswordVault.ShouldStore(PasswordSavePolicy.Always, () => { asked++; return false; }), Is.True);
        Assert.That(PasswordVault.ShouldStore(PasswordSavePolicy.Never, () => { asked++; return true; }), Is.False);
        Assert.That(asked, Is.EqualTo(0));
        Assert.That(PasswordVault.ShouldStore(PasswordSavePolicy.Ask, () => { asked++; return true; }), Is.True);
        Assert.That(PasswordVault.ShouldStore(PasswordSavePolicy.Ask, () => { asked++; return false; }), Is.False);
        Assert.That(asked, Is.EqualTo(2));
    }

    [Test]
    public void TheExportIsCsvWithQuotedCells()
    {
        _withPassword.Password = "inv,ented \"5\"";
        var entries = PasswordVault.List(new[] { (ContainerInfo)_root }).Where(entry => entry.Connection == _withPassword);
        string[] lines = PasswordVault.ToCsv(entries).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.That(lines[0], Is.EqualTo("Session,Protocol,Username,Host,Password"));
        Assert.That(lines[1], Is.EqualTo("Lab / alpha,SSH2,ana,alpha.example.test,\"inv,ented \"\"5\"\"\""));
        Assert.That(lines, Has.Length.EqualTo(2));
    }

    [Test]
    public void SettingsKeepThePolicyAndSurviveADamagedFile()
    {
        string path = Path.Combine(Path.GetTempPath(), "freeterm_settings_" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            Assert.That(FreetermSettings.Load(path).PasswordPolicy, Is.EqualTo(PasswordSavePolicy.Ask));
            new FreetermSettings { PasswordPolicy = PasswordSavePolicy.Never }.Save(path);
            Assert.That(FreetermSettings.Load(path).PasswordPolicy, Is.EqualTo(PasswordSavePolicy.Never));
            File.WriteAllText(path, "{ not json");
            Assert.That(FreetermSettings.Load(path).PasswordPolicy, Is.EqualTo(PasswordSavePolicy.Ask));
            File.WriteAllText(path, "{ \"PasswordPolicy\": 77 }");
            Assert.That(FreetermSettings.Load(path).PasswordPolicy, Is.EqualTo(PasswordSavePolicy.Ask));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
