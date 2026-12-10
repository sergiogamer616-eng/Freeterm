using System;
using System.Drawing;
using System.Globalization;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace mRemoteNG.UI.Freeterm
{
    public enum TerminalProxyType
    {
        None = 0,
        Socks4 = 1,
        Socks5 = 2,
        Http = 3,
    }

    /// <summary>
    /// The terminal and proxy settings Freeterm offers per session. The embedded terminal is
    /// PuTTY, which reads them from a saved session, so each Freeterm session that changes any
    /// of them gets its own PuTTY saved session named <c>Freeterm-&lt;session id&gt;</c>.
    /// </summary>
    public sealed class PuttyTerminalSettings
    {
        public const string SessionPrefix = "Freeterm-";

        /// <summary>The saved session that holds Freeterm's own terminal defaults, once the user has set any.</summary>
        public const string DefaultsSession = SessionPrefix + "Default";

        public string FontName { get; set; } = "Consolas";
        public int FontSize { get; set; } = 10;
        public Color Foreground { get; set; } = Color.FromArgb(187, 187, 187);
        public Color Background { get; set; } = Color.FromArgb(0, 0, 0);
        public string TerminalType { get; set; } = "xterm";
        public bool BackspaceSendsCtrlH { get; set; }
        public bool LogToFile { get; set; }
        public string LogFile { get; set; } = string.Empty;
        public TerminalProxyType ProxyType { get; set; } = TerminalProxyType.None;
        public string ProxyHost { get; set; } = string.Empty;
        public int ProxyPort { get; set; } = 1080;
        public string ProxyUser { get; set; } = string.Empty;

        public static string SessionNameFor(string sessionId) => SessionPrefix + sessionId;

        public static bool IsFreetermSession(string puttySessionName) =>
            !string.IsNullOrEmpty(puttySessionName) &&
            puttySessionName.StartsWith(SessionPrefix, StringComparison.OrdinalIgnoreCase);

        /// <summary>True when every value is what a session without its own settings would get.</summary>
        public bool IsDefault(PuttyTerminalSettings baseline = null)
        {
            PuttyTerminalSettings defaults = baseline ?? new PuttyTerminalSettings();
            return FontName == defaults.FontName && FontSize == defaults.FontSize &&
                   Foreground.ToArgb() == defaults.Foreground.ToArgb() &&
                   Background.ToArgb() == defaults.Background.ToArgb() &&
                   TerminalType == defaults.TerminalType &&
                   BackspaceSendsCtrlH == defaults.BackspaceSendsCtrlH &&
                   LogToFile == defaults.LogToFile && (!LogToFile || LogFile == defaults.LogFile) &&
                   ProxyType == TerminalProxyType.None;
        }
    }

    /// <summary>Reads and writes <see cref="PuttyTerminalSettings"/> as PuTTY saved sessions in the registry.</summary>
    [SupportedOSPlatform("windows")]
    public sealed class PuttySessionStore
    {
        public const string DefaultSessionsKey = "Software\\SimonTatham\\PuTTY\\Sessions";
        private const string PuttyDefaultSession = "Default%20Settings";

        private readonly string _sessionsKey;

        public PuttySessionStore(string sessionsKey = DefaultSessionsKey)
        {
            _sessionsKey = sessionsKey;
        }

        public bool Exists(string sessionName)
        {
            using RegistryKey key = Registry.CurrentUser.OpenSubKey(_sessionsKey + "\\" + sessionName);
            return key != null;
        }

        /// <summary>The stored settings, or the defaults when the session has none.</summary>
        public PuttyTerminalSettings Load(string sessionName)
        {
            PuttyTerminalSettings settings = new();
            using RegistryKey key = Registry.CurrentUser.OpenSubKey(_sessionsKey + "\\" + sessionName);
            if (key == null) return settings;

            settings.FontName = key.GetValue("Font") as string ?? settings.FontName;
            settings.FontSize = ReadInt(key, "FontHeight", settings.FontSize);
            settings.Foreground = ReadColor(key, "Colour0", settings.Foreground);
            settings.Background = ReadColor(key, "Colour2", settings.Background);
            settings.TerminalType = key.GetValue("TerminalType") as string ?? settings.TerminalType;
            settings.BackspaceSendsCtrlH = ReadInt(key, "BackspaceIsDelete", 1) == 0;
            settings.LogFile = key.GetValue("LogFileName") as string ?? string.Empty;
            settings.LogToFile = ReadInt(key, "LogType", 0) != 0 && settings.LogFile.Length > 0;
            int proxy = ReadInt(key, "ProxyMethod", 0);
            settings.ProxyType = Enum.IsDefined(typeof(TerminalProxyType), proxy) ? (TerminalProxyType)proxy : TerminalProxyType.None;
            settings.ProxyHost = key.GetValue("ProxyHost") as string ?? string.Empty;
            settings.ProxyPort = ReadInt(key, "ProxyPort", settings.ProxyPort);
            settings.ProxyUser = key.GetValue("ProxyUsername") as string ?? string.Empty;
            return settings;
        }

        /// <summary>
        /// Writes the settings. A session created here starts as a copy of PuTTY's own
        /// "Default Settings", so anything Freeterm does not manage keeps the user's defaults.
        /// </summary>
        public void Save(string sessionName, PuttyTerminalSettings settings)
        {
            bool isNew = !Exists(sessionName);
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(_sessionsKey + "\\" + sessionName);
            if (key == null) throw new InvalidOperationException("The PuTTY session could not be created in the registry.");

            // A new session starts from Freeterm's defaults when there are any, else from PuTTY's.
            bool ownDefaults = !sessionName.Equals(PuttyTerminalSettings.DefaultsSession, StringComparison.OrdinalIgnoreCase) && Exists(PuttyTerminalSettings.DefaultsSession);
            if (isNew) CopyValuesFrom(ownDefaults ? PuttyTerminalSettings.DefaultsSession : PuttyDefaultSession, key);

            key.SetValue("Present", 1, RegistryValueKind.DWord);
            key.SetValue("Font", settings.FontName ?? string.Empty, RegistryValueKind.String);
            key.SetValue("FontHeight", Math.Clamp(settings.FontSize, 6, 72), RegistryValueKind.DWord);
            string foreground = FormatColor(settings.Foreground);
            string background = FormatColor(settings.Background);
            key.SetValue("Colour0", foreground, RegistryValueKind.String);   // default foreground
            key.SetValue("Colour1", foreground, RegistryValueKind.String);   // bold foreground
            key.SetValue("Colour2", background, RegistryValueKind.String);   // default background
            key.SetValue("Colour3", background, RegistryValueKind.String);   // bold background
            key.SetValue("Colour4", background, RegistryValueKind.String);   // cursor text
            key.SetValue("Colour5", foreground, RegistryValueKind.String);   // cursor colour
            key.SetValue("TerminalType", string.IsNullOrWhiteSpace(settings.TerminalType) ? "xterm" : settings.TerminalType.Trim(), RegistryValueKind.String);
            key.SetValue("BackspaceIsDelete", settings.BackspaceSendsCtrlH ? 0 : 1, RegistryValueKind.DWord);

            bool log = settings.LogToFile && !string.IsNullOrWhiteSpace(settings.LogFile);
            key.SetValue("LogType", log ? 1 : 0, RegistryValueKind.DWord);            // 1 = printable output
            key.SetValue("LogFileName", log ? settings.LogFile.Trim() : string.Empty, RegistryValueKind.String);
            key.SetValue("LogFileClash", 0, RegistryValueKind.DWord);                 // 0 = append, never ask

            bool proxy = settings.ProxyType != TerminalProxyType.None && !string.IsNullOrWhiteSpace(settings.ProxyHost);
            key.SetValue("ProxyMethod", proxy ? (int)settings.ProxyType : 0, RegistryValueKind.DWord);
            key.SetValue("ProxyHost", proxy ? settings.ProxyHost.Trim() : string.Empty, RegistryValueKind.String);
            key.SetValue("ProxyPort", Math.Clamp(settings.ProxyPort, 1, 65535), RegistryValueKind.DWord);
            key.SetValue("ProxyUsername", proxy ? (settings.ProxyUser ?? string.Empty).Trim() : string.Empty, RegistryValueKind.String);
        }

        /// <summary>Freeterm's terminal defaults, or the built-in ones while none have been saved.</summary>
        public PuttyTerminalSettings LoadDefaults() =>
            Exists(PuttyTerminalSettings.DefaultsSession) ? Load(PuttyTerminalSettings.DefaultsSession) : new PuttyTerminalSettings();

        /// <summary>
        /// Saves Freeterm's terminal defaults and the SSH keepalive. The keepalive is written to every
        /// session Freeterm manages, so it also reaches the ones with settings of their own.
        /// </summary>
        public void SaveDefaults(PuttyTerminalSettings settings, int keepAliveSeconds)
        {
            Save(PuttyTerminalSettings.DefaultsSession, settings);
            using RegistryKey sessions = Registry.CurrentUser.OpenSubKey(_sessionsKey, writable: true);
            if (sessions == null) return;
            foreach (string name in sessions.GetSubKeyNames())
            {
                if (!PuttyTerminalSettings.IsFreetermSession(name)) continue;
                using RegistryKey key = sessions.OpenSubKey(name, writable: true);
                key?.SetValue("PingIntervalSecs", Math.Clamp(keepAliveSeconds, 0, 3600), RegistryValueKind.DWord);
                key?.SetValue("PingInterval", 0, RegistryValueKind.DWord);
            }
        }

        /// <summary>
        /// The saved session a terminal should load: a session without one of its own gets Freeterm's
        /// defaults once they exist, and PuTTY's own "Default Settings" until then.
        /// </summary>
        public string Resolve(string puttySession)
        {
            bool unset = string.IsNullOrWhiteSpace(puttySession) || puttySession.Equals("Default Settings", StringComparison.OrdinalIgnoreCase);
            return unset && Exists(PuttyTerminalSettings.DefaultsSession) ? PuttyTerminalSettings.DefaultsSession : puttySession;
        }

        /// <summary>Where the terminal output of a session goes when it is logged to a folder: one file per host and day.</summary>
        public static string LogFileIn(string folder) => System.IO.Path.Combine(folder.Trim(), "&H_&Y&M&D.log");

        public void Copy(string fromSession, string toSession)
        {
            if (!Exists(fromSession)) return;
            using RegistryKey target = Registry.CurrentUser.CreateSubKey(_sessionsKey + "\\" + toSession);
            if (target != null) CopyValuesFrom(fromSession, target);
        }

        public void Delete(string sessionName)
        {
            using RegistryKey sessions = Registry.CurrentUser.OpenSubKey(_sessionsKey, writable: true);
            sessions?.DeleteSubKeyTree(sessionName, throwOnMissingSubKey: false);
        }

        private void CopyValuesFrom(string sourceSession, RegistryKey target)
        {
            using RegistryKey source = Registry.CurrentUser.OpenSubKey(_sessionsKey + "\\" + sourceSession);
            if (source == null) return;
            foreach (string name in source.GetValueNames())
            {
                // The host belongs to each connection, never to the shared settings.
                if (name.Equals("HostName", StringComparison.OrdinalIgnoreCase)) continue;
                object value = source.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (value != null) target.SetValue(name, value, source.GetValueKind(name));
            }
        }

        private static int ReadInt(RegistryKey key, string name, int fallback) =>
            key.GetValue(name) is int value ? value : fallback;

        private static Color ReadColor(RegistryKey key, string name, Color fallback)
        {
            if (key.GetValue(name) is not string text) return fallback;
            string[] parts = text.Split(',');
            if (parts.Length != 3) return fallback;
            return int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int r) &&
                   int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int g) &&
                   int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int b)
                ? Color.FromArgb(Math.Clamp(r, 0, 255), Math.Clamp(g, 0, 255), Math.Clamp(b, 0, 255))
                : fallback;
        }

        private static string FormatColor(Color color) =>
            string.Format(CultureInfo.InvariantCulture, "{0},{1},{2}", color.R, color.G, color.B);
    }
}
