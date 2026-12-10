using System.Collections.Generic;
using System.Windows.Forms;
using mRemoteNG.Connection;
using mRemoteNG.Connection.Protocol;
using mRemoteNG.Connection.Protocol.Terminal;
using mRemoteNG.Container;
using mRemoteNG.Freeterm.Terminal;
using mRemoteNG.UI.Freeterm.Terminal;
using NUnit.Framework;

namespace mRemoteNGTests.Freeterm;

public class FreetermOwnTerminalDefaultTests
{
    private static ConnectionInfo Ssh(TerminalBackend backend = TerminalBackend.Freeterm) => new()
    {
        Name = "s", Protocol = ProtocolType.SSH2, Hostname = "host", TerminalBackend = backend,
    };

    [Test]
    public void APlainSshSessionHasNoObstacle()
    {
        ConnectionInfo info = Ssh();
        info.SSHOptions = "-C -i \"C:\\keys\\a.pem\"";
        Assert.That(OwnTerminalSupport.Obstacle(info, _ => false), Is.EqualTo(OwnTerminalObstacle.None));
        Assert.That(OwnTerminalSupport.ShouldUse(info, _ => false), Is.True);
    }

    [Test]
    public void WhatOnlyPuttyDoesKeepsTheSessionInPutty()
    {
        ConnectionInfo telnet = Ssh();
        telnet.Protocol = ProtocolType.Telnet;
        Assert.That(OwnTerminalSupport.Obstacle(telnet, _ => false), Is.EqualTo(OwnTerminalObstacle.NotSsh2));

        ConnectionInfo jump = Ssh();
        jump.SSHTunnelConnectionName = "bastion";
        Assert.That(OwnTerminalSupport.Obstacle(jump, _ => false), Is.EqualTo(OwnTerminalObstacle.JumpHost));

        ConnectionInfo command = Ssh();
        command.OpeningCommand = "sudo -i";
        Assert.That(OwnTerminalSupport.Obstacle(command, _ => false), Is.EqualTo(OwnTerminalObstacle.OpeningCommand));

        ConnectionInfo x11 = Ssh();
        x11.SSHOptions = "-X";
        Assert.That(OwnTerminalSupport.Obstacle(x11, _ => false), Is.EqualTo(OwnTerminalObstacle.ExtraSshOptions));

        ConnectionInfo tunnel = Ssh();
        tunnel.SSHOptions = "-L 8080:localhost:80";
        Assert.That(OwnTerminalSupport.Obstacle(tunnel, _ => false), Is.EqualTo(OwnTerminalObstacle.ExtraSshOptions));

        ConnectionInfo foreign = Ssh();
        foreign.PuttySession = "my putty profile";
        Assert.That(OwnTerminalSupport.Obstacle(foreign, _ => false), Is.EqualTo(OwnTerminalObstacle.ForeignPuttySession));

        ConnectionInfo protectedKey = Ssh();
        protectedKey.SSHOptions = "-i C:\\keys\\locked.pem";
        string asked = null;
        Assert.That(OwnTerminalSupport.Obstacle(protectedKey, path => { asked = path; return true; }),
            Is.EqualTo(OwnTerminalObstacle.KeyNeedsPassphrase));
        Assert.That(asked, Is.EqualTo("C:\\keys\\locked.pem"));
        Assert.That(OwnTerminalSupport.ShouldUse(protectedKey, _ => true), Is.False);
    }

    [Test]
    public void FreetermsOwnPuttySessionIsNoObstacle()
    {
        ConnectionInfo info = Ssh();
        info.PuttySession = "Freeterm-1234";
        Assert.That(OwnTerminalSupport.Obstacle(info, _ => false), Is.EqualTo(OwnTerminalObstacle.None));
    }

    [Test]
    public void ASessionSetToPuttyStaysInPutty()
    {
        Assert.That(OwnTerminalSupport.ShouldUse(Ssh(TerminalBackend.PuttyNg), _ => false), Is.False);
    }

    [Test]
    public void AMissingKeyFileIsNotAPassphraseProblem()
    {
        Assert.That(OwnTerminalSupport.KeyNeedsPassphrase("Z:\\no\\such\\key.pem"), Is.False);
    }

    [Test]
    public void AdoptMovesOnlySshSessionsThatUsedPutty()
    {
        ConnectionInfo ssh = Ssh(TerminalBackend.PuttyNg);
        ConnectionInfo already = Ssh();
        ConnectionInfo console = Ssh(TerminalBackend.WindowsTerminal);
        ConnectionInfo rdp = new() { Protocol = ProtocolType.RDP, TerminalBackend = TerminalBackend.PuttyNg };
        ContainerInfo folder = new() { Protocol = ProtocolType.SSH2, TerminalBackend = TerminalBackend.PuttyNg };

        int changed = OwnTerminalSupport.Adopt(new List<ConnectionInfo> { ssh, already, console, rdp, folder, null });

        Assert.That(changed, Is.EqualTo(1));
        Assert.That(ssh.TerminalBackend, Is.EqualTo(TerminalBackend.Freeterm));
        Assert.That(console.TerminalBackend, Is.EqualTo(TerminalBackend.WindowsTerminal));
        Assert.That(rdp.TerminalBackend, Is.EqualTo(TerminalBackend.PuttyNg));
        Assert.That(folder.TerminalBackend, Is.EqualTo(TerminalBackend.PuttyNg));
    }

    [Test]
    public void AdoptTakesOverAValueInheritedFromTheFolder()
    {
        ContainerInfo folder = new() { TerminalBackend = TerminalBackend.PuttyNg };
        ConnectionInfo ssh = Ssh(TerminalBackend.WindowsTerminal);
        folder.AddChild(ssh);
        ssh.Inheritance.TerminalBackend = true;

        Assert.That(OwnTerminalSupport.Adopt(new[] { ssh }), Is.EqualTo(1));
        Assert.That(ssh.Inheritance.TerminalBackend, Is.False);
        Assert.That(ssh.TerminalBackend, Is.EqualTo(TerminalBackend.Freeterm));
    }

    [Test]
    public void TheFactoryOpensTheOwnTerminalOrFallsBackToPutty()
    {
        ProtocolFactory factory = new();
        Assert.That(factory.CreateProtocol(Ssh()), Is.InstanceOf<ProtocolFreetermSsh>());

        ConnectionInfo jump = Ssh();
        jump.SSHTunnelConnectionName = "bastion";
        Assert.That(factory.CreateProtocol(jump), Is.InstanceOf<PuttyBase>());
    }

    [TestCase("r", StoppedSessionAction.Reconnect)]
    [TestCase("R", StoppedSessionAction.Reconnect)]
    [TestCase("\r", StoppedSessionAction.Close)]
    [TestCase("x", StoppedSessionAction.None)]
    [TestCase("rm -rf\r", StoppedSessionAction.None)]
    [TestCase("", StoppedSessionAction.None)]
    [TestCase(null, StoppedSessionAction.None)]
    public void KeysOfAStoppedSession(string typed, StoppedSessionAction expected)
    {
        Assert.That(StoppedSessionKeys.Decide(typed), Is.EqualTo(expected));
    }

    [Test]
    public void KeysOfTheStoppedStrip()
    {
        Assert.That(StoppedSessionKeys.Decide(Keys.R), Is.EqualTo(StoppedSessionAction.Reconnect));
        Assert.That(StoppedSessionKeys.Decide(Keys.Enter), Is.EqualTo(StoppedSessionAction.Close));
        Assert.That(StoppedSessionKeys.Decide(Keys.Control | Keys.R), Is.EqualTo(StoppedSessionAction.None));
        Assert.That(StoppedSessionKeys.Decide(Keys.A), Is.EqualTo(StoppedSessionAction.None));
    }

    [TestCase("PuTTY (inactive)", true)]
    [TestCase("PuTTYNG (inactive) ", true)]
    [TestCase("user@host: ~", false)]
    [TestCase("", false)]
    [TestCase(null, false)]
    public void AnEndedPuttySessionIsToldByItsTitle(string title, bool inactive)
    {
        Assert.That(StoppedSessionKeys.IsInactivePuttyTitle(title), Is.EqualTo(inactive));
    }
}
