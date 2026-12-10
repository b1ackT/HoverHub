namespace HoverHub.Core;

/// <summary>User reminder thresholds, never claimed to be certified aircraft limits.</summary>
public sealed record AircraftAlertProfile
{
    public double? MaxIas {get;init;}
    public double? MaxMach {get;init;}
    public double? MinIas {get;init;}
    public double? MaxAoa {get;init;}
    public double? MaxOilC {get;init;}
    public double? MaxWaterC {get;init;}
    public double? HighG {get;init;}=6;
    public double? NegativeG {get;init;}=-3;
    public bool SpeedDrop {get;init;}=true;
    public double SpeedDropRate {get;init;}=20;
    public double SpeedDropLoss {get;init;}=80;
    public double SpeedDropWindow {get;init;}=4;
    public double? MinAltitudeMsl {get;init;}
    public double? MaxSinkRate {get;init;}
    public double? MaxGearIas {get;init;}
    public double? MaxFlapIas {get;init;}
    public bool AfterburnerThrottleVerified {get;init;}
    public double AfterburnerThrottle {get;init;}=101;
    public double ManeuverGDelta {get;init;}=2.5;
    public double ManeuverRate {get;init;}=15;
    public double EngagementMinAbsG {get;init;}=4;
    public double EngagementTurnDegrees {get;init;}=60;
    public double EngagementWindow {get;init;}=8;
    public static string[] Validate(AircraftAlertProfile p)
    {
        var errors=new List<string>();
        void Range(string name,double? value,double min,double max){if(value is double v&&(!double.IsFinite(v)||v<min||v>max))errors.Add(name+" 范围 "+min+"–"+max);}
        Range("最大 IAS",p.MaxIas,1,5000);Range("最低 IAS",p.MinIas,1,5000);Range("最大 Mach",p.MaxMach,.1,10);Range("迎角提醒",p.MaxAoa,1,90);Range("油温",p.MaxOilC,1,2000);Range("water temp",p.MaxWaterC,1,3000);Range("正过载",p.HighG,1.1,30);Range("负过载",p.NegativeG,-30,-.1);
        Range("交战绝对过载",p.EngagementMinAbsG,2,15);Range("交战转向角",p.EngagementTurnDegrees,60,120);Range("机动观察窗口",p.EngagementWindow,3,12);
        Range("加力油门阈值",p.AfterburnerThrottle,100,150);Range("机动 G 偏差",p.ManeuverGDelta,.5,15);Range("机动角速度",p.ManeuverRate,1,360);
        Range("掉速速率",p.SpeedDropRate,5,100);Range("累计掉速",p.SpeedDropLoss,20,500);Range("掉速观察窗口",p.SpeedDropWindow,2,12);
        Range("最低海拔提醒",p.MinAltitudeMsl,-500,20000);Range("最大下降率",p.MaxSinkRate,5,300);Range("起落架速度",p.MaxGearIas,50,2000);Range("襟翼速度",p.MaxFlapIas,50,2000);
        if(p.MinIas is double low&&p.MaxIas is double high&&low>=high)errors.Add("最低 IAS 必须小于最大 IAS");return errors.ToArray();
    }
}
public sealed record AircraftAlert(string Id,string Phrase,bool Active,string Detail);
public sealed record AircraftAlertState(string Id,bool? Active,string Reason);
public sealed record AircraftAlertResult(AircraftAlert[] Events,AircraftAlertState[] States);

/// <summary>Pure snapshot monitor; no polling, UI, audio, aircraft control or screenshots.</summary>
public sealed class AircraftAlertMonitor
{
    private sealed class Rule {public bool Active;public double? Since;public double RepeatAt;}
    private readonly Dictionary<string,Rule> rules=[];
    private readonly Queue<(DateTimeOffset Time,double Ias)> speeds=[];
    private string aircraft="",map="";
    private DateTimeOffset? lastSample;
    private double? lastMach;
    private sealed class MachGate {public bool Armed;public double? Since;public double RepeatAt;}
    private readonly Dictionary<int,MachGate> machGates=[];
    private AircraftAlertProfile? previousProfile;
    public AircraftAlertResult Update(BoardSnapshot b,AircraftAlertProfile profile,double now)
    {
        var events=new List<AircraftAlert>();var states=new List<AircraftAlertState>();
        string type=b.Text("aircraft.type")??"",currentMap=b.Text("map.id")??"";
        bool changed=type!=aircraft||currentMap!=map||profile!=previousProfile;aircraft=type;map=currentMap;previousProfile=profile;
        double? Number(string key)=>b.Get(key) is{Validity:BoardValidity.Valid,Value:double v} cell&&double.IsFinite(v)&&b.Time-cell.Updated<=TimeSpan.FromSeconds(1.5)&&cell.Updated<=b.Time.AddSeconds(1)?v:null;
        bool live=b.Bool("telemetry.valid")&&AircraftAlertProfile.Validate(profile).Length==0;
        if(!live||changed){rules.Clear();speeds.Clear();lastSample=null;lastMach=null;machGates.Clear();}
        bool air=b.Text("flight.phase") is "Takeoff" or "Climb" or "Cruise" or "Descent" or "Approach" or "Landing";
        void RuleCheck(string id,string phrase,bool? triggered,bool clear,string detail,double confirmation=1)
        {
            if(!live||triggered==null){rules.Remove(id);states.Add(new(id,null,!live?"实时数据不可用":"缺少数据或未设置当前机型阈值"));return;}
            if(!rules.TryGetValue(id,out var rule))rules[id]=rule=new();
            if(rule.Active&&clear){rule.Active=false;rule.Since=null;events.Add(new(id,"recovery."+id,false,detail));}
            else if(!rule.Active){if(triggered==true){rule.Since??=now;if(now-rule.Since>=confirmation){rule.Active=true;rule.RepeatAt=now;}}else rule.Since=null;}
            if(rule.Active&&now>=rule.RepeatAt){events.Add(new(id,phrase,true,detail));rule.RepeatAt=now+30;}
            states.Add(new(id,rule.Active,detail));
        }
        double? ias=live?Number("flight.ias"):null,mach=live?Number("flight.mach"):null,aoa=live?Number("flight.aoa"):null,g=live?Number("flight.load"):null;
        double? altitude=Number("flight.altitude"),sink=Number("flight.vertical_speed");bool approach=b.Text("flight.phase") is "Approach" or "Landing"||b.Text("navigation.return_stage")=="APPROACHING";
        RuleCheck("low_altitude","flight.low_altitude",profile.MinAltitudeMsl!=null&&altitude!=null&&air&&!approach?altitude<profile.MinAltitudeMsl:null,altitude!=null&&profile.MinAltitudeMsl!=null&&altitude>profile.MinAltitudeMsl+30,"低于设定海拔提醒线，非离地高度",1);
        RuleCheck("sink_rate","flight.sink_rate",profile.MaxSinkRate!=null&&sink!=null&&air&&!approach?sink< -profile.MaxSinkRate:null,sink!=null&&profile.MaxSinkRate!=null&&sink> -profile.MaxSinkRate*.7,"下降率超过机型设置值",1);
        RuleCheck("gear_speed","flight.gear_speed",profile.MaxGearIas!=null&&ias!=null&&Number("aircraft.gear") is double gear?gear>10&&ias>profile.MaxGearIas:null,ias!=null&&profile.MaxGearIas!=null&&(ias<profile.MaxGearIas-15||Number("aircraft.gear") is<=5),"起落架展开时超过设定速度",1);
        RuleCheck("flap_speed","flight.flap_speed",profile.MaxFlapIas!=null&&ias!=null&&Number("aircraft.flaps") is double flaps?flaps>10&&ias>profile.MaxFlapIas:null,ias!=null&&profile.MaxFlapIas!=null&&(ias<profile.MaxFlapIas-15||Number("aircraft.flaps") is<=5),"襟翼展开时超过设定速度",1);
        bool exceeded=(profile.MaxIas is double vmax&&ias is double speed&&speed>vmax)||(profile.MaxMach is double mmax&&mach is double m&&m>mmax);
        bool? over=exceeded?true:profile.MaxIas==null&&profile.MaxMach==null||profile.MaxIas!=null&&ias==null||profile.MaxMach!=null&&mach==null?null:false;
        // A missing configured lane cannot assert recovery for that lane.
        bool speedClear=(profile.MaxIas==null||ias!=null&&ias<profile.MaxIas-20)&&(profile.MaxMach==null||mach!=null&&mach<profile.MaxMach-.03);
        RuleCheck("overspeed","flight.overspeed",over,speedClear,"超过用户设置的 IAS／Mach 提醒线");
        bool? low=profile.MinIas is double minimum&&ias is double value&&air?value<minimum:null;
        RuleCheck("low_speed","flight.low_speed",low,ias!=null&&profile.MinIas!=null&&ias>profile.MinIas+15,"空中 IAS 低于用户提醒线；并非已确认失速",2);
        RuleCheck("high_aoa","flight.high_aoa",profile.MaxAoa!=null&&aoa!=null&&air?Math.Abs(aoa.Value)>profile.MaxAoa:null,aoa!=null&&profile.MaxAoa!=null&&Math.Abs(aoa.Value)<profile.MaxAoa-2,"迎角幅度超过用户提醒线；并非已确认失速",1);
        bool? stall=profile.MinIas!=null&&profile.MaxAoa!=null&&ias!=null&&aoa!=null&&air?ias<profile.MinIas&&Math.Abs(aoa.Value)>profile.MaxAoa:null;
        RuleCheck("stall_risk","flight.stall_risk",stall,ias!=null&&aoa!=null&&profile.MinIas!=null&&profile.MaxAoa!=null&&(ias>profile.MinIas+15||Math.Abs(aoa.Value)<profile.MaxAoa-2),"低速与大迎角同时满足用户阈值，仅估计失速风险",2);
        RuleCheck("high_g","flight.high_g",g!=null&&(profile.HighG!=null||profile.NegativeG!=null)?(profile.HighG!=null&&g>profile.HighG)||(profile.NegativeG!=null&&g<profile.NegativeG):null,g!=null&&(profile.HighG==null||g<profile.HighG-.5)&&(profile.NegativeG==null||g>profile.NegativeG+.5),"超过设定正／负过载提醒线",.5);
        double? oil=Number("engine.max_oil_temperature"),water=Number("engine.max_water_temperature");
        RuleCheck("oil_temp","engine.oil_high",profile.MaxOilC!=null&&oil!=null?oil>profile.MaxOilC:null,oil!=null&&profile.MaxOilC!=null&&oil<profile.MaxOilC-5,"已返回发动机中的最高 oil temp 超过所设 °C 阈值",2);
        RuleCheck("water_temp","engine.water_high",profile.MaxWaterC!=null&&water!=null?water>profile.MaxWaterC:null,water!=null&&profile.MaxWaterC!=null&&water<profile.MaxWaterC-5,"已返回发动机中的最高 water temp 超过所设 °C 阈值；不推断发动机类型",2);
        DateTimeOffset sampleTime=b.Get("flight.ias")?.Updated??b.Time;
        bool intentional=b.Text("flight.phase") is "Approach" or "Landing"||Number("aircraft.airbrake") is>=10;
        if(live&&ias!=null&&air&&!intentional&&lastSample!=sampleTime)
        {
            if(lastSample is{} old&&(sampleTime-old).TotalSeconds is<=0 or>1.5)speeds.Clear();
            speeds.Enqueue((sampleTime,ias.Value));lastSample=sampleTime;
            while(speeds.Count>1&&sampleTime-speeds.Peek().Time>TimeSpan.FromSeconds(profile.SpeedDropWindow+.5))speeds.Dequeue();
            while(speeds.Count>160)speeds.Dequeue();
        }
        if(!air||intentional){speeds.Clear();lastSample=null;}
        var start=speeds.Count>0?speeds.Peek():default;double elapsed=(sampleTime-start.Time).TotalSeconds;
        double? drop=profile.SpeedDrop&&!intentional&&ias!=null&&start.Ias>=150&&elapsed>=profile.SpeedDropWindow-.5&&elapsed<=profile.SpeedDropWindow+.5?(start.Ias-ias.Value)/elapsed:null;
        RuleCheck("speed_drop","flight.speed_drop",drop!=null?drop>=profile.SpeedDropRate&&start.Ias-ias>=profile.SpeedDropLoss:null,drop!=null&&drop<profile.SpeedDropRate*.5,$"约 {profile.SpeedDropWindow:0.#}s 内 ≥{profile.SpeedDropRate:0.#} km/h/s 且累计 ≥{profile.SpeedDropLoss:0.#} km/h，再确认 1s；进近／着陆或减速板 ≥10% 时抑制",1);
        if(live&&mach is double current&&current is>=0 and<=10)
        {
            var passed=new List<int>();
            for(int step=MachCallouts.MinimumStep;step<=MachCallouts.MaximumStep;step++)
            {
                double threshold=step/10d;if(!machGates.TryGetValue(step,out var gate))machGates[step]=gate=new();
                if(current<threshold-.03)gate.Armed=true;
                if(gate.RepeatAt==0&&lastMach is double before&&before<threshold&&current>=threshold)gate.Armed=true;
                if(gate.Armed&&current>=threshold){gate.Since??=now;if(now-gate.Since>=.5){if(now>=gate.RepeatAt){passed.Add(step);gate.RepeatAt=now+60;}gate.Armed=false;gate.Since=null;}}
                else gate.Since=null;
            }
            if(passed.Count>0){int step=passed.Max();events.Add(new("mach_callout",MachCallouts.PhraseId(step),true,"持续穿越 Mach "+(step/10d).ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)));}
            lastMach=current;
        }
        else{lastMach=null;machGates.Clear();}
        states.Add(new("missile",null,"当前 8111／RWR 数据没有经验证的导弹来袭分类"));states.Add(new("touchdown_quality",null,"缺少经验证的接地瞬间／接地载荷，不能评价平稳或重着陆"));
        if(states.Any(s=>s.Id=="stall_risk"&&s.Active==true))events.RemoveAll(e=>e.Active&&e.Id is "low_speed" or "high_aoa");
        return new(events.ToArray(),states.ToArray());
    }
}
