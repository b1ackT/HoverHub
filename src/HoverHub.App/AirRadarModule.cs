using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using HoverHub.Core;

namespace HoverHub.App;

internal sealed class AirRadarSettings
{
    public NormalizedArea? Region { get; set; }
    public AirRadarCalibration Calibration { get; set; }=new();
    public List<NormalizedArea> Exclusions { get; set; }=[];
    public bool AxesConfirmed { get; set; }
    public double ViewYaw { get; set; }=25;
    public double ViewPitch { get; set; }=45;
    public double ViewRoll { get; set; }
    public double ViewZoom { get; set; }=1;
    public bool ViewFollowPlayer { get; set; }=true;
    public bool FitRadarScale {get;set;}
    public bool ShowDistanceVectors {get;set;}=true;
    public bool ShowMotionVectors {get;set;}=true;
}
public partial class MainWindow
{
    private AirRadarSettings airRadarSettings=new();
    private bool airRadarEnabled,airRadarBusy,airRadarMaskEditing;
    private long airRadarEpoch;
    private string airRadarVehicle="";
    private AirRadarContact[] airRadarContacts=[];
    private readonly DispatcherTimer airRadarTimer=new(){Interval=TimeSpan.FromMilliseconds(500)};
    private readonly TextBlock airRadarStatus=new(){Text="默认关闭 · 未校准",TextWrapping=TextWrapping.Wrap,FontSize=10};
    private readonly Button airRadarEnableButton=new(){Content="开启本次雷达截图识别",Margin=new Thickness(0,6,0,6)};
    private readonly Canvas airRadarPreview=new(){Width=280,Height=180,Background=Brushes.Black,ClipToBounds=true};
    private System.Windows.Media.Imaging.BitmapSource? airRadarFrame;
    private VisualMapDetection[] airRadarDetections=[];
    private GameMapRegionPicker? airRadarPicker;
    private readonly TacticalMap3DSurface tacticalMapPreview=new(){Height=270,HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly CheckBox tactical3DCheck=new(){Content="独立 Minimap 使用 3D 战术视图",Margin=new Thickness(0,6,0,6)};
    private readonly CheckBox airRadarAxesCheck=new(){Content="已核对 B 扫方向／量程，当前为水平稳定扫描",Margin=new Thickness(0,6,0,6)};
    private readonly CheckBox tacticalInteractCheck=new(){Content="操作独立 3D 地图（完成后关闭以恢复穿透）",Margin=new Thickness(0,0,0,6)};
    private readonly DispatcherTimer tacticalCameraSaveTimer=new(){Interval=TimeSpan.FromMilliseconds(400)};
    private readonly AirRadarTracks airRadarTracks=new();
    private readonly Dictionary<string,Slider> airRadarCalibrationSliders=[];
    private Slider? tacticalYawSlider,tacticalPitchSlider,tacticalRollSlider,tacticalZoomSlider;
    private CheckBox? tacticalFollowCheck,tacticalFitCheck;
    private bool syncingTacticalCamera;
    private string AirRadarSettingsPath=>Path.Combine(FileLog.DirectoryPath,"air-radar-settings.json");
    private void InitializeAirRadar()
    {
        try{if(File.Exists(AirRadarSettingsPath) && new FileInfo(AirRadarSettingsPath).Length<32768)airRadarSettings=JsonSerializer.Deserialize<AirRadarSettings>(File.ReadAllText(AirRadarSettingsPath))??new();}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException){}
        if(airRadarSettings.Calibration?.Valid!=true)airRadarSettings.Calibration=new();
        if(airRadarSettings.Region?.Valid!=true)airRadarSettings.Region=null;
        airRadarSettings.Exclusions=(airRadarSettings.Exclusions??[]).Where(x=>x?.Valid==true).Take(32).ToList();
        airRadarSettings.ViewYaw=double.IsFinite(airRadarSettings.ViewYaw)?Math.Clamp(airRadarSettings.ViewYaw,0,360):25;
        airRadarSettings.ViewPitch=double.IsFinite(airRadarSettings.ViewPitch)?Math.Clamp(airRadarSettings.ViewPitch,-89,89):45;
        airRadarSettings.ViewRoll=double.IsFinite(airRadarSettings.ViewRoll)?Math.Clamp(airRadarSettings.ViewRoll,-180,180):0;
        airRadarSettings.ViewZoom=double.IsFinite(airRadarSettings.ViewZoom)?Math.Clamp(airRadarSettings.ViewZoom,.25,12):1;
        tacticalCameraSaveTimer.Tick+=(_,_)=>{tacticalCameraSaveTimer.Stop();SaveAirRadar();};
        tacticalMapPreview.CameraChanged+=ApplyTacticalCamera;
        var body=new StackPanel{Margin=new Thickness(0,8,0,0)};
        body.Children.Add(new TextBlock{Text="机载雷达 B 扫描实验方案：框内横轴为左右方位，纵轴为斜距（上远下近），先排除长网格／扫描线，再提取绿色／黄绿色实心目标头；小闭合框作为锁定样式候选。请只框扫描坐标区，不含外侧文字，光标与友机仍需核对。换量程／扫描模式后必须重新校准。",FontSize=10,TextWrapping=TextWrapping.Wrap});
        airRadarSettings.AxesConfirmed=false;airRadarAxesCheck.IsChecked=false;
        airRadarAxesCheck.Click+=(_,_)=>{airRadarSettings.AxesConfirmed=airRadarAxesCheck.IsChecked==true;if(!airRadarSettings.AxesConfirmed)StopAirRadar();};body.Children.Add(airRadarAxesCheck);
        airRadarEnableButton.Click+=(_,_)=>{if(airRadarEnabled)StopAirRadar();else if(airRadarSettings.Region==null)PickAirRadar();else StartAirRadar();};body.Children.Add(airRadarEnableButton);
        var pick=new Button{Content="框选机载雷达有效坐标区",Margin=new Thickness(0,0,0,6)};pick.Click+=(_,_)=>PickAirRadar();body.Children.Add(pick);
        void Number(string label,double value,double min,double max,Action<double> set,string? key=null)
        {
            var caption=new TextBlock{Text=label+"："+value.ToString("0.#"),FontSize=10,Margin=new Thickness(0,6,0,0)};body.Children.Add(caption);
            var slider=new Slider{Minimum=min,Maximum=max,Value=value};slider.ValueChanged+=(_,_)=>{set(slider.Value);caption.Text=label+"："+slider.Value.ToString("0.#");airRadarSettings.AxesConfirmed=false;airRadarAxesCheck.IsChecked=false;SaveAirRadar();ClearAirRadarContacts();};body.Children.Add(slider);if(key!=null)airRadarCalibrationSliders[key]=slider;
        }
        Number("显示量程上限 km",airRadarSettings.Calibration.RangeMeters/1000,.5,200,value=>airRadarSettings.Calibration=airRadarSettings.Calibration with{RangeMeters=value*1000},"range");
        Number("横轴显示总角度 °（不是扫描宽度）",airRadarSettings.Calibration.AzimuthDegrees,5,180,value=>airRadarSettings.Calibration=airRadarSettings.Calibration with{AzimuthDegrees=value},"display");
        Number("当前扫描宽度 °",airRadarSettings.Calibration.ScanAzimuthDegrees,5,180,value=>airRadarSettings.Calibration=airRadarSettings.Calibration with{ScanAzimuthDegrees=value},"scan");
        Number("当前扫描高度 °",airRadarSettings.Calibration.ScanElevationDegrees,1,90,value=>airRadarSettings.Calibration=airRadarSettings.Calibration with{ScanElevationDegrees=value},"vertical");
        var preset=new Button{Content="按当前截图设置：74km／显示±60°／扫描60°×15°",Margin=new Thickness(0,6,0,6)};
        preset.Click+=(_,_)=>ApplyObservedRadarScale();body.Children.Add(preset);
        body.Children.Add(new TextBlock{Text="量程和模式目前需要手动核对，尚未自动识别雷达文字。更改刻度后停止投影，重新确认再开启；扫描高度不等于目标仰角或目标高度。",FontSize=10,TextWrapping=TextWrapping.Wrap});
        Number("雷达中心相对机头偏角 °",airRadarSettings.Calibration.CenterOffsetDegrees,-180,180,value=>airRadarSettings.Calibration=airRadarSettings.Calibration with{CenterOffsetDegrees=value});
        var elevation=new CheckBox{Content="已确认当前垂直扫描范围（否则高度未知）",IsChecked=airRadarSettings.Calibration.ElevationCalibrated,Margin=new Thickness(0,6,0,0)};
        elevation.Click+=(_,_)=>{airRadarSettings.Calibration=airRadarSettings.Calibration with{ElevationCalibrated=elevation.IsChecked==true};SaveAirRadar();ClearAirRadarContacts();};body.Children.Add(elevation);
        Number("垂直扫描中心仰角 °",airRadarSettings.Calibration.ElevationCenterDegrees,-45,45,value=>airRadarSettings.Calibration=airRadarSettings.Calibration with{ElevationCenterDegrees=value});
        Number("垂直扫描半宽 °",airRadarSettings.Calibration.ElevationHalfWidthDegrees,0,45,value=>airRadarSettings.Calibration=airRadarSettings.Calibration with{ElevationHalfWidthDegrees=value});
        var mask=new CheckBox{Content="点击预览排除静态符号（最多32处）",Margin=new Thickness(0,8,0,6)};mask.Click+=(_,_)=>airRadarMaskEditing=mask.IsChecked==true;body.Children.Add(mask);
        body.Children.Add(airRadarPreview);
        airRadarPreview.MouseLeftButtonUp+=(_,e)=>
        {
            if(!airRadarMaskEditing || airRadarSettings.Exclusions.Count>=32)return;
            var p=e.GetPosition(airRadarPreview);airRadarSettings.Exclusions.Add(new(Math.Clamp(p.X/280-.025,0,.95),Math.Clamp(p.Y/180-.025,0,.95),.05,.05));SaveAirRadar();ClearAirRadarContacts();DrawAirRadarPreview();
        };
        var clear=new Button{Content="清空排除区",Margin=new Thickness(0,6,0,6)};clear.Click+=(_,_)=>{airRadarSettings.Exclusions.Clear();SaveAirRadar();DrawAirRadarPreview();};body.Children.Add(clear);
        body.Children.Add(airRadarStatus);
        body.Children.Add(new TextBlock{Text="橙色为未分类雷达候选，不代表已确认敌机。虚线按扫描中心角估计，扇区为位置范围，标注为斜距。仅适合已核对的水平／稳定扫描；未补偿机身滚转、俯仰及天线姿态。未知高度不作确定高度。",FontSize=10,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,0)});
        WarThunderPanel.Children.Add(new Expander{Header="飞机雷达截图 → 地图范围 · 实验／默认关闭",Content=body,Margin=new Thickness(0,0,0,14)});
        var view=new StackPanel{Margin=new Thickness(0,8,0,0)};view.Children.Add(tacticalMapPreview);
        CheckBox ViewToggle(string label,bool current,Action<bool> set)
        {var box=new CheckBox{Content=label,IsChecked=current,Margin=new Thickness(0,6,0,6)};box.Click+=(_,_)=>{set(box.IsChecked==true);SaveAirRadar();UpdateTacticalMaps();};view.Children.Add(box);return box;}
        tacticalFitCheck=ViewToggle("地图基础尺度跟随雷达量程（仍可缩放旋转）",airRadarSettings.FitRadarScale,value=>airRadarSettings.FitRadarScale=value);
        ViewToggle("橙色：自机→目标距离／方位向量",airRadarSettings.ShowDistanceVectors,value=>airRadarSettings.ShowDistanceVectors=value);
        ViewToggle("蓝色：水平运动向量估计（需连续观测）",airRadarSettings.ShowMotionVectors,value=>airRadarSettings.ShowMotionVectors=value);
        tactical3DCheck.Click+=(_,_)=>{EnsureMinimap();if(minimapWindow!.GuideMode)minimapWindow.CloseGuide();minimapWindow.Tactical3D=tactical3DCheck.IsChecked==true;UpdateMinimap();};view.Children.Add(tactical3DCheck);
        var showMap=new Button{Content="显示独立地图（不会开启 Ghost）"};showMap.Click+=async(_,_)=>await ExecuteAsync("minimap.configure",new{value="on"});view.Children.Add(showMap);
        Slider Camera(string label,double value,double min,double max,Action<double> set)
        {
            var text=new TextBlock{Text=label+"："+value.ToString("0.##"),FontSize=10,Margin=new Thickness(0,6,0,0)};view.Children.Add(text);
            var slider=new Slider{Minimum=min,Maximum=max,Value=value};slider.ValueChanged+=(_,_)=>{text.Text=label+"："+slider.Value.ToString("0.##");if(syncingTacticalCamera)return;set(slider.Value);ScheduleTacticalCameraSave();UpdateTacticalMaps();};view.Children.Add(slider);return slider;
        }
        tacticalZoomSlider=Camera("缩放倍率",airRadarSettings.ViewZoom,.25,12,value=>airRadarSettings.ViewZoom=value);
        tacticalYawSlider=Camera("Z 轴 · 左右旋转 °",airRadarSettings.ViewYaw,0,360,value=>airRadarSettings.ViewYaw=value);
        tacticalPitchSlider=Camera("X 轴 · 俯仰角 °",airRadarSettings.ViewPitch,-89,89,value=>airRadarSettings.ViewPitch=value);
        tacticalRollSlider=Camera("Y 轴 · 侧倾 °",airRadarSettings.ViewRoll,-180,180,value=>airRadarSettings.ViewRoll=value);
        tacticalFollowCheck=new CheckBox{Content="以自身位置和高度为旋转中心",IsChecked=airRadarSettings.ViewFollowPlayer,Margin=new Thickness(0,6,0,6)};
        tacticalFollowCheck.Click+=(_,_)=>ApplyTacticalCamera(CurrentTacticalCamera with{FollowPlayer=tacticalFollowCheck.IsChecked==true});view.Children.Add(tacticalFollowCheck);
        var cameraButtons=new WrapPanel();
        void CameraButton(string label,Action action){var button=new Button{Content=label,Margin=new Thickness(0,0,4,6),Padding=new Thickness(9,4,9,4)};button.Click+=(_,_)=>action();cameraButtons.Children.Add(button);}
        CameraButton("＋",()=>ApplyTacticalCamera(CurrentTacticalCamera with{Zoom=airRadarSettings.ViewZoom*1.25}));
        CameraButton("－",()=>ApplyTacticalCamera(CurrentTacticalCamera with{Zoom=airRadarSettings.ViewZoom/1.25}));
        CameraButton("回正并居中",()=>ApplyTacticalCamera(new()));view.Children.Add(cameraButtons);
        tacticalInteractCheck.Click+=async(_,_)=>
        {
            bool enabled=tacticalInteractCheck.IsChecked==true;EnsureMinimap();
            if(enabled){if(minimapWindow!.GuideMode)minimapWindow.CloseGuide();minimapWindow!.Tactical3D=true;await ExecuteAsync("minimap.configure",new{value="on"});}
            minimapWindow!.SetTacticalInteraction(enabled && minimapWindow.IsVisible);
        };view.Children.Add(tacticalInteractCheck);
        view.Children.Add(new TextBlock{Text="预览内滚轮缩放；左键拖动调左右／俯仰；右键或 Shift＋左键拖动调侧倾。独立地图须先打开操作开关，默认继续穿透游戏输入。",FontSize=10,TextWrapping=TextWrapping.Wrap});
        view.Children.Add(new TextBlock{Text="正交 3D 战术投影；底图平面仅作坐标基准，不代表真实地形高程。自机高度取 8111；其他标记无高度时不绘制成确定的空中位置。",FontSize=10,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,0)});
        var expander=new Expander{Header="3D 战术地图 · 高度与位置范围",Content=view,Margin=new Thickness(0,0,0,14)};
        expander.Expanded+=async(_,_)=>
        {
            if(warThunderSnapshot is {MapValid:true,MapKey:{Length:>0} key} && warThunderEnabled)
            {
                EnsureMinimap();if(minimapWindow!.Surface.MapImage==null && !minimapLoading){minimapMapKey=key;await LoadMinimapImage(key);}
            }
            UpdateTacticalMaps();
        };WarThunderPanel.Children.Add(expander);
        airRadarTimer.Tick+=async(_,_)=>await PollAirRadar();
        router.Register("radar.air.status","机载雷达截图与投影状态",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"机载雷达状态",new{enabled=airRadarEnabled,calibrated=airRadarSettings.Region!=null,count=airRadarContacts.Length,calibration=airRadarSettings.Calibration,state=airRadarStatus.Text}),ct));
        router.Register("radar.air.scale.observed","应用已观察的 TWS 74km／显示120°／扫描60°×15°刻度，不开启截图",(r,ct)=>OnUi(r,()=>{ApplyObservedRadarScale();return CommandResult.Ok(r,"刻度已更新，请重新核对坐标区后开启截图。");},ct));
    }
    private void ApplyObservedRadarScale()
    {
        StopAirRadar();
        airRadarSettings.Calibration=airRadarSettings.Calibration with{RangeMeters=74000,AzimuthDegrees=120,ScanAzimuthDegrees=60,ScanElevationDegrees=15,ElevationCalibrated=false};
        foreach(var pair in new[]{("range",74d),("display",120d),("scan",60d),("vertical",15d)})if(airRadarCalibrationSliders.TryGetValue(pair.Item1,out var slider))slider.Value=pair.Item2;
        airRadarSettings.FitRadarScale=true;if(tacticalFitCheck!=null)tacticalFitCheck.IsChecked=true;airRadarSettings.AxesConfirmed=false;airRadarAxesCheck.IsChecked=false;SaveAirRadar();ClearAirRadarContacts();
        airRadarStatus.Text="已按所见 TWS 刻度设置：74km，横轴±60°，扫描60°×15°；需要重新核对，未开启截图。";
    }
    private void SaveAirRadar(){try{Directory.CreateDirectory(FileLog.DirectoryPath);File.WriteAllText(AirRadarSettingsPath,JsonSerializer.Serialize(airRadarSettings));}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){airRadarStatus.Text="设置保存失败";}}
    private void ClearAirRadarContacts(){airRadarTracks.Clear();airRadarContacts=[];UpdateTacticalMaps();}
    private void StartAirRadar(){if(!airRadarSettings.AxesConfirmed){airRadarStatus.Text="请先核对 B 扫方向、量程和水平稳定扫描条件";return;}airRadarEnabled=true;airRadarVehicle="";airRadarEnableButton.Content="停止本次雷达截图识别";if(FileLog.TestDirectoryOverride==null)airRadarTimer.Start();}
    private void StopAirRadar(){if(tacticalCameraSaveTimer.IsEnabled){tacticalCameraSaveTimer.Stop();SaveAirRadar();}airRadarEpoch++;airRadarEnabled=false;airRadarTimer.Stop();airRadarPicker?.Close();ClearAirRadarContacts();airRadarEnableButton.Content="开启本次雷达截图识别";airRadarStatus.Text="截图识别已停止";}
    private void PickAirRadar()
    {
        if(airRadarPicker!=null)return;
        if(!GameMapCapture.TryGame(out _,out var game)){airRadarStatus.Text="请先显示游戏窗口";return;}
        var picker=new GameMapRegionPicker(game,area=>{airRadarSettings.Region=area;airRadarSettings.Exclusions.Clear();SaveAirRadar();StartAirRadar();},"框选 B 扫描坐标区：不含外侧数字和按钮 · 上远下近 · 右键取消");
        airRadarPicker=picker;picker.Closed+=(_,_)=>airRadarPicker=null;picker.Show();
    }
    private async Task PollAirRadar()
    {
        if(airRadarBusy || rwrBusy || !airRadarEnabled || airRadarSettings.Region==null || closing)return;
        if(!airRadarSettings.AxesConfirmed){StopAirRadar();airRadarStatus.Text="雷达刻度已改变，请核对后重新开启";return;}
        if(!IsVisible || !warThunderEnabled || preferences.Module!="warthunder" || airRadarPicker!=null || !GameMapCapture.TryGame(out var hwnd,out var game) || !GameMapCapture.Foreground(hwnd))
        {airRadarStatus.Text="游戏／战雷模式不在前台，采集暂停";ClearAirRadarContacts();return;}
        var snapshot=warThunderSnapshot;
        if(snapshot is not{OwnPositionAvailable:true,Vehicle.Valid:true,Vehicle.Army:"air"} || AirRadarProjection.MapMeters(snapshot)==null)
        {airRadarStatus.Text="等待有效飞机位置、航向和地图比例";ClearAirRadarContacts();return;}
        if(airRadarVehicle.Length>0 && airRadarVehicle!=snapshot.Vehicle.Type){StopAirRadar();airRadarSettings.AxesConfirmed=false;airRadarAxesCheck.IsChecked=false;airRadarStatus.Text="载具已变化，请重新校准量程和雷达模式";return;}
        airRadarVehicle=snapshot.Vehicle.Type;var roi=GameMapCapture.Region(game,airRadarSettings.Region);
        if(VisualRegionCovered(roi)){airRadarStatus.Text="助手窗口覆盖了雷达框，请移开后继续";ClearAirRadarContacts();return;}
        airRadarBusy=true;long epoch=airRadarEpoch;var watch=Stopwatch.StartNew();
        try
        {
            var exclusions=airRadarSettings.Exclusions.ToArray();
            var result=await Task.Run(()=>{if(!GameMapCapture.Foreground(hwnd))return ((CapturedGameMap?)null,Array.Empty<VisualMapDetection>());var frame=GameMapCapture.Capture(roi);return(frame,AirRadarProjection.DetectGreen(frame.Pixels,frame.Width,frame.Height,exclusions));});
            if(epoch!=airRadarEpoch || closing || !airRadarEnabled || result.Item1==null || !GameMapCapture.Foreground(hwnd))return;
            airRadarFrame=result.Item1.Image;airRadarDetections=result.Item2;
            bool visible=false;var pixels=result.Item1.Pixels;for(int i=0;i<pixels.Length;i+=4)if(pixels[i]>20 || pixels[i+1]>20 || pixels[i+2]>20){visible=true;break;}
            if(!visible){airRadarStatus.Text="采集画面为黑屏，无法识别；可尝试无边框模式";ClearAirRadarContacts();DrawAirRadarPreview();return;}
            if(result.Item2.Length>=16){airRadarStatus.Text="候选过多，可能识别了网格／文字，请调整框或排除静态符号";ClearAirRadarContacts();DrawAirRadarPreview();return;}
            if(warThunderSnapshot?.MapKey!=snapshot.MapKey || DateTimeOffset.UtcNow-snapshot.Time>TimeSpan.FromSeconds(1)){ClearAirRadarContacts();return;}
            var projected=result.Item2.Select(x=>AirRadarProjection.Project(x,airRadarSettings.Calibration,snapshot)).OfType<AirRadarContact>().ToArray();
            var meters=AirRadarProjection.MapMeters(snapshot)!.Value;
            airRadarContacts=airRadarTracks.Observe(projected,DateTimeOffset.UtcNow,meters.Width,meters.Height);
            airRadarTimer.Interval=TimeSpan.FromMilliseconds(watch.ElapsedMilliseconds>120?1000:500);
            airRadarStatus.Text=$"候选 {airRadarContacts.Length} · 斜距量程 {airRadarSettings.Calibration.RangeMeters/1000:0.#} km · 采集 {watch.ElapsedMilliseconds}ms · 高度{(airRadarSettings.Calibration.ElevationCalibrated?"为扫描范围估计":"未知，同高投影仅作示意")}";
            DrawAirRadarPreview();UpdateTacticalMaps();
        }
        catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.ExternalException){airRadarStatus.Text="当前画面不能采集，未推算任何位置";ClearAirRadarContacts();}
        finally{airRadarBusy=false;}
    }
    private void DrawAirRadarPreview()
    {
        airRadarPreview.Children.Clear();if(airRadarFrame!=null)airRadarPreview.Children.Add(new Image{Source=airRadarFrame,Width=280,Height=180,Stretch=Stretch.Fill,IsHitTestVisible=false});
        foreach(var area in airRadarSettings.Exclusions)
        {var box=new System.Windows.Shapes.Rectangle{Width=area.Width*280,Height=area.Height*180,Stroke=Brushes.Yellow,StrokeThickness=1,IsHitTestVisible=false};Canvas.SetLeft(box,area.X*280);Canvas.SetTop(box,area.Y*180);airRadarPreview.Children.Add(box);}
        foreach(var detection in airRadarDetections)
        {var dot=new System.Windows.Shapes.Ellipse{Width=10,Height=10,Stroke=Brushes.OrangeRed,StrokeThickness=1,IsHitTestVisible=false};Canvas.SetLeft(dot,detection.X*280-5);Canvas.SetTop(dot,detection.Y*180-5);airRadarPreview.Children.Add(dot);}
    }
    private void UpdateTacticalMaps()
    {
        if(!UiDue("tactical",100,250))return;
        UpdateAdaptiveMap();
        tacticalMapPreview.ShowMapImage=preferences.WarThunderMapBackdrop;
        tacticalMapPreview.BackgroundAlpha=preferences.WindowOpacityPercent/100;
        var coverage=AirRadarProjection.Coverage(airRadarSettings.Calibration,warThunderEnabled?warThunderSnapshot:null,airRadarEnabled && airRadarSettings.AxesConfirmed);
        tacticalMapPreview.RwrBearings=rwrBearings;
        minimapWindow?.SetRwrBearings(rwrBearings);
        tacticalMapPreview.ConfigureRadarView(coverage,airRadarSettings.FitRadarScale,airRadarSettings.ShowDistanceVectors,airRadarSettings.ShowMotionVectors);
        minimapWindow?.ConfigureRadarView(coverage,airRadarSettings.FitRadarScale,airRadarSettings.ShowDistanceVectors,airRadarSettings.ShowMotionVectors);
        if(minimapWindow!=null){minimapWindow.Surface.RadarContacts=airRadarContacts;minimapWindow.Surface.InvalidateVisual();minimapWindow.UpdateTactical(warThunderEnabled?warThunderSnapshot:null,airRadarContacts,airRadarSettings.ViewYaw,airRadarSettings.ViewPitch,BoundTerrain,terrainFlipY,airRadarSettings.ViewZoom,airRadarSettings.ViewRoll,airRadarSettings.ViewFollowPlayer);}
        tacticalMapPreview.Update(warThunderEnabled?warThunderSnapshot:null,minimapWindow?.Surface.MapImage,airRadarContacts,airRadarSettings.ViewYaw,airRadarSettings.ViewPitch,BoundTerrain,terrainFlipY,airRadarSettings.ViewZoom,airRadarSettings.ViewRoll,airRadarSettings.ViewFollowPlayer);
    }
    private TacticalCamera CurrentTacticalCamera=>new(airRadarSettings.ViewZoom,airRadarSettings.ViewYaw,airRadarSettings.ViewPitch,airRadarSettings.ViewRoll,airRadarSettings.ViewFollowPlayer);
    private void ScheduleTacticalCameraSave(){tacticalCameraSaveTimer.Stop();tacticalCameraSaveTimer.Start();}
    private void ApplyTacticalCamera(TacticalCamera value)
    {
        manualMapUntil=DateTimeOffset.UtcNow.AddSeconds(12);
        var camera=value.Normalized();airRadarSettings.ViewZoom=camera.Zoom;airRadarSettings.ViewYaw=camera.Yaw;airRadarSettings.ViewPitch=camera.Pitch;airRadarSettings.ViewRoll=camera.Roll;airRadarSettings.ViewFollowPlayer=camera.FollowPlayer;
        syncingTacticalCamera=true;
        try{if(tacticalZoomSlider!=null)tacticalZoomSlider.Value=camera.Zoom;if(tacticalYawSlider!=null)tacticalYawSlider.Value=camera.Yaw;if(tacticalPitchSlider!=null)tacticalPitchSlider.Value=camera.Pitch;if(tacticalRollSlider!=null)tacticalRollSlider.Value=camera.Roll;if(tacticalFollowCheck!=null)tacticalFollowCheck.IsChecked=camera.FollowPlayer;}
        finally{syncingTacticalCamera=false;}
        ScheduleTacticalCameraSave();UpdateTacticalMaps();
    }
}
