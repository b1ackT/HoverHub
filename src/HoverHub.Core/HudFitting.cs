namespace HoverHub.Core;

public sealed record HudPart(string Id, string Text, string Compact);
public static class HudFitting
{
    public static string Fit(IEnumerable<HudPart> items, double width, Func<string, double> measure)
    {
        var all = items.ToArray(); var shown = new List<string>();
        for (int i = 0; i < all.Length; i++)
        {
            int remaining = all.Length - i - 1;
            string suffix = remaining > 0 ? $" · +{remaining}" : "";
            string candidate = string.Join(" · ", shown.Append(all[i].Compact));
            if (measure(candidate + suffix) > width) break;
            shown.Add(all[i].Compact);
        }
        if (shown.Count == all.Length) return string.Join(" · ", shown);
        string hidden = $"+{all.Length - shown.Count}";
        return shown.Count > 0 ? string.Join(" · ", shown) + " · " + hidden : all.Length > 0 && measure(all[0].Compact) <= width ? all[0].Compact : measure(hidden) <= width ? hidden : "…";
    }
}
