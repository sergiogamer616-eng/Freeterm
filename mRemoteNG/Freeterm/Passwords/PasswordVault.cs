using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using mRemoteNG.Connection;
using mRemoteNG.Container;
using mRemoteNG.Tree.Root;

namespace mRemoteNG.Freeterm.Passwords
{
    /// <summary>What happens to a password typed in the session dialog.</summary>
    public enum PasswordSavePolicy { Ask = 0, Always = 1, Never = 2 }

    /// <summary>One session (or folder) that keeps a password of its own in the sessions file.</summary>
    public sealed record SavedPassword(ConnectionInfo Connection, string Path, string Protocol, string Username, string Host);

    /// <summary>
    /// The saved passwords of the sessions file and its master password. Nothing here encrypts:
    /// the master password is the "protect with password" setting of the file's root node, and
    /// the file is encrypted with it by the code Freeterm inherited from mRemoteNG.
    /// </summary>
    public static class PasswordVault
    {
        /// <summary>Sessions and folders that store a password themselves (an inherited one belongs to the folder).</summary>
        public static List<SavedPassword> List(IEnumerable<ContainerInfo> roots)
        {
            List<SavedPassword> found = new();
            foreach (ContainerInfo root in roots ?? Enumerable.Empty<ContainerInfo>())
            {
                if (root is RootPuttySessionsNodeInfo) continue;
                foreach (ConnectionInfo connection in root.GetRecursiveChildList())
                {
                    if (connection is PuttySessionInfo || !HasOwnPassword(connection)) continue;
                    found.Add(new SavedPassword(connection, PathOf(connection), connection.IsContainer ? string.Empty : connection.Protocol.ToString(),
                        connection.Username ?? string.Empty, connection.Hostname ?? string.Empty));
                }
            }

            return found;
        }

        public static bool HasOwnPassword(ConnectionInfo connection)
        {
            bool inherited = connection.Parent != null && connection.Inheritance.InheritanceActive && connection.Inheritance.Password;
            return !inherited && !string.IsNullOrEmpty(connection.Password);
        }

        private static string PathOf(ConnectionInfo connection)
        {
            List<string> parts = new() { connection.Name };
            for (ContainerInfo parent = connection.Parent; parent != null && parent is not RootNodeInfo; parent = parent.Parent)
                parts.Insert(0, parent.Name);
            return string.Join(" / ", parts);
        }

        /// <summary>Forgets the passwords of these entries. Returns how many were cleared.</summary>
        public static int Clear(IEnumerable<SavedPassword> entries)
        {
            int cleared = 0;
            foreach (SavedPassword entry in entries)
            {
                entry.Connection.Password = string.Empty;
                cleared++;
            }

            return cleared;
        }

        /// <summary>True when the sessions file is protected with a password the user chose.</summary>
        public static bool HasMaster(RootNodeInfo root) =>
            root != null && root.Password && root.PasswordString != root.DefaultPassword;

        /// <summary>Compares a typed password with the master one, taking the same time whatever differs.</summary>
        public static bool IsMaster(RootNodeInfo root, string candidate)
        {
            if (!HasMaster(root) || string.IsNullOrEmpty(candidate)) return false;
            byte[] expected = SHA256.HashData(Encoding.UTF8.GetBytes(root.PasswordString));
            byte[] typed = SHA256.HashData(Encoding.UTF8.GetBytes(candidate));
            return CryptographicOperations.FixedTimeEquals(expected, typed);
        }

        /// <summary>Whether a text can be used as master password; the built-in key would not protect anything.</summary>
        public static bool IsAcceptableMaster(RootNodeInfo root, string candidate) =>
            !string.IsNullOrEmpty(candidate) && candidate != root.DefaultPassword;

        public static void SetMaster(RootNodeInfo root, string password)
        {
            if (!IsAcceptableMaster(root, password)) throw new ArgumentException("Not usable as a master password.", nameof(password));
            root.PasswordString = password;
        }

        public static void RemoveMaster(RootNodeInfo root)
        {
            root.PasswordString = string.Empty;
            root.Password = false;
        }

        /// <summary>Decides whether a newly typed password is stored; <paramref name="ask"/> is only called for "ask".</summary>
        public static bool ShouldStore(PasswordSavePolicy policy, Func<bool> ask) => policy switch
        {
            PasswordSavePolicy.Always => true,
            PasswordSavePolicy.Never => false,
            _ => ask(),
        };

        /// <summary>The entries as CSV text, passwords in clear. The caller is responsible for the warnings.</summary>
        public static string ToCsv(IEnumerable<SavedPassword> entries)
        {
            StringBuilder text = new();
            text.Append("Session,Protocol,Username,Host,Password\r\n");
            foreach (SavedPassword entry in entries)
            {
                string[] cells = { entry.Path, entry.Protocol, entry.Username, entry.Host, entry.Connection.Password ?? string.Empty };
                text.Append(string.Join(",", cells.Select(Quote))).Append("\r\n");
            }

            return text.ToString();
        }

        private static string Quote(string cell) =>
            cell.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0 ? cell : "\"" + cell.Replace("\"", "\"\"") + "\"";
    }
}
