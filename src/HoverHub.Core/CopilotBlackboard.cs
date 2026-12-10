using System.Collections.ObjectModel;
namespace HoverHub.Core;

public enum BoardType { Boolean,Number,Text }
public enum BoardValidity { Unknown,Valid,Stale }
public enum BoardSource { Raw,Derived,Estimated,Learned,State,User }
public sealed record BoardDefinition(string Key,BoardType Type,string Name,string Unit,string Description);
public sealed record BoardValue(BoardDefinition Definition,object? Value,string Source,DateTimeOffset Updated,BoardValidity Validity)
{
    public BoardSource Provenance {get;init;}=BoardSource.Raw;
    public bool Inferred {get;init;}
    public double? Confidence {get;init;}
}
public sealed record BoardSnapshot(IReadOnlyDictionary<string,BoardValue> Values,DateTimeOffset Time)
{
    public bool Simulated { get; init; }
    public IReadOnlyList<CopilotEvent> Events {get;init;}=Array.Empty<CopilotEvent>();
    public BoardValue? Get(string key)=>Values.GetValueOrDefault(key);
    public bool Bool(string key)=>Get(key) is{Value:true,Validity:BoardValidity.Valid};
    public string? Text(string key)=>Get(key) is{Value:string s,Validity:BoardValidity.Valid}?s:null;
}
public sealed class BlackboardRegistry
{
    private readonly Dictionary<string,BoardDefinition> definitions=[];
    private readonly object definitionsGate=new();
    public IReadOnlyCollection<BoardDefinition> Definitions{get{lock(definitionsGate)return definitions.Values.ToArray();}}
    public void Register(BoardDefinition definition){lock(definitionsGate)if(!definitions.TryAdd(definition.Key,definition))throw new ArgumentException("Duplicate variable: "+definition.Key);}
    public void ReplaceCustom(IEnumerable<BoardDefinition> values)
    {
        var next=values.ToDictionary(d=>d.Key);if(next.Keys.Any(k=>!k.StartsWith("custom.",StringComparison.Ordinal)))throw new ArgumentException("仅允许 custom. 命名空间");
        lock(definitionsGate){foreach(string key in definitions.Keys.Where(k=>k.StartsWith("custom.",StringComparison.Ordinal)).ToArray())definitions.Remove(key);foreach(var p in next)definitions.Add(p.Key,p.Value);}
    }
    public BoardSnapshot Snapshot(DateTimeOffset now,params (string Key,object? Value,string Source,BoardValidity Validity)[] values)
    {
        var known=Definitions.ToDictionary(x=>x.Key);var result=known.ToDictionary(x=>x.Key,x=>new BoardValue(x.Value,null,"unavailable",now,BoardValidity.Unknown));
        foreach(var (key,value,source,validity) in values)
        {
            if(!known.TryGetValue(key,out var d))throw new ArgumentException("Unregistered variable: "+key);
            if(value!=null && !(d.Type switch{BoardType.Boolean=>value is bool,BoardType.Number=>value is double n && double.IsFinite(n),_=>value is string}))throw new ArgumentException("Variable type mismatch: "+key);
            var origin=source.Contains("推测")?BoardSource.Estimated:source.Contains("状态机")?BoardSource.State:source.Contains("用户")||source.Contains("校准")?BoardSource.User:source.Contains("计算")?BoardSource.Derived:BoardSource.Raw;
            result[key]=new(d,value,source,now,value==null?BoardValidity.Unknown:validity){Provenance=origin,Inferred=origin==BoardSource.Estimated};
        }
        return new(new ReadOnlyDictionary<string,BoardValue>(result),now);
    }
    public static BlackboardRegistry Flight()
    {
        var r=new BlackboardRegistry();
        void Add(string key,BoardType type,string name,string unit="",string description="")=>r.Register(new(key,type,name,unit,description.Length>0?description:key=="aircraft.fuel_percent"?"Mfuel / Mfuel0；相对初始报告燃油，不代表已知油箱最大容量":"共享变量 "+key+"；缺失为 Unknown，不代表 0。"));
        Add("session.active",BoardType.Boolean,"对局有效");Add("telemetry.valid",BoardType.Boolean,"实时遥测有效");Add("telemetry.age_ms",BoardType.Number,"遥测年龄","ms");
        Add("ground.valid",BoardType.Boolean,"陆战仪表有效","","独立于飞机飞行遥测有效性；没有数据时其余陆战字段为 Unknown。");
        Add("ground.vehicle",BoardType.Text,"陆战本车型号");Add("ground.crew",BoardType.Number,"现存乘员","人");Add("ground.total_crew",BoardType.Number,"编制乘员","人");Add("ground.ready_ammo",BoardType.Number,"待发弹药","发");Add("ground.repair_seconds",BoardType.Number,"维修剩余时间","s");Add("ground.repairing",BoardType.Boolean,"明确返回的维修状态");
        Add("session.lifecycle",BoardType.Text,"生命周期");Add("telemetry.state",BoardType.Text,"数据状态");
        Add("flight.phase",BoardType.Text,"推测飞行阶段","","规则推测，非游戏确认状态");
        foreach(var (key,name,unit) in new[]{("altitude","高度","m"),("ias","指示空速","km/h"),("tas","真空速","km/h"),("vertical_speed","垂直速度","m/s"),("heading","航向","°")})Add("flight."+key,BoardType.Number,name,unit);
        Add("flight.mach",BoardType.Number,"马赫数","Mach");Add("flight.aoa",BoardType.Number,"迎角","°");Add("flight.load",BoardType.Number,"垂直过载","G");
        Add("flight.phase_seconds",BoardType.Number,"当前推测阶段持续时间","s","单调时钟；未知阶段或遥测失效为 Unknown。");Add("flight.climb_seconds",BoardType.Number,"连续爬升时间","s","已知非爬升阶段为 0；阶段未知或遥测失效为 Unknown。");
        Add("flight.angular_rate",BoardType.Number,"机体合角速度","°/s","Wx/Wy/Wz 三个显式角速度分量的模长，不推测各轴朝向。");Add("flight.maneuvering",BoardType.Boolean,"大幅机动（估计）");
        Add("aircraft.max_throttle",BoardType.Number,"已返回发动机最高油门指令","%");Add("aircraft.boost_requested",BoardType.Boolean,"增推／WEP 指令估计");Add("aircraft.afterburner_requested",BoardType.Boolean,"已核对机型的加力指令估计");
        Add("flight.pitch",BoardType.Number,"机体俯仰","°","姿态仪约定转换；缺失时不伪造垂直转向。");
        Add("combat.turn_degrees",BoardType.Number,"机动窗口内转向幅度","°");Add("combat.maneuver_direction",BoardType.Text,"大幅机动方向");
        Add("combat.aspect",BoardType.Text,"战场方向子状态","","Unknown/Inbound/Outbound/Hot/Cold/Transiting；按用户机场中点规则推算，不确认敌情。");
        Add("combat.battlefield_available",BoardType.Boolean,"战场方向几何可用");Add("combat.battlefield_reason",BoardType.Text,"战场方向判定依据");
        foreach(string axis in new[]{"x","y"}){Add("combat.battlefield_"+axis,BoardType.Number,"估计战场中心 "+axis,"m");Add("combat.home_"+axis,BoardType.Number,"出生侧参考机场 "+axis,"m");Add("combat.opposite_"+axis,BoardType.Number,"最远参考机场 "+axis,"m");}
        Add("combat.battlefield_distance",BoardType.Number,"距估计战场中心","m");Add("combat.battlefield_track_error",BoardType.Number,"实际航迹与战场方向夹角","°");
        Add("mission.phase",BoardType.Text,"任务状态","","ENTRY / CLIMBING / ENGAGING / RTB / DEAD");Add("mission.phase_reason",BoardType.Text,"任务状态原因");Add("session.dead",BoardType.Boolean,"本人死亡等待重生");Add("copilot.rtb_reason",BoardType.Text,"返航原因","","Winchester 仅使用用户明确确认，不从机炮余量推断全部武器。");
        Add("combat.engaging",BoardType.Boolean,"Engaging 情境（估计）");Add("combat.engaging_seconds",BoardType.Number,"Engaging 持续时间","s");Add("combat.engaging_reason",BoardType.Text,"Engaging 判定依据");
        foreach(var (key,name,unit) in new[]{("gear","起落架","%"),("flaps","襟翼","%"),("fuel","燃油质量","kg"),("fuel_percent","燃油比例","%")})Add("aircraft."+key,BoardType.Number,name,unit);
        Add("aircraft.airbrake",BoardType.Number,"减速板开度","%");
        Add("airport.distance",BoardType.Number,"距机场／入口","m");Add("airport.heading_error",BoardType.Number,"跑道航向修正","°");Add("airport.elevation_known",BoardType.Boolean,"跑道标高已校准");
        Add("copilot.enabled",BoardType.Boolean,"行为副驾驶开启");Add("copilot.mode",BoardType.Text,"副驾驶模式");
        Add("copilot.assistance",BoardType.Text,"辅助状态");Add("copilot.radio",BoardType.Text,"无线电状态");
        Add("copilot.fuel_low_percent",BoardType.Number,"燃油提醒阈值","%");Add("copilot.fuel_critical_percent",BoardType.Number,"燃油告急阈值","%");
        Add("map.nearby_summary",BoardType.Text,"附近地图地标");Add("map.id",BoardType.Text,"地图标识");Add("map.x",BoardType.Number,"地图归一化 X");Add("map.y",BoardType.Number,"地图归一化 Y");
        Add("copilot.manual_phase",BoardType.Text,"手动任务状态","","空值表示自动；手动状态不制造遥测事实。");Add("mission.combat_allowed",BoardType.Boolean,"当前状态允许战术交战提示");
        Add("navigation.return_stage",BoardType.Text,"返航导航阶段");Add("navigation.return_reason",BoardType.Text,"返航阶段原因");Add("navigation.target_airport",BoardType.Text,"锁定返航机场");Add("navigation.target_distance",BoardType.Number,"距返航机场","m");
        Add("navigation.available",BoardType.Boolean,"导航几何可用");Add("airport.available",BoardType.Boolean,"机场数据可用");
        Add("combat.confirmed_kills",BoardType.Number,"本次连接确认战果","次");Add("recorder.flight_seconds",BoardType.Number,"有效飞行遥测时间","s");
        Add("engine.rpm",BoardType.Number,"一号发动机转速","RPM");Add("engine.oil_temperature",BoardType.Number,"一号发动机油温","°C");Add("engine.water_temperature",BoardType.Number,"一号发动机水温","°C");
        Add("engine.max_oil_temperature",BoardType.Number,"已返回发动机最高 oil temp","°C");Add("engine.max_water_temperature",BoardType.Number,"已返回发动机最高 water temp","°C");
        Add("warnings.summary",BoardType.Text,"当前触发的飞行提醒");
        foreach(var id in new[]{"low_altitude","sink_rate","gear_speed","flap_speed","overspeed","low_speed","high_aoa","stall_risk","high_g","oil_temp","water_temp","speed_drop","missile","touchdown_quality"})Add("warnings."+id,BoardType.Boolean,"提醒状态 "+id,"","阈值提醒而非游戏确认；缺少来源或当前机型阈值时为 Unknown。");
        Add("fuel.endurance_minutes",BoardType.Number,"历史消耗估计续航","min","仅根据有效燃油消耗窗口估计；加油、换载具或数据中断后重新积累。");
        Add("aircraft.type",BoardType.Text,"载具标识");
        Add("recorder.altitude_min",BoardType.Number,"已记录最低高度","m");Add("recorder.altitude_max",BoardType.Number,"已记录最高高度","m");
        Add("recorder.ias_min",BoardType.Number,"已记录最低 IAS","km/h");Add("recorder.ias_max",BoardType.Number,"已记录最高 IAS","km/h");Add("recorder.fuel_used",BoardType.Number,"连续有效片段燃油消耗合计","kg");
        Add("mission.status",BoardType.Text,"任务状态");return r;
    }
}
public enum FlightPhase { Unknown,Ground,Takeoff,Climb,Cruise,Descent,Approach,Landing }
public sealed record CopilotSensedState(string Lifecycle,FlightPhase Phase,string Data,string Reason,DateTimeOffset Entered)
{public DateTimeOffset LifecycleEntered{get;init;}public DateTimeOffset PhaseEntered{get;init;}public DateTimeOffset DataEntered{get;init;}}
public sealed class FlightStateMachine
{
    private FlightPhase phase,candidate;
    private double pendingSince;
    private double phaseStarted;
    public double? PhaseDuration(double monotonic)=>state.Phase==FlightPhase.Unknown?null:Math.Max(0,monotonic-phaseStarted);
    private CopilotSensedState state=new("Offline",FlightPhase.Unknown,"Disconnected","尚未接入",DateTimeOffset.MinValue);
    public CopilotSensedState Update(WarThunderSnapshot? s,LandingGuidance? guidance,bool connected,DateTimeOffset now,double monotonic)
    {
        var sampleTime=s?.StateTime??s?.Time;
        double age=sampleTime==null || sampleTime>now.AddSeconds(1)?double.PositiveInfinity:Math.Max(0,(now-sampleTime.Value).TotalMilliseconds);
        string data=!connected?"Disconnected":s==null?"Partial":age>1500?"Stale":!s.Connected?"Disconnected":WarThunderFlight.Available(s)?"Valid":"Partial";
        var rawFlight=WarThunderFlight.Read(s);if(data=="Valid" && (rawFlight.Altitude==null || rawFlight.Ias is not >=0 || rawFlight.Tas is not >=0 || rawFlight.Climb==null))data="Partial";
        string life=!connected?"Offline":s?.MissionStatus is "success" or "fail"?"Ended":s?.MissionStatus=="waiting"?"Loading":CopilotDrivingEvidence.Available(s,now)?"Active":"Loading";
        var f=WarThunderFlight.Read(data=="Valid"?s:null);FlightPhase proposed=FlightPhase.Unknown;string reason="缺少可靠飞行状态";
        if(life=="Active" && f.Tas is double tas && f.Climb is double vs)
        {
            double? agl=guidance?.Reading?.HeightAboveRunway;
            bool stopped=tas<5&&f.Ias is<5&&Math.Abs(vs)<.8;
            bool groundEvidence=agl is >=-2 and <=5||f.Altitude is >=-50 and <100&&f.Gear is>=90||phase is FlightPhase.Approach or FlightPhase.Landing&&f.Gear is>=90;
            if(stopped&&groundEvidence){proposed=FlightPhase.Ground;reason="低速、低垂速及跑道／低高度起落架证据（推测已在地面）";}
            else if(phase==FlightPhase.Ground && tas>60 && vs>1){proposed=FlightPhase.Takeoff;reason="从地面状态加速爬升";}
            else if(guidance?.Reading is{Distance:>0 and <6000,Lateral:>-300 and <300} && guidance.HeadingError is >-30 and <30)
            {proposed=agl is >=0 and <15 && vs<0?FlightPhase.Landing:FlightPhase.Approach;reason="锁定跑道的进近几何范围（推测）";}
            else if(vs>(phase==FlightPhase.Climb?1.5:3) && tas>50){proposed=FlightPhase.Climb;reason="持续正垂速";}
            else if(vs<(phase==FlightPhase.Descent?-1.5:-3) && tas>50){proposed=FlightPhase.Descent;reason="持续负垂速";}
            else if(Math.Abs(vs)<1 && tas>80){proposed=FlightPhase.Cruise;reason="持续近似平飞";}
        }
        if(proposed!=candidate){candidate=proposed;pendingSince=monotonic;}
        if(proposed==FlightPhase.Unknown || monotonic-pendingSince>=2)phase=proposed;
        if(data!="Valid")reason=data switch{"Stale"=>"遥测已过期／时间异常","Disconnected"=>"8111 未连接",_=>"必要飞行字段不完整"};
        if(life=="Loading"&&data=="Valid")reason="未确认正在驾驶：静止、零燃油且缺少地图自机，暂停自动提醒";
        if(state.Phase!=phase||state.PhaseEntered==default)phaseStarted=monotonic;
        if(state.Entered==DateTimeOffset.MinValue || state.Lifecycle!=life || state.Phase!=phase || state.Data!=data)state=new(life,phase,data,phase!=proposed?"等待阶段持续确认":reason,now)
            {LifecycleEntered=state.Lifecycle==life && state.LifecycleEntered!=default?state.LifecycleEntered:now,PhaseEntered=state.Phase==phase && state.PhaseEntered!=default?state.PhaseEntered:now,DataEntered=state.Data==data && state.DataEntered!=default?state.DataEntered:now};
        return state;
    }
}
