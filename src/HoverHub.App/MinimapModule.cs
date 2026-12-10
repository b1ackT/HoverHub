using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private MinimapWindow? minimapWindow;
    private bool syncingMinimap, minimapEditing, minimapLoading;
    private string minimapMapKey = "";
    private DateTimeOffset minimapRetry;
    private CancellationTokenSource? minimapImageCancellation;
    private void InitializeMinimap()
    {
        if (!double.IsFinite(preferences.MinimapSize) || preferences.MinimapSize is < 180 or > 800) preferences.MinimapSize=300;
        if (!double.IsFinite(preferences.MinimapLeft) || !double.IsFinite(preferences.MinimapTop)) preferences.MinimapPositionCustom=false;
        SyncMinimapControls();
        InitializeMapGuides();
        IsVisibleChanged += (_,_) => UpdateMinimap();
    }
    private void EnsureMinimap()
    {
        if(minimapWindow!=null) return;
        var window=new MinimapWindow(); nint tracked=0;
        window.SourceInitialized += (_,_) => { tracked=new WindowInteropHelper(window).Handle; foreground?.Track(tracked); };
        window.Closed += (_,_) => foreground?.Untrack(tracked);
        window.Moved += SaveMinimapPosition; window.FinishEditing += () => SetMinimapEditing(false);
        window.TacticalModeChanged+=enabled=>tactical3DCheck.IsChecked=enabled;
        window.CameraChanged+=ApplyTacticalCamera;
        window.CameraInteractionChanged+=enabled=>tacticalInteractCheck.IsChecked=enabled;
        window.GuideModeChanged += active => { foreground?.AllowActivation(tracked,active); ApplyMinimapVisuals(); UpdateMinimap(); };
        window.StudyPointPicked += (point,remove) => PickMapStudyPoint(point,remove);
        minimapWindow=window;
    }
    private void SyncMinimapControls()
    {
        if(MinimapEnabledCheck==null) return;
        syncingMinimap=true; MinimapEnabledCheck.IsChecked=preferences.MinimapEnabled; MinimapSizeSlider.Value=preferences.MinimapSize;
        MinimapPositionButton.Content=minimapEditing ? "完成定位" : "拖动定位"; syncingMinimap=false;
    }
    private void ApplyMinimapVisuals()
    {
        if(minimapWindow==null) return;
        var work=OverlayArea(minimapWindow,preferences.OverlayPositions.GetValueOrDefault("map"));
        minimapWindow.Width=minimapWindow.GuideMode ? Math.Min(work.Width,Math.Max(460,preferences.MinimapSize)) : preferences.MinimapSize;
        minimapWindow.Height=minimapWindow.GuideMode ? Math.Min(work.Height,Math.Max(560,preferences.MinimapSize)) : preferences.MinimapSize;
        minimapWindow.Opacity=1;
        minimapWindow.Surface.Corners=preferences.CornerPercent;
        minimapWindow.Surface.ShowMapImage=preferences.WarThunderMapBackdrop;
        minimapWindow.Surface.BackgroundAlpha=preferences.WindowOpacityPercent/100;
        var bounds=preferences.MinimapPositionCustom ? new Rect(SystemParameters.VirtualScreenLeft,SystemParameters.VirtualScreenTop,SystemParameters.VirtualScreenWidth,SystemParameters.VirtualScreenHeight) : work;
        if(overlayEditing!="map"&&!preferences.OverlayPositions.ContainsKey("map")){
        minimapWindow.Left=Math.Clamp(preferences.MinimapPositionCustom ? preferences.MinimapLeft : work.Right-minimapWindow.Width-20,bounds.Left,Math.Max(bounds.Left,bounds.Right-minimapWindow.Width));
        minimapWindow.Top=Math.Clamp(preferences.MinimapPositionCustom ? preferences.MinimapTop : work.Bottom-minimapWindow.Height-20,bounds.Top,Math.Max(bounds.Top,bounds.Bottom-minimapWindow.Height));}
        ApplyOverlayPosition(minimapWindow,"map");
    }
    private void UpdateMinimap()
    {
        if(MinimapStatusText==null) return;
        if (preferences.Module != "warthunder" || (!warThunderEnabled && !minimapEditing && minimapWindow?.GuideMode != true)
            || (!preferences.MinimapEnabled && !minimapEditing&&!ReturnMapActive) || !IsVisible || editingLayout)
        { minimapWindow?.Hide(); return; }
        if(minimapWindow?.IsVisible==true&&!minimapEditing&&!UiDue("minimap",100,250))return;
        EnsureMinimap(); ApplyMinimapVisuals();
        var snapshot=warThunderEnabled ? warThunderSnapshot : null;
        minimapWindow!.Surface.Snapshot=snapshot;minimapWindow.SetReturnRoute(Volatile.Read(ref returnFrame));
        RefreshMapGuidePins(snapshot);UpdateTacticalMaps();
        string key=snapshot?.MapValid==true ? snapshot.MapKey : "";
        if(key!=minimapMapKey)
        {
            minimapMapKey=key; minimapWindow.Surface.MapImage=null; minimapRetry=DateTimeOffset.MinValue;
            minimapImageCancellation?.Cancel();
        }
        if(key.Length>0 && minimapWindow.Surface.MapImage==null && !minimapLoading && DateTimeOffset.UtcNow>=minimapRetry)
            _=LoadMinimapImage(key);
        MinimapStatusText.Text=minimapWindow.GuideMode ? "Minimap 教学模式 · 返回实时小地图恢复鼠标穿透" : key.Length==0 ? "等待连接有效地图；可先连接 8111 数据。" : minimapWindow.Surface.MapImage==null ? "底图加载中或暂不可用；保留地图对象网格。" : snapshot?.OwnPositionAvailable!=true?"底图已加载 · 游戏未返回自身位置，定位／导航不可用":"地图底图已加载 · 与 Ghost 独立显示";
        if(!minimapWindow.IsVisible) minimapWindow.Show();
        minimapWindow.Surface.InvalidateVisual();
    }
    private async Task LoadMinimapImage(string key)
    {
        minimapLoading=true; minimapImageCancellation?.Dispose();
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        minimapImageCancellation=cancel;
        try
        {
            byte[]? bytes=await warThunder.ReadMapImageAsync(cancel.Token);
            if(bytes==null || cancel.IsCancellationRequested || key!=minimapMapKey || minimapWindow==null) return;
            using var stream=new MemoryStream(bytes);
            var image=new BitmapImage(); image.BeginInit(); image.CacheOption=BitmapCacheOption.OnLoad; image.DecodePixelWidth=2048; image.StreamSource=stream; image.EndInit();
            if(image.PixelWidth>4096 || image.PixelHeight>4096) return;
            image.Freeze(); minimapWindow.Surface.MapImage=image; minimapWindow.Surface.InvalidateVisual();UpdateTacticalMaps();
            MinimapStatusText.Text="地图底图已加载 · 与 Ghost 独立显示";
        }
        catch(OperationCanceledException) { }
        catch(Exception ex) when(ex is NotSupportedException or IOException or ArgumentException or System.Runtime.InteropServices.COMException) { }
        finally { minimapLoading=false; minimapRetry=key==minimapMapKey && !cancel.IsCancellationRequested ? DateTimeOffset.UtcNow.AddSeconds(5) : DateTimeOffset.MinValue; if(ReferenceEquals(minimapImageCancellation,cancel)) minimapImageCancellation=null; }
    }
    private void SaveMinimapPosition()
    {
        if(minimapWindow==null) return;
        preferences.MinimapPositionCustom=true; preferences.MinimapLeft=minimapWindow.Left; preferences.MinimapTop=minimapWindow.Top;
        SaveOverlayPosition(minimapWindow,"map");
        ApplyMinimapVisuals(); preferences.MinimapLeft=minimapWindow.Left; preferences.MinimapTop=minimapWindow.Top; preferences.Save();
    }
    private void SuspendMinimap()
    {
        minimapImageCancellation?.Cancel();
        minimapEditing=false;
        if(minimapWindow!=null)
        {
            minimapWindow.Edit(false);
            minimapWindow.EditStudy(false);
            if(minimapWindow.GuideMode) minimapWindow.CloseGuide();
            minimapWindow.Surface.Snapshot=null;
            minimapWindow.Hide();
        }
        SyncMinimapControls();
    }
    private void SetMinimapEditing(bool editing)
    {
        if(minimapWindow?.GuideMode==true) minimapWindow.CloseGuide();
        if(minimapWindow?.StudyEditing==true) minimapWindow.EditStudy(false);
        minimapEditing=editing;
        if(editing) { UpdateMinimap(); minimapWindow!.Edit(true); }
        else { SaveMinimapPosition(); minimapWindow?.Edit(false); UpdateMinimap(); }
        SyncMinimapControls();
    }
    private void MinimapEnabledChanged(object sender,RoutedEventArgs e)
    {
        if(syncingMinimap || !IsLoaded) return;
        preferences.MinimapEnabled=MinimapEnabledCheck.IsChecked==true;
        if(!preferences.MinimapEnabled && minimapWindow?.GuideMode==true) minimapWindow.CloseGuide();
        if(!preferences.MinimapEnabled && minimapWindow?.StudyEditing==true) minimapWindow.EditStudy(false);
        if(!preferences.MinimapEnabled && minimapEditing) SetMinimapEditing(false);
        preferences.Save(); UpdateMinimap();
    }
    private void MinimapSizeChanged(object sender,RoutedPropertyChangedEventArgs<double> e)
    {
        if(syncingMinimap || !IsLoaded) return;
        preferences.MinimapSize=MinimapSizeSlider.Value; ApplyMinimapVisuals(); QueueInformationSave();
    }
    private void MinimapPositionClick(object sender,RoutedEventArgs e) => SetMinimapEditing(!minimapEditing);
    private void MinimapResetClick(object sender,RoutedEventArgs e) { preferences.MinimapPositionCustom=false; preferences.Save(); ApplyMinimapVisuals(); }
    private void CleanupMinimap() { minimapImageCancellation?.Cancel(); minimapWindow?.Close(); }
    private void RegisterMinimapCommands()
    {
        RegisterMapGuideCommands();
        router.Register("minimap.status","独立小地图状态",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"小地图状态",new { enabled=preferences.MinimapEnabled,visible=minimapWindow?.IsVisible==true,size=preferences.MinimapSize,mapKey=minimapMapKey,imageLoaded=minimapWindow?.Surface.MapImage!=null,editing=minimapEditing }),ct));
        router.Register("minimap.configure","独立小地图开关和尺寸",(r,ct)=>OnUi(r,()=>
        {
            if(r.String("value") is string value && value is not ("on" or "off")) return CommandResult.Fail(r,"invalid_arguments","value 为 on/off。");
            double size=preferences.MinimapSize;
            if(r.String("size")!=null && (!TryNumber(r,"size",out size) || size is <180 or >800)) return CommandResult.Fail(r,"invalid_arguments","size 为180–800。");
            preferences.MinimapSize=size; if(r.String("value") is string mode) preferences.MinimapEnabled=mode=="on";
            if(!preferences.MinimapEnabled && minimapEditing) SetMinimapEditing(false);
            preferences.Save(); SyncMinimapControls(); UpdateMinimap(); return CommandResult.Ok(r,"独立小地图设置已保存。");
        },ct));
    }
}
