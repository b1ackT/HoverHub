using System.Windows;
using System.Windows.Controls;
using HoverHub.Core;
namespace HoverHub.App;
public partial class MainWindow
{
    private readonly GroundCopilotMonitor groundCopilot=new();
    private void CancelGroundCalls(){foreach(var id in new[]{"repair_start","repair_extended","repair_complete","crew_loss","ready_low"})copilotQueue.CancelChannel("ground:"+id);}
    private void ProcessGroundCopilot(WarThunderSnapshot snapshot,bool repairCompleted)
    {
        var now=DateTimeOffset.UtcNow;bool dead=Volatile.Read(ref combatDead);
        var calls=groundCopilot.Observe(snapshot,now,dead,repairCompleted,preferences.CopilotReadyAmmoThreshold);
        var reading=GroundReading.Read(snapshot,now,dead);
        if(!reading.Valid)CancelGroundCalls();
        if(reading.Repairing==false||reading.RepairSeconds is not>0){copilotQueue.CancelPendingChannel("ground:repair_start");copilotQueue.CancelPendingChannel("ground:repair_extended");}
        if(reading.ReadyAmmo is{} ready&&ready>preferences.CopilotReadyAmmoThreshold)copilotQueue.CancelPendingChannel("ground:ready_low");
        if(!preferences.CopilotEnabled||!preferences.CopilotGroundAlerts||dead)return;
        foreach(var call in calls)
        {
            if(call.Id=="repair_complete"&&!preferences.WarThunderRepairAlert)continue;
            string text=preferences.CopilotVoiceLocale=="en-US"?call.English:call.Chinese;
            bool completed=call.Id=="repair_complete";
            copilotQueue.Submit(new(Guid.NewGuid().ToString("N"),"ground:"+call.Id,text,call.Priority,now.AddSeconds(completed?15:8))
            {Locale=preferences.CopilotVoiceLocale,RequiresGroundTelemetry=true,MaySpeakInGame=true,DedupKey="ground:"+call.Id,CooldownSeconds=call.Id is "crew_loss" or "repair_extended"?2:10,StartBy=now.AddSeconds(completed?10:4),Caption=text});
            PublishFeedback("ground:"+call.Id,call.Chinese);
        }
    }
    private void InitializeGroundCopilot(StackPanel parent)
    {
        preferences.CopilotReadyAmmoThreshold=Math.Clamp(preferences.CopilotReadyAmmoThreshold,0,20);
        var panel=new StackPanel();var enabled=new CheckBox{Content="陆战副驾驶：维修、乘员减少、待发弹不足",IsChecked=preferences.CopilotGroundAlerts};
        enabled.Click+=(_,_)=>{preferences.CopilotGroundAlerts=enabled.IsChecked==true;preferences.Save();groundCopilot.Reset();if(!preferences.CopilotGroundAlerts)CancelGroundCalls();};panel.Children.Add(enabled);
        var label=new TextBlock();var threshold=new Slider{Minimum=0,Maximum=20,Value=preferences.CopilotReadyAmmoThreshold,TickFrequency=1,IsSnapToTickEnabled=true};
        void Label()=>label.Text=$"待发弹 ≤ {threshold.Value:0} 发，持续 1 秒提醒一次";Label();threshold.ValueChanged+=(_,_)=>{preferences.CopilotReadyAmmoThreshold=(int)threshold.Value;preferences.Save();groundCopilot.Reset();Label();};panel.Children.Add(label);panel.Children.Add(threshold);
        panel.Children.Add(new TextBlock{Text="仅使用有效陆战仪表：维修开始报剩余秒数；维修剩余时间增加 ≥2 秒、持续确认 0.3 秒后播报延长；归零或近结束时字段消失则提醒维修完成。完成播报最多等候 10 秒，避免被其他语音挤掉。乘员减少时报剩余人数；待发弹不是全车备弹。断线、死亡或换车清理旧提醒。炮手／驾驶员等未校准状态码只显示原值，不猜伤亡。动态数值沿用当前语音后端；严格录音模式下没有录音则仅显示字幕。",TextWrapping=TextWrapping.Wrap});
        parent.Children.Add(new Expander{Header="陆战副驾驶 · 维修／乘员／待发弹",Content=panel,Margin=new Thickness(0,6,0,6)});
        router.Register("copilot.ground.status","当前有效陆战读数与播报设置",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"陆战副驾驶",new{enabled=preferences.CopilotGroundAlerts,readyThreshold=preferences.CopilotReadyAmmoThreshold,reading=GroundReading.Read(warThunderSnapshot,DateTimeOffset.UtcNow,Volatile.Read(ref combatDead))}),ct));
    }
}
