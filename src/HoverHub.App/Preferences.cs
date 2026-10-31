using System.IO;
using System.Text.Json;
using HoverHub.Core;

namespace HoverHub.App;

internal sealed class Preferences
{
    public double Left { get; set; } = 36;
    public double Top { get; set; } = 80;
    public bool Compact { get; set; }
    public string DisplayMode { get; set; } = "capsule";
    public string EntryMode { get; set; } = "capsule";
    public string Module { get; set; } = "media";
    public bool Animations { get; set; } = true;
    public double WindowOpacityPercent { get; set; } = 100;
    public bool WebContentOnly { get; set; } = true;
    public bool ShowMetrics { get; set; }
    public bool ShowSystemCpu { get; set; } = true;
    public bool ShowSystemMemory { get; set; } = true;
    public string CapsuleContent { get; set; } = "lyrics";
    public string PreferredMediaApp { get; set; } = "";
    public bool ShowLyrics { get; set; }
    public bool NeteaseNativeSync { get; set; } = true;
    public bool ShowNetwork { get; set; } = true;
    public bool ShowClash { get; set; } = true;
    public string ClashGroup { get; set; } = "";
    public bool ScrollOverflow { get; set; } = true;
    public bool AutoCapsuleWidth { get; set; }
    public bool HudFitWidth { get; set; } = true;
    public string[] HudOrder { get; set; } = ["cpu", "memory", "download", "upload", "clash", "appCpu", "appMemory"];
    public bool ShowDownload { get; set; } = true;
    public bool ShowUpload { get; set; } = true;
    public bool ShowAppCpu { get; set; }
    public bool ShowAppMemory { get; set; }
    public bool MonitorAppGroup { get; set; } = true;
    public double CornerPercent { get; set; } = 100;
    public bool ScreenEdgePulse { get; set; }
    public string PulsePattern { get; set; } = "orbit";
    public double PulseSecondsPerLap { get; set; } = 1.2;
    public bool UsePulseLapTiming { get; set; } = true;
    public int InformationVisible { get; set; } = 3;
    public double InformationSeconds { get; set; } = 6;
    public bool StoreInformationHistory { get; set; } = true;
    public bool NotificationContent { get; set; }
    public Dictionary<string, InformationRule> InformationRules { get; set; } = new()
    { ["system"] = new("basic", 6), ["music"] = new("important", 6), ["operation"] = new("basic", 4), ["manual"] = new("important", 6) };
    public bool ListenToNotifications { get; set; }
    public bool ExplorerDeleteDiagnostics { get; set; }
    public PulseStyle? NotificationPulse { get; set; } = PulseStyle.Default;
    public double MicroWidth { get; set; } = 88;
    public double MicroHeight { get; set; } = 32;
    public double CapsuleWidth { get; set; } = 200;
    public double CapsuleHeight { get; set; } = 40;
    // Zero preserves content-driven height until the user customizes it.
    public double ExpandedWidth { get; set; } = 340;
    public double ExpandedHeight { get; set; }
    private static string FilePath => Path.Combine(FileLog.DirectoryPath, "layout.json");
    internal static Preferences Load()
    {
        try { return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }
    internal void Save()
    {
        try
        {
            Directory.CreateDirectory(FileLog.DirectoryPath);
            File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(this));
            File.Move(FilePath + ".tmp", FilePath, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { FileLog.Write("layout", ex.Message); }
    }
}
