using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.Versioning;
using mRemoteNG.Connection;
using mRemoteNG.Connection.Protocol;
using mRemoteNG.Container;
using mRemoteNG.Tree;
using mRemoteNG.Tree.Root;

namespace mRemoteNG.Config.Serializers.MiscSerializers
{
    /// <summary>
    /// Reads a MobaXterm session export (<c>.mxtsessions</c>, "Export all sessions to file").
    /// The file is INI-like: every <c>[Bookmarks…]</c> section is one folder, named by its
    /// <c>SubRep</c> key, and every other key is one session:
    /// <c>name=prefix#icon#type%host%port%user%…#terminal settings#…</c>.
    /// Only what a connection needs is read: folder, name, type, host, port, user and, for
    /// SSH, the private key path. Passwords are not part of the export.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public class MobaXtermSessionsDeserializer : IDeserializer<string, ConnectionTreeModel>
    {
        // Session type numbers as they appear in the export.
        private const int TypeSsh = 0;
        private const int TypeTelnet = 1;
        private const int TypeRdp = 4;
        private const int TypeVnc = 5;
        private const int TypeSftp = 7;
        private const int TypeWsl = 14;

        private const int SshPrivateKeyField = 14;

        /// <summary>Names of the sessions left out because their type has no equivalent here.</summary>
        public List<string> SkippedSessions { get; } = new();

        public ConnectionTreeModel Deserialize(string content)
        {
            SkippedSessions.Clear();

            ConnectionTreeModel connectionTreeModel = new();
            RootNodeInfo root = new(RootNodeType.Connection);
            connectionTreeModel.AddRootNode(root);

            Dictionary<string, ContainerInfo> folders = new(StringComparer.OrdinalIgnoreCase);
            List<KeyValuePair<string, string>> pending = new();
            string folderPath = string.Empty;
            bool inBookmarks = false;

            void Flush()
            {
                if (pending.Count == 0) return;
                ContainerInfo folder = GetOrCreateFolder(root, folders, folderPath);
                foreach (KeyValuePair<string, string> entry in pending)
                {
                    ConnectionInfo connection = ParseSession(entry.Key, entry.Value);
                    if (connection != null) folder.AddChild(connection);
                }

                pending.Clear();
            }

            foreach (string rawLine in (content ?? string.Empty).Split('\n'))
            {
                string line = rawLine.TrimEnd('\r');
                if (line.Length == 0) continue;

                if (line.StartsWith("[", StringComparison.Ordinal) && line.EndsWith("]", StringComparison.Ordinal))
                {
                    Flush();
                    folderPath = string.Empty;
                    inBookmarks = line.StartsWith("[Bookmarks", StringComparison.OrdinalIgnoreCase);
                    continue;
                }

                if (!inBookmarks) continue;

                int separator = line.IndexOf('=');
                if (separator <= 0) continue;
                string key = line.Substring(0, separator);
                string value = line.Substring(separator + 1);

                if (key.Equals("SubRep", StringComparison.OrdinalIgnoreCase))
                    folderPath = value.Trim();
                else if (!key.Equals("ImgNum", StringComparison.OrdinalIgnoreCase))
                    pending.Add(new KeyValuePair<string, string>(key, value));
            }

            Flush();
            return connectionTreeModel;
        }

        private static ContainerInfo GetOrCreateFolder(ContainerInfo root, Dictionary<string, ContainerInfo> folders, string path)
        {
            ContainerInfo current = root;
            string walked = string.Empty;
            foreach (string part in path.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string name = part.Trim();
                if (name.Length == 0) continue;
                walked = walked.Length == 0 ? name : walked + "\\" + name;
                if (!folders.TryGetValue(walked, out ContainerInfo folder))
                {
                    folder = new ContainerInfo { Name = name };
                    current.AddChild(folder);
                    folders[walked] = folder;
                }

                current = folder;
            }

            return current;
        }

        private ConnectionInfo ParseSession(string name, string value)
        {
            // value: prefix # icon # type%field%field… # terminal settings # …
            string[] blocks = value.Split('#');
            if (blocks.Length < 3)
            {
                SkippedSessions.Add(name);
                return null;
            }

            string[] fields = blocks[2].Split('%');
            if (!int.TryParse(fields[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int type))
            {
                SkippedSessions.Add(name);
                return null;
            }

            ConnectionInfo connection = new() { Name = name.Trim() };

            switch (type)
            {
                case TypeSsh:
                case TypeSftp:
                    connection.Protocol = ProtocolType.SSH2;
                    connection.Icon = "SSH";
                    // Freeterm's own terminal; a session it cannot show opens in PuTTY by itself.
                    connection.Inheritance.TerminalBackend = false;
                    connection.TerminalBackend = mRemoteNG.Connection.Protocol.Terminal.TerminalBackend.Freeterm;
                    FillHostPortUser(connection, fields, 22);
                    string keyPath = ExpandPlaceholders(Field(fields, SshPrivateKeyField));
                    if (keyPath.Length > 0)
                    {
                        // PEM and OpenSSH keys are converted for the embedded terminal when connecting.
                        connection.SSHOptions = "-i \"" + keyPath + "\"";
                    }

                    if (type == TypeSftp)
                        connection.Description = (connection.Description + " (SFTP session in MobaXterm)").Trim();
                    break;
                case TypeTelnet:
                    connection.Protocol = ProtocolType.Telnet;
                    connection.Icon = "Telnet";
                    FillHostPortUser(connection, fields, 23);
                    break;
                case TypeRdp:
                    connection.Protocol = ProtocolType.RDP;
                    connection.Icon = "Remote Desktop";
                    FillHostPortUser(connection, fields, 3389);
                    break;
                case TypeVnc:
                    connection.Protocol = ProtocolType.VNC;
                    FillHostPortUser(connection, fields, 5900, readUser: false);
                    break;
                case TypeWsl:
                    connection.Protocol = ProtocolType.WSL;
                    connection.Icon = "Linux";
                    // The field is a distribution name, or a bare number for "the default one".
                    string distribution = Field(fields, 1);
                    if (distribution.Length > 0 && !int.TryParse(distribution, out _))
                        connection.Hostname = distribution;
                    break;
                default:
                    SkippedSessions.Add(name);
                    return null;
            }

            return connection;
        }

        private static void FillHostPortUser(ConnectionInfo connection, string[] fields, int defaultPort, bool readUser = true)
        {
            connection.Hostname = Field(fields, 1);
            connection.Port = int.TryParse(Field(fields, 2), NumberStyles.Integer, CultureInfo.InvariantCulture, out int port) && port > 0 && port <= 65535
                ? port
                : defaultPort;
            if (readUser) connection.Username = Field(fields, 3);
        }

        private static string Field(string[] fields, int index) =>
            index < fields.Length ? fields[index].Trim() : string.Empty;

        private static string ExpandPlaceholders(string path)
        {
            if (path.Length == 0) return path;
            return path
                .Replace("_ProfileDir_", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), StringComparison.OrdinalIgnoreCase)
                .Replace("_MyDocuments_", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), StringComparison.OrdinalIgnoreCase);
        }
    }
}
