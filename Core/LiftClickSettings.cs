using System.IO;
using System.Text.Json;

namespace LiftClick.Core;

public sealed class LiftClickSettings
{
    public const int DefaultHoldArmMs = 320;
    public const int MinHoldArmMs = 150;
    public const int MaxHoldArmMs = 800;
    public const int DefaultHoldCancelMs = 950;
    public const int MinHoldCancelMs = 450;
    public const int MaxHoldCancelMs = 2500;
    public const int MinHoldWindowGapMs = 150;
    public const int DefaultDragGraceMs = 380;
    public const int MinDragGraceMs = 0;
    public const int MaxDragGraceMs = 800;

    public bool ReleaseToClickEnabled { get; set; } = true;

    /// <summary>1-finger pause-with-windows: brief pause + lift = double-click, pause + pull = drag, rest = cancel.</summary>
    public bool HoldGesturesEnabled { get; set; } = true;

    /// <summary>Time still (ms) before double-click or drag arms.</summary>
    public int HoldArmMs { get; set; } = DefaultHoldArmMs;

    /// <summary>Time still (ms) after which lifting cancels with no click.</summary>
    public int HoldCancelMs { get; set; } = DefaultHoldCancelMs;

    /// <summary>Grace window (ms) to resume dragging after a fast lift. 0 drops immediately.</summary>
    public int DragGraceMs { get; set; } = DefaultDragGraceMs;

    /// <summary>1.0 = Windows default | up to 3.0 = 3.0x pointer speed.</summary>
    public double PointerSpeed { get; set; } = 1.0;

    /// <summary>Keep full speed on fast moves and reduce gain for fine adjustments above 1.0×.</summary>
    public bool AdaptivePrecision { get; set; } = true;

    public static string DataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LiftClick");

    public static string SettingsPath => Path.Combine(DataDir, "settings.json");

    public void Normalize()
    {
        PointerSpeed = Math.Clamp(PointerSpeed, 1.0, 3.0);
        HoldArmMs = Math.Clamp(HoldArmMs, MinHoldArmMs, MaxHoldArmMs);
        HoldCancelMs = Math.Clamp(HoldCancelMs, MinHoldCancelMs, MaxHoldCancelMs);
        if (HoldCancelMs < HoldArmMs + MinHoldWindowGapMs)
            HoldCancelMs = Math.Min(MaxHoldCancelMs, HoldArmMs + MinHoldWindowGapMs);
        DragGraceMs = Math.Clamp(DragGraceMs, MinDragGraceMs, MaxDragGraceMs);
    }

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
                    loaded.Normalize();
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
