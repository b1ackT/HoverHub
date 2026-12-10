namespace HoverHub.Core;
public static class NotificationSpeech
{
    public static CopilotCue? Build(InformationEntry entry,bool readContent,string locale,DateTimeOffset now)
    {
        if(entry.Level=="ignore"||entry.Category is not("system" or "gamechat")||entry.Created>now.AddSeconds(1)||now-entry.Created>TimeSpan.FromSeconds(10))return null;
        string speechLocale=readContent&&(entry.Title+entry.Body).Any(c=>c is>='\u4e00' and<='\u9fff')?"zh-CN":locale;
        bool english=speechLocale=="en-US";string source=NotificationText.Source(entry.Source,entry.Title,english);
        string title=readContent?NotificationText.Title(entry.Title,source):"",body=readContent?NotificationText.Clean(entry.Body.Replace('\n',' '),180):"";
        string text=english?$"New notification{(source.Length>0?" from "+source:"") }.":source.Length>0?$"收到{source}的新通知。":"收到新通知。";
        bool generic=title is "新通知" or "Windows 新通知" or "New notification";
        if(title.Length>0&&!generic)text+=title[..Math.Min(title.Length,100)]+(english?". ":"。");
        if(body.Length>0&&body!=title)text+=body;
        if(readContent&&generic&&body.Length==0)text+=english?"No readable message text was supplied.":"系统未提供可读取的消息正文。";
        return new(Guid.NewGuid().ToString("N"),"notification:"+entry.Source,text.Trim(),40,now.AddSeconds(25)){Locale=speechLocale,MaySpeakInGame=true,DedupKey="notification:"+entry.Id,CooldownSeconds=2,Caption=text.Trim()};
    }
}
