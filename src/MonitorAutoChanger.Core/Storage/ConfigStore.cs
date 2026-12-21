using System.Text.Json;
using MonitorAutoChanger.Core.Models;

namespace MonitorAutoChanger.Core.Storage;

public sealed class ConfigStore
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true
    };

    public string ConfigPath { get; }

    public ConfigStore(string? customPath = null)
    {
        if (!string.IsNullOrWhiteSpace(customPath))
        {
            ConfigPath = customPath;
        }
        else
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            ConfigPath = Path.Combine(appData, "ModePilot", "config.json");
        }
    }

    public AppConfig Load()
    {
        try
        {
            if (!File.Exists(ConfigPath))
            {
                var defaults = new AppConfig();
                Save(defaults);
                return defaults;
            }

            if (new FileInfo(ConfigPath).Length > 1024 * 1024)
                return new AppConfig();

            var json = File.ReadAllText(ConfigPath);
            var cfg = JsonSerializer.Deserialize<AppConfig>(json);
            return cfg ?? new AppConfig();
        }
        catch
        {
            return new AppConfig();
        }
    }

    public void Save(AppConfig config)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(ConfigPath));
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        File.WriteAllText(ConfigPath, JsonSerializer.Serialize(config, JsonOpts));
    }
}
