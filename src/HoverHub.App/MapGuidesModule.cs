using System.IO;
using System.Windows;
using System.Windows.Controls;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private MapGuideNotebook? mapGuideNotebook;
    private ComboBox? mapGuideChoice;
    private TextBlock? mapGuideStatus;
    private Button? mapStudyEditButton;
    private void InitializeMapGuides()
    {
        mapGuideNotebook=new(Path.Combine(FileLog.DirectoryPath,"map-study-pins.json"));
        var body=new StackPanel { Margin=new Thickness(0,8,0,0) };
        body.Children.Add(new TextBlock { Text="教学来源：RATLINE 社区地图指南。手动选择地图，不从8111 generation猜测地图名称。",TextWrapping=TextWrapping.Wrap,FontSize=11,Margin=new Thickness(0,0,0,6) });
        mapGuideChoice=new ComboBox { ItemsSource=MapGuideCatalog.Items,SelectedItem=MapGuideCatalog.Find(mapGuideNotebook.MapId),Margin=new Thickness(0,0,0,6) };
        mapGuideChoice.SelectionChanged+=(_,_)=>
        {
            if(mapGuideChoice.SelectedItem is not MapGuide guide) return;
            mapGuideNotebook.Select(guide.Id);
            if(minimapWindow?.StudyEditing==true) minimapWindow.EditStudy(false);
            RefreshMapGuidePins(warThunderEnabled ? warThunderSnapshot : null);
        };
        body.Children.Add(mapGuideChoice);
        var buttons=new WrapPanel();
        void Button(string text,Action action,string? tip=null)
        {
            var button=new Button { Content=text,Margin=new Thickness(0,0,4,6),ToolTip=tip };
            button.Click+=(_,_)=>action(); buttons.Children.Add(button);
        }
        Button("在 Minimap 内看教学",()=>_=OpenSelectedMapGuide(),"仅主动打开时加载源站；教学视图可交互，会取得输入焦点。返回实时小地图后恢复鼠标穿透。");
        Button("将所选地图绑定当前底图",()=>BindCurrentStudyMap(),"请先核对当前地图；地图切换或程序重启后需要重新确认，避免将学习点放错地图。");
        mapStudyEditButton=new Button { Content="编辑自记学习点",Margin=new Thickness(0,0,4,6) };
        mapStudyEditButton.Click+=(_,_)=>SetMapStudyEditing(minimapWindow?.StudyEditing!=true);
        buttons.Children.Add(mapStudyEditButton); body.Children.Add(buttons);
        mapGuideStatus=new TextBlock { TextWrapping=TextWrapping.Wrap,FontSize=10 };
        body.Children.Add(mapGuideStatus);
        body.Children.Add(new TextBlock { Text="学习点由你在实时小地图上手工记录，紫色显示；左键添加，右键删除，完成后点击本页按钮。不会把教学位置当作敌人或复制源站坐标。",TextWrapping=TextWrapping.Wrap,FontSize=10,Margin=new Thickness(0,5,0,0) });
        WarThunderPanel.Children.Add(new Expander { Header="Minimap · 地图教学与自记点位",Content=body,Margin=new Thickness(0,0,0,14) });
        RefreshMapGuidePins(null);
    }
    private async Task OpenSelectedMapGuide()
    {
        if(mapGuideNotebook==null) return;
        if(minimapEditing) SetMinimapEditing(false);
        preferences.MinimapEnabled=true; preferences.Save(); SyncMinimapControls();
        UpdateMinimap();
        if(minimapWindow==null) return;
        await minimapWindow.OpenGuideAsync(MapGuideCatalog.Find(mapGuideNotebook.MapId)!);
    }
    private bool BindCurrentStudyMap()
    {
        string key=warThunderEnabled && warThunderSnapshot?.MapValid==true ? warThunderSnapshot.MapKey : "";
        if(mapGuideNotebook==null || !mapGuideNotebook.Bind(key))
        { if(mapGuideStatus!=null) mapGuideStatus.Text="当前没有有效8111地图；连接地图后手动核对并绑定。"; return false; }
        RefreshMapGuidePins(warThunderSnapshot); return true;
    }
    private void SetMapStudyEditing(bool editing)
    {
        if(mapGuideNotebook==null) return;
        string key=warThunderEnabled && warThunderSnapshot?.MapValid==true ? warThunderSnapshot.MapKey : "";
        if(editing && (key.Length==0 || mapGuideNotebook.ActiveTelemetryKey!=key))
        { if(mapGuideStatus!=null) mapGuideStatus.Text="请先核对地图名称，再点击“将所选地图绑定当前底图”。"; return; }
        if(editing)
        {
            if(minimapEditing) SetMinimapEditing(false);
            preferences.MinimapEnabled=true; preferences.Save(); SyncMinimapControls(); UpdateMinimap();
        }
        minimapWindow?.EditStudy(editing);
        RefreshMapGuidePins(warThunderEnabled ? warThunderSnapshot : null);
    }
    private void PickMapStudyPoint(Point point,bool remove)
    {
        if(mapGuideNotebook==null || warThunderSnapshot?.MapValid!=true || !warThunderEnabled) return;
        if(remove) mapGuideNotebook.RemoveNearest(warThunderSnapshot.MapKey,point.X,point.Y);
        else mapGuideNotebook.Add(warThunderSnapshot.MapKey,point.X,point.Y);
        RefreshMapGuidePins(warThunderSnapshot);
    }
    private void RefreshMapGuidePins(WarThunderSnapshot? snapshot)
    {
        if(mapGuideNotebook==null) return;
        string key=snapshot?.MapValid==true ? snapshot.MapKey : "";
        mapGuideNotebook.ObserveMap(key);
        bool bound=key.Length>0 && key==mapGuideNotebook.ActiveTelemetryKey;
        if(minimapWindow!=null)
        {
            if(!bound && minimapWindow.StudyEditing) minimapWindow.EditStudy(false);
            minimapWindow.Surface.StudyPins=mapGuideNotebook.Visible(key); minimapWindow.Surface.InvalidateVisual();
        }
        if(mapStudyEditButton!=null) mapStudyEditButton.Content=minimapWindow?.StudyEditing==true ? "完成学习点编辑" : "编辑自记学习点";
        if(mapGuideStatus!=null) mapGuideStatus.Text="所选教学："+MapGuideCatalog.Find(mapGuideNotebook.MapId)!.Name
            +(bound ? $" · 已手动绑定当前底图 · 学习点 {mapGuideNotebook.Visible(key).Length}" : " · 未绑定当前底图，学习点不显示")
            +(mapGuideNotebook.Error==null ? "" : "\n"+mapGuideNotebook.Error);
    }
    private void RegisterMapGuideCommands()
    {
        router.Register("minimap.guide.status","Minimap教学与本地学习点状态",(r,ct)=>OnUi(r,()=>CommandResult.Ok(r,"地图教学状态",new
        { selected=mapGuideNotebook?.MapId,source=MapGuideCatalog.Find(mapGuideNotebook?.MapId)?.Url,guideMode=minimapWindow?.GuideMode==true,editing=minimapWindow?.StudyEditing==true,bound=mapGuideNotebook?.ActiveTelemetryKey.Length>0,pins=mapGuideNotebook?.Pins.ToArray() }),ct));
        router.Register("minimap.guide.select","手动选择教学地图（不猜测当前地图）",(r,ct)=>OnUi(r,()=>
        {
            string? id=r.String("value"); if(id==null || mapGuideNotebook?.Select(id)!=true) return CommandResult.Fail(r,"invalid_arguments","请选择已收录的地图ID。");
            if(mapGuideChoice!=null) mapGuideChoice.SelectedItem=MapGuideCatalog.Find(id);
            RefreshMapGuidePins(warThunderEnabled ? warThunderSnapshot : null); return CommandResult.Ok(r,"教学地图已选择，绑定前请核对底图。");
        },ct));
        router.Register("minimap.guide.bind","明确确认所选教学地图对应当前底图",(r,ct)=>OnUi(r,()=>BindCurrentStudyMap()?CommandResult.Ok(r,"教学地图已手动绑定当前底图。"):CommandResult.Fail(r,"map_unavailable","当前没有有效地图。"),ct));
        router.Register("minimap.study.add","在已绑定地图添加本地学习点",(r,ct)=>OnUi(r,()=>
        {
            if(!TryNumber(r,"x",out double x)||!TryNumber(r,"y",out double y)||mapGuideNotebook==null||warThunderSnapshot?.MapValid!=true||!warThunderEnabled) return CommandResult.Fail(r,"invalid_arguments","需要有效地图及0–1坐标。");
            var pin=mapGuideNotebook.Add(warThunderSnapshot.MapKey,x,y,r.String("label")); if(pin==null) return CommandResult.Fail(r,"invalid_arguments","请先手动绑定地图，并检查坐标范围和点位上限。");
            RefreshMapGuidePins(warThunderSnapshot); return CommandResult.Ok(r,"本地学习点已添加。",pin);
        },ct));
    }
}
