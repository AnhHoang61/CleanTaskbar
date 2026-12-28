using System.Drawing;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CleanTaskbar.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TaskbarStyle
{
    Normal,
    Clear,
    Blur,
    Acrylic,
    Opaque
}

public sealed class TaskbarRule
{
    public TaskbarStyle Style { get; set; } = TaskbarStyle.Clear;
    public string ColorHex { get; set; } = "#00000000";

    public TaskbarRule Clone() => new()
    {
        Style = Style,
        ColorHex = ColorHex
    };

    public Color GetColor()
    {
        if (TryParseHex(ColorHex, out var color))
        {
            return color;
        }
        return Color.FromArgb(0, 0, 0, 0);
    }

    public void SetColor(Color color)
    {
        ColorHex = $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";
    }

    public static bool TryParseHex(string? hex, out Color color)
    {
        color = Color.Transparent;
        if (string.IsNullOrWhiteSpace(hex))
        {
            return false;
        }

        var raw = hex.Trim().TrimStart('#');
        if (raw.Length == 6 && uint.TryParse(raw, System.Globalization.NumberStyles.HexNumber, null, out var rgb))
        {
            color = Color.FromArgb(255, (int)((rgb >> 16) & 0xFF), (int)((rgb >> 8) & 0xFF), (int)(rgb & 0xFF));
            return true;
        }

        if (raw.Length == 8 && uint.TryParse(raw, System.Globalization.NumberStyles.HexNumber, null, out var argb))
        {
            color = Color.FromArgb((int)((argb >> 24) & 0xFF), (int)((argb >> 16) & 0xFF), (int)((argb >> 8) & 0xFF), (int)(argb & 0xFF));
            return true;
        }

        return false;
    }
}

public sealed class DynamicRule
{
    public bool Enabled { get; set; }
    public TaskbarRule Rule { get; set; } = new();

    public DynamicRule Clone() => new()
    {
        Enabled = Enabled,
        Rule = Rule.Clone()
    };
}

public sealed class AppConfig
{
    public bool Enabled { get; set; } = true;
    public int RefreshIntervalMs { get; set; } = 350;

    public TaskbarRule Default { get; set; } = new()
    {
        Style = TaskbarStyle.Clear,
        ColorHex = "#00000000"
    };

    public DynamicRule MaximizedWindow { get; set; } = new()
    {
        Enabled = false,
        Rule = new TaskbarRule
        {
            Style = TaskbarStyle.Acrylic,
            ColorHex = "#AA141418"
        }
    };

    public AppConfig Clone() => new()
    {
        Enabled = Enabled,
        RefreshIntervalMs = RefreshIntervalMs,
        Default = Default.Clone(),
        MaximizedWindow = MaximizedWindow.Clone()
    };
}

public static class ConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static string ConfigDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "CleanTaskbar");

    public static string ConfigPath { get; } = Path.Combine(ConfigDirectory, "config.json");

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var json = File.ReadAllText(ConfigPath);
                var loaded = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
                if (loaded is not null)
                {
                    loaded.Default ??= new TaskbarRule();
                    loaded.MaximizedWindow ??= new DynamicRule();
                    loaded.MaximizedWindow.Rule ??= new TaskbarRule { Style = TaskbarStyle.Acrylic, ColorHex = "#AA141418" };
                    loaded.RefreshIntervalMs = Math.Clamp(loaded.RefreshIntervalMs, 100, 5000);
                    return loaded;
                }
            }
        }
        catch
        {
            // Fall back to default config if file is unreadable or malformed.
        }

        var fallback = new AppConfig();
        Save(fallback);
        return fallback;
    }

    public static void Save(AppConfig config)
    {
        Directory.CreateDirectory(ConfigDirectory);
        var json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(ConfigPath, json);
    }
}
