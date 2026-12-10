namespace HoverHub.Core;
public static class CombatVoiceSelector
{
    public static readonly string[] Grades=["normal","double","triple","fury","multi","streak5","streak10"];
    public static string Grade(CombatFeedback? cue)=>cue?.RapidKills switch{2=>"double",3=>"triple",4=>"fury",>=5=>"multi",_=>cue is{StreakStartKnown:true,ObservedStreak:10}?"streak10":cue is{StreakStartKnown:true,ObservedStreak:5}?"streak5":"normal"};
    public static string Phrase(string grade)=>grade=="normal"?"combat.confirmed":"combat."+grade;
    public static bool RatingPhrase(string phrase)=>phrase=="combat.confirmed"||Grades.Skip(1).Any(g=>phrase=="combat."+g);
}
public sealed record CombatAudioOptions
{
    public bool VoiceEnabled {get;init;}=true;
    public bool EffectsEnabled {get;init;}
    public string EffectStyle {get;init;}="ding";
    public static string NormalizeStyle(string style)=>style switch{"soft"=>"ding","arcade"=>"cod",_=>style};
    public double EffectVolume {get;init;}=55;
    public Dictionary<string,string> VoiceFiles {get;init;}=[];
    public Dictionary<string,string> EffectFiles {get;init;}=[];
    public static string[] Validate(CombatAudioOptions p)
    {
        var errors=new List<string>();if(NormalizeStyle(p.EffectStyle) is not("ding" or "cod" or "bf1"))errors.Add("未知音效样式");if(!double.IsFinite(p.EffectVolume)||p.EffectVolume is<0 or>100)errors.Add("音效音量须为 0–100");
        if(p.VoiceFiles==null||p.EffectFiles==null){errors.Add("音频配置不能为空");return errors.ToArray();}
        foreach(var pair in p.VoiceFiles.Concat(p.EffectFiles))if(!CombatVoiceSelector.Grades.Contains(pair.Key)||string.IsNullOrWhiteSpace(pair.Value)||pair.Value.Length>1024||!Path.IsPathFullyQualified(pair.Value)||pair.Value.StartsWith("\\",StringComparison.Ordinal)||!pair.Value.EndsWith(".wav",StringComparison.OrdinalIgnoreCase))errors.Add("自定义音频需要支持等级与本机 WAV 绝对路径");
        return errors.ToArray();
    }
}
