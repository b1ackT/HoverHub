using System.Text.Json;

namespace HoverHub.Core;

public sealed record ClashHudState(string State, string Group = "", string Node = "", int? DelayMs = null,
    DateTimeOffset? DelayTime = null, string[]? Groups = null);

public static class ClashHud
{
    public static ClashHudState Parse(JsonElement root, string preferredGroup = "", string mode = "rule")
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("proxies", out var proxies) || proxies.ValueKind != JsonValueKind.Object) return new("invalid_response");
        var groups = proxies.EnumerateObject().Where(x => x.Value.ValueKind == JsonValueKind.Object && x.Value.TryGetProperty("now", out _))
            .Select(x => x.Name).ToArray();
        if (preferredGroup.Length > 0 && !groups.Contains(preferredGroup)) return new("group_missing", preferredGroup, Groups: groups);
        string group = groups.Contains(preferredGroup) ? preferredGroup : mode == "global" && groups.Contains("GLOBAL") ? "GLOBAL" :
            groups.FirstOrDefault(x => x != "GLOBAL" && (x.Contains("代理") || x.Contains("节点") || x.Equals("PROXY", StringComparison.OrdinalIgnoreCase))) ??
            groups.FirstOrDefault(x => x != "GLOBAL") ?? groups.FirstOrDefault() ?? "";
        if (group.Length == 0) return new("no_group", Groups: groups);
        string node = group; var visited = new HashSet<string>();
        for (int depth = 0; depth < 16; depth++)
        {
            if (!visited.Add(node)) return new("group_cycle", group, Groups: groups);
            if (!proxies.TryGetProperty(node, out var value)) return new("missing_proxy", group, Groups: groups);
            if (value.ValueKind != JsonValueKind.Object) return new("invalid_response", group, Groups: groups);
            if (value.TryGetProperty("now", out var selected) && selected.ValueKind == JsonValueKind.String)
            { node = selected.GetString() ?? ""; continue; }
            int? delay = null; DateTimeOffset? time = null;
            if (value.TryGetProperty("history", out var history) && history.ValueKind == JsonValueKind.Array && history.GetArrayLength() > 0)
            {
                var last = history[history.GetArrayLength() - 1];
                if (last.ValueKind != JsonValueKind.Object) return new("invalid_response", group, node, Groups: groups);
                if (last.TryGetProperty("delay", out var number) && number.ValueKind == JsonValueKind.Number && number.TryGetInt32(out int ms)) delay = ms;
                if (last.TryGetProperty("time", out var timestamp) && timestamp.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(timestamp.GetString(), out var parsed)) time = parsed;
            }
            return new("connected", group, node, delay, time, groups);
        }
        return new("group_cycle", group, Groups: groups);
    }
    public static double BytesPerSecond(long previous, long current, double seconds) =>
        seconds > 0 && current >= previous ? (current - previous) / seconds : 0;
    public static string FormatRate(double value) => value >= 1024 * 1024 ? $"{value / 1048576:F1} MB/s" : value >= 1024 ? $"{value / 1024:F0} KB/s" : $"{Math.Max(0, value):F0} B/s";
}
