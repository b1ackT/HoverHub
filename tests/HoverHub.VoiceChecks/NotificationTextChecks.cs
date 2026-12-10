using HoverHub.Core;
internal static class NotificationTextChecks
{
    internal static void Run()
    {
        void Check(bool c,string why){if(!c)throw new Exception(why);}
        var now=DateTimeOffset.UtcNow;var e=new InformationEntry{Category="system",Source="system:OpenAI.ChatGPT_abc!App",Title="ChatGPT · 回复完成",Body="已完成维修提示修复。",Created=now,Level="important"};
        var cue=NotificationSpeech.Build(e,true,"en-US",now)!;
        Check(cue.Locale=="zh-CN"&&cue.Text.Contains("ChatGPT")&&cue.Text.Contains("维修提示修复")&&!cue.Text.Contains("system:")&&!cue.Text.Contains("_abc"),"Speech leaked internal identity or lost actual content/language");
        Check(cue.Text.Split("ChatGPT").Length==2,"App name repeated in announcement");
        cue=NotificationSpeech.Build(e,false,"en-US",now)!;Check(cue.Text=="New notification from ChatGPT."&&!cue.Text.Contains("回复")&&!cue.Text.Contains("维修"),"Source-only privacy failed");
        foreach(string id in new[]{"system:Microsoft.App_123!App","system.com.vendor.application","system:unknown","system:com.vendor"})Check(!NotificationText.Source(id).Contains(':')&&!NotificationText.Source(id).Contains('.')&&!NotificationText.Source(id).Contains('_'),"Unknown technical ID shown to user");
        Check(NotificationText.Source("system:arbitrary_123!App","QQ · 张三")=="QQ","Windows display app name discarded");
        Check(NotificationText.Source("gamechat:system") =="战雷聊天"&&NotificationText.Source("ground:repair_complete")=="战雷助手","Game internal channel shown");
        Check(NotificationSpeech.Build(withLevel(),false,"en-US",now)==null,"Ignored notification spoken");
        InformationEntry withLevel()=>new(){Category="system",Level="ignore",Created=now};
        Console.WriteLine("PASS notification text: app labels vs IDs, specific content, Chinese speech, no repeated app name, source-only privacy and unknown metadata fallback.");
    }
}
