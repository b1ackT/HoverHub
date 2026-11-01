using System.Globalization;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private readonly NetworkSpeedService network = new();
    private readonly SystemPerformance systemPerformance = new();
    private readonly FlClashService flClash = new();
    private ClashHudState clashState = new("waiting");
    private CancellationTokenSource? clashRequest;
    private bool clashBusy, updatingClashGroups;
    private int clashTicks;
    private string? marqueeKey;
    private double marqueeViewport;
    private int marqueeDistance;
    private sealed record GroupChoice(string Id, string Label);

    private void InitializeHud()
    {
        SummaryViewport.SizeChanged += (_, _) => { if (IsLoaded && CapsuleUsesHud) UpdateSummary(); else RefreshSummaryPresentation(); };
        updatingClashGroups = true;
        ClashGroupSelector.ItemsSource = new[] { new GroupChoice("", "自动选择策略组") }; ClashGroupSelector.SelectedIndex = 0;
        updatingClashGroups = false;
        UpdateHudLabels();
    }
    private void RegisterHudCommands()
    {
        foreach (string command in new[] { "ui.network", "ui.clash", "ui.scroll", "ui.autowidth", "ui.cpu", "ui.memory" })
            router.Register(command, "设置 HUD 网络、FlClash、溢出滚动或自适应长度", (r, ct) => OnUi(r, () =>
            {
                if (r.String("value") is not ("on" or "off")) return CommandResult.Fail(r, "invalid_arguments", "value 应为 on 或 off。");
                bool enabled = r.String("value") == "on";
                switch (r.Command)
                {
                    case "ui.network": preferences.ShowNetwork = enabled; break;
                    case "ui.cpu": preferences.ShowSystemCpu = enabled; break;
                    case "ui.memory": preferences.ShowSystemMemory = enabled; break;
                    case "ui.clash": preferences.ShowClash = enabled; if (!enabled) { clashRequest?.Cancel(); clashState = new("off"); } else _ = RefreshClashAsync(); break;
                    case "ui.scroll": preferences.ScrollOverflow = enabled; break;
                    case "ui.autowidth": if (editingLayout) return EditInProgress(r); preferences.AutoCapsuleWidth = enabled; break;
                }
                preferences.Save(); UpdateHudLabels(); UpdateAdaptiveControls(); ComposeHudSummary(); UpdateSummary(); ResizeAppearance(false);
                return CommandResult.Ok(r, "HUD 偏好已保存。");
            }, ct));
        router.Register("ui.clash.group", "选择 HUD 显示的 FlClash 策略组，空字符串为自动", (r, ct) => OnUi(r, () =>
        {
            if (r.String("value") is not string value) return CommandResult.Fail(r, "invalid_arguments", "value 应为策略组名称。");
            preferences.ClashGroup = value; preferences.Save(); _ = RefreshClashAsync(); return CommandResult.Ok(r, "已选择策略组。");
        }, ct));
        router.Register("hud.status", "读取本机网速、FlClash 节点及显示偏好", (r, ct) => OnUi(r, () => CommandResult.Ok(r, "HUD 状态", new
        {
            system = systemPerformance.Current, showCpu = preferences.ShowSystemCpu, showMemory = preferences.ShowSystemMemory,
            content = preferences.CapsuleContent, preferredMediaApp = preferences.PreferredMediaApp, selectedMedia = SummaryMedia()?.App,
            network = new { enabled = preferences.ShowNetwork, downloadBytesPerSecond = network.Download, uploadBytesPerSecond = network.Upload, adapters = network.AdapterCount },
            clash = clashState, clashEndpoint = flClash.Endpoint,
            scrollOverflow = preferences.ScrollOverflow, autoWidth = preferences.AutoCapsuleWidth, scrolling = marqueeKey != null,
            fitWidth = preferences.HudFitWidth, order = preferences.HudOrder, fullText = metricSummary, displayedText = SummaryText.Text
        }), ct));
        router.Register("hud.clash.refresh", "刷新 FlClash 当前策略组和已缓存延迟", async (r, ct) =>
        { await Dispatcher.InvokeAsync(RefreshClashAsync).Task.Unwrap(); return CommandResult.Ok(r, "已刷新 FlClash 状态。"); });
        router.Register("hud.clash.test", "通过当前节点进行一次延迟测试", async (r, ct) =>
        {
            string? node = await Dispatcher.InvokeAsync(() => clashState.State == "connected" ? clashState.Node : null);
            if (string.IsNullOrEmpty(node) || node is "DIRECT" or "REJECT") return CommandResult.Fail(r, "not_connected", "请先连接 FlClash 并选择代理节点。");
            int? delay = await flClash.TestDelayAsync(node, ct);
            await Dispatcher.InvokeAsync(async () => await RefreshClashAsync()).Task.Unwrap();
            return delay is > 0 ? CommandResult.Ok(r, "当前节点测速完成。", new { node, delayMs = delay }) : CommandResult.Fail(r, "timeout", "当前节点测速超时。");
        });
    }
    private void SampleHud()
    {
        if (preferences.ShowNetwork && (UseModularCapsule ? Widgets.Any(x => x.Kind is "download" or "upload") : preferences.ShowDownload || preferences.ShowUpload) && IsVisible)
        {
            try { network.Sample(); } catch (NetworkInformationException) { }
        }
        if (++clashTicks % 5 == 1 && preferences.ShowClash && (!UseModularCapsule || Widgets.Any(x => x.Kind is "node" or "delay")) && IsVisible) _ = RefreshClashAsync();
        ComposeHudSummary(); UpdateHudLabels();
    }
    private void ComposeHudSummary()
    {
        var parts = new Dictionary<string, HudPart>();
        var sample = systemPerformance.Current;
        void Add(string id, string text, string? compact = null) { if (HudEnabled(id)) parts[id] = new(id, text, compact ?? text); }
        Add("cpu", sample.CpuPercent is double cpu ? $"CPU {cpu:F1}%" : "CPU —");
        Add("memory", sample.MemoryPercent is double memory ? $"内存 {memory:F0}% ({sample.UsedBytes / 1073741824d:F1}/{sample.TotalBytes / 1073741824d:F1} GB)" : "内存 —", sample.MemoryPercent is double mem ? $"内存 {mem:F0}%" : "内存 —");
        Add("download", $"↓{ClashHud.FormatRate(network.Download)}"); Add("upload", $"↑{ClashHud.FormatRate(network.Upload)}");
        Add("clash", clashState.State == "connected" ? $"{clashState.Node} {(clashState.DelayMs is > 0 ? clashState.DelayMs + " ms" : "未测速")}" : "FlClash 未连接");
        var app = processSampler.History.LastOrDefault();
        Add("appCpu", app?.CpuPercent is double appCpu && processSampler.State == "sampling" ? $"应用CPU {appCpu:F1}%" : "应用CPU —");
        Add("appMemory", app != null && processSampler.State == "sampling" ? $"应用 {app.WorkingSet / 1048576d:F0} MB" : "应用内存 —");
        orderedHudParts = preferences.HudOrder.Where(parts.ContainsKey).Select(x => parts[x]).ToList();
        metricSummary = orderedHudParts.Count > 0 ? string.Join(" · ", orderedHudParts.Select(x => x.Text)) : "HUD 显示项已全部关闭";
    }
    private async Task RefreshClashAsync()
    {
        if (clashBusy || closing || !preferences.ShowClash) return;
        clashBusy = true;
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); clashRequest = request;
        try
        {
            var state = await flClash.ReadAsync(preferences.ClashGroup, request.Token);
            if (closing || !preferences.ShowClash || request.IsCancellationRequested) return;
            clashState = state;
            updatingClashGroups = true;
            var choices = new[] { new GroupChoice("", "自动选择策略组") }.Concat((state.Groups ?? []).Select(x => new GroupChoice(x, x))).ToArray();
            ClashGroupSelector.ItemsSource = choices; ClashGroupSelector.SelectedItem = choices.FirstOrDefault(x => x.Id == preferences.ClashGroup) ?? choices[0];
            updatingClashGroups = false;
            ComposeHudSummary(); UpdateHudLabels(); UpdateSummary(); ResizeAppearance(false);
        }
        catch (OperationCanceledException) { }
        finally { clashBusy = false; if (clashRequest == request) clashRequest = null; updatingClashGroups = false; }
    }
    private void UpdateHudLabels()
    {
        NetworkButton.Content = preferences.ShowNetwork ? "HUD 网速                 开启" : "HUD 网速                 关闭";
        CpuButton.Content = preferences.ShowSystemCpu ? "整机 CPU                    开启" : "整机 CPU                    关闭";
        MemoryButton.Content = preferences.ShowSystemMemory ? "系统内存                    开启" : "系统内存                    关闭";
        ClashButton.Content = preferences.ShowClash ? "HUD FlClash 节点       开启" : "HUD FlClash 节点       关闭";
        ScrollButton.Content = preferences.ScrollOverflow ? "文字溢出滚动            开启" : "文字溢出滚动            关闭";
        AutoWidthButton.Content = preferences.AutoCapsuleWidth ? "胶囊自适应长度        开启" : "胶囊自适应长度        关闭";
        NetworkText.Text = preferences.ShowNetwork ? $"网络  ↓ {ClashHud.FormatRate(network.Download)}  ↑ {ClashHud.FormatRate(network.Upload)}" : "网络采样已关闭";
        ClashText.Text = clashState.State == "connected" ? $"FlClash · {clashState.Group} → {clashState.Node}\n上次测速：{(clashState.DelayMs is > 0 ? clashState.DelayMs + " ms" : "暂无有效延迟")}" :
            "FlClash：" + (clashState.State switch
            {
                "controller_disabled" => "请开启仅本机外部控制接口，开启后自动连接。", "waiting" => "等待连接",
                "off" => "HUD 节点显示已关闭", "timeout" => "本机接口连接超时", "unauthorized" => "本机接口认证失败",
                "group_missing" => "所选策略组已不存在，请重新选择", _ => "暂未连接，请检查 FlClash 是否运行"
            });
        ClashGroupSelector.IsEnabled = preferences.ShowClash && (clashState.Groups?.Length ?? 0) > 0;
    }
    private double SummaryTextWidth() => new FormattedText(SummaryText.Text ?? "", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
        new Typeface(SummaryText.FontFamily, SummaryText.FontStyle, SummaryText.FontWeight, SummaryText.FontStretch), SummaryText.FontSize, Brushes.White,
        VisualTreeHelper.GetDpi(this).PixelsPerDip).WidthIncludingTrailingWhitespace;
    private double AutomaticCapsuleWidth() => UseModularCapsule ? WidgetAutomaticWidth() : Math.Clamp(Math.Ceiling((MeasureSummary(capsuleFullSummary.Length > 0 ? capsuleFullSummary : SummaryText.Text ?? "") + 108) / 16) * 16, 160, Math.Min(680, LayoutMaxWidth));
    private void RefreshSummaryPresentation()
    {
        if (UseModularCapsule) { StopSummaryScroll(); RefreshWidgetMotion(); return; }
        if (!IsLoaded || !IsVisible || editingLayout || preferences.DisplayMode != "capsule" || !preferences.ScrollOverflow || !MotionEnabled)
        { StopSummaryScroll(); return; }
        double viewport = SummaryViewport.ActualWidth;
        double width = SummaryTextWidth();
        if (viewport <= 0 || width <= viewport + 1) { StopSummaryScroll(); return; }
        string key = CapsuleUsesHud ? "hud:" + clashState.Node : SummaryText.Text;
        int distance = (int)Math.Ceiling((width - viewport) / 32) * 32;
        SummaryText.Width = width; SummaryText.TextTrimming = TextTrimming.None;
        if (key == marqueeKey && distance == marqueeDistance && Math.Abs(viewport - marqueeViewport) < 1) return;
        marqueeKey = key; marqueeDistance = distance; marqueeViewport = viewport;
        double travel = Math.Max(1.5, distance / 35d);
        var animation = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(2 + 2 * travel), RepeatBehavior = RepeatBehavior.Forever };
        animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1))));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(-distance, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1 + travel))));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(-distance, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2 + travel))));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2 + 2 * travel))));
        SummaryTranslate.BeginAnimation(TranslateTransform.XProperty, animation);
    }
    private void StopSummaryScroll()
    {
        SummaryTranslate.BeginAnimation(TranslateTransform.XProperty, null); SummaryTranslate.X = 0;
        SummaryText.Width = double.NaN; SummaryText.TextTrimming = TextTrimming.CharacterEllipsis; marqueeKey = null;
    }
    private async void HudToggleClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string command }) return;
        bool current = command switch { "ui.cpu" => preferences.ShowSystemCpu, "ui.memory" => preferences.ShowSystemMemory, "ui.network" => preferences.ShowNetwork, "ui.clash" => preferences.ShowClash, "ui.scroll" => preferences.ScrollOverflow, _ => preferences.AutoCapsuleWidth };
        await ExecuteAsync(command, new { value = current ? "off" : "on" });
    }
    private async void ClashGroupChanged(object sender, SelectionChangedEventArgs e)
    { if (!updatingClashGroups && ClashGroupSelector.SelectedItem is GroupChoice selected) await ExecuteAsync("ui.clash.group", new { value = selected.Id }); }
}
