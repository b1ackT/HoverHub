using System.Text.Json;
using System.Text.Json.Serialization;

namespace HoverHub.Core;

/// <summary>Game performance references; never a speed/altitude envelope or certified flight limit.</summary>
public sealed record AircraftPerformanceData
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string[] Aliases { get; init; } = [];
    public string Source { get; init; } = "";
    public string Mode { get; init; } = "RB-reference";
    public double? MaxSpeedKmh { get; init; }
    public double? AtAltitudeM { get; init; }
    public double? IasLimitKmh { get; init; }
    public double? MachLimit { get; init; }
    public double IasWarningMarginKmh { get; init; } = 50;
    public double MachWarningMargin { get; init; } = .05;
    public AircraftAlertProfile ReminderProfile() => new()
    {
        MaxIas = IasLimitKmh - IasWarningMarginKmh,
        MaxMach = MachLimit - MachWarningMargin
    };
}

public sealed record AircraftPerformanceFile
{
    public int SchemaVersion { get; init; } = 1;
    public string SpeedUnit { get; init; } = "km/h";
    public string AltitudeUnit { get; init; } = "m";
    public AircraftPerformanceData[] Aircraft { get; init; } = [];
}

public static class AircraftPerformanceCatalog
{
    public const int MaxFileBytes = 1024 * 1024;
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true,
        WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    public static AircraftPerformanceData[] BuiltIn =>
    [
        Plane("f_15ex", "F-15EX", 2718, 10668, 1629, 2.55),
        Plane("f_15e", "F-15E", 2718, 10668, 1629, 2.55),
        Plane("su_30sm2", "Su-30SM2", 2304, 12000, 1540, 2.1),
        Plane("j_10c", "J-10C", 2203, 12000, 1543, 2.1),
        Plane("ef_2000_block_10", "EF-2000", 2149, 11000, 1607, 2.46),
        Plane("rafale_c_f3", "Rafale C F3", 1908, 12000, 1458, 2)
    ];
    private static AircraftPerformanceData Plane(string id, string name, double speed, double altitude, double ias, double mach)
        => new() { Id=id, Name=name, Source="https://wiki.warthunder.com/unit/"+id, MaxSpeedKmh=speed, AtAltitudeM=altitude, IasLimitKmh=ias, MachLimit=mach };
    // Exact matching after separator/case normalization; no substring/family fallback.
    private static string Key(string? value) => new((value??"").Where(c=>c!='-'&&c!='_'&&!char.IsWhiteSpace(c)).Select(char.ToLowerInvariant).ToArray());
    private static IEnumerable<string> Keys(AircraftPerformanceData p) => new[]{p.Id,p.Name}.Concat(p.Aliases).Select(Key).Distinct();
    public static AircraftPerformanceData? Find(string? type, IReadOnlyList<AircraftPerformanceData> imported)
    {
        string key=Key(type); if(key.Length==0)return null;
        return imported.FirstOrDefault(p=>Keys(p).Contains(key)) ?? BuiltIn.FirstOrDefault(p=>Keys(p).Contains(key));
    }
    public static AircraftAlertProfile Resolve(string? type, IReadOnlyDictionary<string,AircraftAlertProfile> userProfiles, IReadOnlyList<AircraftPerformanceData> imported)
        => type!=null&&userProfiles.TryGetValue(type,out var custom) ? custom : Find(type,imported)?.ReminderProfile() ?? new();
    public static string[] Validate(AircraftPerformanceFile file)
    {
        var errors=new List<string>();
        if(file.SchemaVersion!=1)errors.Add("仅支持 schemaVersion 1");
        if(file.SpeedUnit!="km/h"||file.AltitudeUnit!="m")errors.Add("单位必须为 km/h 和 m，不会自动换算节或英尺");
        if(file.Aircraft is not {Length:>0 and<=256})return [..errors,"需要 1–256 条机型数据"];
        var owners=new Dictionary<string,int>();
        for(int i=0;i<file.Aircraft.Length;i++)
        {
            var p=file.Aircraft[i];string prefix=$"第 {i+1} 条：";
            if(p==null){errors.Add(prefix+"机型不能为空");continue;}
            if(string.IsNullOrWhiteSpace(p.Id)||p.Id.Length>120||string.IsNullOrWhiteSpace(p.Name)||p.Name.Length>120||p.Aliases==null||p.Aliases.Length>20||p.Aliases.Any(a=>string.IsNullOrWhiteSpace(a)||a.Length>120))
            {errors.Add(prefix+"机型 ID、名称或别名无效");continue;}
            if(string.IsNullOrWhiteSpace(p.Source)||p.Source.Length>1000)errors.Add(prefix+"需要注明来源（网址或手动记录说明）");
            if(p.Mode!="RB-reference")errors.Add(prefix+"当前仅支持 RB-reference 性能卡数据");
            void Range(string name,double? value,double min,double max){if(value is double v&&(!double.IsFinite(v)||v<min||v>max))errors.Add(prefix+name+"超出范围");}
            Range("最大速度",p.MaxSpeedKmh,1,5000);Range("对应高度",p.AtAltitudeM,-500,30000);
            Range("IAS 限制",p.IasLimitKmh,100,5000);Range("Mach 限制",p.MachLimit,.2,10);
            Range("IAS 提前量",p.IasWarningMarginKmh,0,500);Range("Mach 提前量",p.MachWarningMargin,0,1);
            if((p.MaxSpeedKmh==null)!=(p.AtAltitudeM==null))errors.Add(prefix+"最大速度与对应高度必须成对填写或同时为 null");
            if(p.IasLimitKmh==null&&p.MachLimit==null&&p.MaxSpeedKmh==null)errors.Add(prefix+"没有可用性能数据");
            if(AircraftAlertProfile.Validate(p.ReminderProfile()).Length>0)errors.Add(prefix+"提前量导致提醒线无效");
            foreach(string key in Keys(p))if(key.Length==0)errors.Add(prefix+"无效匹配键");else if(owners.TryGetValue(key,out int owner)&&owner!=i)errors.Add(prefix+"机型 ID／别名与其他条目冲突");else owners[key]=i;
        }
        return errors.ToArray();
    }
    public static AircraftPerformanceData[] Parse(string json)
    {
        if(System.Text.Encoding.UTF8.GetByteCount(json)>MaxFileBytes)throw new InvalidDataException("机型文件超过 1 MiB");
        var file=JsonSerializer.Deserialize<AircraftPerformanceFile>(json,Json)??throw new InvalidDataException("机型文件为空");
        var errors=Validate(file);if(errors.Length>0)throw new InvalidDataException(string.Join("；",errors.Take(12)));
        var importedIds=file.Aircraft.Select(p=>Key(p.Id)).ToHashSet();
        errors=Validate(new(){Aircraft=BuiltIn.Where(p=>!importedIds.Contains(Key(p.Id))).Concat(file.Aircraft).ToArray()});
        if(errors.Length>0)throw new InvalidDataException(string.Join("；",errors.Take(12)));
        return file.Aircraft;
    }
    public static string Export(IEnumerable<AircraftPerformanceData> aircraft) => JsonSerializer.Serialize(new AircraftPerformanceFile{Aircraft=aircraft.ToArray()},Json);
}
