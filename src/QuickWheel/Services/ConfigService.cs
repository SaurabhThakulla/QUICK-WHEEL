using System.Text.Json;
using QuickWheel.Models;

namespace QuickWheel.Services;

public sealed class ConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public string ConfigDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QuickWheel");

    public string ConfigPath => Path.Combine(ConfigDirectory, "config.json");

    public QuickWheelConfig Load()
    {
        try
        {
            Directory.CreateDirectory(ConfigDirectory);

            if (!File.Exists(ConfigPath))
            {
                var defaults = QuickWheelConfig.CreateDefault();
                Save(defaults);
                return defaults;
            }

            var json = File.ReadAllText(ConfigPath);
            var config = JsonSerializer.Deserialize<QuickWheelConfig>(json, JsonOptions)
                         ?? QuickWheelConfig.CreateDefault();
            config.Normalize();
            try
            {
                Save(config);
            }
            catch
            {
                // The repaired in-memory configuration is still usable.
            }

            return config;
        }
        catch
        {
            var defaults = QuickWheelConfig.CreateDefault();
            try
            {
                Save(defaults);
            }
            catch
            {
                // Keep the in-memory defaults even if the config directory is unavailable.
            }

            return defaults;
        }
    }

    public void Save(QuickWheelConfig config)
    {
        config.Normalize();
        Directory.CreateDirectory(ConfigDirectory);

        var tempPath = ConfigPath + ".tmp";
        var json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, ConfigPath, true);
    }
}
