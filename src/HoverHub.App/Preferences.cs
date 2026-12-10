using System.IO;
using System.Text.Json;
using HoverHub.Core;

namespace HoverHub.App;

internal sealed class Preferences
{
    public double Left { get; set; } = 36;
    public double Top { get; set; } = 80;
    public double GlobalFontScale {get;set;}=1;
    public bool AdaptiveMapCamera {get;set;}=true;
    public double CombatMapRadiusKm {get;set;}=40;
    public Dictionary<string,OverlayPosition> OverlayPositions {get;set;}=[];
    public bool Compact { get; set; }
    public string DisplayMode { get; set; } = "capsule";
    public string EntryMode { get; set; } = "capsule";
    public string Module { get; set; } = "media";
    public int AmbientDesignRevision {get;set;}
    public List<string> WarThunderObservedFields {get;set;}=[];
    public bool Animations { get; set; } = true;
    public bool LowPerformanceHud { get; set; }
    public bool AutoPerformance {get;set;}=true;
    public double WindowOpacityPercent { get; set; } = 100;
    public bool WebContentOnly { get; set; } = true;
    public bool ShowMetrics { get; set; }
    public bool ShowSystemCpu { get; set; } = true;
    public bool ShowSystemMemory { get; set; } = true;
    public string CapsuleContent { get; set; } = "lyrics";
    public List<CapsuleWidget>? CapsuleWidgets { get; set; }
    public bool CapsuleScaleFont { get; set; } = true;
    public double CapsuleBaseFont { get; set; } = 12;
    public int CapsuleColumns { get; set; }
    public int CapsuleRows { get; set; }
    public bool CapsuleProgressEnabled { get; set; } = true;
    public string CapsuleProgressSource { get; set; } = "auto";
    public string CapsuleProgressColor { get; set; } = "#BECDE1";
    public string CapsuleProgressFillColor { get; set; } = "#BCCFBE";
    public double CapsuleProgressFillOpacity { get; set; } = .28;
    public string CapsuleProgressStyle { get; set; } = "line";
    public double CapsuleProgressThickness { get; set; } = 3;
    public double CapsuleNoticeScrollSpeed { get; set; } = 38;
    public bool CapsuleAutoHeight { get; set; } = true;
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
    public bool AmbientEnabled { get; set; }
    public bool AmbientAfterglow { get; set; } = true;
    public bool AmbientDefer { get; set; } = true;
    public bool AmbientFreePointer { get; set; }
    public bool AmbientPrivacy { get; set; } = true;
    public bool InformationQuiet { get; set; }
    public string AmbientEdge { get; set; } = "right";
    public int AmbientDwellMs { get; set; } = 300;
    public int AmbientMaximumDelaySeconds { get; set; }
    public double AmbientBrightness { get; set; } = 20;
    public string AmbientColor { get; set; } = "#BCCFBE";
    public string[] AmbientGameProcesses { get; set; } = ["aces"];
    public bool CopilotEnabled { get; set; }
    public string CopilotVoiceLocale {get;set;}="zh-CN";
    public bool CopilotCriticalBreaksSilence {get;set;}=true;
    public bool CopilotRecordFlight {get;set;}
    public double CopilotFuelLowPercent {get;set;}=10;
    public double CopilotFuelCriticalPercent {get;set;}=3;
    public int CopilotFuelPolicyVersion {get;set;}
    public string NoticeLayout {get;set;}="morph";
    public int NoticeFlowRows {get;set;}=3;
    public double HudFeedbackSeconds {get;set;}=1.2;
    public bool CombatHitMarker {get;set;}=true;
    public CombatAudioOptions CombatAudio {get;set;}=new();
    public CombatOverlayOptions CombatOverlay {get;set;}=new();
    public bool CopilotAircraftAlerts {get;set;}=true;
    public bool CopilotContextVoice {get;set;}=true;
    public bool CopilotNotificationVoice {get;set;}=true;
    public bool CopilotMapVoice {get;set;}=true;
    public string CopilotAudioMode {get;set;}="recordings-first";
    public string CopilotSystemVoice {get;set;}="";
    public int CopilotSpeechRate {get;set;}=-1;
    public Dictionary<string,HoverHub.Core.AircraftAlertProfile> CopilotAircraftProfiles {get;set;}=[];
    public HoverHub.Core.AircraftPerformanceData[] CopilotAircraftData {get;set;}=[];
    public bool CopilotMuted { get; set; }
    public bool CopilotCommandWheel {get;set;}=true;
    public bool CopilotMicEnabled { get; set; }
    public bool CopilotCloudConsent { get; set; }
    public string CopilotTier { get; set; } = "local";
    public string CopilotActivity { get; set; } = "natural";
    public string CopilotResetRule { get; set; } = "session";
    public int CopilotWindowSeconds { get; set; } = 60;
    public int CopilotVolume { get; set; } = 60;
    public HoverHub.Core.CopilotProviderOptions CopilotProvider { get; set; } = new();
    public string CopilotBudgetDay { get; set; } = "";
    public int CopilotReservedTokens { get; set; }
    public bool DogtagsEnabled { get; set; } = true;
    public bool MinimapEnabled { get; set; }
    public double MinimapSize { get; set; } = 300;
    public bool MinimapPositionCustom { get; set; }
    public double MinimapLeft { get; set; }
    public double MinimapTop { get; set; }
    public bool RadarOwnOverlay { get; set; }
    public double RadarSize { get; set; } = 220;
    public double RadarMapRadius { get; set; } = .5;
    public string WarThunderPlayerName { get; set; } = "";
    public bool WarThunderRepairAlert { get; set; } = true;
    public bool CopilotGroundAlerts {get;set;}=true;
    public int CopilotReadyAmmoThreshold {get;set;}=2;
    public bool WarThunderMapBackdrop { get; set; }
    public bool AutoNearestAirport { get; set; }=true;
    public bool AutoRunwayDirection { get; set; }=true;
    public ReturnOptions ReturnNavigation {get;set;}=new();
    public double LandingGuideDistanceKm { get; set; }=10;
    public bool HoverSurfaceReveal { get; set; }=true;
    public double HoverSurfacePercent { get; set; }=85;
    public bool WarThunderChatEnabled { get; set; }
    public bool WarThunderChatAutoTranslate { get; set; }
    public bool WarThunderChatHud { get; set; }
    public string WarThunderChatLanguage { get; set; }="简体中文";
    public List<WarThunderDisplayField>? WarThunderGroundFields { get; set; }
    public List<WarThunderDisplayField>? WarThunderAirFields { get; set; }
    public bool RadarPositionCustom { get; set; }
    public double RadarLeft { get; set; } = -1;
    public double RadarTop { get; set; } = -1;
    public double RadarOpacity { get; set; } = 80;
    public double RadarGhostSeconds { get; set; } = 8;
    public double RadarNearEnter { get; set; } = .35;
    public double RadarNearExit { get; set; } = .45;
    public string RadarKillSound { get; set; } = "";
    public string RadarStreakSound { get; set; } = "";
    public double RadarVolume { get; set; } = 25;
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
    internal void Save() => TrySave();
    internal bool TrySave()
    {
        try
        {
            Directory.CreateDirectory(FileLog.DirectoryPath);
            File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(this));
            File.Move(FilePath + ".tmp", FilePath, true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { FileLog.Write("layout", ex.Message); return false; }
    }
}
