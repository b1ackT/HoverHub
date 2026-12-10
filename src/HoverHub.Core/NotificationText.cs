using System.Globalization;
namespace HoverHub.Core;

// Keep source IDs for rules and diagnostics, never use them as human-facing text.
public static class NotificationText
{
    public static string Clean(string? text,int maximum=16000)=>new((text??"").Where(c=>!char.IsControl(c)&&CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.Format).Take(maximum).ToArray());
    private static bool Internal(string value)=>value.Contains('!')||value.Contains(':')||value.Contains('\\')||value.Contains('/')||value.Contains('_')||value.Contains('.')&&!value.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)||Guid.TryParse(value,out _);
    public static string Source(string? id,string? title=null,bool english=false)
    {
        string raw=Clean(id,160).Trim();if(raw.Length==0)return "";
        bool system=raw.StartsWith("system:",StringComparison.OrdinalIgnoreCase)||raw.StartsWith("system.",StringComparison.OrdinalIgnoreCase);
        if(raw.StartsWith("gamechat",StringComparison.OrdinalIgnoreCase))return english?"War Thunder chat":"战雷聊天";
        if(system)
        {
            string heading=Clean(title,300);int split=heading.IndexOf(" · ",StringComparison.Ordinal);
            if(split>0){string app=heading[..split].Trim();if(!Internal(app)&&app.Length<=60)return english&&app=="Windows 通知"?"Windows":app;}
            string key=raw.ToLowerInvariant();
            foreach(var (part,label) in new[]{("chatgpt","ChatGPT"),("openai","ChatGPT"),("msedge","Microsoft Edge"),("chrome","Google Chrome"),("telegram","Telegram"),("wechat","微信"),("weixin","微信"),("discord","Discord"),("outlook","Outlook")})if(key.Contains(part,StringComparison.Ordinal))return label;
            string plain=raw[7..];if(!Internal(plain)&&plain.Length<=48&&plain is not("unknown" or "Windows"))return plain.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?plain[..^4]:plain;
            return english?"Windows":"Windows 通知";
        }
        if(raw.StartsWith("preview:",StringComparison.Ordinal))return english?"Preview":"预览";
        if(raw.StartsWith("bt:",StringComparison.Ordinal))return english?"Copilot":"行为树";
        if(raw.StartsWith("aircraft:",StringComparison.Ordinal)||raw.StartsWith("phrase:",StringComparison.Ordinal)||raw.StartsWith("ground:",StringComparison.Ordinal)||raw.StartsWith("warthunder:",StringComparison.Ordinal)||raw is "combat" or "approach" or "return-navigation" or "mission-state")return english?"War Thunder Copilot":"战雷助手";
        if(raw is "manual" or "external"||raw.StartsWith("operation",StringComparison.Ordinal))return "HoverHub";
        if(Internal(raw))return english?"Notification":"消息";
        return raw.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?raw[..^4]:raw;
    }
    public static string Title(string title,string source)
    {
        string text=Clean(title,1024).Trim();foreach(string separator in new[]{" · ",": ","："})if(text.StartsWith(source+separator,StringComparison.OrdinalIgnoreCase))return text[(source.Length+separator.Length)..].Trim();return text;
    }
}
