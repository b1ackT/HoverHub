using System.Text.Json;

namespace HoverHub.Core;

public sealed record MapGuide(string Id,string Name)
{
    public string Url=>"https://ratline.site/guides/"+Id+".html";
    public override string ToString()=>Name;
}
public static class MapGuideCatalog
{
    // Map names and public URLs verified against the source index on 2026-11-02.
    // Guide annotations/images/coordinates are not copied or shipped in the application.
    public static readonly MapGuide[] Items=new string[] {"Volokolamsk","VietnamHills","Tunisia","Sweden","SunCity","Stalingrad","SpacePort","Sinai","Seversk-13","SecondBattleOfElAlmein","SandsOfSinai","RedDesert","Pradesh","PortNovorossiysk","Poland","Normandy","mozdok","MiddleEast","MaginotLine","Kuban","Karelia","Jungle","Japan","IberianCastle","GoldenQuarry","Fulda","FrozenPass","FireArc","Finland","FieldsOfNormandy","EuropeanProvince","EasternEurope","Carpathians","CargoPort","Campania","Breslau","Berlin","BattleOfHurtgenForest","Attica","AshRiver","Ardennes","AralSea","AmericanDesert","Alaska","AdvanceToTheRhine","AbandonedTown","AbandonedFactory","WhiteRockCastle","Flanders","38thParallel"}
        .Select(name=>new MapGuide(name.ToLowerInvariant(),name)).OrderBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).ToArray();
    public static MapGuide? Find(string? id)=>Items.FirstOrDefault(x=>x.Id==id);
    public static bool SourceUrl(string? value)=>Uri.TryCreate(value,UriKind.Absolute,out var uri) && uri.Scheme=="https" && uri.UserInfo.Length==0 && uri.Port==443 && uri.Host.Equals("ratline.site",StringComparison.OrdinalIgnoreCase);
}
public sealed record MapStudyPin(string Id,string MapId,double X,double Y,string Label,DateTimeOffset CreatedAt,string SourceUrl);

public sealed class MapGuideNotebook
{
    private sealed record State(string MapId,MapStudyPin[] Pins);
    private readonly List<MapStudyPin> pins=[];
    private readonly string path;
    public string MapId { get; private set; }="poland";
    public string ActiveTelemetryKey { get; private set; }="";
    public string? Error { get; private set; }
    public IReadOnlyList<MapStudyPin> Pins=>pins;
    public MapGuideNotebook(string path)
    {
        this.path=path;
        try
        {
            if(!File.Exists(path) || new FileInfo(path).Length>4*1024*1024) return;
            var state=JsonSerializer.Deserialize<State>(File.ReadAllText(path));
            if(state==null) return;
            MapId=MapGuideCatalog.Find(state.MapId)?.Id??MapId;
            foreach(var pin in (state.Pins??[]).Take(2000))
                if(MapGuideCatalog.Find(pin.MapId)!=null && ValidPoint(pin.X,pin.Y) && pin.Id is { Length: >0 and <=64 } && pin.Label is { Length: >0 and <=80 } && MapGuideCatalog.SourceUrl(pin.SourceUrl)) pins.Add(pin);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException) { Error="学习点记录暂不可读。"; }
    }
    public bool Select(string id)
    {
        if(MapGuideCatalog.Find(id)==null) return false;
        if(MapId!=id) { MapId=id; ActiveTelemetryKey=""; Save(); }
        return true;
    }
    public bool Bind(string telemetryKey)
    {
        if(telemetryKey.Length is <1 or >2048) return false;
        ActiveTelemetryKey=telemetryKey; return true;
    }
    public void ObserveMap(string key) { if(ActiveTelemetryKey!=key) ActiveTelemetryKey=""; }
    public MapStudyPin[] Visible(string key)=>key.Length>0 && ActiveTelemetryKey==key ? pins.Where(x=>x.MapId==MapId).TakeLast(100).ToArray() : [];
    public MapStudyPin? Add(string key,double x,double y,string? label=null)
    {
        if(ActiveTelemetryKey!=key || key.Length==0 || !ValidPoint(x,y) || pins.Count>=2000) return null;
        string text=string.IsNullOrWhiteSpace(label)?"学习点 "+(pins.Count(p=>p.MapId==MapId)+1):new string(label.Trim().Where(c=>!char.IsControl(c)).Take(80).ToArray());
        var pin=new MapStudyPin(Guid.NewGuid().ToString("N"),MapId,x,y,text,DateTimeOffset.Now,MapGuideCatalog.Find(MapId)!.Url);
        pins.Add(pin); Save(); return pin;
    }
    public bool RemoveNearest(string key,double x,double y)
    {
        if(ActiveTelemetryKey!=key || !ValidPoint(x,y)) return false;
        var target=pins.Where(p=>p.MapId==MapId).MinBy(p=>(p.X-x)*(p.X-x)+(p.Y-y)*(p.Y-y));
        if(target==null || (target.X-x)*(target.X-x)+(target.Y-y)*(target.Y-y)>.0064) return false;
        pins.Remove(target); Save(); return true;
    }
    private static bool ValidPoint(double x,double y)=>double.IsFinite(x) && double.IsFinite(y) && x is >=0 and <=1 && y is >=0 and <=1;
    private void Save()
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!); File.WriteAllText(path+".tmp",JsonSerializer.Serialize(new State(MapId,pins.ToArray()))); File.Move(path+".tmp",path,true); Error=null; }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { Error="学习点保存失败；当前编辑仅在内存。"; }
    }
}
