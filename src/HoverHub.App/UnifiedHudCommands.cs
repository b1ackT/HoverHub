using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private CancellationTokenSource? artworkRequest;
    private async Task UpdateHudArtworkAsync(MediaState state, string entryId)
    {
        artworkRequest?.Cancel(); artworkRequest?.Dispose();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        artworkRequest = request; request.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            byte[]? bytes = await media.ReadArtworkAsync(state.Id, state.Title, state.Artist, request.Token);
            if (bytes == null || request.IsCancellationRequested || !hudPresentation.Items.Any(x => x.Id == entryId)) return;
            using var stream = new MemoryStream(bytes); var image = new BitmapImage();
            image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.DecodePixelWidth = 96; image.StreamSource = stream; image.EndInit(); image.Freeze();
            SetHudArtwork(entryId, image);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or ArgumentException or System.Runtime.InteropServices.COMException or NotSupportedException)
        { if (ex is not OperationCanceledException) FileLog.Write("media.artwork", ex.GetType().Name); }
        finally { if (ReferenceEquals(artworkRequest, request)) artworkRequest = null; }
    }
    private void SetHudArtwork(string entryId, ImageSource image)
    {
        if (!hudArtwork.ContainsKey(entryId)) hudArtworkOrder.Enqueue(entryId);
        hudArtwork[entryId] = image;
        while (hudArtwork.Count > 8) hudArtwork.Remove(hudArtworkOrder.Dequeue());
        RefreshUnifiedHud();
    }
    private void CompleteHudContentMotion()
    {
        ++unifiedContentGeneration;
        ++baseTransitionGeneration; BaseTransitionLayer.Children.Clear();
        UnifiedHudHost.BeginAnimation(OpacityProperty, null);
        BaseHudContent.BeginAnimation(OpacityProperty, null);
        baseHudTranslate.BeginAnimation(TranslateTransform.YProperty, null);
        if (UnifiedHudHost.Children.Count > 0)
        {
            UIElement latest = UnifiedHudHost.Children[^1]; UnifiedHudHost.Children.Clear(); UnifiedHudHost.Children.Add(latest);
            latest.BeginAnimation(OpacityProperty, null); latest.Opacity = 1; latest.RenderTransform = Transform.Identity;
        }
        RefreshUnifiedHud(false, true);
    }
    private void RegisterUnifiedHudCommands()
    {
        router.Register("hud.presentation.status", "读取同一 HUD 的逻辑、视觉和目标状态", (r, ct) => OnUi(r, () => CommandResult.Ok(r, "统一 HUD 状态", new
        {
            hwnd = $"0x{handle:X}", kind = unifiedKind, current = unifiedNotice,
            visual = new { width = Width, height = Height, left = Left, top = Top, radius = VisualCorner, opacity = Opacity },
            target = hudMorph?.Target, transitioning = hudMorph?.Running ?? false, generation = hudMorph?.Generation ?? 0,
            contentGeneration = unifiedContentGeneration, contentLayers = UnifiedHudHost.Children.Count,
            channels = hudPresentation.Items, detail = hudDetail, pinned = hudPinned, motion = HudMotion, lowPerformance = preferences.LowPerformanceHud,
            notificationWindows = (notificationHud?.IsVisible == true ? 1 : 0) + (notificationEdge?.IsVisible == true ? 1 : 0), mini = miniHudActive,
            capsulePreview = CapsuleNoticeVisible,
            progress = new { enabled=preferences.CapsuleProgressEnabled,source=preferences.CapsuleProgressSource,value=capsuleProgressValue,label=capsuleProgressLabel,color=preferences.CapsuleProgressColor,fillColor=preferences.CapsuleProgressFillColor,style=preferences.CapsuleProgressStyle },
            notificationPulse = new { active=notificationPulseActive,remaining=notificationPulseRemaining,screenWindows=screenPulses.Count },
            noticeReading = new { started=capsuleReadClock.Started,readingSeconds=capsuleReadClock.ReadingSeconds,readingUntil=capsuleReadClock.ReadingUntil,until=capsuleReadClock.Until }
        }), ct));
        router.Register("hud.preview", "在主 HUD 预览 music/message/volume/system-state，不控制真实播放器", (r, ct) => OnUi(r, () =>
        {
            string category = r.String("type") ?? "message";
            if (category is not ("music" or "message" or "volume" or "system-state")) return CommandResult.Fail(r, "invalid_arguments", "type 为 music/message/volume/system-state。");
            double seconds = 4;
            if (r.String("seconds") != null && (!TryNumber(r, "seconds", out seconds) || seconds is < 1 or > 120)) return CommandResult.Fail(r, "invalid_arguments", "seconds 为 1–120。");
            BitmapImage? cover = null;
            if (r.String("cover") is string path)
            {
                if (!Path.IsPathFullyQualified(path) || !File.Exists(path) || new FileInfo(path).Length > 2 * 1024 * 1024) return CommandResult.Fail(r, "invalid_arguments", "cover 为不超过 2MiB 的本地图片完整路径。");
                using var stream = File.OpenRead(path); cover = new BitmapImage(); cover.BeginInit(); cover.CacheOption = BitmapCacheOption.OnLoad; cover.DecodePixelWidth = 96; cover.StreamSource = stream; cover.EndInit(); cover.Freeze();
            }
            var entry = PublishInformation(category, "preview:" + category, r.String("title") ?? "统一 HUD 预览", r.String("body") ?? "同一外壳，连续形变。", new("important", seconds));
            if (cover != null) SetHudArtwork(entry.Id, cover);
            return CommandResult.Ok(r, "主 HUD 预览已更新。", entry);
        }, ct));
        router.Register("hud.detail", "在同一 HUD 展开或返回摘要", (r, ct) => OnUi(r, () =>
        {
            if (r.String("value") is not ("on" or "off")) return CommandResult.Fail(r, "invalid_arguments", "value 为 on/off。");
            if (preferences.AmbientEnabled) { if (r.String("value") == "on") ambient.Open(); else ambient.Retreat(DateTimeOffset.UtcNow); TickAmbient(); }
            else { hudDetail = r.String("value") == "on"; RefreshUnifiedHud(); }
            return CommandResult.Ok(r, "HUD 详情状态已更新。");
        }, ct));
        router.Register("hud.performance", "低性能模式关闭形变与交叉混合；仍保留单容器", (r, ct) => OnUi(r, () =>
        {
            if (r.String("value") is not ("on" or "off")) return CommandResult.Fail(r, "invalid_arguments", "value 为 on/off。");
            preferences.LowPerformanceHud = r.String("value") == "on"; preferences.Save(); CompleteHudContentMotion(); hudMorph?.Finish();
            HudPerformanceButton.Content = preferences.LowPerformanceHud ? "HUD 低性能模式：开启" : "HUD 低性能模式：关闭";
            return CommandResult.Ok(r, "HUD 性能模式已保存。");
        }, ct));
    }
    private async void HudPerformanceClick(object sender, RoutedEventArgs e) => await ExecuteAsync("hud.performance", new { value = preferences.LowPerformanceHud ? "off" : "on" });
}
