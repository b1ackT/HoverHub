using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using HoverHub.Core;
using Microsoft.Web.WebView2.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private WebMediaWindow? webWindow;
    private void HideWebWindow()
    {
        fileLockWindow?.Hide();
        if (webWindow?.InputEnabled == true) webWindow.SetInputMode(false);
        webWindow?.Hide();
    }
    private WebMediaWindow ShowWebWindow()
    {
        if (webWindow == null)
        {
            var window = new WebMediaWindow(ExecuteAsync); webWindow = window;
            window.ApplyVisuals(preferences.WindowOpacityPercent, preferences.WebContentOnly);
            window.ApplyCorners(preferences.CornerPercent);
            window.SourceInitialized += (_, _) => foreground?.Track(window.Handle);
            window.InputModeChanged += enabled => foreground?.AllowActivation(window.Handle, enabled);
            window.Closed += (_, _) => { foreground?.Untrack(window.Handle); if (webWindow == window) webWindow = null; };
        }
        webWindow.Show(); return webWindow;
    }
    private void RegisterWebCommands()
    {
        router.Register("web.open", "在独立悬浮窗口打开 HTTPS 网页", async (r, ct) =>
        {
            string? url = r.String("url");
            if (!WebTargets.ValidUrl(url)) return CommandResult.Fail(r, "invalid_url", "请提供有效 HTTPS 链接。");
            await Dispatcher.InvokeAsync(async () => await ShowWebWindow().NavigateAsync(url!)).Task.Unwrap();
            return CommandResult.Ok(r, "网页已提交加载，请以网页窗口状态为准。");
        });
        router.Register("web.site", "打开 Bilibili、直播、抖音、Pixiv 或 X", async (r, ct) =>
        {
            string? url = WebTargets.Site(r.String("value") ?? "");
            if (url == null) return CommandResult.Fail(r, "invalid_arguments", "未知平台。");
            await Dispatcher.InvokeAsync(async () => await ShowWebWindow().NavigateAsync(url)).Task.Unwrap();
            return CommandResult.Ok(r, "已提交平台页面加载。");
        });
        router.Register("web.clipboard", "读取剪贴板中的链接并在网页窗口打开", async (r, ct) =>
        {
            return await Dispatcher.InvokeAsync(async () =>
            {
                string url = Clipboard.ContainsText() ? Clipboard.GetText().Trim() : "";
                if (!WebTargets.ValidUrl(url)) return CommandResult.Fail(r, "invalid_url", "剪贴板中没有有效的 HTTPS 链接。");
                await ShowWebWindow().NavigateAsync(url); return CommandResult.Ok(r, "已打开剪贴板链接。");
            }).Task.Unwrap();
        });
        router.Register("web.input", "明确切换网页键盘输入模式（开启会取得焦点）", (r, ct) => OnUi(r, () =>
        {
            if (r.String("value") is not ("on" or "off")) return CommandResult.Fail(r, "invalid_arguments", "value 应为 on 或 off。");
            if (webWindow == null) return CommandResult.Fail(r, "not_open", "请先打开网页窗口。");
            if (r.String("value") == "on") { preferences.WebContentOnly = false; ApplyWindowVisuals(); preferences.Save(); }
            webWindow.SetInputMode(r.String("value") == "on"); return CommandResult.Ok(r, "网页输入模式已更新。");
        }, ct), preservesForeground: false);
        foreach (string command in new[] { "web.back", "web.reload", "web.close" })
            router.Register(command, "控制网页窗口", (r, ct) => OnUi(r, () =>
            {
                if (webWindow == null) return CommandResult.Fail(r, "not_open", "网页窗口未打开。");
                if (r.Command == "web.close") webWindow.Close();
                else if (r.Command == "web.back" && webWindow.Browser.CanGoBack) webWindow.Browser.GoBack();
                else if (r.Command == "web.reload") webWindow.Browser.Reload();
                return CommandResult.Ok(r, "网页操作已提交。");
            }, ct));
        foreach (string command in new[] { "web.media.toggle", "web.media.seek", "web.media.status" })
            router.Register(command, "通过网页媒体元素控制播放，不模拟全局按键", async (r, ct) =>
            {
                double seconds = 0;
                if (r.Command == "web.media.seek" && (!TryNumber(r, "seconds", out seconds) || Math.Abs(seconds) > 86400)) return CommandResult.Fail(r, "invalid_arguments", "seconds 无效。");
                return await Dispatcher.InvokeAsync(async () =>
                {
                    if (webWindow == null) return CommandResult.Fail(r, "not_open", "网页窗口未打开。");
                    string raw = await webWindow.MediaCommandAsync(r.Command == "web.media.toggle" ? "toggle" : r.Command == "web.media.status" ? "status" : "seek", seconds);
                    using var json = JsonDocument.Parse(raw);
                    return json.RootElement.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True
                        ? CommandResult.Ok(r, "网页媒体操作完成。", json.RootElement.Clone()) : CommandResult.Fail(r, "media_unavailable", "请先在网页播放器内打开媒体；部分站点不支持外层控制。");
                }).Task.Unwrap();
            });
        router.Register("web.status", "读取网页窗口状态", (r, ct) => OnUi(r, () => CommandResult.Ok(r, "网页状态", new
        { open = webWindow != null, visible = webWindow?.IsVisible ?? false, state = webWindow?.State ?? "closed", inputMode = webWindow?.InputEnabled ?? false,
            url = webWindow?.CurrentUrl, opacityPercent = webWindow == null ? preferences.WindowOpacityPercent : webWindow.Opacity * 100,
            contentOnly = webWindow?.ContentOnly ?? preferences.WebContentOnly, borderless = true, renderer = "composition", downloads = downloadJobs.ToArray() }), ct));
        router.Register("web.snapshot", "导出网页内容 PNG 用于验证", async (r, ct) =>
        {
            string? path = r.String("path");
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return CommandResult.Fail(r, "invalid_path", "请提供新的 PNG 完整路径。");
            return await Dispatcher.InvokeAsync(async () =>
            {
                if (webWindow?.Browser.CoreWebView2 == null) return CommandResult.Fail(r, "not_open", "网页窗口未准备好。");
                await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
                if (r.String("scope") == "window")
                {
                    webWindow.UpdateLayout();
                    var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)webWindow.ActualWidth, (int)webWindow.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                    bitmap.Render(webWindow);
                    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap)); encoder.Save(file);
                }
                else await webWindow.Browser.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, file);
                return CommandResult.Ok(r, "网页预览已保存。");
            }).Task.Unwrap();
        });
        RegisterWebDownloads();
    }
    private async void WebSiteClick(object sender, RoutedEventArgs e)
    { if (sender is Button { Tag: string site }) await ExecuteAsync("web.site", new { value = site }); }
}
