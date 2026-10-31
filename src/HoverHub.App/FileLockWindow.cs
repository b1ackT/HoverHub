using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace HoverHub.App;

internal sealed class FileLockWindow : Window
{
    private readonly TextBox path = new() { Margin = new Thickness(0, 0, 0, 10), Padding = new Thickness(10), FontSize = 12 };
    private readonly TextBox report = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, BorderThickness = new Thickness(0), Padding = new Thickness(12), FontFamily = new FontFamily("Consolas, Microsoft YaHei UI") };
    private readonly TextBlock hint = new() { FontSize = 11, Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap };
    private readonly Button scan = new() { Content = "查询 / 刷新" };
    private readonly ComboBox owners = new() { DisplayMemberPath = "Label", Margin = new Thickness(0, 0, 0, 8) };
    private readonly Button closeProgram = new() { Content = "请求关闭程序", IsEnabled = false };
    private readonly Button forceEnd = new() { Content = "强制结束程序", IsEnabled = false };
    private string[] targets = [];
    private DialogAttachment? attachment;
    private bool closed, runningAction, settingPath;
    internal nint AttachedDialog => attachment?.Dialog ?? 0;
    private CancellationTokenSource? request;
    private bool busy;
    internal FileLockWindow()
    {
        Title = "HoverHub · 文件占用诊断"; Width = 640; Height = 540; MinWidth = 460; MinHeight = 340;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true;
        Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; AllowDrop = true;
        FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"); Foreground = (Brush)FindResource("TextPrimary");
        var root = new Grid(); Content = root;
        var dock = new DockPanel { Margin = new Thickness(18) };
        root.Children.Add(new Border { Background = (Brush)FindResource("Surface"), CornerRadius = new CornerRadius(14), Child = dock });
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 16) }; DockPanel.SetDock(header, Dock.Top); dock.Children.Add(header);
        var close = new Button { Content = "×", Style = (Style)FindResource("IconButton") }; DockPanel.SetDock(close, Dock.Right); header.Children.Add(close); close.Click += (_, _) => Close();
        var title = new TextBlock { Text = "文件占用诊断", FontWeight = FontWeights.SemiBold, FontSize = 15, Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center };
        title.MouseLeftButtonDown += (_, e) => { if (e.ChangedButton == MouseButton.Left) { try { DragMove(); } catch (InvalidOperationException) { } e.Handled = true; } }; header.Children.Add(title);
        var controls = new StackPanel(); DockPanel.SetDock(controls, Dock.Top); dock.Children.Add(controls);
        controls.Children.Add(new TextBlock { Text = "输入路径、粘贴路径，或拖入一个文件 / 文件夹", FontSize = 11, Foreground = (Brush)FindResource("Muted"), Margin = new Thickness(0, 0, 0, 8) }); controls.Children.Add(path);
        var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) }; controls.Children.Add(actions);
        Add("选择文件", () => { var picker = new Microsoft.Win32.OpenFileDialog(); if (picker.ShowDialog(this) == true) path.Text = picker.FileName; });
        Add("选择目录", () => { var picker = new Microsoft.Win32.OpenFolderDialog(); if (picker.ShowDialog(this) == true) path.Text = picker.FolderName; });
        Add("粘贴路径", () => { if (Clipboard.ContainsText()) path.Text = Clipboard.GetText().Trim().Trim('"'); });
        actions.Children.Add(scan); scan.Click += async (_, _) => await QueryAsync();
        Add("停止", () => { request?.Cancel(); hint.Text = "已请求停止，等待当前系统查询返回。"; });
        Add("复制结果", () => { if (report.Text.Length > 0) Clipboard.SetText(report.Text); });
        controls.Children.Add(new TextBlock { Text = "选择本次查询中的占用程序", FontSize = 11, Foreground = (Brush)FindResource("Muted"), Margin = new Thickness(0, 0, 0, 6) });
        controls.Children.Add(owners);
        var releaseActions = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) }; controls.Children.Add(releaseActions);
        releaseActions.Children.Add(closeProgram); releaseActions.Children.Add(forceEnd);
        closeProgram.Click += async (_, _) => await ReleaseSelectedAsync(false);
        forceEnd.Click += async (_, _) => await ReleaseSelectedAsync(true);
        owners.SelectionChanged += (_, _) => UpdateReleaseButtons();
        path.TextChanged += (_, _) => { if (!settingPath) { targets = []; owners.ItemsSource = null; UpdateReleaseButtons(); } };
        DockPanel.SetDock(hint, Dock.Bottom); dock.Children.Add(hint); dock.Children.Add(report);
        foreach (var box in new[] { path, report }) { box.Background = (Brush)FindResource("SurfaceSecondary"); box.Foreground = (Brush)FindResource("TextPrimary"); box.CaretBrush = (Brush)FindResource("Accent"); box.BorderBrush = (Brush)FindResource("Outline"); }
        hint.Foreground = (Brush)FindResource("Muted"); hint.Text = "先查询并选择程序；请求关闭会让应用自行退出，强制结束需要确认。";
        path.KeyDown += async (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; await QueryAsync(); } };
        PreviewDragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        Drop += async (_, e) => { if (!busy && !runningAction && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths) { path.Text = paths[0]; await QueryAsync(); } };
        var resize = new Thumb { Width = 14, Height = 14, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Cursor = Cursors.SizeNWSE, Opacity = 0 };
        resize.DragDelta += (_, e) => { Width = Math.Clamp(Width + e.HorizontalChange, MinWidth, SystemParameters.VirtualScreenWidth); Height = Math.Clamp(Height + e.VerticalChange, MinHeight, SystemParameters.VirtualScreenHeight); }; root.Children.Add(resize);
        Closed += (_, _) => { closed = true; request?.Cancel(); attachment?.Dispose(); };
        void Add(string text, Action action) { var button = new Button { Content = text, Margin = new Thickness(0, 0, 4, 4) }; button.Click += (_, _) => { if (text is "停止" or "复制结果" || !busy && !runningAction) action(); }; actions.Children.Add(button); }
    }
    internal async Task QueryAsync(string? file = null)
    {
        if (busy || runningAction || closed) return;
        if (file != null) { settingPath = true; path.Text = file; settingPath = false; targets = [file]; }
        if (targets.Length == 0) targets = [path.Text.Trim().Trim('"')];
        var snapshot = targets.ToArray();
        busy = true; scan.IsEnabled = false; path.IsReadOnly = true; owners.ItemsSource = null; UpdateReleaseButtons();
        request = new CancellationTokenSource(); hint.Text = "正在查询文件使用者…";
        try
        {
            var result = await Task.Run(() => FileLockService.Query(snapshot, request.Token));
            if (closed) return;
            report.Text = FileLockService.Report(result); hint.Text = $"查询完成 · {result.Owners.Length} 个文件使用者 · {result.FileCount} 个文件";
            owners.ItemsSource = result.Owners; if (result.Owners.Length > 0) owners.SelectedIndex = 0;
            if (attachment != null) hint.Text += "；释放后在 Explorer 原提示中点击重试。";
        }
        catch (OperationCanceledException) { hint.Text = "查询已停止。"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or ArgumentException)
        { hint.Text = "查询失败：" + ex.Message; report.Text = ""; }
        finally { busy = false; scan.IsEnabled = true; path.IsReadOnly = attachment != null; request.Dispose(); request = null; UpdateReleaseButtons(); }
    }
    private void UpdateReleaseButtons() => closeProgram.IsEnabled = forceEnd.IsEnabled = !closed && !busy && !runningAction && owners.SelectedItem is FileLockService.Owner owner && FileLockService.CanEnd(owner);
    private async Task ReleaseSelectedAsync(bool force)
    {
        if (busy || runningAction || closed || owners.SelectedItem is not FileLockService.Owner owner || !FileLockService.CanEnd(owner)) return;
        var snapshot = targets.ToArray();
        runningAction = true; scan.IsEnabled = false; path.IsReadOnly = true; UpdateReleaseButtons();
        string? actionMessage = null;
        try
        {
            if (force && MessageBox.Show(this, $"强制结束以下占用程序？未保存的内容可能丢失。\n\n{owner.Name}\nPID：{owner.Pid}\n{owner.Executable}", "强制结束占用程序", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            hint.Text = force ? "正在校验占用关系并结束程序…" : "正在校验占用关系并请求程序关闭…";
            var result = await Task.Run(() => FileLockService.Release(snapshot, owner.Pid, owner.StartTime, force, CancellationToken.None));
            actionMessage = result.State switch
            {
                "exited" => "程序已退出，已重新检查文件占用。", "already_exited" => "该程序已退出。",
                "not_owner" => "该进程已不再占用目标文件，未执行结束。", "no_main_window" => "此进程没有可关闭的主窗口，可核对后选择强制结束。",
                "close_requested" => "已请求正常关闭；应用可能在等待保存确认，请处理后刷新。", _ => "已请求结束，但程序尚未退出，请稍后刷新。"
            };
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        { actionMessage = "操作失败：" + ex.Message; }
        finally
        {
            runningAction = false;
            if (!closed) { await QueryAsync(); if (actionMessage != null) hint.Text = actionMessage; UpdateReleaseButtons(); }
        }
    }
    internal void ShowAttached(nint dialog, string[] paths)
    {
        targets = paths.ToArray(); settingPath = true; path.Text = string.Join(Environment.NewLine, paths); settingPath = false; path.IsReadOnly = true;
        Width = 560; Height = 580; ShowActivated = false; Topmost = false;
        new System.Windows.Interop.WindowInteropHelper(this).Owner = dialog;
        Show(); attachment = new DialogAttachment(this, dialog); _ = QueryAsync();
    }
}
