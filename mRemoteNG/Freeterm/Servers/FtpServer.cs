using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace mRemoteNG.Freeterm.Servers
{
    /// <summary>
    /// A small FTP server for one folder: passive mode, binary transfers, one user. With no
    /// user name set, anyone may sign in ("anonymous") but only to read.
    /// </summary>
    public sealed class FtpServer : FileServerBase
    {
        private TcpListener _listener;

        public override string Name => "FTP";
        public override int DefaultPort => 21;

        /// <summary>The account that may read and write. Empty: anonymous, read-only access.</summary>
        public string UserName { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;

        protected override int Open(int port, CancellationToken cancel)
        {
            TcpListener listener = new(IPAddress.Any, port);
            listener.Start();
            _listener = listener;
            Task.Run(async () =>
            {
                while (!cancel.IsCancellationRequested)
                {
                    TcpClient client;
                    try { client = await listener.AcceptTcpClientAsync(cancel); }
                    catch (Exception) { break; }
                    _ = Task.Run(() => new Session(this, client, cancel).Run());
                }
            });
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }

        protected override void Close() => _listener?.Stop();

        private sealed class Session
        {
            private readonly FtpServer _server;
            private readonly TcpClient _client;
            private readonly CancellationToken _cancel;
            private readonly string _who;
            private StreamWriter _out;
            private TcpListener _passive;
            private string _directory = "/";
            private string _user = string.Empty;
            private string _renameFrom;
            private bool _signedIn;
            private bool _canWrite;

            public Session(FtpServer server, TcpClient client, CancellationToken cancel)
            {
                _server = server;
                _client = client;
                _cancel = cancel;
                _who = (client.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString() ?? "?";
            }

            public void Run()
            {
                using (_client)
                {
                    try
                    {
                        _client.ReceiveTimeout = 300000;
                        NetworkStream stream = _client.GetStream();
                        using StreamReader reader = new(stream, new UTF8Encoding(false));
                        _out = new StreamWriter(stream, new UTF8Encoding(false)) { NewLine = "\r\n", AutoFlush = true };
                        using CancellationTokenRegistration stop = _cancel.Register(() => _client.Close());
                        Reply("220 Freeterm FTP server ready");
                        string line;
                        while ((line = reader.ReadLine()) != null)
                        {
                            int space = line.IndexOf(' ');
                            string command = (space < 0 ? line : line[..space]).ToUpperInvariant();
                            string argument = space < 0 ? string.Empty : line[(space + 1)..].Trim();
                            if (command == "QUIT") { Reply("221 Bye"); break; }
                            try { Handle(command, argument); }
                            catch (IOException ex) { Reply("550 " + ex.Message.Replace('\r', ' ').Replace('\n', ' ')); }
                            catch (UnauthorizedAccessException) { Reply("550 Permission denied"); }
                        }
                    }
                    catch (Exception)
                    {
                        // The client went away, or the server is stopping.
                    }
                    finally
                    {
                        _passive?.Stop();
                    }
                }
            }

            private void Reply(string text) => _out.WriteLine(text);

            private void Handle(string command, string argument)
            {
                switch (command)
                {
                    case "USER":
                        _user = argument;
                        _signedIn = false;
                        Reply("331 Password required");
                        return;
                    case "PASS":
                        SignIn(argument);
                        return;
                    case "FEAT":
                        Reply("211-Features\r\n PASV\r\n EPSV\r\n SIZE\r\n MDTM\r\n UTF8\r\n211 End");
                        return;
                    case "SYST": Reply("215 UNIX Type: L8"); return;
                    case "NOOP": Reply("200 OK"); return;
                    case "OPTS": Reply("200 OK"); return;
                }

                if (!_signedIn)
                {
                    Reply("530 Please sign in with USER and PASS");
                    return;
                }

                switch (command)
                {
                    case "PWD": Reply($"257 \"{_directory}\" is the current directory"); break;
                    case "TYPE": Reply("200 Type set"); break;
                    case "MODE": case "STRU": Reply("200 OK"); break;
                    case "CWD": ChangeDirectory(argument); break;
                    case "CDUP": ChangeDirectory(".."); break;
                    case "PASV": OpenPassive(extended: false); break;
                    case "EPSV": OpenPassive(extended: true); break;
                    case "PORT": case "EPRT": Reply("502 Active mode is not supported; use passive mode"); break;
                    case "LIST": case "NLST": List(argument, namesOnly: command == "NLST"); break;
                    case "RETR": Retrieve(argument); break;
                    case "SIZE":
                    {
                        string file = Local(argument);
                        if (file != null && File.Exists(file)) Reply("213 " + new FileInfo(file).Length);
                        else Reply("550 Not a file");
                        break;
                    }
                    case "MDTM":
                    {
                        string file = Local(argument);
                        if (file != null && File.Exists(file)) Reply("213 " + File.GetLastWriteTimeUtc(file).ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture));
                        else Reply("550 Not a file");
                        break;
                    }
                    case "STOR": case "DELE": case "MKD": case "RMD": case "RNFR": case "RNTO":
                        if (!_canWrite) { Reply("550 This account can only read"); break; }
                        Write(command, argument);
                        break;
                    default: Reply("502 Command not implemented"); break;
                }
            }

            private void SignIn(string password)
            {
                bool anonymous = _server.UserName.Length == 0;
                bool ok = anonymous
                    ? _user.Length > 0
                    : Same(_user, _server.UserName) & Same(password, _server.Password);
                _signedIn = ok;
                _canWrite = ok && !anonymous;
                Reply(ok ? "230 Signed in" : "530 Wrong user name or password");
                _server.Report($"{_who} {(ok ? "signed in" : "sign-in refused")} ({_user})");
            }

            // Compared in constant time, so the reply time says nothing about the password.
            private static bool Same(string a, string b) =>
                CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(a ?? string.Empty)), SHA256.HashData(Encoding.UTF8.GetBytes(b ?? string.Empty)));

            // The client's path as an absolute path inside the served tree ("/a/b"), without "." and "..".
            private string Virtual(string path)
            {
                string combined = string.IsNullOrEmpty(path) ? _directory : path.StartsWith('/') ? path : _directory.TrimEnd('/') + "/" + path;
                System.Collections.Generic.List<string> parts = new();
                foreach (string part in combined.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (part == ".") continue;
                    if (part == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); continue; }
                    parts.Add(part);
                }

                return "/" + string.Join("/", parts);
            }

            private string Local(string path) => _server.Resolve(Virtual(path));

            private void ChangeDirectory(string path)
            {
                string target = Virtual(path);
                string local = _server.Resolve(target);
                if (local == null || !Directory.Exists(local)) { Reply("550 No such directory"); return; }
                _directory = target;
                Reply("250 Directory changed");
            }

            private void OpenPassive(bool extended)
            {
                _passive?.Stop();
                // The data port is opened on the address the client already reached us on.
                IPAddress address = ((IPEndPoint)_client.Client.LocalEndPoint).Address;
                if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
                _passive = new TcpListener(address, 0);
                _passive.Start(1);
                int port = ((IPEndPoint)_passive.LocalEndpoint).Port;
                if (extended) Reply($"229 Entering Extended Passive Mode (|||{port}|)");
                else Reply($"227 Entering Passive Mode ({address.ToString().Replace('.', ',')},{port >> 8},{port & 255})");
            }

            // Runs a transfer over the data connection the client opens after PASV.
            private void WithData(Action<NetworkStream> transfer)
            {
                TcpListener passive = _passive;
                _passive = null;
                if (passive == null) { Reply("425 Use PASV first"); return; }
                try
                {
                    Reply("150 Opening data connection");
                    Task<TcpClient> accept = passive.AcceptTcpClientAsync();
                    if (!accept.Wait(15000)) { Reply("425 No data connection"); return; }
                    using TcpClient data = accept.Result;
                    // Only the client of this session may use its data port.
                    if (!Equals((data.Client.RemoteEndPoint as IPEndPoint)?.Address, (_client.Client.RemoteEndPoint as IPEndPoint)?.Address))
                    {
                        Reply("425 Data connection from another address refused");
                        return;
                    }

                    using (NetworkStream stream = data.GetStream()) transfer(stream);
                    Reply("226 Transfer complete");
                }
                finally
                {
                    passive.Stop();
                }
            }

            private void List(string argument, bool namesOnly)
            {
                // Clients send options such as "-la" in place of a path.
                string path = argument.StartsWith('-') ? string.Empty : argument;
                string local = Local(path);
                if (local == null || !Directory.Exists(local)) { Reply("550 No such directory"); return; }
                StringBuilder listing = new();
                foreach (FileSystemInfo entry in new DirectoryInfo(local).EnumerateFileSystemInfos().OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
                {
                    if (namesOnly) { listing.Append(entry.Name).Append("\r\n"); continue; }
                    bool directory = entry is DirectoryInfo;
                    long size = entry is FileInfo file ? file.Length : 0;
                    DateTime modified = entry.LastWriteTime;
                    string when = modified > DateTime.Now.AddMonths(-6)
                        ? modified.ToString("MMM dd HH:mm", CultureInfo.InvariantCulture)
                        : modified.ToString("MMM dd  yyyy", CultureInfo.InvariantCulture);
                    listing.Append(directory ? "drwxr-xr-x" : "-rw-r--r--").Append(" 1 owner group ")
                        .Append(size.ToString(CultureInfo.InvariantCulture).PadLeft(12)).Append(' ').Append(when).Append(' ').Append(entry.Name).Append("\r\n");
                }

                byte[] bytes = Encoding.UTF8.GetBytes(listing.ToString());
                WithData(stream => stream.Write(bytes, 0, bytes.Length));
            }

            private void Retrieve(string argument)
            {
                string local = Local(argument);
                if (local == null || !File.Exists(local)) { Reply("550 No such file"); return; }
                WithData(stream =>
                {
                    using FileStream file = new(local, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    file.CopyTo(stream);
                });
                _server.Report($"{_who} RETR {Virtual(argument)}");
            }

            private void Write(string command, string argument)
            {
                string local = Local(argument);
                // The served folder itself is never renamed, removed or replaced.
                if (local == null || string.Equals(local, _server.Root, StringComparison.OrdinalIgnoreCase)) { Reply("550 Not allowed"); return; }
                switch (command)
                {
                    case "STOR":
                        if (Directory.Exists(local)) { Reply("550 That is a directory"); return; }
                        WithData(stream =>
                        {
                            using FileStream file = new(local, FileMode.Create, FileAccess.Write, FileShare.None);
                            stream.CopyTo(file);
                        });
                        break;
                    case "DELE":
                        if (!File.Exists(local)) { Reply("550 No such file"); return; }
                        File.Delete(local);
                        Reply("250 Deleted");
                        break;
                    case "MKD":
                        Directory.CreateDirectory(local);
                        Reply($"257 \"{Virtual(argument)}\" created");
                        break;
                    case "RMD":
                        if (!Directory.Exists(local)) { Reply("550 No such directory"); return; }
                        Directory.Delete(local, recursive: false);
                        Reply("250 Removed");
                        break;
                    case "RNFR":
                        if (!File.Exists(local) && !Directory.Exists(local)) { Reply("550 No such file"); return; }
                        _renameFrom = local;
                        Reply("350 Ready for RNTO");
                        return;
                    case "RNTO":
                        if (_renameFrom == null) { Reply("503 Use RNFR first"); return; }
                        if (File.Exists(local) || Directory.Exists(local)) { Reply("550 The new name is already taken"); return; }
                        if (Directory.Exists(_renameFrom)) Directory.Move(_renameFrom, local);
                        else File.Move(_renameFrom, local);
                        _renameFrom = null;
                        Reply("250 Renamed");
                        break;
                }

                _server.Report($"{_who} {command} {Virtual(argument)}");
            }
        }
    }
}
