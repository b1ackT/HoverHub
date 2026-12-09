namespace HoverHub.Core;

public sealed record CombatOverlayOptions
{
    public bool ShowMarker {get;init;}=true;
    public bool ShowInfo {get;init;}=true;
    public double MarkerSeconds {get;init;}=.25;
    public double InfoSeconds {get;init;}=1.6;
    public double MarkerSize {get;init;}=48;
    public string MarkerStyle {get;init;}="x";
    public string InfoStyle {get;init;}="none";
    public string MarkerImage {get;init;}="";
    public string InfoImage {get;init;}="";
    public static readonly string[] Styles=["x","cross","diamond","dot","star","none","custom"];
    public static string[] Validate(CombatOverlayOptions p)
    {
        var errors=new List<string>();
        if(!double.IsFinite(p.MarkerSeconds)||p.MarkerSeconds is<.1 or>5)errors.Add("准星时间须为 0.1–5 秒");
        if(!double.IsFinite(p.InfoSeconds)||p.InfoSeconds is<.4 or>10)errors.Add("信息时间须为 0.4–10 秒");
        if(!double.IsFinite(p.MarkerSize)||p.MarkerSize is<16 or>96)errors.Add("准星大小须为 16–96");
        if(!Styles.Contains(p.MarkerStyle)||!Styles.Contains(p.InfoStyle))errors.Add("不支持的图标样式");
        foreach(var (style,path) in new[]{(p.MarkerStyle,p.MarkerImage),(p.InfoStyle,p.InfoImage)})
            if(style=="custom"&&(string.IsNullOrWhiteSpace(path)||path.Length>1024||!Path.IsPathFullyQualified(path)||path.StartsWith("\\\\",StringComparison.Ordinal)||!path.EndsWith(".png",StringComparison.OrdinalIgnoreCase)))errors.Add("自定义图标需要本机 PNG 绝对路径");
        return errors.ToArray();
    }
}
