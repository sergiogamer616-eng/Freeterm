using System;
using System.Collections.Generic;
using System.IO;
using mRemoteNG.Connection;
using mRemoteNG.Connection.Protocol;
using mRemoteNG.Connection.Protocol.Terminal;
using mRemoteNG.UI.Freeterm;
using ConnectionInfo = mRemoteNG.Connection.ConnectionInfo;

namespace mRemoteNG.Freeterm.Terminal
{
    /// <summary>Why a session cannot be shown in Freeterm's own terminal and falls back to PuTTY.</summary>
    public enum OwnTerminalObstacle
    {
        None,
        NotSsh2,
        JumpHost,
        ExtraSshOptions,
        OpeningCommand,
        ForeignPuttySession,
        KeyNeedsPassphrase,
    }

    /// <summary>
    /// Freeterm's own terminal is the usual one for SSH sessions, but it does not do everything
    /// PuTTY does. A session that needs something it lacks keeps opening in PuTTY, by itself.
    /// </summary>
    public static class OwnTerminalSupport
    {
        /// <summary>What stops the own terminal from showing this session; None when nothing does.</summary>
        /// <param name="keyNeedsPassphrase">Tells whether a private key file is protected; null reads the file.</param>
        public static OwnTerminalObstacle Obstacle(ConnectionInfo info, Func<string, bool> keyNeedsPassphrase = null)
        {
            if (info == null || info.Protocol != ProtocolType.SSH2) return OwnTerminalObstacle.NotSsh2;
            if (!string.IsNullOrWhiteSpace(info.SSHTunnelConnectionName)) return OwnTerminalObstacle.JumpHost;
            if (!string.IsNullOrWhiteSpace(info.OpeningCommand)) return OwnTerminalObstacle.OpeningCommand;

            // Compression is harmless to leave out; X11 forwarding, tunnels and the rest are not.
            SshOptionsText options = SshOptionsText.Parse(info.SSHOptions);
            if (options.X11Forwarding || options.Extra.Trim().Length > 0) return OwnTerminalObstacle.ExtraSshOptions;

            // A PuTTY saved session that is not Freeterm's carries settings only PuTTY understands.
            string puttySession = (info.PuttySession ?? string.Empty).Trim();
            if (puttySession.Length > 0 && puttySession != "Default Settings" && !PuttyTerminalSettings.IsFreetermSession(puttySession))
                return OwnTerminalObstacle.ForeignPuttySession;

            string key = Environment.ExpandEnvironmentVariables((options.PrivateKeyPath ?? string.Empty).Trim().Trim('"'));
            if (key.Length > 0 && (keyNeedsPassphrase ?? KeyNeedsPassphrase)(key)) return OwnTerminalObstacle.KeyNeedsPassphrase;
            return OwnTerminalObstacle.None;
        }

        /// <summary>Whether the session asks for the own terminal and the own terminal can show it.</summary>
        public static bool ShouldUse(ConnectionInfo info, Func<string, bool> keyNeedsPassphrase = null) =>
            info != null && info.TerminalBackend == TerminalBackend.Freeterm &&
            Obstacle(info, keyNeedsPassphrase) == OwnTerminalObstacle.None;

        /// <summary>
        /// True for a key file that exists and cannot be read without a passphrase. A missing or
        /// unreadable file is not reported here: the connection itself explains that better.
        /// </summary>
        public static bool KeyNeedsPassphrase(string path)
        {
            try
            {
                if (!File.Exists(path)) return false;
                using Renci.SshNet.PrivateKeyFile _ = new(path);
                return false;
            }
            catch (Renci.SshNet.Common.SshPassPhraseNullOrEmptyException)
            {
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Moves the SSH sessions that still open in PuTTY to the own terminal. Done once, when the
        /// own terminal became the usual one; later the choice in each session is respected.
        /// Returns how many sessions changed.
        /// </summary>
        public static int Adopt(IEnumerable<ConnectionInfo> sessions)
        {
            int changed = 0;
            foreach (ConnectionInfo session in sessions ?? Array.Empty<ConnectionInfo>())
            {
                if (session == null || session is mRemoteNG.Container.ContainerInfo or PuttySessionInfo) continue;
                if (session.Protocol != ProtocolType.SSH2) continue;
                if (session.TerminalBackend != TerminalBackend.PuttyNg) continue;
                // The value may come from the session's folder; from now on it is the session's own.
                session.Inheritance.TerminalBackend = false;
                session.TerminalBackend = TerminalBackend.Freeterm;
                changed++;
            }

            return changed;
        }
    }
}
