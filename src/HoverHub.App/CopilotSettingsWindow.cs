using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using HoverHub.Core;

namespace HoverHub.App;

// Opened only by an explicit settings click; regular captions never create this input window.
internal sealed class CopilotSettingsWindow : Window
{
    private readonly TextBlock status=new() { TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,6) };
    internal void RefreshStatus(string text)=>status.Text=text;
    internal CopilotSettingsWindow(Preferences p,ICopilotSecrets secrets,Action<bool> saved,Func<string,Task> ask)
    {
        Title="HoverHub · Copilot 设置与问答"; Width=480; Height=720; MinWidth=360; MinHeight=360; ShowInTaskbar=true;
        SetResourceReference(BackgroundProperty,"Surface"); SetResourceReference(ForegroundProperty,"TextPrimary");
        var panel=new StackPanel { Margin=new Thickness(18) }; Content=new ScrollViewer { Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        void Label(string text)=>panel.Children.Add(new TextBlock { Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,9,0,4) });
        TextBox Input(string label,string value) { Label(label); var box=new TextBox { Text=value,Padding=new Thickness(5) }; panel.Children.Add(box); return box; }
        ComboBox Select(string label,string[] values,string selected) { Label(label); var box=new ComboBox { ItemsSource=values,SelectedItem=selected }; panel.Children.Add(box); return box; }
        CheckBox Check(string text,bool value) { var box=new CheckBox { Content=text,IsChecked=value,Margin=new Thickness(0,8,0,4) }; panel.Children.Add(box); return box; }
        Button Button(string text,Action action) { var button=new Button { Content=text,Padding=new Thickness(8,5,8,5),Margin=new Thickness(0,6,0,4) }; button.Click+=(_,_)=>action(); panel.Children.Add(button); return button; }
        var player=Input("本人完整游戏名（含中队前缀；击杀播报按此精确匹配）",p.WarThunderPlayerName);
        var options=p.CopilotProvider;
        var tier=Select("模式：local 仅模板 / commentary 智能点评 / chat 点评与问答",["local","commentary","chat"],p.CopilotTier);
        var activity=Select("说话频率：quiet 安静 / natural 自然 / active 活跃",["quiet","natural","active"],p.CopilotActivity);
        var reset=Select("连杀重置：session 本次连接 / death 已确认死亡 / window 时间窗口 / manual 手动",["session","death","window","manual"],p.CopilotResetRule);
        var window=Input("时间窗口秒数（10–300）",p.CopilotWindowSeconds.ToString());
        var volume=Input("本地语音音量（0–100）",p.CopilotVolume.ToString());
        var mic=Check("启用本地 Push-to-Talk：游戏内按住 Ctrl+Alt+V（最长30秒）",p.CopilotMicEnabled);
        Label("只在按住时使用本机麦克风及 Windows 识别引擎；没有引擎时使用下方文本问答。音频不上传。默认关闭。");
        var endpoint=Input("API Base URL（HTTPS；Key 将发送给此主机）",options.BaseUrl);
        var model=Input("模型（官方当前默认 deepseek-flash，可自行修改）",options.Model);
        Label("API Key（留空保留已存凭据；不在此显示原 Key）"); var key=new PasswordBox { Padding=new Thickness(5) }; panel.Children.Add(key);
        var direct=Check("直连 DeepSeek（关闭则使用系统代理）",options.Direct);
        var timeout=Input("请求超时秒数（2–30）",options.TimeoutSeconds.ToString());
        var length=Input("最大输出 tokens（64–512）",options.MaxTokens.ToString());
        var temperature=Input("随机度（0–1）",options.Temperature.ToString(CultureInfo.InvariantCulture));
        var rpm=Input("每分钟最多请求（1–20）",options.RequestsPerMinute.ToString());
        var budget=Input("每日预留 tokens 上限（0 禁用云端；保守估算，非费用账单）",options.DailyTokenLimit.ToString());
        var consent=Check("允许云端处理：仅发送计数、事件摘要和我主动提交的问题",p.CopilotCloudConsent);
        Label("不发送截图、完整战报、游戏聊天或采集到的玩家昵称。已知昵称和Key会从主动问题中脱敏。模型仅选事实引用和受控口语；首版不开放自由事实生成。");
        bool Save()
        {
            try
            {
                if(!int.TryParse(timeout.Text,out int seconds) || !int.TryParse(length.Text,out int tokens) || !double.TryParse(temperature.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double temp)
                    || !int.TryParse(rpm.Text,out int limit) || !int.TryParse(budget.Text,out int daily) || !int.TryParse(volume.Text,out int vol) || vol is <0 or >100 || !int.TryParse(window.Text,out int interval) || interval is <10 or >300)
                { status.Text="数值格式或范围不正确。"; return false; }
                var next=new CopilotProviderOptions(endpoint.Text.Trim(),model.Text.Trim(),seconds,tokens,temp,limit,daily,direct.IsChecked==true);
                if(!next.Valid) { status.Text="请检查 HTTPS 地址、模型及数值范围。"; return false; }
                if((string)tier.SelectedItem!="local" && consent.IsChecked!=true) { status.Text="请先选择云端数据授权，或保持 local 模式。"; return false; }
                if(key.Password.Length>0) { secrets.Save(key.Password); key.Clear(); }
                string name=WarThunderClient.NormalizeHudText(player.Text).Trim();
                if(name.Length>160) { status.Text="本人游戏名过长。"; return false; }
                bool changed=name!=p.WarThunderPlayerName; p.WarThunderPlayerName=name;
                p.CopilotProvider=next; p.CopilotTier=(string)tier.SelectedItem; p.CopilotActivity=(string)activity.SelectedItem;
                p.CopilotResetRule=(string)reset.SelectedItem; p.CopilotWindowSeconds=interval; p.CopilotVolume=vol;
                p.CopilotMicEnabled=mic.IsChecked==true; p.CopilotCloudConsent=consent.IsChecked==true; saved(changed); status.Text="设置已保存，Key 仅存于 Windows 凭据管理器。"; return true;
            }
            catch(Exception ex) when(ex is InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException) { status.Text="设置保存失败，请检查凭据存储。"; return false; }
        }
        Button("保存设置",()=>Save());
        Button("删除已保存的 API Key",()=> { secrets.Delete(); key.Clear(); saved(false); status.Text="已删除保存的Key。"; });
        Label("文本问答（提交后按已保存模式处理）");
        var question=new TextBox { AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=60,MaxLength=300 }; panel.Children.Add(question);
        Button("发送问题",()=> { if(Save() && question.Text.Trim().Length>0) _=ask(question.Text.Trim()); });
        panel.Children.Add(status);
        Closed+=(_,_)=>key.Clear();
    }
}
