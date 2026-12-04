using System;
using System.IO;
using System.Text.Json;
using Soundpad.Models;

namespace Soundpad.Services;

public static class ConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static string ConfigPath { get; } = ResolveConfigPath();

    private static string ResolveConfigPath()
    {
        // Prefer storing config in %AppData%\Soundpad so single-exe portable runs stay clean
        var appData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Soundpad");
        Directory.CreateDirectory(appData);
        return Path.Combine(appData, "config.json");
    }

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var json = File.ReadAllText(ConfigPath);
                var loaded = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
                if (loaded != null) return loaded;
            }
        }
        catch { /* fall back to defaults */ }

        return new AppConfig();
    }

    public static void Save(AppConfig config)
    {
        try
        {
            var dir = Path.GetDirectoryName(ConfigPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var tmp = ConfigPath + ".tmp";
            var json = JsonSerializer.Serialize(config, JsonOptions);
            File.WriteAllText(tmp, json);
            File.Move(tmp, ConfigPath, overwrite: true);
        }
        catch { /* ignore transient IO errors */ }
    }
}
