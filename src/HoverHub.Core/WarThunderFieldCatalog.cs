using System.Globalization;
using System.Text.RegularExpressions;

namespace HoverHub.Core;

public sealed record WarThunderFieldMeaning(string Label,string Unit,string Explanation,string Confidence,string Kind="raw",bool Known=true)
{
    public string Tooltip(string endpoint,string key,string? raw=null)=>$"{Label}\n英文：{endpoint}/{key}"+(raw==null?"":"\n原值："+raw)+
        (Unit.Length==0?"":"\n单位："+Unit)+$"\n{Explanation}\n依据：{Confidence}";
}

// Interpretations are presentation-only. Never mutate telemetry, infer missing values,
// turn status codes into crew health, or apply unverified unit conversions.
public static class WarThunderFieldCatalog
{
    private const string Named="字段名称／接口文档对照";
    private const string Guessed="推测；状态枚举尚未逐项实机校准";
    private static WarThunderFieldMeaning M(string label,string unit,string explanation,string kind="raw",bool inferred=false)=>new(label,unit,explanation,inferred?Guessed:Named,kind);
    private static readonly IReadOnlyDictionary<string,WarThunderFieldMeaning> Indicators=new Dictionary<string,WarThunderFieldMeaning>(StringComparer.OrdinalIgnoreCase)
    {
        ["valid"]=M("数据有效性","","true 表示当前仪表数据可用；false 不能当成所有指标为零。","valid"),
        ["army"]=M("载具类别","","tank：地面载具；air：飞机；ship：舰船。","army"),
        ["type"]=M("载具内部型号","","游戏内部资源路径，不是玩家昵称或载具战斗评分。"),
        ["repair_time"]=new("维修剩余时间","秒","本机实际维修期间观测到约 11.5→4.3，约 7 秒内递减约 7 秒；维修结束后字段消失。仅显示游戏实际返回值，不延续缺失后的旧倒计时。","本机实测：2026-11-06，ussr_t_72b3_arena_m 维修样本","repair-seconds"),
        ["is_repairing"]=new("维修状态","","本次维修期间为 1；维修结束后字段消失，未观测到返回 0 的样本。缺失并不通用于所有载具的明确未维修状态。","本机实测：2026-11-06 维修过程","repair-flag"),
        ["rpm"]=M("发动机转速","转/分","每分钟转数；700 表示每分钟约转 700 圈。","unit"),
        ["speed"]=M("速度仪表原值","","速度相关仪表读数；当前量纲未校准，不直接标成 km/h 或 m/s。"),
        ["stabilizer"]=M("火炮稳定器状态","","1 通常表示启用、0 通常表示关闭；其他值保留状态码。","switch",true),
        ["gear"]=M("当前档位编码","","不能直接把编码 4 当成前进四挡。与 gear_neutral 相等时可推测为空挡；偏移与真实档位的关系需逐载具核对。","gear",true),
        ["gear_neutral"]=M("空挡基准编码","","疑似用于解释 gear 的基准值；基准与档位关系需按载具核对，不是可用空挡数量或车速。",inferred:true),
        ["has_speed_warning"]=M("速度告警标志","","0 通常表示无告警，1 表示存在告警；不是速度数值。","warning",true),
        ["driving_direction_mode"]=M("驾驶方向模式","","驾驶方向控制的枚举值；0/1 与前进、倒车或自动模式的对应尚未验证。","code",true),
        ["cruise_control"]=M("巡航控制状态／级别","","可能是巡航档位或状态编码；不能把数值直接当成目标速度。","code",true),
        ["lws"]=M("激光告警系统状态","","LWS 通常为 Laser Warning System。曾观测 -1 为不可用；其他值可能是状态或枚举，不能由此推出告警方位或距离。","unavailable-code",true),
        ["ircm"]=M("红外对抗系统状态","","IRCM 通常为 Infrared Countermeasures。-1 曾表示不可用；0/1 疑似关闭/启用，不能当成热诱弹剩余数量。","optional-switch",true),
        ["roll_indicators_is_available"]=M("横滚指示是否可用","","表示此类仪表是否可用，不是横滚角；0/1 常对应不可用/可用。","availability",true),
        ["first_stage_ammo"]=M("待发弹药数量","发","首级／待发弹药架中的弹药数量，不代表整车总备弹。","unit"),
        ["crew_total"]=M("编制乘员数量","人","当前载具返回的总乘员数。","unit"),
        ["crew_current"]=M("现存乘员数量","人","当前存活／可用乘员数；与 crew_total 对比，不是乘员技能等级。","unit"),
        ["crew_distance"]=M("乘员相关参数（待核对）","","名称可能涉及乘员距离、位置或就位状态，但量纲及编码含义未确认。1 不能直接解释成 1 米或 100% 健康。","raw",true),
        ["gunner_state"]=M("炮手状态码","","炮手状态枚举；不能未经核对就把 0 认定为死亡，或把 1 认定为满血。","code",true),
        ["driver_state"]=M("驾驶员状态码","","驾驶员状态枚举；具体编码未验证。","code",true),
        ["fuel"]=M("燃油仪表读数","","可能是仪表刻度，不能直接等同 state 的 Mfuel, kg。"),
        ["fuel_consume"]=M("燃油消耗仪表读数","","消耗相关仪表量；未确认每秒、每小时或质量/体积单位，不计算续航。"),
        ["manifold_pressure"]=M("进气歧管压力仪表","","发动机进气压力相关仪表值，单位需按当前接口字段核对。"),
        ["oil_pressure"]=M("滑油压力仪表","","滑油压力读数，未标单位时保留原值。"),
        ["oil_temperature"]=M("滑油温度仪表","","仪表读数；未明确单位时不直接添加摄氏度。"),
        ["water_temperature"]=M("冷却液温度仪表","","冷却液温度相关仪表读数。"),
        ["carb_temperature"]=M("化油器温度仪表","","化油器温度相关读数。"),
        ["compass"]=M("罗盘仪表读数","","航向相关仪表量；角度单位、正方向需校准，不能直接当成北向方位角。"),
        ["aviahorizon_pitch"]=M("姿态仪俯仰读数","","姿态仪俯仰量；仪表符号、比例可能不同于物理俯仰角。"),
        ["aviahorizon_roll"]=M("姿态仪横滚读数","","姿态仪横滚量；未校准前保留原值。"),
        ["altitude_hour"]=M("高度表指针（hour）","","高度表分位指针，不能把单根指针的值直接当成完整高度。"),
        ["altitude_min"]=M("高度表指针（min）","","高度表分位指针；完整物理高度优先使用 state 的 H, m。"),
        ["altitude_10k"]=M("高度表万位指针","","高度表高位刻度，不代表单独的海拔米数。")
    };
    private static readonly IReadOnlyDictionary<string,string> StateNames=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase)
    {
        ["H"]="高度",["TAS"]="真空速",["IAS"]="指示空速",["M"]="马赫数",["AoA"]="迎角",["AoS"]="侧滑角",["Ny"]="垂直过载",
        ["Vy"]="垂直速度",["Wx"]="X 轴角速度",["Wy"]="Y 轴角速度",["Wz"]="Z 轴角速度",
        ["Mfuel"]="剩余燃油质量",["Mfuel0"]="初始燃油质量",["aileron"]="副翼输入",["elevator"]="升降舵输入",["rudder"]="方向舵输入",
        ["flaps"]="襟翼位置",["gear"]="起落架位置",["airbrake"]="减速板位置",["throttle"]="油门",["RPM throttle"]="转速调节输入",
        ["mixture"]="混合比",["radiator"]="散热器开度",["compressor stage"]="增压器档位",["magneto"]="磁电机状态",["feathered"]="螺旋桨顺桨状态",
        ["power"]="输出功率",["RPM"]="发动机转速",["manifold pressure"]="进气歧管压力",["water temp"]="冷却液温度",["oil temp"]="滑油温度",
        ["pitch"]="螺旋桨桨距",["thrust"]="推力",["efficiency"]="效率"
    };
    public static WarThunderFieldMeaning Describe(string endpoint,string key)
    {
        if(key=="valid")return Indicators["valid"];
        if(endpoint=="indicator")
        {
            if(Indicators.TryGetValue(key,out var known))return known;
            var numbered=Regex.Match(key,@"^(.*?)(\d+)$",RegexOptions.CultureInvariant);
            if(numbered.Success && Indicators.TryGetValue(numbered.Groups[1].Value,out var family))
                return family with{Label=family.Label+" "+numbered.Groups[2].Value};
        }
        if(endpoint=="state")
        {
            var parts=key.Split(',',2,StringSplitOptions.TrimEntries);string name=parts[0],unit=parts.Length==2?parts[1]:name=="Ny"?"G":name=="M"?"马赫":"";
            var engine=Regex.Match(name,@"^(.*?)\s+([1-9]\d*)$",RegexOptions.CultureInvariant);
            string baseName=engine.Success?engine.Groups[1].Value:name;
            if(StateNames.TryGetValue(baseName,out var label))
                return M(label+(engine.Success?" · "+engine.Groups[2].Value+" 号发动机":""),unit,
                    "单位优先采用字段名自身的标注。百分比按原值显示，不再乘以 100；负的垂直速度、舵面输入或角度可能是有效值。"+(baseName.StartsWith('W')?"角速度的机体坐标轴方向需另行核对。":""),unit.Length>0?"unit":"raw");
        }
        if(endpoint=="map")return key switch
        {
            "grid_size"=>M("网格尺寸","","二维网格尺寸原值，不是目标距离；具体坐标单位需与底图校准。"),
            "grid_steps"=>M("网格步长","","网格间隔原值，不能直接当成每格米数。"),
            "grid_zero"=>M("网格原点","","二维参考原点，不是玩家坐标或海拔。"),
            "map_min"=>M("地图世界坐标下界","m","底图世界平面坐标范围的一端；与 map_max 一起换算归一化地图坐标，不包含完整地形高度。"),
            "map_max"=>M("地图世界坐标上界","m","底图世界平面坐标范围的另一端。"),
            "map_generation"=>M("地图批次编号","","变化表示地图批次更新；不是目标数量、击杀数或地图大小。"),
            "hud_type"=>M("地图 HUD 类型","","已观测 1 对应地面地图、0 对应空中地图；其他值保留编码。","hud-type"),
            _=>new(key,"","尚未建立可靠中文释义，保留字段和数值。","未知",Known:false)
        };
        return new(key,"","尚未建立可靠中文释义，保留字段和数值。","未知",Known:false);
    }
    public static string Format(string endpoint,string key,string raw,IReadOnlyDictionary<string,string>? values=null)
    {
        var info=Describe(endpoint,key);
        if(string.IsNullOrWhiteSpace(raw) || raw=="null")return "—";
        if(info.Kind=="valid")return raw is "true"?"有效（true）":raw is "false"?"无效（false）":raw;
        if(info.Kind=="army")return raw switch{"tank"=>"地面载具","air"=>"飞机","ship"=>"舰船",_=>raw};
        if(!double.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out double n))return raw;
        if(!double.IsFinite(n))return "不可用";
        string number=n.ToString("0.########",CultureInfo.InvariantCulture);
        if(endpoint=="indicator" && info.Kind=="unit" && n<0)return "不可用（原值 "+number+"）";
        return info.Kind switch
        {
            "repair-seconds" when n>=0=>n.ToString("0.0",CultureInfo.InvariantCulture)+" 秒",
            "repair-seconds"=>"不可用（原值 "+number+"）",
            "repair-flag" when n==1=>"正在维修（1）",
            "repair-flag"=>"状态码 "+number,
            "unit"=>number+(info.Unit.Length>0?" "+info.Unit:""),
            "code"=>"状态码 "+number,
            "gear" when values?.TryGetValue("gear_neutral",out var neutral)==true && double.TryParse(neutral,NumberStyles.Float,CultureInfo.InvariantCulture,out double zero) && n==zero=>"疑似空挡（原值 "+number+"）",
            "gear"=>"档位编码 "+number,
            "switch" or "optional-switch" when n is 0 or 1=>(n==1?"疑似启用":"疑似关闭")+"（"+number+"）",
            "optional-switch" or "unavailable-code" when n==-1=>"不可用（-1）",
            "availability" when n is 0 or 1=>(n==1?"疑似可用":"疑似不可用")+"（"+number+"）",
            "warning" when n is 0 or 1=>(n==1?"疑似有告警":"疑似无告警")+"（"+number+"）",
            "hud-type" when n is 0 or 1=>(n==1?"地面地图":"空中地图")+"（"+number+"）",
            _=>raw
        };
    }
}
