namespace HoverHub.Core;
public static class NotificationSpeech
{
    public static CopilotCue? Build(InformationEntry entry,bool readContent,string locale,DateTimeOffset now)
    {
        if(entry.Level=="ignore"||entry.Category is not("system" or "gamechat")||entry.Created>now.AddSeconds(1)||now-entry.Created>TimeSpan.FromSeconds(10))return null;
        static string Clean(string s,int max)=>new(s.Where(c=>!char.IsControl(c)).Take(max).ToArray());
        string source=Clean(entry.Source,36),title=readContent?Clean(entry.Title,90):"",body=readContent?Clean(entry.Body,120):"";
        string text=locale=="en-US"?"Message received.":"收到新消息。";
        if(source.Length>0)text+=" "+source+". ";if(title.Length>0)text+=title+". ";if(body.Length>0&&body!=title)text+=body;
        return new(Guid.NewGuid().ToString("N"),"notification:"+source,text.Trim(),40,now.AddSeconds(25)){Locale=locale,MaySpeakInGame=true,DedupKey="notification:"+entry.Id,CooldownSeconds=2};
    }
}
