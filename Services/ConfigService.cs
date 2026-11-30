using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using KeyRemap.Models;

namespace KeyRemap.Services
{
    public static class ConfigService
    {
        private static readonly string AppDataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KeyRemap");
        private static readonly string ConfigFilePath = Path.Combine(AppDataFolder, "remaps.json");
        private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

        public static void SaveSettings(AppSettings settings)
        {
            if (!Directory.Exists(AppDataFolder))
            {
                Directory.CreateDirectory(AppDataFolder);
            }

            string json = JsonSerializer.Serialize(settings, WriteOptions);
            File.WriteAllText(ConfigFilePath, json);
        }

        public static AppSettings LoadSettings()
        {
            if (!File.Exists(ConfigFilePath))
            {
                return CreateDefaultSettings();
            }

            string json = File.ReadAllText(ConfigFilePath);
            try
            {
                // Try reading as new AppSettings format
                var settings = JsonSerializer.Deserialize<AppSettings>(json);
                if (settings != null && settings.Layouts != null && settings.Layouts.Count > 0)
                {
                    return settings;
                }
            }
            catch
            {
                // Fall back to old migration
            }

            try
            {
                // Attempt migration from old List<RemapEntry> format
                var oldRemaps = JsonSerializer.Deserialize<List<RemapEntry>>(json);
                if (oldRemaps != null)
                {
                    var settings = CreateDefaultSettings();
                    settings.Layouts[0].Remaps = new ObservableCollection<RemapEntry>(oldRemaps);
                    return settings;
                }
            }
            catch
            {
                // Ignore
            }

            return CreateDefaultSettings();
        }

        private static AppSettings CreateDefaultSettings()
        {
            var settings = new AppSettings();
            settings.Layouts.Add(new RemapLayout { Name = "Default" });
            settings.CurrentLayoutName = "Default";
            return settings;
        }
    }
}
