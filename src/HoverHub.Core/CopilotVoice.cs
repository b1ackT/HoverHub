using System.Globalization;
using System.Text;

namespace HoverHub.Core;

public enum AssistanceState { Normal,RTB,Landing }
public enum RadioState { Active,Silent }
public sealed record CopilotInteraction(AssistanceState Assistance,RadioState Radio,long Revision,string Reason)
{public DateTimeOffset AssistanceEntered{get;init;}=DateTimeOffset.UtcNow;public DateTimeOffset RadioEntered{get;init;}=DateTimeOffset.UtcNow;}
public sealed class CopilotInteractionState
{
    private readonly object gate=new();
    private CopilotInteraction state=new(AssistanceState.Normal,RadioState.Active,0,"初始状态");
    public CopilotInteraction Current {get{lock(gate)return state;}}
    public CopilotInteraction Change(AssistanceState? assistance=null,RadioState? radio=null,string reason="用户请求")
    {lock(gate){var a=assistance??state.Assistance;var r=radio??state.Radio;if(a!=state.Assistance||r!=state.Radio)state=new(a,r,state.Revision+1,reason){AssistanceEntered=a==state.Assistance?state.AssistanceEntered:DateTimeOffset.UtcNow,RadioEntered=r==state.Radio?state.RadioEntered:DateTimeOffset.UtcNow};return state;}}
}
public enum VoiceCommand { Unknown,Nearby,Status,Fuel,Engine,Airspeed,Altitude,Heading,Position,Warning,Airfield,FlightTime,Kills,Sortie,RTB,Landing,CancelNavigation,Silence,Resume,Repeat,LandingChecklist,PreflightChecklist,ApproachBriefing,Debrief,Winchester,KillerStats,ToggleAutoStats,GroundCrew,GroundReady,GroundRepair }
public sealed record VoiceCommandMatch(VoiceCommand Command,bool Accepted,string Reason);
public static class LocalVoiceCommandRouter
{
    private static string Normalize(string text)=>new(text.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
    public static readonly IReadOnlyDictionary<VoiceCommand,string[]> Aliases=new Dictionary<VoiceCommand,string[]>
    {
        [VoiceCommand.GroundCrew]=["crew check","乘员检查","乘员数量"],[VoiceCommand.GroundReady]=["ready rack check","待发弹检查","待发弹药"],[VoiceCommand.GroundRepair]=["repair check","维修情况","维修检查"],
        [VoiceCommand.Nearby]=["nearby report","附近有什么","周围有什么"], [VoiceCommand.Status]=["status report","状态报告","综合状态","报告状态"], [VoiceCommand.Fuel]=["fuel check","检查燃油","燃油检查","燃油多少"],
        [VoiceCommand.Engine]=["engine check","检查发动机","发动机检查"], [VoiceCommand.Airspeed]=["airspeed check","空速检查","报告空速"],
        [VoiceCommand.Altitude]=["altitude check","高度检查","报告高度"], [VoiceCommand.Heading]=["heading check","航向检查","报告航向"],
        [VoiceCommand.Position]=["position report","位置报告","报告位置"], [VoiceCommand.Warning]=["warning check","异常检查","检查告警"],
        [VoiceCommand.Airfield]=["airfield check","机场检查","机场信息"], [VoiceCommand.FlightTime]=["flight time","飞行时间"],
        [VoiceCommand.Kills]=["kill count","击杀数","战果统计"], [VoiceCommand.Sortie]=["sortie report","出击报告"],
        [VoiceCommand.KillerStats]=["killer stats","查击杀者战绩","查询击杀者"], [VoiceCommand.ToggleAutoStats]=["toggle auto lookup","切换自动查询","自动查询开关"],
        [VoiceCommand.Winchester]=["winchester","温切斯特","弹药耗尽返航"],
        [VoiceCommand.RTB]=["rtb","return to base","返航","开启返航"], [VoiceCommand.Landing]=["landing","降落","开启降落辅助"],
        [VoiceCommand.CancelNavigation]=["cancel navigation","取消导航","退出导航"], [VoiceCommand.Silence]=["radio silence","无线电静默","保持静默"],
        [VoiceCommand.Resume]=["resume radio","恢复通信","恢复无线电"], [VoiceCommand.Repeat]=["say again","再说一遍","重复播报"],
        [VoiceCommand.LandingChecklist]=["landing checklist","降落检查单"], [VoiceCommand.PreflightChecklist]=["preflight checklist","起飞前检查单"],
        [VoiceCommand.ApproachBriefing]=["approach briefing","进近简报","进近信息"], [VoiceCommand.Debrief]=["debrief","飞行复盘"]
    };
    public static VoiceCommandMatch Match(string text,double confidence,bool typed=false)
    {
        if(text.Length>160||!double.IsFinite(confidence))return new(VoiceCommand.Unknown,false,"无效输入");
        string normalized=Normalize(text);var command=Aliases.FirstOrDefault(p=>p.Value.Any(a=>Normalize(a)==normalized)).Key;
        if(command==VoiceCommand.Unknown)return new(command,false,"未匹配本地固定指令；未发送云端");
        bool mutation=command is VoiceCommand.ToggleAutoStats or VoiceCommand.Winchester or VoiceCommand.RTB or VoiceCommand.Landing or VoiceCommand.CancelNavigation or VoiceCommand.Silence or VoiceCommand.Resume;
        if(!typed && confidence<(mutation?.85:.65))return new(command,false,"识别置信度不足，请重试或使用文本指令");
        return new(command,true,"");
    }
}

public sealed record VoicePhrase(string Id,string Category,int Priority,double CooldownSeconds,bool Interruptible,string[] English,string[] Chinese)
{
    public bool Available {get;init;}=true;
    public string UnavailableReason {get;init;}="";
    public string[] RequiredFacts {get;init;}=[];
}
public sealed class CopilotVoiceBank
{
    private readonly Dictionary<string,string> recent=[];
    public static IReadOnlyList<VoicePhrase> Phrases {get;}=new VoicePhrase[]
    {
        new("session.ready","state",30,60,true,["Standing by."],["待命。"]),
        new("fuel.low","warning",80,180,true,["Fuel low.","Check fuel."],["油量偏低。","注意油量。"]),
        new("fuel.critical","critical",100,60,false,["Fuel critical."],["油量告急。"]),
        new("warning.recovered","state",30,60,true,["Fuel alert cleared."],["油量提醒解除。"]),
        new("navigation.rtb","navigation",70,0,true,["Roger. Returning to base."],["收到，返航辅助。"]),
        new("navigation.landing","navigation",70,0,true,["Landing assist. Standing by."],["降落辅助，待命。"]),
        new("navigation.cancel","navigation",70,0,true,["Navigation cancelled."],["导航已取消。"]),
        new("telemetry.lost","warning",80,10,true,["Telemetry lost."],["遥测中断。"]),
        new("telemetry.restored","state",30,10,true,["Telemetry restored."],["遥测恢复。"]),
        new("data.insufficient","query",70,0,true,["Unable to confirm."],["无法确认。"]),
        new("radio.silent","query",70,0,true,["Roger. Radio silence."],["收到，无线电静默。"]),
        new("radio.active","query",70,0,true,["Back on comms."],["通信恢复。"]),
        new("flight.climb","personality",10,120,true,["We're climbing. I'll keep an eye on the instruments."],["我们正在爬升，我会留意仪表。"]),
        new("flight.cruise","personality",10,180,true,["We're in steady flight. I'll stay on the instruments."],["目前处于平稳飞行阶段，我会继续留意仪表。"]),
        new("combat.confirmed","event",40,0,true,["Splash one!","Target down!","Good hit! Splash!"],["漂亮！击毁！","目标拿下！","命中！击毁确认！"]),
        new("sortie.ready","state",30,60,true,["Ready when you are, Captain."],["准备好了，机长。"]){Available=false,UnavailableReason="缺少可靠的本次出击开始确认"},
        new("flight.airborne","state",30,60,true,["And we're airborne. Looking good."],["升空了，状态不错。"]){Available=false,UnavailableReason="尚未验证接地到离地事件"},
        new("flight.quiet","personality",10,180,true,["Quiet up here, isn't it?"],["上面还挺安静的，不是吗？"]){Available=false,UnavailableReason="没有经确认的空域情境"},
        new("flight.mach1","state",30,60,true,["Mach one."],["马赫数一。"]),
        new("flight.mach1_1","state",30,60,true,["Mach one point one."],["马赫数一点一。"]),
        new("flight.mach1_2","state",30,60,true,["Mach one point two."],["马赫数一点二。"]),
        new("flight.mach1_3","state",30,60,true,["Mach one point three."],["马赫数一点三。"]),
        new("flight.long_climb","personality",30,180,true,["We've been climbing for a while. I'll keep an eye on our energy and fuel."],["我们已经持续爬升一段时间了，我会留意能量和燃油。"]),
        new("flight.long_descent","personality",30,180,true,["We've been descending for a while. Keep an eye on our airspeed and altitude."],["我们已经持续下降一段时间了，留意空速和高度。"]),
        new("flight.steady_cruise","personality",10,300,true,["We've settled into steady flight. I'm here if you need a report.","A quiet cockpit. Let's keep it that way.","You fly. I'll keep the numbers in line."],["我们已经稳定飞行一段时间了，需要时可以叫我汇报。","座舱终于安静了一会儿。希望能多保持一阵。","你负责飞，我负责盯住这些数字。"]),
        new("combat.engaging","event",60,60,true,["Engaging. Stay sharp.","Let's hunt some wild dogs."],["进入交战情境，保持警觉。","来猎几条野狗吧。"]){RequiredFacts=["combat.engaging"]},
        new("combat.going_cold","event",60,20,true,["Going cold.","Evading.","Turning."],["转冷。","规避。","转向脱离。"]){RequiredFacts=["combat.battlefield_available"]},
        new("combat.going_hot","event",60,20,true,["Going hot.","Engaging.","Pushing.","Let's get them."],["转热。","接敌。","向前压进。","拿下他们。"]){RequiredFacts=["combat.battlefield_available"]},
        new("nav.winchester","navigation",70,0,true,["Winchester. RTB."],["温切斯特，返航。"]),
        new("approach.gear","warning",80,20,true,["Check gear."],["检查起落架。"]),
        new("approach.speed","warning",80,15,true,["Approach speed high."],["进近速度偏高。"]),
        new("approach.sink","warning",90,15,true,["Sink rate!"],["下降率过高！"]),
        new("approach.go_around","warning",90,45,true,["Go around!"],["复飞！"]),
        new("stats.lookup","query",70,0,true,["Checking player records."],["正在查询玩家战绩。"]),
        new("stats.auto_on","query",70,0,true,["Automatic lookup on."],["自动查询已开启。"]),
        new("stats.auto_off","query",70,0,true,["Automatic lookup off."],["自动查询已关闭。"]),
        new("engine.abnormal","warning",80,30,true,["Something's off with the engine readings."],["发动机读数有些不对劲。"]){Available=false,UnavailableReason="缺少已验证机型限制值"},
        new("flight.speed_drop","warning",80,30,true,["Losing speed. Check energy."],["掉速过快，注意能量。"]),
        new("flight.high_g","warning",80,30,true,["Over G!"],["过载！"]),
        new("flight.overspeed","warning",80,30,true,["Overspeed."],["速度超限。"]),
        new("flight.low_speed","warning",80,30,true,["Low airspeed."],["空速过低。"]),
        new("flight.high_aoa","warning",80,30,true,["High angle of attack."],["迎角过大。"]),
        new("flight.stall_risk","warning",90,30,true,["Stall risk. Check energy."],["失速风险，注意能量。"]),
        new("engine.oil_high","warning",80,30,true,["Oil temp high."],["油温偏高。"]),
        new("engine.water_high","warning",80,30,true,["Water temp high."],["温度读数偏高。"]),
        new("warning.threshold_clear","state",30,30,true,["Alert cleared."],["提醒解除。"]),
        new("flight.low_altitude","warning",90,30,true,["Altitude low."],["海拔低于提醒线。"]),
        new("flight.sink_rate","warning",90,30,true,["Sink rate."],["下降率过大。"]),
        new("flight.gear_speed","warning",80,30,true,["Gear overspeed."],["起落架速度超限。"]),
        new("flight.flap_speed","warning",80,30,true,["Flap overspeed."],["襟翼速度超限。"]),
        new("recovery.low_altitude","state",30,30,true,["Altitude recovered."],["海拔已回升。"]),
        new("recovery.sink_rate","state",30,30,true,["Descent easing."],["下降率已缓和。"]),
        new("recovery.gear_speed","state",30,30,true,["Gear speed clear."],["起落架速度提醒解除。"]),
        new("recovery.flap_speed","state",30,30,true,["Flap speed clear."],["襟翼速度提醒解除。"]),
        new("map.airfield_near","navigation",30,90,true,["Airfield nearby."],["附近有机场。"]),
        new("map.airfield_passing","navigation",30,90,true,["Passing airfield."],["正在经过机场。"]),
        new("map.spawn_near","navigation",30,90,true,["Spawn point nearby."],["附近有重生点。"]),
        new("map.spawn_passing","navigation",30,90,true,["Passing spawn point."],["正在经过重生点。"]),
        new("map.objective_near","navigation",30,90,true,["Objective nearby."],["附近有地图目标点。"]),
        new("map.objective_passing","navigation",30,90,true,["Passing objective."],["正在经过地图目标点。"]),
        new("recovery.overspeed","state",30,30,true,["Speed back within limits."],["速度回到提醒线内。"]),
        new("recovery.low_speed","state",30,30,true,["Airspeed recovered."],["空速已回升。"]),
        new("recovery.high_aoa","state",30,30,true,["Angle of attack recovered."],["迎角已回落。"]),
        new("recovery.high_g","state",30,30,true,["G-load normalized."],["过载已回落。"]),
        new("recovery.oil_temp","state",30,30,true,["Oil temperature recovered."],["油温已回落。"]),
        new("recovery.water_temp","state",30,30,true,["Water temperature recovered."],["温度读数已回落。"]),
        new("recovery.speed_drop","state",30,30,true,["Speed loss easing."],["掉速已缓和。"]),
        new("recovery.stall_risk","state",30,30,true,["Stall risk reduced."],["失速风险减弱。"]),
        new("flight.descent","state",30,90,true,["Descending."],["正在下降。"]),
        new("flight.approach_state","navigation",60,90,true,["On approach. Check runway."],["接近进近航线，核对跑道。"]),
        new("flight.recovered","state",30,30,true,["That's better."],["好多了。"]){Available=false,UnavailableReason="请使用已确认的 warning.recovered 事件"},
        new("nav.rtb","navigation",70,0,true,["RTB. Heading home."],["返航，回家。"]),
        new("nav.airfield_found","navigation",60,30,true,["I've got our airfield."],["找到我们的机场了。"]){Available=false,UnavailableReason="机场归属未确认"},
        new("nav.approach","navigation",60,30,true,["Looking good so far."],["目前进近状态不错。"]){Available=false,UnavailableReason="尚无完整机型进近合格判据"},
        new("gear.reminder","navigation",60,30,true,["Don't forget the gear."],["别忘了起落架。"]){Available=false,UnavailableReason="需接入可靠的进近构型检查"},
        new("gear.down","state",30,30,true,["Gear's down. Good."],["起落架已放下，很好。"]){Available=false,UnavailableReason="当前版本仅在主动检查单中报告原始百分比"},
        new("landing.touchdown","state",30,60,true,["And we're down."],["好，落地了。"]){Available=false,UnavailableReason="接地尚未可靠确认"},
        new("landing.smooth","personality",10,60,true,["Smooth. I'll give you that one."],["挺稳的，这次算你厉害。"]){Available=false,UnavailableReason="接地质量尚未验证"},
        new("landing.hard","personality",10,60,true,["Well, the runway certainly felt that."],["嗯，跑道肯定感受到我们的热情了。"]){Available=false,UnavailableReason="接地质量尚未验证"},
        new("landing.parked","state",30,60,true,["Welcome home, Captain."],["欢迎回家，机长。"]){Available=false,UnavailableReason="机场归属和停妥尚未确认"},
        new("combat.double","event",40,0,true,["That's two!","Two down. Nice work."],["两个拿下！","双杀，漂亮。"]),
        new("combat.triple","event",40,0,true,["Three in a row!","Someone is having a lucky day.","Three down. Keep it rolling."],["三个连着拿下！","某人今天运气不错啊。","三个，继续这个手感。"]),
        new("combat.fury","event",40,0,true,["Four down. Save some for the rest of us.","Four. Now we're getting somewhere."],["四个，给队友也留几个吧。","四个，开始有意思了。"]),
        new("combat.multi","event",40,0,true,["Now we're just showing off.","They're going to remember this sortie."],["这下有点炫技了。","他们会记住这次出击的。"]),
        new("combat.streak5","event",40,0,true,["Five in a row. Leave a few for the team.","Five. We're making a habit of this."],["五连杀，给队友留几个。","五个，这都快成习惯了。"]),
        new("combat.streak10","event",40,0,true,["Ten down. Someone check the scoreboard.","Ten. That'll leave a mark."],["十个，谁看一眼记分板。","十个，这次有得记了。"]),
        new("combat.five","event",40,5,true,["Five confirmed. What a day."],["五个确认，今天状态真不错。"]){Available=false,UnavailableReason="尚未绑定独立计数条件"},
        new("sortie.lost","event",40,30,true,["Damn. We were doing well."],["啧，刚才明明打得不错。"]){Available=false,UnavailableReason="没有可靠的本人出击结束事件"},
        new("sortie.restart","state",30,30,true,["Fresh start. Let's try that again."],["重新开始，再来一次。"]){Available=false,UnavailableReason="没有可靠的本人出击开始事件"},
        new("data.unknown","query",70,0,true,["I can't confirm that yet."],["这个暂时还无法确认。"]),
        new("sortie.end","state",30,30,true,["I'll take care of the debrief."],["飞行复盘交给我。"]){Available=false,UnavailableReason="没有可靠的本人出击结束事件"}
    }.Concat(MachCallouts.Phrases().Where(p=>p.Id is not("flight.mach1" or "flight.mach1_1" or "flight.mach1_2" or "flight.mach1_3"))).ToArray();
    public CopilotCue? Create(string id,string locale,DateTimeOffset now,bool request=false)
    {
        var p=Phrases.FirstOrDefault(x=>x.Id==id);if(p==null||!p.Available)return null;
        var choices=locale=="en-US"?p.English:p.Chinese;string text;
        lock(recent){var available=choices.Where(x=>x!=recent.GetValueOrDefault(id)).ToArray();text=(available.Length>0?available:choices)[Random.Shared.Next(available.Length>0?available.Length:choices.Length)];recent[id]=text;}
        return new(Guid.NewGuid().ToString("N"),"phrase:"+id,text,request?70:p.Priority,now.AddSeconds(12))
        {Locale=locale,PlayerRequest=request,Critical=p.Category=="critical",Interruptible=p.Interruptible,CooldownSeconds=request?0:p.CooldownSeconds,DedupKey=id,MaySpeakInGame=p.Priority>=30,RequiresTelemetry=id.StartsWith("approach.")||id.StartsWith("fuel.")||id.StartsWith("flight.")||id.StartsWith("combat."),RequiresMap=id.StartsWith("approach.")||id is "combat.going_hot" or "combat.going_cold",PhraseId=id,Contextual=p.Category=="personality"||id is "flight.climb" or "flight.cruise" or "flight.descent"};
    }
}

public static class LocalCopilotReport
{
    public static string Build(VoiceCommand command,BoardSnapshot? board,bool english=false)
    {
        if(board==null)return english?"I don't have a telemetry snapshot yet.":"还没有可用的遥测快照。";
        string Unknown()=>english?"unavailable":"未知";
        string Field(string key)
        {var v=board.Get(key);return v is{Validity:BoardValidity.Valid,Value:not null}?v.Value is double n?n.ToString("0.#",CultureInfo.InvariantCulture)+" "+v.Definition.Unit:v.Value.ToString()!:Unknown();}
        bool live=board.Bool("telemetry.valid") && DateTimeOffset.UtcNow-board.Time<TimeSpan.FromSeconds(2);
        bool ground=board.Bool("ground.valid")&&DateTimeOffset.UtcNow>=board.Time&&DateTimeOffset.UtcNow-board.Time<TimeSpan.FromSeconds(2);
        string GroundNumber(string key)=>board.Get(key) is{Validity:BoardValidity.Valid,Value:double n}?n.ToString("0.#",CultureInfo.InvariantCulture):Unknown();
        if(ground&&command==VoiceCommand.GroundCrew)return english?$"Crew {GroundNumber("ground.crew")} of {GroundNumber("ground.total_crew")}.":$"乘员剩余 {Field("ground.crew")}，编制 {Field("ground.total_crew")}。";
        if(ground&&command==VoiceCommand.GroundReady)return english?$"Ready rack {GroundNumber("ground.ready_ammo")} rounds.":$"待发弹 {Field("ground.ready_ammo")}。";
        if(ground&&command==VoiceCommand.GroundRepair)return board.Get("ground.repair_seconds") is{Validity:BoardValidity.Valid,Value:double seconds}?english?$"Repairing. {Math.Ceiling(seconds):0} seconds remaining.":$"维修剩余 {Math.Ceiling(seconds):0} 秒。":english?"No repair countdown is available.":"当前没有返回维修倒计时。";
        if(ground&&command==VoiceCommand.Nearby)return Field("map.nearby_summary");
        if(ground&&command is VoiceCommand.Status or VoiceCommand.Warning)
            return english?$"Crew {GroundNumber("ground.crew")} of {GroundNumber("ground.total_crew")}. Ready rack {GroundNumber("ground.ready_ammo")} rounds. Repair time {GroundNumber("ground.repair_seconds")} seconds.":$"乘员 {Field("ground.crew")}／{Field("ground.total_crew")}；待发弹 {Field("ground.ready_ammo")}；维修剩余 {Field("ground.repair_seconds")}。";
        if(!live && command is not(VoiceCommand.FlightTime or VoiceCommand.Kills or VoiceCommand.Sortie or VoiceCommand.Debrief))return english?"Live instruments are unavailable. I won't read old data as current.":"实时仪表不可用，不会将过期读数作为当前数据播报。";
        string Pair(string zh,string en,string key)=>(english?en:zh)+Field(key);
        return command switch
        {
            VoiceCommand.Nearby=>Field("map.nearby_summary"),
            VoiceCommand.Status=>string.Join("；",Pair("高度 ","Altitude ","flight.altitude"),Pair("指示空速 ","Indicated airspeed ","flight.ias"),Pair("航向 ","Heading ","flight.heading"),Pair("推测阶段 ","Estimated phase ","flight.phase")),
            VoiceCommand.Fuel=>Pair("燃油质量 ","Fuel mass ","aircraft.fuel")+"；"+Pair("相对初始报告比例 ","Fraction of initially reported fuel ","aircraft.fuel_percent")+"；"+Pair("估计续航 ","Estimated endurance ","fuel.endurance_minutes"),
            VoiceCommand.Engine=>Pair("一号发动机转速 ","Engine one RPM ","engine.rpm")+"；"+Pair("油温 ","Oil temperature ","engine.oil_temperature")+"；"+Pair("水温 ","Water temperature ","engine.water_temperature"),
            VoiceCommand.Airspeed=>Pair("指示空速 ","Indicated airspeed ","flight.ias")+"；"+Pair("真空速 ","True airspeed ","flight.tas"),
            VoiceCommand.Altitude=>Pair("海拔高度 ","Altitude ","flight.altitude"), VoiceCommand.Heading=>Pair("航向 ","Heading ","flight.heading"),
            VoiceCommand.Position=>Pair("地图 X ","Map X ","map.x")+"；"+Pair("地图 Y ","Map Y ","map.y"),
            VoiceCommand.Warning=>(board.Get("aircraft.fuel_percent") is{Validity:BoardValidity.Valid,Value:double fuel}&&board.Get("copilot.fuel_low_percent") is{Value:double low}&&fuel<low?(english?"Fuel is below the configured warning threshold. ":"燃油低于设定的提醒阈值。"):(english?"No configured fuel warning is active. ":"当前未触发已配置的燃油提醒。"))+Field("warnings.summary")+(english?" Unconfigured limits, missile classification and touchdown quality remain unverified.":"。未配置的机型限制、导弹分类和接地质量仍无法确认。"),
            VoiceCommand.Airfield or VoiceCommand.ApproachBriefing=>board.Bool("navigation.available")?Pair("目标入口距离 ","Target threshold distance ","airport.distance")+"；"+Pair("跑道航向偏差 ","Runway heading error ","airport.heading_error")+(english?". Airfield ownership is unverified. Unknown elevation means no vertical guidance.":"。机场归属未验证；未知标高时不提供垂直引导。"):(english?"No verified navigation geometry is available.":"目前无可用导航几何数据。"),
            VoiceCommand.FlightTime=>Pair("有效飞行遥测累计 ","Accumulated valid flight telemetry ","recorder.flight_seconds"),
            VoiceCommand.Kills=>Pair("本次连接确认战果 ","Confirmed kills since connection ","combat.confirmed_kills"),
            VoiceCommand.Sortie or VoiceCommand.Debrief=>(english?"Local report: ":"本地记录报告：")+Pair("有效飞行遥测时间 ","Valid flight telemetry time ","recorder.flight_seconds")+"；"+Pair("本次连接确认战果 ","Confirmed kills since connection ","combat.confirmed_kills")+"；"+Pair("记录高度范围 ","Recorded altitude range ","recorder.altitude_min")+"–"+Field("recorder.altitude_max")+"；"+Pair("记录 IAS 范围 ","Recorded IAS range ","recorder.ias_min")+"–"+Field("recorder.ias_max")+"；"+Pair("连续有效片段燃油消耗 ","Fuel used across continuous valid segments ","recorder.fuel_used")+(english?". Sortie boundary and touchdown quality are not confirmed.":"。出击边界与接地质量尚未确认，不编造相关统计。"),
            VoiceCommand.LandingChecklist=>(english?"Landing information checklist. ":"降落信息检查单。")+Pair("起落架 ","Gear ","aircraft.gear")+"；"+Pair("襟翼 ","Flaps ","aircraft.flaps")+"；"+Pair("指示空速 ","Indicated airspeed ","flight.ias")+(english?". Verify the correct limits for your aircraft.":"。请自行核对当前机型的限制值。"),
            VoiceCommand.PreflightChecklist=>(english?"Preflight information checklist. ":"起飞前信息检查单。")+Pair("燃油 ","Fuel ","aircraft.fuel")+"；"+Pair("襟翼 ","Flaps ","aircraft.flaps")+(english?". Aircraft-specific limits are not configured.":"。尚未配置当前机型的专属限制值。"),
            _=>english?"I can't confirm that from here.":"目前的数据不足以确认。"
        };
    }
}
public sealed record CopilotEvent(long Sequence,string Name,DateTimeOffset Time,DateTimeOffset Expires,string Detail="");
public sealed class CopilotEventJournal
{
    private readonly object gate=new();private long sequence;private readonly Queue<CopilotEvent> events=[];
    public void Publish(string name,DateTimeOffset now,string detail=""){lock(gate){events.Enqueue(new(++sequence,name,now,now.AddSeconds(5),detail));while(events.Count>128)events.Dequeue();}}
    public CopilotEvent[] Snapshot(DateTimeOffset now){lock(gate){while(events.TryPeek(out var e)&&e.Expires<=now)events.Dequeue();return events.ToArray();}}
    public void Clear(){lock(gate)events.Clear();}
}
