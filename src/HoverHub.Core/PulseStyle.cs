using System.Text.Json.Serialization;

namespace HoverHub.Core;

public sealed record PulseStyle(string Color = "#7AA7FF", double Brightness = 100, double Width = 3,
    double DurationMs = 2400, double TrailPercent = 25, int Laps = 2, bool Enabled = true)
{
    public static PulseStyle Default => new();
    [JsonIgnore]
    public bool IsValid => Color is { Length: 7 } && Color[0] == '#' && Color.AsSpan(1).ContainsAnyExcept("0123456789abcdefABCDEF") == false &&
        double.IsFinite(Brightness) && Brightness is >= 10 and <= 100 &&
        double.IsFinite(Width) && Width is >= 1 and <= 8 &&
        double.IsFinite(DurationMs) && DurationMs is >= 500 and <= 8000 &&
        double.IsFinite(TrailPercent) && TrailPercent is >= 5 and <= 60 && Laps is >= 1 and <= 20;
}
