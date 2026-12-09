using System;
using System.Runtime.Versioning;
using System.Windows.Forms;
using mRemoteNG.App;
using mRemoteNG.Connection;
using mRemoteNG.Tree;
using mRemoteNG.UI.Forms;

namespace mRemoteNG.UI.Freeterm
{
    /// <summary>The session commands shared by the toolbar, the home tab and the tree menu.</summary>
    [SupportedOSPlatform("windows")]
    internal static class SessionActions
    {
        /// <summary>Asks for a new session and, if accepted, adds it under the selected folder.</summary>
        public static void NewSession()
        {
            try
            {
                FrmMain mainForm = FrmMain.Default;
                AppWindows.TreeForm.Show(mainForm.pnlDock);
                var tree = AppWindows.TreeForm.ConnectionTree;

                ConnectionInfo connection = tree.CreateConnectionWithDefaults();
                using SessionDialog dialog = new(connection, isNew: true);
                if (dialog.ShowDialog(mainForm) != DialogResult.OK) return;

                tree.AddPreparedConnection(connection);
                Runtime.ConnectionsService.SaveConnectionsAsync();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Creating a new session failed.", ex);
            }
        }

        /// <summary>Opens the session dialog on an existing session.</summary>
        public static void EditSession(ConnectionInfo connection)
        {
            if (!CanEdit(connection)) return;
            try
            {
                using SessionDialog dialog = new(connection, isNew: false);
                if (dialog.ShowDialog(FrmMain.Default) == DialogResult.OK)
                    Runtime.ConnectionsService.SaveConnectionsAsync();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Editing the session failed.", ex);
            }
        }

        public static void Ping(ConnectionInfo connection)
        {
            if (!CanPing(connection)) return;
            try
            {
                using PingDialog dialog = new(connection.Hostname.Trim());
                dialog.ShowDialog(FrmMain.Default);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Pinging the host failed.", ex);
            }
        }

        /// <summary>Connects once with another user, without changing the saved session.</summary>
        public static void ConnectAs(ConnectionInfo connection)
        {
            if (!CanEdit(connection)) return;
            try
            {
                using ConnectAsDialog dialog = new(connection.Name, connection.Username);
                if (dialog.ShowDialog(FrmMain.Default) != DialogResult.OK) return;

                // A copy is opened so the saved session keeps its own user and password.
                ConnectionInfo oneOff = connection.Clone();
                oneOff.Inheritance.TurnOffInheritanceCompletely();
                oneOff.Username = dialog.Username;
                oneOff.Password = dialog.Password;
                oneOff.Name = dialog.Username.Length > 0 ? $"{connection.Name} ({dialog.Username})" : connection.Name;
                Runtime.ConnectionInitiator.OpenConnection(oneOff, ConnectionInfo.Force.DoNotJump);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Connecting as another user failed.", ex);
            }
        }

        /// <summary>Makes this session's settings the starting point of every new session.</summary>
        public static void SaveAsDefaults(ConnectionInfo connection)
        {
            if (!CanEdit(connection)) return;
            try
            {
                DefaultConnectionInfo defaults = DefaultConnectionInfo.Instance;
                defaults.LoadFrom(connection);
                // What identifies one server or one person is never a default for the next session.
                defaults.Hostname = string.Empty;
                defaults.Password = string.Empty;
                defaults.Description = string.Empty;
                defaults.SaveTo(Properties.Settings.Default, name => "ConDefault" + name);
                Properties.Settings.Default.Save();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Saving the default presets failed.", ex);
            }
        }

        private static ConnectionInfo _copiedSettings;

        public static bool HasCopiedSettings => _copiedSettings != null;

        public static void CopySettings(ConnectionInfo connection)
        {
            if (!CanEdit(connection)) return;
            _copiedSettings = connection.Clone();
        }

        /// <summary>Applies the copied settings, keeping the target's own name, host, user and password.</summary>
        public static void PasteSettings(ConnectionInfo target)
        {
            if (!CanEdit(target) || _copiedSettings == null) return;
            try
            {
                ConnectionInfo source = _copiedSettings;
                target.Protocol = source.Protocol;
                target.Port = source.Port;
                target.SSHOptions = source.SSHOptions;
                target.OpeningCommand = source.OpeningCommand;
                target.SSHTunnelConnectionName = source.SSHTunnelConnectionName;
                target.Icon = source.Icon;
                target.Panel = source.Panel;
                target.TabColor = source.TabColor;

                // Terminal settings are per session: the target gets its own copy, not a shared one.
                string sourceSession = source.PuttySession ?? string.Empty;
                if (PuttyTerminalSettings.IsFreetermSession(sourceSession))
                {
                    string ownSession = PuttyTerminalSettings.SessionNameFor(target.ConstantID);
                    new PuttySessionStore().Copy(sourceSession, ownSession);
                    target.PuttySession = ownSession;
                }
                else
                {
                    target.PuttySession = sourceSession;
                }

                Runtime.ConnectionsService.SaveConnectionsAsync();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Pasting the session settings failed.", ex);
            }
        }

        public static bool CanEdit(ConnectionInfo connection) =>
            connection != null && connection.GetTreeNodeType() == TreeNodeType.Connection;

        public static bool CanPing(ConnectionInfo connection) =>
            connection != null &&
            connection.GetTreeNodeType() is TreeNodeType.Connection or TreeNodeType.PuttySession &&
            !string.IsNullOrWhiteSpace(connection.Hostname);
    }
}
