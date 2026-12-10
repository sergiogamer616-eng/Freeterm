using System;
using System.IO;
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

        public void Save() => Save(DefaultPath);

        public void Repair()
        {
            if (!Enum.IsDefined(PasswordPolicy)) PasswordPolicy = PasswordSavePolicy.Ask;
        }
    }
}
