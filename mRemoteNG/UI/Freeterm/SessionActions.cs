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

        public static bool CanEdit(ConnectionInfo connection) =>
            connection != null && connection.GetTreeNodeType() == TreeNodeType.Connection;

        public static bool CanPing(ConnectionInfo connection) =>
            connection != null &&
            connection.GetTreeNodeType() is TreeNodeType.Connection or TreeNodeType.PuttySession &&
            !string.IsNullOrWhiteSpace(connection.Hostname);
    }
}
