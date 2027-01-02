using System.IO;
using System.Text.Json;

namespace LiftClick.Core;

public sealed class LiftClickSettings
{
    public bool ReleaseToClickEnabled { get; set; } = true;

    /// <summary>1-finger pause-with-windows: brief pause + lift = double-click, pause + pull = drag, rest = cancel.</summary>
    public bool HoldGesturesEnabled { get; set; } = true;

    /// <summary>1.0 = Windows default | up to 3.0 = 3.0x pointer speed.</summary>
    public double PointerSpeed { get; set; } = 1.0;

    /// <summary>Keep full speed on fast moves and reduce gain for fine adjustments above 1.0×.</summary>
    public bool AdaptivePrecision { get; set; } = true;

    public static string DataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LiftClick");

    public static string SettingsPath => Path.Combine(DataDir, "settings.json");

    public static LiftClickSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var loaded = JsonSerializer.Deserialize<LiftClickSettings>(json);
                if (loaded is not null)
                {
                    loaded.PointerSpeed = Math.Clamp(loaded.PointerSpeed, 1.0, 3.0);
                    return loaded;
                }
            }
        }
        catch { }
        return new LiftClickSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsPath, json);
        }
        catch { }
    }

    public LiftClickSettings Clone() => (LiftClickSettings)MemberwiseClone();
}
