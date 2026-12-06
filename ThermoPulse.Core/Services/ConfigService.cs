using System.Text.Json;
using ThermoPulse.Core.Models;

namespace ThermoPulse.Core.Services;

/// <summary>
/// Loads and persists user preferences in LocalApplicationData.
/// </summary>
public sealed class ConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _configPath;

    public ConfigService(string? customDirectory = null)
    {
        string baseDir = customDirectory ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ThermoPulse");
        Directory.CreateDirectory(baseDir);
        _configPath = Path.Combine(baseDir, "config.json");
    }

    public string ConfigPath => _configPath;

    public ThermoPulseConfig Load()
    {
        if (!File.Exists(_configPath))
        {
            var defaults = new ThermoPulseConfig();
            Save(defaults);
            return defaults;
        }

        try
        {
            string json = File.ReadAllText(_configPath);
            return JsonSerializer.Deserialize<ThermoPulseConfig>(json, JsonOptions) ?? new ThermoPulseConfig();
        }
        catch
        {
            return new ThermoPulseConfig();
        }
    }

    public void Save(ThermoPulseConfig config)
    {
        string? dir = Path.GetDirectoryName(_configPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(_configPath, json);
    }
}
