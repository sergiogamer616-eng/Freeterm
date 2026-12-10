using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using mRemoteNG.Freeterm.Passwords;

namespace mRemoteNG.Freeterm
{
    /// <summary>Freeterm's own options, kept as a JSON file in the settings folder.</summary>
    public sealed class FreetermSettings
    {
        private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
        private static FreetermSettings _current;

        public PasswordSavePolicy PasswordPolicy { get; set; } = PasswordSavePolicy.Ask;

        /// <summary>Whether the home tab opens when Freeterm starts.</summary>
        public bool OpenHomeAtStartup { get; set; } = true;

        /// <summary>Terminal output of sessions without settings of their own is saved to this folder.</summary>
        public bool TerminalLogEnabled { get; set; }
        public string TerminalLogFolder { get; set; } = string.Empty;

        /// <summary>Whether Freeterm's own terminal colours words of the output (error, warning, OK, addresses…).</summary>
        public bool HighlightOutput { get; set; } = true;

        /// <summary>
        /// Set once the SSH sessions that existed when the own terminal became the usual one were
        /// moved to it; after that each session keeps the terminal chosen in its dialog.
        /// </summary>
        public bool OwnTerminalAdopted { get; set; }

        public bool StartXServerAtStartup { get; set; }

        /// <summary>Seconds between the packets that keep an idle SSH connection open; 0 sends none.</summary>
        public int SshKeepAliveSeconds { get; set; } = 30;

        /// <summary>Whether the file panel follows the active SSH session at all.</summary>
        public bool SftpPanelEnabled { get; set; } = true;

        /// <summary>Whether the file panel comes to the front by itself when an SSH session is selected.</summary>
        public bool SftpAutoSwitch { get; set; } = true;

        /// <summary>The top bar's buttons, in order; a button left out is hidden. Null is the standard bar.</summary>
        public List<string> ToolbarButtons { get; set; }

        /// <summary>The top bar's buttons as they come.</summary>
        public static readonly IReadOnlyList<string> StandardToolbar = new[]
        {
            "session", "servers", "tools", "sessions", "view", "split", "multiexec", "tunneling", "settings", "help", "xserver", "exit",
        };

        /// <summary>The bar to show: known buttons only, none twice, and always the settings button, the way back.</summary>
        public static List<string> NormalizeToolbar(IEnumerable<string> saved)
        {
            if (saved == null) return StandardToolbar.ToList();
            List<string> buttons = saved.Where(id => StandardToolbar.Contains(id)).Distinct().ToList();
            if (!buttons.Contains("settings")) buttons.Add("settings");
            return buttons;
        }

        /// <summary>The seconds of keepalive as SSH.NET wants them; "none" is minus one millisecond there.</summary>
        public TimeSpan SshKeepAliveInterval =>
            SshKeepAliveSeconds > 0 ? TimeSpan.FromSeconds(SshKeepAliveSeconds) : TimeSpan.FromMilliseconds(-1);

        public static string DefaultPath =>
            Path.Combine(App.Info.SettingsFileInfo.SettingsPath ?? Path.GetTempPath(), "freeterm_settings.json");

        /// <summary>The options in use, read from the settings folder the first time.</summary>
        public static FreetermSettings Current => _current ??= Load(DefaultPath);

        /// <summary>Reads the file; a missing or damaged file gives the defaults.</summary>
        public static FreetermSettings Load(string path)
        {
            FreetermSettings settings = null;
            try
            {
                if (File.Exists(path)) settings = JsonSerializer.Deserialize<FreetermSettings>(File.ReadAllText(path), Options);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                settings = null;
            }

            settings ??= new FreetermSettings();
            settings.Repair();
            return settings;
        }

        public void Save(string path)
        {
            Repair();
            File.WriteAllText(path, JsonSerializer.Serialize(this, Options));
        }

        public void Save()
        {
            Save(DefaultPath);
            Saved?.Invoke();
        }

        /// <summary>Raised after the options in use were saved, so open windows can follow them.</summary>
        public static event Action Saved;

        public void Repair()
        {
            if (!Enum.IsDefined(PasswordPolicy)) PasswordPolicy = PasswordSavePolicy.Ask;
            SshKeepAliveSeconds = Math.Clamp(SshKeepAliveSeconds, 0, 3600);
            TerminalLogFolder ??= string.Empty;
            if (TerminalLogFolder.Trim().Length == 0) TerminalLogEnabled = false;
            if (ToolbarButtons != null) ToolbarButtons = NormalizeToolbar(ToolbarButtons);
        }
    }
}
