using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private sealed class ChatEntry(WarThunderChatMessage message)
    { internal WarThunderChatMessage Message=message;internal string? Translation;internal string State="原文"; }
    private readonly WarThunderChatClient chatReader=new();
    private readonly List<ChatEntry> chatEntries=[];
    private readonly HashSet<string> chatSeen=[];
    private readonly Dictionary<string,string> chatTranslations=[];
    private readonly DispatcherTimer chatTimer=new(){Interval=TimeSpan.FromSeconds(1)};
    private readonly StackPanel chatList=new();
    private readonly TextBlock chatStatus=new(){FontSize=10,TextWrapping=TextWrapping.Wrap};
    private readonly SemaphoreSlim chatTranslateLock=new(1,1);
    private CancellationTokenSource? chatCancellation;
    private bool chatPolling,chatPrimed;
    private long chatCursor,chatEpoch;
    private string chatMap="",chatReadState="未连接";
    private string chatRenderKey="";
    private void InitializeWarThunderChat()
    {
        if(!DeepSeekChatTranslator.Languages.Contains(preferences.WarThunderChatLanguage))preferences.WarThunderChatLanguage="简体中文";
        var body=new StackPanel{Margin=new Thickness(0,8,0,0)};
        void Toggle(string label,bool value,Action<bool> set)
        {var box=new CheckBox{Content=label,IsChecked=value,Margin=new Thickness(0,0,0,6)};box.Click+=(_,_)=>{set(box.IsChecked==true);preferences.Save();};body.Children.Add(box);}
        Toggle("读取 8111 聊天（只读，不发送游戏消息）",preferences.WarThunderChatEnabled,value=>{preferences.WarThunderChatEnabled=value;if(value && warThunderEnabled)ResetWarThunderChat();else StopWarThunderChat();});
        Toggle("自动翻译新消息 · 发送正文到已配置的 AI 服务",preferences.WarThunderChatAutoTranslate,value=>preferences.WarThunderChatAutoTranslate=value);
        Toggle("新聊天／译文在主 HUD 提示",preferences.WarThunderChatHud,value=>preferences.WarThunderChatHud=value);
        var language=new ComboBox{ItemsSource=DeepSeekChatTranslator.Languages,SelectedItem=preferences.WarThunderChatLanguage,Margin=new Thickness(0,0,0,6)};
        language.SelectionChanged+=(_,_)=>{preferences.WarThunderChatLanguage=(string)language.SelectedItem;preferences.Save();};body.Children.Add(language);
        var configure=new Button{Content="配置翻译服务（复用 Copilot 密钥）",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,6)};
        configure.Click+=CopilotSettingsClick;body.Children.Add(configure);
        body.Children.Add(new TextBlock{Text="原文和发送者保留；默认不自动翻译。点击每条消息的翻译按钮即可翻译，共用 Copilot 请求与每日限额；聊天中的指令只作为待翻译文字。",FontSize=10,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)});
        body.Children.Add(chatStatus);body.Children.Add(new ScrollViewer{Content=chatList,MaxHeight=300,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        WarThunderPanel.Children.Add(new Expander{Header="游戏聊天 · 原文与翻译",Content=body,Margin=new Thickness(0,0,0,14)});
        chatTimer.Tick+=async(_,_)=>await PollWarThunderChat();
        router.Register("warthunder.chat.status","8111 聊天与翻译状态",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"聊天状态",new{enabled=preferences.WarThunderChatEnabled,automatic=preferences.WarThunderChatAutoTranslate,language=preferences.WarThunderChatLanguage,state=chatReadState,count=chatEntries.Count,translated=chatEntries.Count(x=>x.Translation!=null)}),ct));
        router.Register("warthunder.chat.translate","手动翻译本机已读聊天",async(r,ct)=>
        {
            if(!long.TryParse(r.String("id"),out long id))return CommandResult.Fail(r,"invalid_arguments","需要聊天 id。");
            await Dispatcher.InvokeAsync(async()=>{var item=chatEntries.FirstOrDefault(x=>x.Message.Id==id);if(item!=null)await TranslateGameChat(item,true);}).Task.Unwrap();
            return await OnUi(r,()=>CommandResult.Ok(r,"翻译请求已处理。",new{state=chatEntries.FirstOrDefault(x=>x.Message.Id==id)?.State??"未找到消息"}),ct);
        });
        RenderWarThunderChat();
    }
    private void StopWarThunderChat()
    {chatEpoch++;chatTimer.Stop();chatCancellation?.Cancel();chatCancellation?.Dispose();chatCancellation=null;chatReadState="聊天读取已停止";RenderWarThunderChat();}
    private void ResetWarThunderChat()
    {
        StopWarThunderChat();chatCursor=0;chatPrimed=false;chatMap=warThunderSnapshot?.MapKey??"";chatEntries.Clear();chatSeen.Clear();
        if(!preferences.WarThunderChatEnabled)return;
        chatCancellation=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        if(FileLog.TestDirectoryOverride==null)chatTimer.Start();
    }
    private async Task PollWarThunderChat()
    {
        if(chatPolling || !warThunderEnabled || !preferences.WarThunderChatEnabled || chatCancellation==null || closing)return;
        string map=warThunderSnapshot?.MapKey??"";
        if(map.Length>0 && chatMap.Length>0 && map!=chatMap)ResetWarThunderChat();if(map.Length>0)chatMap=map;
        chatPolling=true;long epoch=chatEpoch;var ct=chatCancellation!.Token;
        try
        {
            var batch=await chatReader.ReadAsync(chatCursor,ct);if(epoch!=chatEpoch || closing)return;
            ProcessWarThunderChat(batch);
        }
        catch(OperationCanceledException){}
        finally{chatPolling=false;}
    }
    private void ProcessWarThunderChat(WarThunderChatBatch batch)
    {
        chatReadState=batch.State=="ok"?"8111 聊天已连接 · 每秒读取增量":batch.State;
        bool fresh=chatPrimed;
        foreach(var message in batch.Messages)
        {
            chatCursor=Math.Max(chatCursor,message.Id);string identity=$"{message.Id}:{message.Time}:{message.Sender}:{message.Text}";
            if(!chatSeen.Add(identity))continue;
            if(WarThunderPlayerIdentity.LookupName(message.Sender)==WarThunderPlayerIdentity.LookupName(preferences.WarThunderPlayerName))continue;
            var entry=new ChatEntry(message);chatEntries.Add(entry);while(chatEntries.Count>50)chatEntries.RemoveAt(0);
            if(fresh && preferences.WarThunderChatAutoTranslate)_=TranslateGameChat(entry,false);
            else if(fresh && preferences.WarThunderChatHud)PublishInformation("gamechat","warthunder:chat",message.Sender+" · "+message.Mode,message.Text,new("basic",5));
        }
        chatPrimed=true;if(chatSeen.Count>5000){chatSeen.Clear();chatPrimed=false;}
        RenderWarThunderChat();
    }
    private async Task TranslateGameChat(ChatEntry entry,bool manual)
    {
        if(closing)return;
        string language=preferences.WarThunderChatLanguage,key=language+"\n"+entry.Message.Text;long epoch=chatEpoch;
        void Show(string text){entry.Translation=text;entry.State="已译为 "+language;RenderWarThunderChat();if(manual || preferences.WarThunderChatHud)PublishInformation("gamechat","warthunder:chat",entry.Message.Sender+" · 译文",text,new("basic",6));}
        if(chatTranslations.TryGetValue(key,out var cached)){Show(cached);return;}
        if(language=="简体中文" && !entry.Message.Text.Any(c=>char.IsLetter(c) && c is not (>= '\u3400' and <= '\u9fff'))){entry.State="已是中文／无需翻译";RenderWarThunderChat();return;}
        if(copilotSecrets.Read()==null){entry.State="请先配置 AI 服务密钥";RenderWarThunderChat();return;}
        var ct=chatCancellation?.Token??lifetime.Token;
        bool acquired;
        try{acquired=await chatTranslateLock.WaitAsync(0,ct);}catch(OperationCanceledException){return;}
        if(!acquired){entry.State="正在处理其他消息，可稍后点翻译";RenderWarThunderChat();return;}
        try
        {
            var options=preferences.CopilotProvider;
            int reserve=Encoding.UTF8.GetByteCount(entry.Message.Text)+800;
            if(!copilotBudget.Reserve(DateTimeOffset.UtcNow,reserve,options)){entry.State="已达共享调用限额，保留原文";RenderWarThunderChat();return;}
            preferences.CopilotBudgetDay=copilotBudget.Day;preferences.CopilotReservedTokens=copilotBudget.ReservedTokens;preferences.Save();
            entry.State="翻译中…";RenderWarThunderChat();
            using var translator=new DeepSeekChatTranslator(options,copilotSecrets.Read);
            var result=await translator.TranslateAsync(entry.Message.Text,language,ct);
            if(epoch!=chatEpoch || closing)return;
            if(language!=preferences.WarThunderChatLanguage){entry.State="目标语言已更改，请重新翻译";RenderWarThunderChat();return;}
            if(result.Translation is {} translation){if(chatTranslations.Count>=128)chatTranslations.Clear();chatTranslations[key]=translation;Show(translation);}
            else {entry.State="翻译未完成："+result.State;RenderWarThunderChat();}
        }
        catch(OperationCanceledException){entry.State="翻译已取消";}
        finally{chatTranslateLock.Release();}
    }
    private void RenderWarThunderChat()
    {
        string key=chatReadState+string.Join('|',chatEntries.Select(x=>$"{x.Message.Id}:{x.State}:{x.Translation}"));
        if(key==chatRenderKey)return;chatRenderKey=key;
        chatStatus.Text=chatReadState+" · 最近 "+chatEntries.Count+" 条（首次只载入，不自动翻译历史）";
        chatList.Children.Clear();
        foreach(var entry in chatEntries.AsEnumerable().Reverse())
        {
            var panel=new StackPanel{Margin=new Thickness(0,6,0,10)};
            panel.Children.Add(new TextBlock{Text=entry.Message.Sender+" · "+entry.Message.Mode,FontSize=10,FontWeight=FontWeights.SemiBold});
            panel.Children.Add(new TextBlock{Text=entry.Message.Text,FontSize=11,TextWrapping=TextWrapping.Wrap});
            if(entry.Translation!=null)panel.Children.Add(new TextBlock{Text="译："+entry.Translation,FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,0)});
            var button=new Button{Content=entry.State+" · 翻译",HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(8,3,8,3),Margin=new Thickness(0,4,0,0)};
            button.Click+=async(_,_)=>await TranslateGameChat(entry,true);panel.Children.Add(button);chatList.Children.Add(panel);
        }
    }
    private void CleanupWarThunderChat(){StopWarThunderChat();chatReader.Dispose();}
}
