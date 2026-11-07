using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using HoverHub.Core;
namespace HoverHub.App;
public partial class MainWindow
{
    private bool miniHudActive, capsulePointerInside;
    private Point? collapsePointerOrigin;
    private Size capsuleMiniBaseSize=new(280,40);
    private readonly DispatcherTimer capsuleHoverTimer = new() { Interval = TimeSpan.FromMilliseconds(220) };
    private readonly DispatcherTimer capsuleLeaveTimer = new() { Interval = TimeSpan.FromMilliseconds(320) };
    private void InitializeCapsuleHover()
    {
        ShellBorder.MouseEnter += (_, _) => { capsulePointerInside = true; capsuleLeaveTimer.Stop(); if (preferences.DisplayMode == "capsule" && !miniHudActive && !editingLayout && !widgetResizeEditing && CanAutoExpandAt(CurrentScreenPointer())) capsuleHoverTimer.Start(); };
        ShellBorder.MouseMove+=(_,_)=>{if(collapsePointerOrigin!=null && CanAutoExpandAt(CurrentScreenPointer()) && capsulePointerInside && preferences.DisplayMode=="capsule" && !unifiedActive && !miniHudActive && !editingLayout && !widgetResizeEditing)capsuleHoverTimer.Start();};
        ShellBorder.MouseLeave += (_, _) => { capsulePointerInside = false; capsuleHoverTimer.Stop(); if (miniHudActive) capsuleLeaveTimer.Start(); };
        capsuleHoverTimer.Tick += (_, _) => { capsuleHoverTimer.Stop(); if (capsulePointerInside && IsVisible && !closing && CanAutoExpandAt(CurrentScreenPointer())) SetMiniHud(true); };
        capsuleLeaveTimer.Tick += (_, _) => { capsuleLeaveTimer.Stop(); if (!capsulePointerInside && !closing) SetMiniHud(false); };
        IsVisibleChanged += (_, _) => { if (!IsVisible) { capsulePointerInside = false; capsuleHoverTimer.Stop(); capsuleLeaveTimer.Stop(); SetMiniHud(false); } };
        router.Register("hud.mini", "临时展开／收回微型 HUD，不修改胶囊预设", (r, ct) => OnUi(r, () =>
        {
            if (r.String("value") is not ("on" or "off")) return CommandResult.Fail(r, "invalid_arguments", "value 为 on/off。");
            SetMiniHud(r.String("value") == "on"); return CommandResult.Ok(r, "微型 HUD 已更新。", new { active = miniHudActive });
        }, ct));
    }
    private Point CurrentScreenPointer()=>GetCursorPos(out var point)?new Point(point.X,point.Y):PointToScreen(Mouse.GetPosition(this));
    private void SuppressHoverAfterCollapse(){capsuleHoverTimer.Stop();collapsePointerOrigin=CurrentScreenPointer();}
    private bool CanAutoExpandAt(Point pointer)
    {
        if(collapsePointerOrigin is not Point origin)return true;
        if((pointer-origin).Length<5)return false;
        collapsePointerOrigin=null;return true;
    }
    private void SetMiniHud(bool active)
    {
        if(unifiedActive && active)return;
        if(active && !editingLayout && !widgetResizeEditing && preferences.DisplayMode=="capsule" && preferences.Module=="media" && SummaryMedia() is { } song)
        {
            // Hover is a layout transition, not a new notification/history item.
            const string id="music-hover";
            if(!hudMusicBindings.TryGetValue(id,out var previous) || previous.Title!=song.Title || previous.Artist!=song.Artist || previous.Session!=song.Id)hudArtwork.Remove(id);
            hudMusicBindings[id]=(song.Id,song.Title,song.Artist);
            hudPresentation.Submit(id,"music","music:"+song.App,song.Music.DisplayTitle,song.Music.Artist,false,1,DateTimeOffset.UtcNow);
            RefreshUnifiedHud();_ = UpdateHudArtworkAsync(song,id);return;
        }
        if (editingLayout || widgetResizeEditing || preferences.DisplayMode != "capsule") active = false;
        if (miniHudActive == active) return;
        if(active) capsuleMiniBaseSize=hudRestSize;
        miniHudActive = active;
        MiniHudContent.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        UpdateMiniHud(); RenderCapsuleWidgets(); ResizeAppearance(true);
    }
    private void UpdateMiniHud()
    {
        if (!miniHudActive) return;
        if (CapsuleNoticeVisible)
        {
            MiniMediaTitle.Text = capsuleNotice?.Title ?? "有待处理通知";
            MiniMediaArtist.Text = capsuleNotice?.Source ?? "靠近查看，或打开完整详情";
            MiniHudMetrics.Text = capsuleNotice?.Body ?? "当前开启隐私提示；点击后查看详情。";
            MiniHudMetrics.ToolTip = MiniHudMetrics.Text;
            return;
        }
        if (preferences.Module == "warthunder") { UpdateWarThunderMiniHud(); return; }
        var media = SummaryMedia(); MiniMediaTitle.Text = media?.Title ?? "微型 HUD";
        MiniMediaArtist.Text = media?.Artist is { Length: > 0 } artist ? artist : "系统状态 · 当前媒体";
        var parts = Widgets.Where(x => x.Kind is not ("media" or "artist" or "lyrics")).Take(6)
            .Select(x => (x.ShowLabel ? CapsuleWidgets.Catalog.First(d => d.Kind == x.Kind).Label + " " : "") + WidgetValue(x.Kind)).ToArray();
        MiniHudMetrics.Text = string.Join("\n", parts.Chunk(2).Select(pair => string.Join("    ", pair)));
        MiniHudMetrics.ToolTip = string.Join("\n", parts);
    }
    private void MiniHudClick(object sender, MouseButtonEventArgs e) { if (!OpenCapsuleNoticeDetail()) SetView("expanded"); e.Handled = true; }
}
