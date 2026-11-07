using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using HoverHub.Core;
namespace HoverHub.App;

public partial class MainWindow
{
    private readonly Dictionary<string,(string Session,string Title,string Artist)> hudMusicBindings=[];
    private readonly Dictionary<string,MediaSessionViewModel> musicViewModels=[];
    private readonly Dictionary<string,MusicCardView> mediaSessionCards=[];
    private MediaSessionViewModel? previewMusicModel,compactMusicModel;
    private DateTimeOffset nextMusicTimelineRead;
    private readonly TextBlock musicDiagnosticsText=new(){FontSize=10,TextWrapping=TextWrapping.Wrap};
    private Expander? musicDiagnostics;
    private void InitializeMusicDiagnostics()
    {
        musicDiagnostics=new Expander{Header="媒体诊断（原始来源／元数据）",Content=musicDiagnosticsText,Margin=new Thickness(0,12,0,0)};
        musicDiagnostics.Expanded+=(_,_)=>UpdateMusicDiagnostics();MediaPanel.Children.Add(musicDiagnostics);
    }
    private void UpdateMusicDiagnostics()
    {
        if(musicDiagnostics?.IsExpanded!=true)return;
        musicDiagnosticsText.Text=string.Join("\n\n",mediaStates.Select(x=>$"来源 ID：{x.App}\n歌曲：{x.Title}\n歌手：{x.Artist}\n状态：{x.Playback} · GSMTC 当前会话：{x.Current}\n时长：{x.Duration:0.###} s · 元数据有效：{x.Music.MetadataValid}\n能力：播放 {x.CanPlay} / 暂停 {x.CanPause} / 切换 {x.CanToggle} / 上一曲 {x.CanPrevious} / 下一曲 {x.CanNext}\n选中：{SummaryMedia()?.Id==x.Id}"));
    }
    private MediaState? MusicForNotice(HudNotice notice)
    {
        if(notice.Category!="music" || !hudMusicBindings.TryGetValue(notice.Id,out var binding))return null;
        var selected=SummaryMedia();
        return selected?.Id==binding.Session && selected.Title==binding.Title && selected.Artist==binding.Artist?selected:null;
    }
    private MediaSessionViewModel GetMusicViewModel(MediaState state)
    {
        if(!musicViewModels.TryGetValue(state.Id,out var model)){model=new(media);musicViewModels.Add(state.Id,model);model.Apply(state);}
        return model;
    }
    private void SynchronizeMusicViewModels(MediaState[] states)
    {
        if(unifiedNotice is {Category:"music"} notice && hudMusicBindings.TryGetValue(notice.Id,out var previous)
            && states.FirstOrDefault(x=>x.Id==previous.Session) is {} next && (next.Title!=previous.Title || next.Artist!=previous.Artist))
            stagedMusicFrame=CaptureHudFrame();
        var live=states.Select(x=>x.Id).ToHashSet();
        foreach(string id in musicViewModels.Keys.Where(x=>!live.Contains(x)).ToArray())
        {musicViewModels[id].Dispose();musicViewModels.Remove(id);if(mediaSessionCards.Remove(id,out var card))MediaCards.Children.Remove(card);}
        foreach(var state in states){var model=GetMusicViewModel(state);model.Apply(state);}
    }
    private void RenderMediaSessionCards()
    {
        foreach(var state in mediaStates)
        {
            if(mediaSessionCards.TryGetValue(state.Id,out var existing)){existing.AllowMotion=HudMotion;continue;}
            var card=new MusicCardView{DataContext=GetMusicViewModel(state),LayoutMode=MusicCardLayout.Expanded,AllowMotion=HudMotion,Margin=new Thickness(0,0,0,12)};
            ConfigureMusicSessionPicker(card);mediaSessionCards.Add(state.Id,card);MediaCards.Children.Add(card);
        }
    }
    private FrameworkElement BuildMusicCard(HudNotice notice,double width,bool detail)
    {
        var state=MusicForNotice(notice);MediaSessionViewModel model;
        if(state!=null)model=GetMusicViewModel(state);
        else
        {
            previewMusicModel?.Dispose();model=previewMusicModel=new(media);
            model.Apply(new("preview:"+notice.Id,notice.Source,notice.Title,notice.Body,"Stopped",false,false,false,false,false,"",0));
        }
        if(hudArtwork.TryGetValue(notice.Id,out var image) && model.Artwork==null)model.SetPreviewArtwork(image);
        var card=new MusicCardView
        {
            Width=width,DataContext=model,LayoutMode=detail?MusicCardLayout.Expanded:MusicCardLayout.Preview,AllowMotion=HudMotion,
            OpenMainCommand=new MediaActionCommand(()=>{SetModule(preferences.Module=="settings"?"media":preferences.Module);SetView("expanded");ShowWithoutActivation();return Task.CompletedTask;},()=>true),
            ExpandCommand=new MediaActionCommand(()=>{hudDetail=!hudDetail;hudPinned=hudDetail;RefreshUnifiedHud();return Task.CompletedTask;},()=>true)
        };
        ConfigureMusicSessionPicker(card);return card;
    }
    private void BindCompactMusic(MediaSessionViewModel? model)
    {
        if(ReferenceEquals(compactMusicModel,model))return;
        compactMusicModel=model;
        System.Windows.Data.BindingOperations.ClearBinding(QuickAction,IsEnabledProperty);
        System.Windows.Data.BindingOperations.ClearBinding(QuickAction,ToolTipProperty);
        System.Windows.Data.BindingOperations.ClearBinding(QuickGlyph,System.Windows.Shapes.Path.DataProperty);
        System.Windows.Data.BindingOperations.ClearBinding(QuickAction,System.Windows.Automation.AutomationProperties.NameProperty);
        QuickAction.Command=model?.ToggleCommand;
        if(model==null)return;
        QuickAction.SetBinding(IsEnabledProperty,new System.Windows.Data.Binding(nameof(MediaSessionViewModel.CanToggle)){Source=model});
        QuickAction.SetBinding(ToolTipProperty,new System.Windows.Data.Binding(nameof(MediaSessionViewModel.PlayLabel)){Source=model});
        QuickAction.SetBinding(System.Windows.Automation.AutomationProperties.NameProperty,new System.Windows.Data.Binding(nameof(MediaSessionViewModel.PlayLabel)){Source=model});
        QuickGlyph.SetBinding(System.Windows.Shapes.Path.DataProperty,new System.Windows.Data.Binding(nameof(MediaSessionViewModel.PlayGeometry)){Source=model});
    }
    private void UpdateMusicDetail()
    {
        if(!IsVisible || preferences.Module!="media" && unifiedNotice?.Category!="music" || DateTimeOffset.UtcNow<nextMusicTimelineRead)return;
        nextMusicTimelineRead=DateTimeOffset.UtcNow.AddSeconds(1);
        if(preferences.DisplayMode=="expanded" && MediaPanel.IsVisible)
        {foreach(var pair in musicViewModels)pair.Value.UpdateTimeline(media.ReadTimeline(pair.Key));}
        else if(SummaryMedia() is {} selected)GetMusicViewModel(selected).UpdateTimeline(media.ReadTimeline(selected.Id));
    }
    private void CleanupMusicViewModels()
    {previewMusicModel?.Dispose();foreach(var model in musicViewModels.Values)model.Dispose();musicViewModels.Clear();mediaSessionCards.Clear();}
}
