using System;
using System.IO;
using System.Text.Json;

namespace mRemoteNG.Freeterm
{
    public enum ToolbarButtonMode { Captions = 0, Standard = 1, Small = 2 }

    /// <summary>What the View menu controls, kept as a JSON file in the settings folder.</summary>
    public sealed class FreetermViewSettings
    {
        private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

        public bool ShowMenuBar { get; set; } = true;
        public bool ShowButtonsBar { get; set; } = true;
        public ToolbarButtonMode ButtonMode { get; set; } = ToolbarButtonMode.Captions;
        public bool ShowSidebar { get; set; } = true;
        public bool SidebarOnRight { get; set; }
        public bool ShowStatusBar { get; set; } = true;

        /// <summary>Reads the file; a missing or damaged file gives the defaults.</summary>
        public static FreetermViewSettings Load(string path)
        {
            FreetermViewSettings settings = null;
            try
            {
                if (File.Exists(path)) settings = JsonSerializer.Deserialize<FreetermViewSettings>(File.ReadAllText(path), Options);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                settings = null;
            }

            settings ??= new FreetermViewSettings();
            settings.Repair();
            return settings;
        }

        public void Save(string path)
        {
            Repair();
            File.WriteAllText(path, JsonSerializer.Serialize(this, Options));
        }

        // With both bars hidden there would be no way to bring either back.
        public void Repair()
        {
            if (!ShowMenuBar && !ShowButtonsBar) ShowButtonsBar = true;
            if (!Enum.IsDefined(ButtonMode)) ButtonMode = ToolbarButtonMode.Captions;
        }
    }
}
