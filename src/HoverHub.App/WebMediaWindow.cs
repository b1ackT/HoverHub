using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using HoverHub.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace HoverHub.App;

internal sealed class WebMediaWindow : Window
{
    internal readonly WebView2CompositionControl Browser = new() { Focusable = false, AllowExternalDrop = false, DefaultBackgroundColor = System.Drawing.Color.FromArgb(19, 23, 30) };
    private readonly Border chromeSurface = new();
    private readonly Border restoreSurface = new();
    private Grid? visualRoot;
    private double cornerPercent = 100;
    internal bool ContentOnly { get; private set; } = true;
    private readonly TextBox address = new() { IsReadOnly = true, Focusable = false, Margin = new Thickness(8, 0, 8, 6), Padding = new Thickness(6), Background = new SolidColorBrush(Color.FromRgb(34, 37, 43)), Foreground = Brushes.White };
    private readonly TextBlock status = new() { Margin = new Thickness(10, 6, 10, 6), FontSize = 11, TextWrapping = TextWrapping.Wrap };
    private readonly Button inputButton = new() { Content = "输入模式：关闭", Padding = new Thickness(8, 5, 8, 5) };
    private readonly Func<string, object?, Task> execute;
    private Task? initialization;
    internal bool InputEnabled { get; private set; }
    internal nint Handle { get; private set; }
    internal string State { get; private set; } = "idle";
    internal event Action<bool>? InputModeChanged;
    internal string CurrentUrl => Browser.CoreWebView2?.Source ?? "";

    internal WebMediaWindow(Func<string, object?, Task> execute)
    {
        this.execute = execute;
        Title = "HoverHub · 网页与视频"; Width = Math.Min(980, SystemParameters.WorkArea.Width - 40); Height = Math.Min(660, SystemParameters.WorkArea.Height - 40);
        MinWidth = 480; MinHeight = 320; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true;
        Topmost = true; ShowActivated = false; ShowInTaskbar = false; Focusable = false;
        Background = Brushes.Transparent; Foreground = (Brush)FindResource("TextPrimary");
        FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"); UseLayoutRounding = true;
        Left = SystemParameters.WorkArea.Left + 60; Top = SystemParameters.WorkArea.Top + 60;
        var root = new Grid { Background = (Brush)FindResource("Surface") }; visualRoot = root; Content = root;
        SizeChanged += (_, _) => ApplyCorners(cornerPercent);
        root.Children.Add(Browser);
        var chrome = new StackPanel();
        chromeSurface.Background = (Brush)FindResource("Surface"); chromeSurface.CornerRadius = new CornerRadius(12);
        chromeSurface.Padding = new Thickness(8); chromeSurface.Margin = new Thickness(12); chromeSurface.VerticalAlignment = VerticalAlignment.Top;
        chromeSurface.Child = chrome; root.Children.Add(chromeSurface);
        var header = new DockPanel { Margin = new Thickness(10, 6, 6, 6) };
        var close = new Button { Content = "关闭网页", Padding = new Thickness(8, 5, 8, 5) }; close.Click += (_, _) => Close(); DockPanel.SetDock(close, Dock.Right); header.Children.Add(close);
        DockPanel.SetDock(inputButton, Dock.Right); header.Children.Add(inputButton); inputButton.Click += async (_, _) => await execute("web.input", new { value = InputEnabled ? "off" : "on" });
        var clean = new Button { Content = "纯内容", Padding = new Thickness(8, 5, 8, 5) };
        clean.Click += async (_, _) => await execute("web.content", new { value = "on" }); DockPanel.SetDock(clean, Dock.Right); header.Children.Add(clean);
        var title = new TextBlock { Text = "HOVERHUB · 网页与视频", Foreground = (Brush)FindResource("Accent"), VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent };
        title.MouseLeftButtonDown += (_, e) => { if (e.ChangedButton == MouseButton.Left) { try { DragMove(); } catch (InvalidOperationException) { } e.Handled = true; } };
        header.Children.Add(title); chrome.Children.Add(header);
        var sites = new WrapPanel { Margin = new Thickness(8, 0, 8, 6) };
        foreach (var (label, site) in new[] { ("Pixiv", "pixiv"), ("X", "x"), ("Bilibili", "bilibili"), ("B站直播", "bilibili-live"), ("抖音", "douyin") })
            Add(sites, label, "web.site", new { value = site });
        Add(sites, "粘贴链接", "web.clipboard"); Add(sites, "返回", "web.back"); Add(sites, "刷新", "web.reload");
        chrome.Children.Add(sites);
        address.KeyDown += async (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; await execute("web.open", new { url = address.Text }); } };
        chrome.Children.Add(address);
        var controls = new WrapPanel { Margin = new Thickness(8, 0, 8, 6) };
        Add(controls, "播放 / 暂停", "web.media.toggle"); Add(controls, "−10 秒", "web.media.seek", new { seconds = "-10" });
        Add(controls, "+10 秒", "web.media.seek", new { seconds = "10" }); Add(controls, "下载当前图片", "web.images");
        Add(controls, "下载记录", "web.downloads");
        chrome.Children.Add(controls);
        chrome.Children.Add(status);
        var restore = new StackPanel { Orientation = Orientation.Horizontal };
        var grip = new TextBlock { Text = "⠿", Padding = new Thickness(8, 6, 8, 6), Cursor = Cursors.SizeAll, Background = Brushes.Transparent, ToolTip = "拖动窗口" };
        grip.MouseLeftButtonDown += (_, e) => { if (e.ChangedButton == MouseButton.Left) { try { DragMove(); } catch (InvalidOperationException) { } e.Handled = true; } };
        restore.Children.Add(grip); Add(restore, "⋯ 工具", "web.content", new { value = "off" }); Add(restore, "×", "web.close");
        restoreSurface.Background = (Brush)FindResource("Surface"); restoreSurface.CornerRadius = new CornerRadius(8);
        restoreSurface.Padding = new Thickness(2); restoreSurface.Margin = new Thickness(10); restoreSurface.VerticalAlignment = VerticalAlignment.Top;
        restoreSurface.HorizontalAlignment = HorizontalAlignment.Right; restoreSurface.Child = restore; root.Children.Add(restoreSurface);
        AddResizeHandles(root);
        Hint("鼠标浏览模式；键盘输入或登录需手动开启输入模式，该模式会切换焦点。");
        SourceInitialized += (_, _) =>
        {
            Handle = new WindowInteropHelper(this).Handle;
            Native.SetWindowLongPtrW(Handle, -20, (nint)(Native.GetWindowLongPtrW(Handle, -20).ToInt64() | Native.NoActivate | Native.ToolWindow));
            HwndSource.FromHwnd(Handle).AddHook((nint hwnd, int msg, nint wp, nint lp, ref bool handled) =>
            { if (msg == 0x21 && !InputEnabled) { handled = true; return 3; } return 0; });
        };
        Closed += (_, _) => { State = "closed"; Browser.Dispose(); };
    }
    internal void ApplyVisuals(double opacityPercent, bool contentOnly)
    {
        Opacity = 1;SurfaceTransparency.Apply(this,Math.Clamp(opacityPercent,0,100)/100);ContentOnly = contentOnly;
        chromeSurface.Visibility = contentOnly ? Visibility.Collapsed : Visibility.Visible;
        restoreSurface.Visibility = contentOnly ? Visibility.Visible : Visibility.Collapsed;
    }
    internal void ApplyCorners(double percent)
    {
        cornerPercent = percent; CornerStyling.Apply(this, percent);
        if (visualRoot != null && ActualWidth > 0 && ActualHeight > 0) visualRoot.Clip = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight), 14 * percent / 100, 14 * percent / 100);
    }
    private void AddResizeHandles(Grid root)
    {
        foreach (var (horizontal, vertical, cursor) in new[]
        {
            (HorizontalAlignment.Left, VerticalAlignment.Stretch, Cursors.SizeWE), (HorizontalAlignment.Right, VerticalAlignment.Stretch, Cursors.SizeWE),
            (HorizontalAlignment.Stretch, VerticalAlignment.Top, Cursors.SizeNS), (HorizontalAlignment.Stretch, VerticalAlignment.Bottom, Cursors.SizeNS),
            (HorizontalAlignment.Left, VerticalAlignment.Top, Cursors.SizeNWSE), (HorizontalAlignment.Right, VerticalAlignment.Bottom, Cursors.SizeNWSE),
            (HorizontalAlignment.Left, VerticalAlignment.Bottom, Cursors.SizeNESW), (HorizontalAlignment.Right, VerticalAlignment.Top, Cursors.SizeNESW)
        })
        {
            var thumb = new Thumb { HorizontalAlignment = horizontal, VerticalAlignment = vertical, Cursor = cursor, Focusable = false,
                Width = horizontal == HorizontalAlignment.Stretch ? double.NaN : 6, Height = vertical == VerticalAlignment.Stretch ? double.NaN : 6,
                Margin = horizontal == HorizontalAlignment.Stretch ? new Thickness(6, 0, 6, 0) : vertical == VerticalAlignment.Stretch ? new Thickness(0, 6, 0, 6) : new Thickness(0),
                Template = ResizeTemplate() };
            thumb.DragDelta += (_, e) =>
            {
                double dx = horizontal == HorizontalAlignment.Left ? -e.HorizontalChange : horizontal == HorizontalAlignment.Right ? e.HorizontalChange : 0;
                double dy = vertical == VerticalAlignment.Top ? -e.VerticalChange : vertical == VerticalAlignment.Bottom ? e.VerticalChange : 0;
                double width = Math.Clamp(Width + dx, MinWidth, Math.Max(MinWidth, SystemParameters.VirtualScreenWidth));
                double height = Math.Clamp(Height + dy, MinHeight, Math.Max(MinHeight, SystemParameters.VirtualScreenHeight));
                if (horizontal == HorizontalAlignment.Left) Left -= width - Width;
                if (vertical == VerticalAlignment.Top) Top -= height - Height;
                Width = width; Height = height;
            };
            root.Children.Add(thumb);
        }
    }
    private static ControlTemplate ResizeTemplate() => (ControlTemplate)System.Windows.Markup.XamlReader.Parse(
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Thumb'><Border Background='Transparent'/></ControlTemplate>");
    private void Add(Panel panel, string label, string command, object? args = null)
    {
        var button = new Button { Content = label, Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 4, 3) };
        button.Click += async (_, _) => await execute(command, args); panel.Children.Add(button);
    }
    internal void Hint(string text) => status.Text = text;
    internal Task EnsureReadyAsync() => initialization ??= InitializeAsync();
    private async Task InitializeAsync()
    {
        State = "initializing";
        var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(FileLog.DirectoryPath, "WebView"));
        await Browser.EnsureCoreWebView2Async(environment);
        var core = Browser.CoreWebView2;
        core.Settings.IsWebMessageEnabled = false; core.Settings.AreHostObjectsAllowed = false;
        core.Settings.AreDefaultScriptDialogsEnabled = false; core.Settings.IsStatusBarEnabled = false;
        core.PermissionRequested += (_, args) => args.State = CoreWebView2PermissionState.Deny;
        core.NewWindowRequested += (_, args) => { args.Handled = true; if (WebTargets.ValidUrl(args.Uri)) core.Navigate(args.Uri); };
        core.NavigationStarting += (_, args) =>
        {
            if (!WebTargets.ValidUrl(args.Uri) && args.Uri != "about:blank") { args.Cancel = true; Hint("此链接需要其他应用，已留在当前窗口。"); return; }
            State = "loading"; address.Text = args.Uri;
        };
        core.NavigationCompleted += (_, args) =>
        {
            State = args.IsSuccess ? "ready" : "navigation_failed";
            Hint(args.IsSuccess ? "页面已加载。登录信息保存在 HoverHub 独立网页资料中。" : "网页加载失败：" + args.WebErrorStatus);
            address.Text = core.Source;
        };
        core.DocumentTitleChanged += (_, _) => Title = "HoverHub · " + core.DocumentTitle;
        core.DownloadStarting += (_, args) =>
        {
            string extension = Path.GetExtension(args.ResultFilePath).ToLowerInvariant();
            if (!new[] { ".jpg", ".jpeg", ".png", ".webp", ".gif", ".mp4", ".webm", ".zip" }.Contains(extension))
            { args.Cancel = true; Hint("当前只允许保存图片、视频或作品 ZIP。"); return; }
            string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "HoverHub"); Directory.CreateDirectory(directory);
            string file = Path.Combine(directory, Guid.NewGuid().ToString("N")[..8] + "-" + Path.GetFileName(args.ResultFilePath));
            args.ResultFilePath = file; args.Handled = true; Hint("下载已开始：" + Path.GetFileName(file));
        };
        State = "ready";
    }
    internal async Task NavigateAsync(string url)
    {
        try { await EnsureReadyAsync(); Browser.CoreWebView2.Navigate(url); }
        catch (Exception ex) { State = "unavailable"; Hint("网页运行时不可用：" + ex.Message); throw; }
    }
    internal void SetInputMode(bool enabled)
    {
        InputEnabled = enabled; InputModeChanged?.Invoke(enabled);
        long style = Native.GetWindowLongPtrW(Handle, -20).ToInt64();
        Native.SetWindowLongPtrW(Handle, -20, (nint)(enabled ? style & ~Native.NoActivate : style | Native.NoActivate));
        Browser.Focusable = enabled; address.IsReadOnly = !enabled; address.Focusable = enabled; Focusable = enabled;
        inputButton.Content = enabled ? "输入模式：开启" : "输入模式：关闭";
        Hint(enabled ? "输入模式已开启，会取得前台焦点。请在桌面完成搜索或登录。" : "已关闭输入模式；请切回游戏继续使用悬浮面板。");
        if (enabled) { Activate(); Browser.Focus(); } else Keyboard.ClearFocus();
    }
    internal async Task<string> MediaCommandAsync(string operation, double seconds = 0)
    {
        await EnsureReadyAsync();
        string action = operation == "status" ? "" : operation == "toggle" ? "if(v.paused){await v.play()}else{v.pause()}" :
            "if(!v.seekable.length)return {ok:false};const target=Math.max(v.seekable.start(0),Math.min(v.currentTime+(" + seconds.ToString(System.Globalization.CultureInfo.InvariantCulture) + "),v.seekable.end(v.seekable.length-1)));" +
            "if(Math.abs(v.currentTime-target)>0.1){await new Promise(resolve=>{v.addEventListener('seeked',resolve,{once:true});setTimeout(resolve,1500);v.currentTime=target});if(Math.abs(v.currentTime-target)>1)return {ok:false}}";
        string script = "(async()=>{const v=[...document.querySelectorAll('video,audio')].find(x=>x.readyState>0);if(!v)return {ok:false,message:'当前页面没有可控制的媒体，请先在网页里打开播放器'};try{" + action + ";return {ok:true,paused:v.paused,position:v.currentTime,duration:Number.isFinite(v.duration)?v.duration:null}}catch(e){return {ok:false,message:'请先在网页播放器中点击播放'}}})()";
        string raw = await Browser.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.evaluate", JsonSerializer.Serialize(new { expression = script, awaitPromise = true, returnByValue = true, userGesture = operation != "status" })).WaitAsync(TimeSpan.FromSeconds(8));
        using var json = JsonDocument.Parse(raw);
        return json.RootElement.TryGetProperty("result", out var result) && result.TryGetProperty("value", out var value)
            ? value.GetRawText() : "{\"ok\":false}";
    }
}
