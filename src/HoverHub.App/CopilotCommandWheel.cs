using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using HoverHub.Core;
namespace HoverHub.App;
public partial class MainWindow
{
    private OverlayWheelHook? commandWheelHook;
    private VoiceCommandWheelWindow? commandWheelWindow;
    private readonly DispatcherTimer commandWheelTimer=new(){Interval=TimeSpan.FromMilliseconds(33)};
    private volatile bool commandWheelAllowed,wheelCancelled;
    private int wheelChordHeld,wheelMovePosted,wheelPointerX,wheelPointerY;
    private nint wheelForeground;
    private string lastWheelCommand="",lastWheelResult="";
    private bool groundWheelContext;
    private void InitializeCommandWheel(StackPanel parent)
    {
        var enabled=new CheckBox{Content="本地语音命令轮盘：Alt＋鼠标右键（滚轮翻页）",IsChecked=preferences.CopilotCommandWheel,Margin=new Thickness(0,6,0,6)};
        enabled.Click+=(_,_)=>{preferences.CopilotCommandWheel=enabled.IsChecked==true;preferences.Save();RefreshCommandWheelInput();};parent.Children.Add(enabled);
        parent.Children.Add(new TextBlock{Text="按住 Alt＋右键，移向命令，松开右键执行。中心／圈外不选中即取消；悬停返航展开机场子轮盘，末页可手动选状态；首尾不循环。Esc 或提前松开 Alt 取消。复用本地固定指令，不需要麦克风或云端。",TextWrapping=TextWrapping.Wrap});
        if(FileLog.TestDirectoryOverride==null)commandWheelHook=new(this,_=>{},HandleCommandWheelMouse);
        IsVisibleChanged+=(_,_)=>RefreshCommandWheelInput();
        commandWheelTimer.Tick+=(_,_)=>{if(commandWheelWindow?.IsVisible!=true){commandWheelTimer.Stop();return;}if(!commandWheelAllowed||(CopilotKeyDown(0x12)&0x8000)==0||(CopilotKeyDown(0x1B)&0x8000)!=0||Native.GetForegroundWindow()!=wheelForeground)CancelCommandWheel();};
        RefreshCommandWheelInput();
        router.Register("copilot.wheel.status","本地命令轮盘状态",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"命令轮盘",new{enabled=preferences.CopilotCommandWheel,listening=commandWheelHook?.Installed==true,allowed=commandWheelAllowed,visible=commandWheelWindow?.IsVisible==true,selected=commandWheelWindow?.Model.Selection?.Command.ToString(),commands=VoiceCommandWheel.Items.Length,lastCommand=lastWheelCommand,lastResult=lastWheelResult}),ct));
    }
    private void RefreshCommandWheelInput()
    {
        commandWheelAllowed=preferences.CopilotCommandWheel&&preferences.CopilotEnabled&&IsVisible&&!closing;
        commandWheelHook?.SetEnabled(commandWheelAllowed);if(!commandWheelAllowed){Interlocked.Exchange(ref wheelChordHeld,0);CancelCommandWheel();}
    }
    // Runs on the existing isolated mouse-input infrastructure: only queue UI work here.
    private bool HandleCommandWheelMouse(int message,int x,int y,int delta)
    {
        if(message==0x0204&&commandWheelAllowed&&(CopilotKeyDown(0x12)&0x8000)!=0)
        {
            if(Interlocked.Exchange(ref wheelChordHeld,1)!=0)return true;
            wheelCancelled=false;Dispatcher.BeginInvoke(()=>BeginCommandWheel(x,y));return true;
        }
        if(Volatile.Read(ref wheelChordHeld)==0)return false;
        if(message==0x0205){Interlocked.Exchange(ref wheelChordHeld,0);bool alt=(CopilotKeyDown(0x12)&0x8000)!=0;Dispatcher.BeginInvoke(()=>ReleaseCommandWheel(x,y,alt));return true;}
        if(message==0x020A){Dispatcher.BeginInvoke(()=>commandWheelWindow?.Page(delta));return true;}
        if(message==0x0200)
        {
            Volatile.Write(ref wheelPointerX,x);Volatile.Write(ref wheelPointerY,y);
            if(Interlocked.Exchange(ref wheelMovePosted,1)==0)Dispatcher.BeginInvoke(()=>{Interlocked.Exchange(ref wheelMovePosted,0);if(!wheelCancelled)commandWheelWindow?.SelectAt(Volatile.Read(ref wheelPointerX),Volatile.Read(ref wheelPointerY));});
        }
        return false;
    }
    private void BeginCommandWheel(int x,int y)
    {
        if(!commandWheelAllowed||Volatile.Read(ref wheelChordHeld)==0)return;
        wheelForeground=Native.GetForegroundWindow();commandWheelWindow??=new();commandWheelWindow.Model.SetGround(warThunderSnapshot?.Vehicle is{Valid:true,Army:"tank"}||warThunderSnapshot?.Vehicle.Valid!=true&&groundWheelContext);commandWheelWindow.Model.AutoLookup=playerStatsOptions.AutoLookup;commandWheelWindow.Model.SetAirports(commandWheelWindow.Model.Ground?[]:Volatile.Read(ref returnFrame).Airports);commandWheelWindow.OpenAt(x,y);commandWheelTimer.Start();
    }
    private void ReleaseCommandWheel(int x,int y,bool alt)
    {
        commandWheelTimer.Stop();if(commandWheelWindow?.IsVisible!=true)return;
        commandWheelWindow.SelectAt(x,y);var item=commandWheelWindow.Model.Release(alt,wheelCancelled||!commandWheelAllowed||Native.GetForegroundWindow()!=wheelForeground);commandWheelWindow.Hide();
        if(item==null)return;
        if(item.AutoState){SetManualMissionState(null);lastWheelCommand="state:auto";lastWheelResult="自动任务状态";return;}
        if(item.State is{} phase){SetManualMissionState(phase);if(item.AirportId!=null)SelectReturnAirport(item.AirportId);lastWheelCommand="state:"+phase;lastWheelResult="任务状态已选择";return;}
        if(item.AirportId!=null){lastWheelCommand="airport:"+item.AirportId;lastWheelResult=SelectReturnAirport(item.AirportId,item.Command)?"返航机场已选择":"机场数据不可用";return;}
        lastWheelCommand=item.Command.ToString();lastWheelResult=ExecuteLocalVoice(LocalVoiceCommandRouter.Aliases[item.Command][0],1,true);
    }
    private void CancelCommandWheel(){wheelCancelled=true;commandWheelTimer.Stop();commandWheelWindow?.Hide();}
    private void DisposeCommandWheel(){CancelCommandWheel();commandWheelHook?.Dispose();commandWheelWindow?.Close();}
}
