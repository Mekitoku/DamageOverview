using System;
using System.IO;

namespace DamageOverview
{
    /// <summary>Text file with one "Name=Value" per line. It is created with the default values.</summary>
    public class Settings
    {
        public const string DefaultKey = "ScrollLock";
        public const int DefaultMaxRows = 14;

        public string ToggleKey = DefaultKey;
        public int MaxRows = DefaultMaxRows;
        public bool ShowMaterials = true;

        public static Settings Load(string path)
        {
            if (File.Exists(path))
                return Parse(File.ReadAllLines(path));

            var settings = new Settings();
            File.WriteAllLines(path, new[]
            {
                "# Damage Overview. Restart the game after a change.",
                "# Key names: https://learn.microsoft.com/dotnet/api/system.windows.forms.keys",
                "ToggleKey=" + settings.ToggleKey,
                "# Lines in the list, 3 to 30",
                "MaxRows=" + settings.MaxRows,
                "# Components needed for the repair, true or false",
                "ShowMaterials=true"
            });
            return settings;
        }

        public static Settings Parse(string[] lines)
        {
            var settings = new Settings();
            foreach (string line in lines)
            {
                int separator = line.IndexOf('=');
                if (separator < 0 || line.TrimStart().StartsWith("#"))
                    continue;

                string name = line.Substring(0, separator).Trim();
                string value = line.Substring(separator + 1).Trim();
                if (name.Equals("ToggleKey", StringComparison.OrdinalIgnoreCase) && value.Length > 0)
                    settings.ToggleKey = value;
                else if (name.Equals("MaxRows", StringComparison.OrdinalIgnoreCase) && int.TryParse(value, out int rows))
                    settings.MaxRows = Math.Max(3, Math.Min(30, rows));
                else if (name.Equals("ShowMaterials", StringComparison.OrdinalIgnoreCase) && bool.TryParse(value, out bool show))
                    settings.ShowMaterials = show;
            }
            return settings;
        }
    }
}
