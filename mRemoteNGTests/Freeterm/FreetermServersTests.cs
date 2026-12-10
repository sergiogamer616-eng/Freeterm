using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using mRemoteNG.Freeterm;
using mRemoteNG.Freeterm.Servers;
using mRemoteNG.UI.Freeterm;
using NUnit.Framework;

namespace mRemoteNGTests.Freeterm;

public class FreetermServersTests
{
    private string _root;

    [SetUp]
    public void CreateFolder()
    {
        _root = Path.Combine(Path.GetTempPath(), "freeterm_srv_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "sub dir"));
        File.WriteAllText(Path.Combine(_root, "hello.txt"), "hola");
        File.WriteAllBytes(Path.Combine(_root, "sub dir", "big.bin"), Enumerable.Range(0, 1300).Select(i => (byte)i).ToArray());
    }

    [TearDown]
    public void RemoveFolder()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { /* a server may still hold a file for a moment */ }
    }

    [TestCase("/hello.txt", true)]
    [TestCase("sub dir/big.bin", true)]
    [TestCase("/", true)]
    [TestCase("/../secret.txt", false)]
    [TestCase("..\\..\\windows\\win.ini", false)]
    [TestCase("/sub dir/../../x", false)]
    [TestCase("C:/Windows/win.ini", false)]
    [TestCase("hello.txt:stream", false)]
    public void PathsNeverLeaveTheServedFolder(string clientPath, bool allowed)
    {
        string resolved = FileServerBase.ResolveUnder(_root, clientPath);
        Assert.That(resolved != null, Is.EqualTo(allowed));
        if (resolved != null) Assert.That(resolved, Does.StartWith(_root));
    }

    [Test]
    public void HttpServesFilesAndListingsAndNothingElse()
    {
        using HttpFileServer server = new();
        server.Start(_root, 0);
        using HttpClient client = new() { BaseAddress = new Uri($"http://127.0.0.1:{server.Port}/") };

        Assert.That(client.GetStringAsync("hello.txt").Result, Is.EqualTo("hola"));
        Assert.That(client.GetByteArrayAsync("sub%20dir/big.bin").Result.Length, Is.EqualTo(1300));
        Assert.That(client.GetStringAsync("").Result, Does.Contain("hello.txt").And.Contain("sub%20dir/"));
        Assert.That(client.GetAsync("missing.txt").Result.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(RawHttp(server.Port, "GET /../secret.txt HTTP/1.0\r\n\r\n"), Does.StartWith("HTTP/1.1 404"));
        Assert.That(RawHttp(server.Port, "POST /hello.txt HTTP/1.0\r\n\r\n"), Does.StartWith("HTTP/1.1 405"));

        server.Stop();
        Assert.That(server.IsRunning, Is.False);
    }

    private static string RawHttp(int port, string request)
    {
        using TcpClient client = new("127.0.0.1", port);
        NetworkStream stream = client.GetStream();
        byte[] bytes = Encoding.ASCII.GetBytes(request);
        stream.Write(bytes, 0, bytes.Length);
        using StreamReader reader = new(stream, Encoding.ASCII);
        return reader.ReadToEnd();
    }

    [Test]
    public void TftpSendsAndReceivesFiles()
    {
        using TftpServer server = new();
        server.Start(_root, 0);
        IPEndPoint serverEnd = new(IPAddress.Loopback, server.Port);

        // Read a file that needs three data packets (512 + 512 + 276 bytes).
        using (UdpClient client = new(new IPEndPoint(IPAddress.Loopback, 0)))
        {
            client.Client.ReceiveTimeout = 5000;
            byte[] request = new byte[] { 0, 1 }.Concat(Encoding.ASCII.GetBytes("sub dir/big.bin\0octet\0")).ToArray();
            client.Send(request, request.Length, serverEnd);
            using MemoryStream received = new();
            while (true)
            {
                IPEndPoint from = null;
                byte[] packet = client.Receive(ref from);
                Assert.That(packet[1], Is.EqualTo(3), "a DATA packet was expected");
                received.Write(packet, 4, packet.Length - 4);
                client.Send(new byte[] { 0, 4, packet[2], packet[3] }, 4, from);
                if (packet.Length - 4 < 512) break;
            }

            Assert.That(received.ToArray(), Is.EqualTo(File.ReadAllBytes(Path.Combine(_root, "sub dir", "big.bin"))));
        }

        // Write a new file, then check an existing one is refused.
        using (UdpClient client = new(new IPEndPoint(IPAddress.Loopback, 0)))
        {
            client.Client.ReceiveTimeout = 5000;
            byte[] request = new byte[] { 0, 2 }.Concat(Encoding.ASCII.GetBytes("new.txt\0octet\0")).ToArray();
            client.Send(request, request.Length, serverEnd);
            IPEndPoint from = null;
            byte[] ack = client.Receive(ref from);
            Assert.That(ack.Take(4), Is.EqualTo(new byte[] { 0, 4, 0, 0 }));
            byte[] data = new byte[] { 0, 3, 0, 1 }.Concat(Encoding.ASCII.GetBytes("nuevo")).ToArray();
            client.Send(data, data.Length, from);
            Assert.That(client.Receive(ref from).Take(4), Is.EqualTo(new byte[] { 0, 4, 0, 1 }));

            byte[] again = new byte[] { 0, 2 }.Concat(Encoding.ASCII.GetBytes("hello.txt\0octet\0")).ToArray();
            client.Send(again, again.Length, serverEnd);
            Assert.That(client.Receive(ref from)[1], Is.EqualTo(5), "an ERROR packet was expected");
        }

        server.Stop();
        Assert.That(File.ReadAllText(Path.Combine(_root, "new.txt")), Is.EqualTo("nuevo"));
        Assert.That(File.ReadAllText(Path.Combine(_root, "hello.txt")), Is.EqualTo("hola"));
    }

    [Test]
    public void FtpListsUploadsAndDownloadsForItsUser()
    {
        using FtpServer server = new() { UserName = "sergio", Password = "secreto" };
        server.Start(_root, 0);
        using TcpClient control = new("127.0.0.1", server.Port);
        control.ReceiveTimeout = 5000;
        NetworkStream stream = control.GetStream();
        StreamReader reader = new(stream, Encoding.UTF8);
        StreamWriter writer = new(stream, new UTF8Encoding(false)) { NewLine = "\r\n", AutoFlush = true };

        string Send(string command)
        {
            if (command != null) writer.WriteLine(command);
            return reader.ReadLine();
        }

        TcpClient Passive()
        {
            string reply = Send("EPSV");
            Assert.That(reply, Does.StartWith("229"));
            int port = int.Parse(reply.Split('|')[3]);
            return new TcpClient("127.0.0.1", port);
        }

        Assert.That(Send(null), Does.StartWith("220"));
        Assert.That(Send("PWD"), Does.StartWith("530"));
        Assert.That(Send("USER sergio"), Does.StartWith("331"));
        Assert.That(Send("PASS wrong"), Does.StartWith("530"));
        Assert.That(Send("USER sergio"), Does.StartWith("331"));
        Assert.That(Send("PASS secreto"), Does.StartWith("230"));
        Assert.That(Send("CWD /../.."), Does.StartWith("250"));
        Assert.That(Send("PWD"), Does.Contain("\"/\""));

        using (TcpClient data = Passive())
        {
            Assert.That(Send("LIST"), Does.StartWith("150"));
            string listing = new StreamReader(data.GetStream()).ReadToEnd();
            Assert.That(listing, Does.Contain("hello.txt").And.Contain("sub dir"));
            Assert.That(Send(null), Does.StartWith("226"));
        }

        using (TcpClient data = Passive())
        {
            Assert.That(Send("STOR sub dir/subido.txt"), Does.StartWith("150"));
            byte[] content = Encoding.UTF8.GetBytes("contenido");
            data.GetStream().Write(content, 0, content.Length);
            data.Close();
            Assert.That(Send(null), Does.StartWith("226"));
        }

        using (TcpClient data = Passive())
        {
            Assert.That(Send("RETR /sub dir/subido.txt"), Does.StartWith("150"));
            Assert.That(new StreamReader(data.GetStream()).ReadToEnd(), Is.EqualTo("contenido"));
            Assert.That(Send(null), Does.StartWith("226"));
        }

        Assert.That(Send("RETR ../../etc/passwd"), Does.StartWith("550"));
        Assert.That(Send("DELE /sub dir/subido.txt"), Does.StartWith("250"));
        Assert.That(Send("QUIT"), Does.StartWith("221"));
        server.Stop();
        Assert.That(File.Exists(Path.Combine(_root, "sub dir", "subido.txt")), Is.False);
    }

    [Test]
    public void AnonymousFtpCanOnlyRead()
    {
        using FtpServer server = new();
        server.Start(_root, 0);
        using TcpClient control = new("127.0.0.1", server.Port);
        control.ReceiveTimeout = 5000;
        NetworkStream stream = control.GetStream();
        StreamReader reader = new(stream, Encoding.UTF8);
        StreamWriter writer = new(stream, new UTF8Encoding(false)) { NewLine = "\r\n", AutoFlush = true };
        Assert.That(reader.ReadLine(), Does.StartWith("220"));
        writer.WriteLine("USER anonymous");
        Assert.That(reader.ReadLine(), Does.StartWith("331"));
        writer.WriteLine("PASS x");
        Assert.That(reader.ReadLine(), Does.StartWith("230"));
        writer.WriteLine("DELE hello.txt");
        Assert.That(reader.ReadLine(), Does.StartWith("550"));
        writer.WriteLine("SIZE hello.txt");
        Assert.That(reader.ReadLine(), Is.EqualTo("213 4"));
        server.Stop();
        Assert.That(File.Exists(Path.Combine(_root, "hello.txt")), Is.True);
    }
}

public class FreetermViewTests
{
    [Test]
    public void ViewSettingsRoundTripAndNeverHideBothBars()
    {
        string path = Path.Combine(Path.GetTempPath(), "freeterm_view_" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            Assert.That(FreetermViewSettings.Load(path).ShowButtonsBar, Is.True);
            new FreetermViewSettings { ShowMenuBar = false, ShowButtonsBar = false, ButtonMode = ToolbarButtonMode.Small, SidebarOnRight = true }.Save(path);
            FreetermViewSettings loaded = FreetermViewSettings.Load(path);
            Assert.That(loaded.ShowMenuBar, Is.False);
            Assert.That(loaded.ShowButtonsBar, Is.True);
            Assert.That(loaded.ButtonMode, Is.EqualTo(ToolbarButtonMode.Small));
            Assert.That(loaded.SidebarOnRight, Is.True);

            File.WriteAllText(path, "{ not json");
            Assert.That(FreetermViewSettings.Load(path).ButtonMode, Is.EqualTo(ToolbarButtonMode.Captions));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestCase(1, SplitMode.Four, new[] { 0 })]
    [TestCase(3, SplitMode.SideBySide, new[] { 0, 1, 0 })]
    [TestCase(3, SplitMode.Four, new[] { 0, 1, 2 })]
    [TestCase(6, SplitMode.Four, new[] { 0, 1, 2, 3, 0, 1 })]
    [TestCase(4, SplitMode.Single, new[] { 0, 0, 0, 0 })]
    [TestCase(0, SplitMode.Stacked, new int[0])]
    public void TerminalsAreSharedOutAmongTheAreas(int terminals, SplitMode mode, int[] expected) =>
        Assert.That(TerminalSplit.Distribute(terminals, mode), Is.EqualTo(expected));
}

public class FreetermPackagesAndXDesktopTests
{
    private const string SearchOutput =
        "   -\r   \\\r                                        \rNombre                 Id                       Versión   Coincidencia  Origen\r\n" +
        "---------------------------------------------------------------------------------\r\n" +
        "PuTTY                  PuTTY.PuTTY              0.83.0.0                winget\r\n" +
        "WinSCP                 WinSCP.WinSCP            6.5.3     Tag: ssh      winget\r\n" +
        "Un nombre muy largo…   Editor.Con.Id.Cortado…   1.0                     winget\r\n" +
        "Notepad++              Notepad++.Notepad++      8.8.1                   winget\r\n";

    [Test]
    public void WingetTablesAreReadByColumnPosition()
    {
        var packages = mRemoteNG.Freeterm.Toolbox.WingetParser.Parse(SearchOutput);
        Assert.That(packages.Select(p => p.Id), Is.EqualTo(new[] { "PuTTY.PuTTY", "WinSCP.WinSCP", "Notepad++.Notepad++" }));
        Assert.That(packages[0], Is.EqualTo(new mRemoteNG.Freeterm.Toolbox.WingetPackage("PuTTY", "PuTTY.PuTTY", "0.83.0.0", "winget")));
        Assert.That(packages[1].Version, Is.EqualTo("6.5.3"));
        Assert.That(mRemoteNG.Freeterm.Toolbox.WingetParser.Parse("No se encontró ningún paquete."), Is.Empty);
    }

    [TestCase("Git.Git", true)]
    [TestCase("Notepad++.Notepad++", true)]
    [TestCase("a & calc", false)]
    [TestCase("Cortado…", false)]
    [TestCase("-flag", false)]
    [TestCase("", false)]
    public void OnlyPlainIdsReachTheCommandLine(string id, bool safe) =>
        Assert.That(mRemoteNG.Freeterm.Toolbox.WingetParser.IsSafeId(id), Is.EqualTo(safe));

    [Test]
    public void TheXauthorityFileHoldsOneWildcardCookie()
    {
        byte[] cookie = Enumerable.Range(1, 16).Select(i => (byte)i).ToArray();
        byte[] expected = new byte[] { 0xFF, 0xFF, 0, 0, 0, 1, (byte)'1', 0, 18 }
            .Concat(Encoding.ASCII.GetBytes("MIT-MAGIC-COOKIE-1")).Concat(new byte[] { 0, 16 }).Concat(cookie).ToArray();
        Assert.That(XDesktop.BuildXauthority(1, cookie), Is.EqualTo(expected));
    }

    [TestCase(@"C:\Users\Sergio\AppData\Local\Freeterm\x11\display1.xauth", "/mnt/c/Users/Sergio/AppData/Local/Freeterm/x11/display1.xauth")]
    [TestCase(@"d:\x", "/mnt/d/x")]
    [TestCase(@"\\server\share\x", null)]
    [TestCase("", null)]
    public void WindowsPathsBecomeWslPaths(string windows, string expected) => Assert.That(XDesktop.ToWslPath(windows), Is.EqualTo(expected));

    [Test]
    public void TheWslCommandTriesLocalhostThenTheGateway()
    {
        string command = XDesktop.BuildWslCommand("twm", "/mnt/c/Users/O'Neil/display1.xauth", 1);
        Assert.That(command, Does.StartWith(@"export XAUTHORITY='/mnt/c/Users/O'\''Neil/display1.xauth'; "));
        Assert.That(command, Does.EndWith("DISPLAY=127.0.0.1:1 twm || DISPLAY=${H:-127.0.0.1}:1 twm"));
        Assert.Throws<ArgumentException>(() => XDesktop.BuildWslCommand("twm; rm -rf ~", "/x", 1));
    }
}
