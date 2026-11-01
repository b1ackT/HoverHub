namespace HoverHub.Core;

public enum WarThunderMarkerSide { Blue, Red, Unknown }
public sealed record WarThunderMapMarker(WarThunderMapObject Object,WarThunderMarkerSide Side);

// Source-map color is a display attribute, not an AI/player identity or sensor detection.
public static class WarThunderMapMarkers
{
    public static WarThunderMapMarker[] Read(WarThunderSnapshot? snapshot)
    {
        if(snapshot?.MapValid!=true) return [];
        return snapshot.Objects
            .Where(x=>x.Type is "ground_model" or "aircraft" or "ship")
            .Where(x=>!x.Icon.Equals("Player",StringComparison.OrdinalIgnoreCase))
            .Select(x=>new WarThunderMapMarker(x,x.Color.Equals("#174dff",StringComparison.OrdinalIgnoreCase) ? WarThunderMarkerSide.Blue
                : x.Color.Equals("#fa0c00",StringComparison.OrdinalIgnoreCase) || x.Color.Equals("#fa3200",StringComparison.OrdinalIgnoreCase) ? WarThunderMarkerSide.Red : WarThunderMarkerSide.Unknown))
            .ToArray();
    }
    public static RadarPoint? Project(WarThunderMapObject item,WarThunderMapObject? player,double radius)
    {
        if(player==null || !double.IsFinite(radius) || radius<=0) return null;
        double x=(item.X-player.X)/radius,y=(item.Y-player.Y)/radius;
        return double.IsFinite(x) && double.IsFinite(y) && x*x+y*y<=1 ? new(x,y) : null;
    }
}
