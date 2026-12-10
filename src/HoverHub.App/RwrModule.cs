using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using HoverHub.Core;
namespace HoverHub.App;

internal sealed class RwrSettings
{
    public NormalizedArea? Region{get;set;}
    public bool NorthUp{get;set;}
    public List<NormalizedArea> Exclusions{get;set;}=[];
}
public partial class MainWindow
{
    private RwrSettings rwrSettings=new();
    private RwrBearing[] rwrBearings=[];
    private readonly DispatcherTimer rwrTimer=new(){Interval=TimeSpan.FromSeconds(1)};
    private readonly TextBlock rwrStatus=new(){Text="默认关闭 · 方位候选，不测距",TextWrapping=TextWrapping.Wrap,FontSize=10};
    private readonly Button rwrToggle=new(){Content="开启本次 RWR 方位识别",Margin=new Thickness(0,6,0,6)};
    private readonly Canvas rwrPreview=new(){Width=180,Height=180,Background=Brushes.Black,ClipToBounds=true};
    private GameMapRegionPicker? rwrPicker;
    private bool rwrEnabled,rwrBusy,rwrConfirmed;
    private long rwrEpoch;
    private string rwrVehicle="";
    private string RwrPath=>Path.Combine(FileLog.DirectoryPath,"rwr-settings.json");
    private void InitializeRwr()
    {
        try{if(File.Exists(RwrPath) && new FileInfo(RwrPath).Length<8192)rwrSettings=JsonSerializer.Deserialize<RwrSettings>(File.ReadAllText(RwrPath))??new();}
        catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException){}
        if(rwrSettings.Region?.Valid!=true)rwrSettings.Region=null;
        rwrSettings.Exclusions=(rwrSettings.Exclusions??[]).Where(x=>x?.Valid==true).Take(32).ToList();
        var panel=new StackPanel();
        panel.Children.Add(new TextBlock{Text="框选完整 RWR 圆盘，圆心必须居中。识别黄色／橙色／红色符号的方位候选，不区分搜索／锁定／导弹；图标半径不换算公里。地图扇形长度仅作方向示意，既不代表射程，也不代表高度。",TextWrapping=TextWrapping.Wrap,FontSize=10});
        var confirm=new CheckBox{Content="已核对圆心、方向和符号颜色",Margin=new Thickness(0,6,0,6)};
        confirm.Click+=(_,_)=>{rwrConfirmed=confirm.IsChecked==true;if(!rwrConfirmed)StopRwr();};panel.Children.Add(confirm);
        var orientation=new CheckBox{Content="圆盘北向上（未选中：机头向上）",IsChecked=rwrSettings.NorthUp};
        orientation.Click+=(_,_)=>{rwrSettings.NorthUp=orientation.IsChecked==true;rwrConfirmed=false;confirm.IsChecked=false;StopRwr();SaveRwr();};panel.Children.Add(orientation);
        var pick=new Button{Content="框选 RWR 完整圆盘",Margin=new Thickness(0,6,0,6)};
        pick.Click+=(_,_)=>
        {
            if(rwrPicker!=null || !GameMapCapture.TryGame(out _,out var game))return;StopRwr();rwrConfirmed=false;confirm.IsChecked=false;
            var picker=new GameMapRegionPicker(game,area=>{rwrSettings.Region=area;rwrSettings.Exclusions.Clear();SaveRwr();},"框选完整 RWR 圆盘，圆心居中，勿含外侧文字 · 右键取消");
            rwrPicker=picker;picker.Closed+=(_,_)=>rwrPicker=null;picker.Show();
        };panel.Children.Add(pick);
        rwrToggle.Click+=(_,_)=>
        {
            if(rwrEnabled){StopRwr();return;}
            if(!rwrConfirmed || rwrSettings.Region==null){rwrStatus.Text="请框选圆盘并核对方向后开启";return;}
            rwrEnabled=true;rwrEpoch++;rwrVehicle="";rwrToggle.Content="停止 RWR 方位识别";
            if(FileLog.TestDirectoryOverride==null)rwrTimer.Start();
        };panel.Children.Add(rwrToggle);panel.Children.Add(rwrPreview);
        panel.Children.Add(new TextBlock{Text="点击预览排除文字或静态符号（最多32处）；不支持绿色／其他样式自动分类。",FontSize=10,TextWrapping=TextWrapping.Wrap});
        rwrPreview.MouseLeftButtonUp+=(_,e)=>{if(rwrSettings.Exclusions.Count>=32)return;var p=e.GetPosition(rwrPreview);rwrSettings.Exclusions.Add(new(Math.Clamp(p.X/180-.025,0,.95),Math.Clamp(p.Y/180-.025,0,.95),.05,.05));SaveRwr();ClearRwr();};
        var clear=new Button{Content="清空排除区"};clear.Click+=(_,_)=>{rwrSettings.Exclusions.Clear();SaveRwr();ClearRwr();};panel.Children.Add(clear);panel.Children.Add(rwrStatus);
        WarThunderPanel.Children.Add(new Expander{Header="RWR → 地图来向 · 实验／默认关闭",Content=panel,Margin=new Thickness(0,0,0,14)});
        rwrTimer.Tick+=async(_,_)=>await PollRwr();
        router.Register("radar.rwr.status","RWR 方位层状态",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"RWR 状态",new{enabled=rwrEnabled,confirmed=rwrConfirmed,count=rwrBearings.Length,rangeAvailable=false,missileClassification=false,state=rwrStatus.Text}),ct));
    }
    private void SaveRwr(){try{File.WriteAllText(RwrPath,JsonSerializer.Serialize(rwrSettings));}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){rwrStatus.Text="RWR 设置保存失败";}}
    private void ClearRwr(){if(rwrBearings.Length==0)return;rwrBearings=[];UpdateTacticalMaps();}
    private void StopRwr(){rwrEpoch++;rwrEnabled=false;rwrTimer.Stop();rwrPicker?.Close();ClearRwr();rwrToggle.Content="开启本次 RWR 方位识别";rwrStatus.Text="RWR 已停止";}
    private async Task PollRwr()
    {
        if(!rwrEnabled || rwrBusy || airRadarBusy || closing || rwrSettings.Region==null)return;
        if(!IsVisible || !warThunderEnabled || preferences.Module!="warthunder" || rwrPicker!=null || airRadarPicker!=null || !GameMapCapture.TryGame(out var hwnd,out var game) || !GameMapCapture.Foreground(hwnd))
        {ClearRwr();rwrStatus.Text="非游戏前台／战雷模式，暂停采集";return;}
        var snapshot=warThunderSnapshot;
        if(snapshot is not{OwnPositionAvailable:true,Vehicle.Army:"air",Player:{Dx:double dx,Dy:double dy} own} || !double.IsFinite(dx+dy) || Math.Abs(dx)+Math.Abs(dy)<.001 || DateTimeOffset.UtcNow-snapshot.Time>TimeSpan.FromSeconds(1))
        {ClearRwr();rwrStatus.Text="等待有效飞机位置、航向";return;}
        if(rwrVehicle.Length>0 && rwrVehicle!=snapshot.Vehicle.Type){rwrConfirmed=false;StopRwr();return;}rwrVehicle=snapshot.Vehicle.Type;
        var roi=GameMapCapture.Region(game,rwrSettings.Region);if(VisualRegionCovered(roi)){ClearRwr();rwrStatus.Text="RWR 被助手覆盖，暂停采集";return;}
        rwrBusy=true;long epoch=rwrEpoch;var watch=Stopwatch.StartNew();
        try
        {
            double heading=Math.Atan2(dx,-dy)*180/Math.PI;var exclusions=rwrSettings.Exclusions.ToArray();bool northUp=rwrSettings.NorthUp;
            var result=await Task.Run(()=>{if(!GameMapCapture.Foreground(hwnd))return ((CapturedGameMap?)null,Array.Empty<RwrBearing>());var frame=GameMapCapture.Capture(roi);return(frame,RwrProjection.Detect(frame.Pixels,frame.Width,frame.Height,heading,northUp,exclusions));});
            if(epoch!=rwrEpoch || !rwrEnabled || closing || !GameMapCapture.Foreground(hwnd))return;
            if(warThunderSnapshot?.MapKey!=snapshot.MapKey || DateTimeOffset.UtcNow-snapshot.Time>TimeSpan.FromSeconds(1)){ClearRwr();return;}
            rwrBearings=result.Item2;rwrPreview.Children.Clear();
            if(result.Item1!=null)rwrPreview.Children.Add(new Image{Source=result.Item1.Image,Width=180,Height=180,Stretch=Stretch.Fill});
            foreach(var area in exclusions){var mask=new System.Windows.Shapes.Rectangle{Width=area.Width*180,Height=area.Height*180,Stroke=Brushes.Yellow};Canvas.SetLeft(mask,area.X*180);Canvas.SetTop(mask,area.Y*180);rwrPreview.Children.Add(mask);}
            rwrTimer.Interval=TimeSpan.FromMilliseconds(watch.ElapsedMilliseconds>100?2000:1000);
            rwrStatus.Text=$"{rwrBearings.Length} 个未分类方位候选 · {watch.ElapsedMilliseconds}ms · 距离／高度未知";UpdateTacticalMaps();
        }
        catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.ExternalException){ClearRwr();rwrStatus.Text="RWR 采集失败，未生成方位";}
        finally{rwrBusy=false;}
    }
}
